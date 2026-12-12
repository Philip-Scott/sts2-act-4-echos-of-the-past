#!/usr/bin/env python3
"""Worktree-local native playtests with private or explicitly shared-visible X11."""

import argparse
import hashlib
import json
import os
from pathlib import Path
import re
import shutil
import signal
import socket
import subprocess
import sys
import tempfile
import time


ROOT = Path(__file__).resolve().parent.parent
RUNS = ROOT / "artifacts/native-demo"
CACHE_PATHS = ("cache/mesa_shader_cache", "xdg/SlayTheSpire2/shader_cache")
DOWNFALL_SCENARIOS = tuple("downfall-" + name for name in (
    "snecko", "slimeboss", "hermit", "hexaghost", "guardian", "champ", "awakened", "automaton"))
MANUAL_PARTIES = ("party-1", "party-2", "party-3", "party-4", "downfall-party")
DOWNFALL_INSPECTIONS = ("downfall-party", "downfall-matchup")


def required_file(path):
    path = Path(path).expanduser().resolve(strict=True)
    if not path.is_file():
        raise ValueError(f"Not a file: {path}")
    return path


def tool(name):
    found = shutil.which(name)
    if not found:
        raise ValueError(f"Missing {name}; see native Corrupted Player README dependency setup.")
    return str(Path(found).resolve())


def resolve_xvfb():
    configured = os.environ.get("ARCHITECT_XVFB")
    if configured:
        return tool(configured)
    if shutil.which("Xvfb"):
        return tool("Xvfb")
    candidate = ROOT / "artifacts/tools/xvfb/usr/bin/Xvfb"
    return tool(str(candidate) if candidate.is_file() else "Xvfb")


def private_preflight():
    xvfb = resolve_xvfb()
    for name in ("bwrap", "xauth", "xdpyinfo", "xdotool", "magick"):
        tool(name)
    required_file("/usr/share/glvnd/egl_vendor.d/50_mesa.json")
    return xvfb


def mods_input(game):
    mods = Path(os.environ.get("ARCHITECT_MODS_INPUT", ROOT / "artifacts/mods")).expanduser().resolve()
    base = mods if "ARCHITECT_MODS_INPUT" in os.environ else game / "mods"
    for name, directory in (("TheArchitect", mods), ("BaseLib", base)):
        for suffix in ("dll", "json", "pck"):
            path = directory / name / f"{name}.{suffix}"
            if not path.is_file():
                raise ValueError(f"Missing {path}. Build TheArchitect first; an ARCHITECT_MODS_INPUT "
                                 "override must include BaseLib.dll, BaseLib.json and BaseLib.pck "
                                 "under BaseLib/ (no installed-runtime fallback).")
    return mods, base / "BaseLib"


def hashes(directory):
    return {str(p.relative_to(directory)): hashlib.sha256(p.read_bytes()).hexdigest()
            for p in sorted(directory.rglob("*")) if p.is_file()}


def mod_directories(directory):
    return [child for child in sorted(directory.iterdir())
            if child.is_dir() and not child.name.startswith(".") and
            any(manifest.is_file() and
                (manifest.with_suffix(".dll").is_file() or manifest.with_suffix(".pck").is_file())
                for manifest in child.glob("*.json"))]


def mod_hashes(directory):
    return {f"{mod.name}/{relative}": digest
            for mod in mod_directories(directory) for relative, digest in hashes(mod).items()}


def copy_mods(source, destination):
    destination.mkdir()
    for mod in mod_directories(source):
        shutil.copytree(mod, destination / mod.name)


def write_json(path, value):
    temporary = path.with_suffix(".tmp")
    temporary.write_text(json.dumps(value, indent=2) + "\n")
    temporary.replace(path)


def load_party_history(path, member_count):
    source = required_file(path).read_bytes()
    config = json.loads(source)
    if not isinstance(config, dict) or not isinstance(config.get("Seed"), str) or not config["Seed"].strip():
        raise ValueError("Party history requires a nonempty Seed string.")
    members = config.get("Members")
    if not isinstance(members, list) or len(members) != member_count:
        raise ValueError(f"Party history requires exactly {member_count} Members.")
    copied_config = {"Seed": config["Seed"], "Members": []}
    histories = {}
    identities = set()
    for index, member in enumerate(members, 1):
        if not isinstance(member, dict):
            raise ValueError(f"Party history member {index} must be an object.")
        copied_member = {}
        for field, minimum in (("MaxEnergy", 1), ("BaseOrbSlotCount", 0)):
            value = member.get(field)
            if type(value) is not int or value < minimum:
                raise ValueError(f"Party history member {index} requires integer {field} >= {minimum}.")
            copied_member[field] = value
        for field, role in (("PlayerHistoryPath", "player"), ("OpponentHistoryPath", "opponent")):
            value = member.get(field)
            if not isinstance(value, str) or not Path(value).is_absolute():
                raise ValueError(f"Party history member {index} requires an absolute {field}.")
            content = required_file(value).read_bytes()
            history = json.loads(content)
            if (not isinstance(history, dict) or history.get("win") is not True or
                    history.get("was_abandoned") is not False or
                    not isinstance(history.get("players"), list) or len(history["players"]) != 1 or
                    not isinstance(history["players"][0], dict)):
                raise ValueError(f"Party history member {index} {role} requires a completed single-player victory.")
            seed, start_time = history.get("seed"), history.get("start_time")
            if not isinstance(seed, str) or not seed.strip() or type(start_time) is not int:
                raise ValueError(f"Party history member {index} {role} requires a seed and integer start_time.")
            identity = (seed, start_time)
            if identity in identities:
                raise ValueError("Choose distinct victories across all party history selections.")
            identities.add(identity)
            relative = f"party-history/{role}-{index}.run"
            histories[relative] = content
            copied_member[field] = relative
        copied_config["Members"].append(copied_member)
    return copied_config, histories, hashlib.sha256(source).hexdigest()


def copy_party_history(run, selection):
    config, histories, source_hash = selection
    (run / "party-history").mkdir(mode=0o700)
    for relative, content in histories.items():
        (run / relative).write_bytes(content)
    members = [{**member,
                "PlayerHistoryPath": str(run / member["PlayerHistoryPath"]),
                "OpponentHistoryPath": str(run / member["OpponentHistoryPath"])}
               for member in config["Members"]]
    write_json(run / "party-history.json", {"Seed": config["Seed"], "Members": members})
    files = ["party-history.json", *histories]
    return {"party_history": True, "party_history_source_sha256": source_hash,
            "party_history_files": {relative: hashlib.sha256((run / relative).read_bytes()).hexdigest()
                                    for relative in files}}


def owned_run(name):
    if not re.fullmatch(r"run-[a-zA-Z0-9_-]+", name):
        raise ValueError("Use the exact run-* ID printed by this worktree's launcher, not a path.")
    run = RUNS / name
    if run.is_symlink() or run.resolve().parent != RUNS.resolve():
        raise ValueError("Run must belong to this worktree.")
    metadata = json.loads((run / "run.json").read_text())
    if not isinstance(metadata, dict):
        raise ValueError(f"Invalid run receipt: {run}/run.json")
    if metadata.get("worktree") != str(ROOT):
        raise ValueError("Run belongs to a different worktree.")
    if metadata.get("state") not in ("preparing", "starting", "running", "stopping", "exited"):
        raise ValueError(f"Invalid run state: {run}/run.json")
    return run, metadata


def stop_child(process):
    if process is not None and process.poll() is None:
        process.terminate()
        try:
            process.wait(timeout=5)
        except subprocess.TimeoutExpired:
            process.kill()
            process.wait()


def recording_command(run, resolution):
    return [tool("ffmpeg"), "-hide_banner", "-loglevel", "warning", "-n",
            "-f", "x11grab", "-framerate", "30", "-video_size", resolution,
            "-i", ":0", "-an", "-c:v", "libx264", "-preset", "ultrafast",
            "-crf", "23", "-pix_fmt", "yuv420p", "-threads", "2",
            "-movflags", "+faststart", str(run / "playtest.mp4")]


def private_audio_command():
    return [tool("pipewire"), "-c", str(ROOT / "scripts/native-demo-audio.conf")]


def finish_recording(recorder, run):
    try:
        if recorder.poll() is None:
            recorder.communicate(input=b"q\n", timeout=30)
        if recorder.returncode != 0:
            raise ValueError(f"Video recording failed; inspect {run}/recording.log.")
        probe = subprocess.run(
            [tool("ffprobe"), "-v", "error", "-select_streams", "v:0",
             "-show_entries", "stream=width,height,nb_frames:format=duration",
             "-of", "json", str(run / "playtest.mp4")],
            check=True, capture_output=True, text=True, timeout=15)
        video = json.loads(probe.stdout)
        if (not video.get("streams") or
                int(video["streams"][0].get("nb_frames", 0)) < 1 or
                float(video.get("format", {}).get("duration", 0)) <= 0):
            raise ValueError(f"Recording contains no video frames: {run}/playtest.mp4")
        write_json(run / "recording.json", video)
    finally:
        stop_child(recorder)


def seed_shader_cache(run, game, requested=None, cold=False):
    if cold:
        return None
    if requested:
        source, metadata = owned_run(requested)
        candidates = [(source, metadata)]
    else:
        candidates = []
        for receipt in sorted(RUNS.glob("run-*/run.json"), key=lambda p: p.stat().st_mtime, reverse=True):
            source, metadata = owned_run(receipt.parent.name)
            candidates.append((source, metadata))
    for source, metadata in candidates:
        compatible = (metadata["state"] == "exited" and metadata.get("exit_code") == 0
                      and metadata["game"] == str(game)
                      and metadata.get("display") == ":0 (private namespace)")
        if not compatible:
            if requested:
                raise ValueError("--cache-from requires a completed virtual run of this game in this worktree.")
            continue
        copied = False
        for relative in CACHE_PATHS:
            directory = source / relative
            if directory.is_dir():
                shutil.copytree(directory, run / relative)
                copied = True
        if copied:
            return source.name
        if requested:
            raise ValueError(f"{source.name} has no shader caches to copy.")
    return None


def local_display_socket(display):
    match = re.fullmatch(r":([0-9]+)(?:\.[0-9]+)?", display)
    if not match:
        raise ValueError("--shared-visible requires a local DISPLAY such as :0 (no TCP).")
    return Path("/tmp/.X11-unix") / ("X" + match.group(1))


def sandbox_command(game, run, xvfb, render_threads=4, shared_display=None, render_device=None):
    # Hide host homes, Steam/desktop sockets, and sibling run control sockets.
    command = [tool("bwrap"), "--die-with-parent", "--unshare-pid", "--unshare-net",
               "--unshare-ipc", "--unshare-uts", "--ro-bind", "/", "/"]
    homes = {str(Path(path).resolve()) for path in ("/home", "/var/home", "/root", Path.home())
             if Path(path).exists()}
    for home in sorted(homes):
        command += ["--tmpfs", home]
    command += ["--tmpfs", "/run", "--bind", str(run / "tmp"), "/tmp",
               "--ro-bind", str(ROOT), str(ROOT), "--tmpfs", str(RUNS),
               "--ro-bind", str(game), str(game),
               "--bind", str(run), str(run),
               "--ro-bind", str(run / "mods"), str(run / "mods"),
               "--ro-bind", str(run / "mods"), str(game / "mods"),
               "--dev", "/dev", "--proc", "/proc", "--clearenv"]
    if shared_display:
        display_socket = str(local_display_socket(shared_display))
        command += ["--ro-bind", display_socket, display_socket,
                    "--ro-bind", str(run / "Xauthority"), str(run / "Xauthority"),
                    "--dev-bind", render_device, render_device]
    else:
        command += ["--ro-bind", xvfb, str(run / "Xvfb")]
    environment = {
        "PATH": "/usr/bin:/bin", "LANG": "C.UTF-8", "HOME": str(run / "home"),
        "XDG_DATA_HOME": str(run / "xdg"), "XDG_CONFIG_HOME": str(run / "config"),
        "XDG_CACHE_HOME": str(run / "cache"), "XDG_RUNTIME_DIR": str(run / "tmp"),
        "TMPDIR": str(run / "tmp"),
        "__GLX_VENDOR_LIBRARY_NAME": "mesa",
        "__EGL_VENDOR_LIBRARY_FILENAMES": "/usr/share/glvnd/egl_vendor.d/50_mesa.json",
        "ALSA_CONFIG_PATH": str(ROOT / "scripts/native-demo-alsa.conf"),
        "ARCHITECT_NATIVE_RUNTIME": str(run),
    }
    if shared_display:
        environment.update(DISPLAY=shared_display, XAUTHORITY=str(run / "Xauthority"))
    else:
        environment.update(LIBGL_ALWAYS_SOFTWARE="1", LP_NUM_THREADS=str(render_threads))
    environment.update({k: v for k, v in os.environ.items() if k.startswith("DOTNET_")})
    for key, value in environment.items():
        command += ["--setenv", key, value]
    return command + ["--chdir", str(run), tool("python3"), str(Path(__file__).resolve()),
                      "_serve", run.name]


def launch(args):
    save_template = getattr(args, "save_template", None)
    save_input = getattr(args, "save_input", None)
    if save_template or save_input:
        expected_scenario = "save-template" if save_template else "save-input"
        if (save_template and save_input or args.scenario != expected_scenario or
                args.layout_only or getattr(args, "party_history", None)):
            raise ValueError("Save fixtures cannot be combined with other scenarios.")
    if args.scenario in ("save-template", "save-input") and not (save_template or save_input):
        raise ValueError("Save fixtures require an input path.")
    if save_template and args.shared_visible:
        raise ValueError("Template export requires a private display.")
    if save_input and args.shared_visible and not args.manual:
        raise ValueError("Visible save fixtures require --manual.")
    party_history_path = getattr(args, "party_history", None)
    if party_history_path is not None and (
            not args.manual or not args.shared_visible or args.scenario not in MANUAL_PARTIES[:4]):
        raise ValueError("--party-history requires --manual --shared-visible and --party-1/2/3/4.")
    if args.scenario in ("enchantment-art", "stance-tooltips", "stance-vfx", "watcher-audio", "watcher-background") and args.shared_visible:
        raise ValueError(f"--{args.scenario} requires a private display; omit --shared-visible.")
    if args.manual and (not args.shared_visible or args.scenario not in MANUAL_PARTIES + DOWNFALL_INSPECTIONS + ("save-input",)):
        raise ValueError("--manual requires --shared-visible and --party-1/2/3/4, --downfall-party or --downfall-matchup.")
    if args.scenario in DOWNFALL_INSPECTIONS and not args.manual:
        raise ValueError(f"--{args.scenario} requires --manual and --shared-visible.")
    if args.scenario == "party-1" and not args.manual:
        raise ValueError("--party-1 requires --manual.")
    if args.layout_only and (args.manual or args.scenario not in ("party-2", "party-3", "party-4")):
        raise ValueError("--layout-only requires --party-2, --party-3 or --party-4 without --manual.")
    if getattr(args, "downfall_keywords", False) and args.scenario not in DOWNFALL_SCENARIOS:
        raise ValueError("--downfall-keywords requires a --downfall-<character> scenario.")
    if getattr(args, "record", False):
        if args.shared_visible:
            raise ValueError("--record requires a private display; shared desktop recording is not allowed.")
        tool("ffmpeg")
        tool("ffprobe")
    if args.scenario == "watcher-audio":
        tool("pipewire")
        tool("wireplumber")
        tool("pactl")
    party_history = load_party_history(party_history_path, int(args.scenario[-1])) if party_history_path is not None else None
    game = required_file(Path(args.game) / "SlayTheSpire2").parent
    requires_snapshot = args.scenario not in DOWNFALL_SCENARIOS + DOWNFALL_INSPECTIONS + ("save-template", "save-input", "ancient", "saved-run", "relic-art", "enchantment-art", "violet-lotus", "stance-tooltips", "watcher-audio", "watcher-background", "party", "party-1", "party-2", "party-3", "party-4", "party-layout", "party-layout-prototype", "attack-vfx", "deck-preview", "ending", "corruption", "stance-vfx", "encounters")
    if requires_snapshot and not os.environ.get("ARCHITECT_SNAPSHOT_INPUT"):
        raise ValueError("Set ARCHITECT_SNAPSHOT_INPUT to the captured snapshot to copy (never modified).")
    snapshot = required_file(os.environ["ARCHITECT_SNAPSHOT_INPUT"]) if (
        requires_snapshot or args.scenario == "deck-preview" and os.environ.get("ARCHITECT_SNAPSHOT_INPUT")
    ) else None
    run_save = None
    if args.scenario == "saved-run":
        if not os.environ.get("ARCHITECT_RUN_INPUT"):
            raise ValueError("Set ARCHITECT_RUN_INPUT to the saved run to copy (never modified).")
        run_save = required_file(os.environ["ARCHITECT_RUN_INPUT"])
    shared_display = os.environ.get("DISPLAY", "") if args.shared_visible else None
    if args.shared_visible:
        if not local_display_socket(shared_display).is_socket():
            raise ValueError("Host X11 socket is unavailable; set DISPLAY to a running local X11 server.")
        if not os.environ.get("XAUTHORITY"):
            raise ValueError("Set XAUTHORITY to the host X11 authorization file for --shared-visible.")
        authority = required_file(os.environ["XAUTHORITY"])
        if not re.fullmatch(r"/dev/dri/renderD[0-9]+", args.render_device) or not Path(args.render_device).is_char_device():
            raise ValueError("--render-device must name an available /dev/dri/renderD* GPU render node.")
        if args.cache_from:
            raise ValueError("--cache-from currently supports private software displays only; omit it for shared-visible.")
    xvfb = None if args.shared_visible else private_preflight()
    if args.shared_visible:
        for name in ("bwrap", "xdpyinfo"):
            tool(name)
        required_file("/usr/share/glvnd/egl_vendor.d/50_mesa.json")
    mods, base_input = mods_input(game)
    if args.scenario in DOWNFALL_SCENARIOS + DOWNFALL_INSPECTIONS:
        for suffix in ("dll", "json", "pck"):
            required_file(mods / f"Downfall/Downfall.{suffix}")
    RUNS.mkdir(parents=True, exist_ok=True)
    run = Path(tempfile.mkdtemp(prefix=f"run-{time.strftime('%Y%m%d-%H%M%S')}-{args.label}-",
                               dir=RUNS))
    metadata = {"id": run.name, "worktree": str(ROOT), "game": str(game),
                "label": args.label, "scenario": args.scenario, "state": "preparing",
                "manual": args.manual,
                "record": getattr(args, "record", False),
                "downfall_keywords": getattr(args, "downfall_keywords", False),
                "layout_only": args.layout_only,
                "render_threads": None if args.shared_visible else args.render_threads,
                "display_mode": "shared-visible" if args.shared_visible else "virtual",
                "host_display": shared_display, "resolution": args.resolution,
                "render_device": args.render_device if args.shared_visible else None}
    write_json(run / "run.json", metadata)
    process = None
    try:
        before = mod_hashes(mods)
        copy_mods(mods, run / "mods")
        if mod_hashes(mods) != before or hashes(run / "mods") != before:
            raise ValueError("Mods changed while copying; finish the build before launching.")
        if "ARCHITECT_MODS_INPUT" not in os.environ:
            base = run / "mods/BaseLib"
            base.mkdir(exist_ok=True)
            for suffix in ("dll", "json", "pck"):
                shutil.copyfile(required_file(base_input / f"BaseLib.{suffix}"),
                                base / f"BaseLib.{suffix}")
        for mod in ("BaseLib", "TheArchitect"):
            for suffix in ("dll", "json", "pck"):
                required_file(run / f"mods/{mod}/{mod}.{suffix}")
        for directory in ("home", "xdg", "tmp", "config", "cache", "captures"):
            (run / directory).mkdir(mode=0o700)
        (run / "Xvfb").touch()
        (run / "tmp/.X11-unix").mkdir(mode=0o700)
        if args.shared_visible:
            shutil.copyfile(authority, run / "Xauthority")
            os.chmod(run / "Xauthority", 0o600)
        metadata["cache_source"] = seed_shader_cache(run, game, args.cache_from,
                                                    args.cold or args.shared_visible)
        settings = run / "xdg/SlayTheSpire2/default/1"
        settings.mkdir(parents=True)
        capture_settings = json.loads((ROOT / "scripts/native-demo-settings.json").read_text())
        width, height = map(int, args.resolution.split("x"))
        capture_settings["window_size"] = {"x": width, "y": height}
        write_json(settings / "settings.save", capture_settings)
        if snapshot is not None:
            shutil.copyfile(snapshot, run / "snapshot-input.json")
        if run_save is not None:
            shutil.copyfile(run_save, run / "run-input.json")
            metadata["run_save_sha256"] = hashlib.sha256((run / "run-input.json").read_bytes()).hexdigest()
        if party_history is not None:
            metadata.update(copy_party_history(run, party_history))
        for name, source in (("save-template", save_template), ("save-input", save_input)):
            if source:
                content = required_file(source).read_bytes()
                if not isinstance(json.loads(content), dict):
                    raise ValueError(f"{name} must contain a JSON object.")
                (run / f"{name}.json").write_bytes(content)
                metadata[name + "_sha256"] = hashlib.sha256(content).hexdigest()
        metadata.update(mods=hashes(run / "mods"),
                        snapshot_sha256=hashlib.sha256((run / "snapshot-input.json").read_bytes()).hexdigest()
                        if snapshot is not None else None,
                        state="starting", started_at=time.time())
        write_json(run / "run.json", metadata)
        print(f"Isolated native demo: {run.name}\nArtifacts: {run}", flush=True)
        if args.shared_visible:
            print("Shared desktop: windows may affect focus at startup. External input controls are disabled.", flush=True)
        with (run / "launcher.log").open("w") as log:
            process = subprocess.Popen(sandbox_command(game, run, xvfb, args.render_threads,
                                                      shared_display, args.render_device), stdout=log,
                                       stderr=subprocess.STDOUT)
            def interrupt(signum, _frame):
                stop_child(process)
                raise SystemExit(128 + signum)
            signal.signal(signal.SIGTERM, interrupt)
            signal.signal(signal.SIGINT, interrupt)
            result = process.wait()
        if result:
            print(f"Native demo exited {result}; inspect {run}/launcher.log and game.log", file=sys.stderr)
        return result if result >= 0 else 128 - result
    finally:
        stop_child(process)
        metadata = json.loads((run / "run.json").read_text())
        metadata.update(state="exited", finished_at=time.time(),
                        exit_code=process.returncode if process else None)
        write_json(run / "run.json", metadata)
        (run / "control.sock").unlink(missing_ok=True)


def receive(connection):
    data = b""
    while not data.endswith(b"\n"):
        part = connection.recv(4096)
        if not part:
            raise ValueError("Incomplete control message.")
        data += part
        if len(data) > 8192:
            raise ValueError("Control message too large.")
    return json.loads(data)


def focus_game(game, resolution):
    width, height = map(int, resolution.split("x"))
    deadline = time.monotonic() + 30
    while game.poll() is None and time.monotonic() < deadline:
        windows = subprocess.run(["xdotool", "search", "--onlyvisible", "--pid", str(game.pid)],
                                 capture_output=True, text=True, timeout=5)
        if windows.returncode == 0 and windows.stdout.strip():
            window = windows.stdout.splitlines()[-1]
            subprocess.run(["xdotool", "windowfocus", "--sync", window],
                           check=True, timeout=5)
            subprocess.run(["xdotool", "mousemove", str(width - 10), str(height - 10)],
                           check=True, timeout=5)
            return window
        if windows.returncode not in (0, 1):
            raise ValueError(f"Cannot find private game window: {windows.stderr}")
        time.sleep(0.1)
    raise ValueError("Game did not open a private X11 window within 30 seconds; see game.log.")


def perform(request, run, metadata):
    if not isinstance(request, dict):
        raise ValueError("Control message must be an object.")
    action = request.get("action")
    shared_visible = metadata.get("display_mode") == "shared-visible"
    if shared_visible and action in ("pointer", "key", "click"):
        raise ValueError("Desktop input controls are disabled in shared-visible mode; use in-process native tests.")
    if action == "status" or action == "stop":
        result = {**metadata, "state": "stopping" if action == "stop" else "running"}
        if action == "status" and shared_visible:
            receipt = run / "telemetry.json"
            result["telemetry"] = json.loads(receipt.read_text()) if receipt.exists() else None
        elif action == "status":
            result["pointer"] = subprocess.run(["xdotool", "getmouselocation", "--shell"],
                                              check=True, capture_output=True, text=True,
                                              timeout=5).stdout.strip()
        return result
    if action == "capture":
        name = f"capture-{time.time_ns()}"
        if shared_visible:
            temporary = run / "capture-request.tmp"
            temporary.write_text(name)
            temporary.replace(run / "capture-request")
            deadline = time.monotonic() + 15
            while not (run / "captures" / (name + ".ready")).exists():
                if time.monotonic() > deadline:
                    raise ValueError("Native viewport capture timed out; rebuild the mod and inspect game.log.")
                time.sleep(0.05)
            return {"capture": str(run / "captures" / (name + ".png"))}
        name += ".png"
        subprocess.run(["magick", "import", "-window", "root", str(run / "captures" / name)],
                       check=True, timeout=15, stdout=subprocess.DEVNULL)
        return {"capture": str(run / "captures" / name)}
    if action == "pointer":
        x, y = request.get("x"), request.get("y")
        resolution = metadata.get("resolution", "1280x720")
        width, height = map(int, resolution.split("x"))
        if type(x) is not int or type(y) is not int or not (0 <= x < width and 0 <= y < height):
            raise ValueError(f"Pointer coordinates must be inside {resolution}.")
        command = ["xdotool", "mousemove", str(x), str(y)]
    elif action == "key":
        key = request.get("key", "")
        if not isinstance(key, str) or not re.fullmatch(r"[A-Za-z0-9_+]+", key):
            raise ValueError("Key must be a keysym or combination such as Escape or ctrl+a.")
        command = ["xdotool", "key", "--clearmodifiers", key]
    elif action == "click":
        button = request.get("button")
        if type(button) is not int or not 1 <= button <= 3:
            raise ValueError("Mouse button must be 1, 2, or 3.")
        command = ["xdotool", "click", str(button)]
    else:
        raise ValueError(f"Unknown control action: {action}")
    subprocess.run(command, check=True, timeout=5, stdout=subprocess.DEVNULL)
    return {"ok": True}


def serve(args):
    run, metadata = owned_run(args.run)
    # A host display is permitted only by the explicit shared-visible launch mode.
    if os.environ.get("ARCHITECT_NATIVE_RUNTIME") != str(run) or Path("/proc/1/comm").read_text().strip() != "bwrap":
        raise ValueError("_serve is internal; use run to enter the private PID/display sandbox.")
    os.chdir(run)
    shared_visible = metadata.get("display_mode") == "shared-visible"
    resolution = metadata.get("resolution", "1280x720")
    if not shared_visible:
        os.environ["DISPLAY"] = ":0"
        os.environ["XAUTHORITY"] = str(run / "Xauthority")
        subprocess.run(["xauth", "-f", os.environ["XAUTHORITY"], "add", ":0", ".",
                        os.urandom(16).hex()], check=True)
    elif os.environ.get("DISPLAY") != metadata["host_display"]:
        raise ValueError("Shared-visible display does not match its launch receipt.")
    xvfb = game = recorder = audio_server = audio_policy = None
    recording_log = None
    audio_log = None
    def interrupt(signum, _frame):
        raise SystemExit(128 + signum)
    signal.signal(signal.SIGTERM, interrupt)
    signal.signal(signal.SIGINT, interrupt)
    try:
        if not shared_visible:
            with (run / "display.log").open("w") as display_log:
                xvfb = subprocess.Popen([str(run / "Xvfb"), ":0", "-screen", "0", resolution + "x24",
                                         "-nolisten", "tcp", "-auth", os.environ["XAUTHORITY"],
                                         "-noreset"], stdout=display_log, stderr=subprocess.STDOUT)
        deadline = time.monotonic() + 15
        while subprocess.run(["xdpyinfo"], stdout=subprocess.DEVNULL,
                             stderr=subprocess.DEVNULL, timeout=2).returncode:
            if (xvfb is not None and xvfb.poll() is not None) or time.monotonic() > deadline:
                raise ValueError(f"X11 display is unavailable; inspect {run}/launcher.log and display.log.")
            time.sleep(0.1)
        if metadata["scenario"] == "watcher-audio":
            if shared_visible:
                raise ValueError("Watcher audio requires private devices and audio server.")
            # /tmp is this run's private bind, and this short socket avoids AF_UNIX path limits.
            os.environ["PULSE_SERVER"] = "unix:/tmp/watcher-audio.sock"
            os.environ["PIPEWIRE_RUNTIME_DIR"] = "/tmp"
            os.environ["PIPEWIRE_REMOTE"] = "watcher-audio"
            audio_log = (run / "audio-server.log").open("w")
            audio_server = subprocess.Popen(private_audio_command(), stdout=audio_log,
                                            stderr=subprocess.STDOUT)
            deadline = time.monotonic() + 15
            while subprocess.run(["pactl", "info"], stdout=subprocess.DEVNULL,
                                 stderr=subprocess.DEVNULL, timeout=2).returncode:
                if audio_server.poll() is not None or time.monotonic() > deadline:
                    raise ValueError("Private audio server failed; inspect audio-server.log.")
                time.sleep(0.1)
            audio_policy = subprocess.Popen([tool("wireplumber")], stdout=audio_log,
                                            stderr=subprocess.STDOUT)
        command = [str(Path(metadata["game"]) / "SlayTheSpire2"),
                   "--display-driver", "x11", "--rendering-method", "gl_compatibility",
                   "--windowed", "--resolution", resolution, "--audio-driver",
                   "PulseAudio" if metadata["scenario"] == "watcher-audio" else "Dummy",
                   "--max-fps", "30",
                   "--log-file", str(run / "game.log"), "--force-steam", "off",
                   "--architect-native-test"]
        if metadata["scenario"] == "corruption":
            command.append("--architect-corruption-visuals")
        elif metadata["scenario"] != "default":
            command.append("--architect-native-" + metadata["scenario"])
        if resolution == "1920x1080":
            command.append("--architect-native-1080p")
        if shared_visible:
            command.append("--architect-shared-visible")
        if metadata.get("manual"):
            command.append("--architect-native-party-manual")
        if metadata.get("party_history"):
            command += ["--architect-native-party-history", str(run / "party-history.json")]
        if metadata.get("layout_only"):
            command.append("--architect-native-party-layout")
        if metadata.get("downfall_keywords"):
            command.append("--architect-native-downfall-keywords")
        if metadata.get("record"):
            command.append("--architect-native-recording")
        game = subprocess.Popen(command, cwd=metadata["game"])
        metadata.update(state="running", display=metadata["host_display"] if shared_visible else ":0 (private namespace)",
                        game_pid=game.pid, display_pid=xvfb.pid if xvfb else None,
                        window=None if shared_visible else focus_game(game, resolution),
                        namespaces={name: os.readlink(f"/proc/self/ns/{name}")
                                    for name in ("pid", "net", "ipc", "mnt")})
        write_json(run / "run.json", metadata)
        if metadata.get("record"):
            if shared_visible:
                raise ValueError("Recording must use a private display.")
            recording_log = (run / "recording.log").open("wb")
            recorder = subprocess.Popen(recording_command(run, resolution),
                                        stdin=subprocess.PIPE, stdout=recording_log,
                                        stderr=subprocess.STDOUT)
        print(f"NATIVE INSTANCE {json.dumps(metadata)}", flush=True)
        with socket.socket(socket.AF_UNIX) as server:
            # Relative addresses avoid AF_UNIX's 108-byte limit in long worktree paths.
            server.bind("control.sock")
            os.chmod("control.sock", 0o600)
            server.listen(4)
            server.settimeout(0.25)
            while game.poll() is None:
                if recorder is not None and recorder.poll() is not None:
                    raise ValueError(f"Video recorder exited before the game; inspect {run}/recording.log.")
                if xvfb is not None and xvfb.poll() is not None:
                    raise ValueError("Private display exited; see display.log.")
                if audio_server is not None and audio_server.poll() is not None:
                    raise ValueError("Private audio server exited; see audio-server.log.")
                if audio_policy is not None and audio_policy.poll() is not None:
                    raise ValueError("Private audio policy exited; see audio-server.log.")
                try:
                    connection, _ = server.accept()
                except socket.timeout:
                    continue
                with connection:
                    connection.settimeout(20)
                    try:
                        request = receive(connection)
                        response = perform(request, run, metadata)
                    except (ValueError, OSError, subprocess.SubprocessError) as error:
                        response = {"error": str(error)}
                        request = {}
                        print(f"Control error: {error}", file=sys.stderr, flush=True)
                    try:
                        connection.sendall(json.dumps(response).encode() + b"\n")
                    except (BrokenPipeError, ConnectionResetError):
                        print("Control client disconnected before response.", file=sys.stderr, flush=True)
                    if request.get("action") == "stop":
                        metadata.update(stop_requested=True, state="stopping")
                        write_json(run / "run.json", metadata)
                        return 0
        return game.returncode
    finally:
        stop_child(game)
        try:
            if recorder is not None:
                finish_recording(recorder, run)
        finally:
            if recording_log is not None:
                recording_log.close()
            stop_child(audio_policy)
            stop_child(audio_server)
            if audio_log is not None:
                audio_log.close()
            stop_child(xvfb)
            (run / "control.sock").unlink(missing_ok=True)


def control(args):
    run, metadata = owned_run(args.run)
    if args.action == "status" and metadata["state"] in ("exited", "stopping"):
        print(json.dumps(metadata, indent=2))
        return 0
    os.chdir(run)
    with socket.socket(socket.AF_UNIX) as client:
        client.settimeout(25)
        try:
            client.connect("control.sock")
        except (FileNotFoundError, ConnectionRefusedError) as error:
            raise ValueError(f"{run.name} is not controllable ({metadata['state']}); inspect launcher.log.") from error
        client.sendall(json.dumps(vars(args)).encode() + b"\n")
        response = receive(client)
    if "error" in response:
        raise ValueError(response["error"])
    if args.action == "stop":
        deadline = time.monotonic() + 20
        while time.monotonic() < deadline:
            response = json.loads((run / "run.json").read_text())
            if response["state"] == "exited":
                break
            time.sleep(0.1)
        else:
            raise ValueError(f"{run.name}: stop acknowledged but teardown did not finish; inspect launcher.log.")
    print(json.dumps(response, indent=2))
    return 0


def main():
    parser = argparse.ArgumentParser(description=__doc__)
    commands = parser.add_subparsers(dest="action", required=True)
    run = commands.add_parser("run", help="Run in foreground; Ctrl-C stops only this instance.")
    run.add_argument("game")
    run.add_argument("--label", default="native")
    run.add_argument("--resolution", choices=("1280x720", "1920x1080"), default="1280x720",
                     help="Game and private-display size; use 1920x1080 for release screenshots.")
    run.add_argument("--shared-visible", action="store_true",
                     help="Opt in to GPU windows on the shared desktop; no external input automation.")
    run.add_argument("--manual", action="store_true",
                     help="Leave a shared-visible --party-1/2/3/4, --downfall-party or --downfall-matchup fight open with GUI input enabled.")
    run.add_argument("--party-history", metavar="PATH",
                     help="Copy single-player victory loadouts from this JSON config for --manual --shared-visible --party-1/2/3/4.")
    run.add_argument("--save-template", metavar="PATH", help="Export a native template from a seed/Ascension request.")
    run.add_argument("--save-input", metavar="PATH", help="Load a Python-prepared save as an isolated local fixture.")
    run.add_argument("--layout-only", action="store_true",
                     help="Check a --party-2/3/4 inspection layout and card hover, then exit without playing turns.")
    run.add_argument("--downfall-keywords", action="store_true",
                     help="Exercise keyword mechanics for the selected --downfall-<character> scenario.")
    run.add_argument("--record", action="store_true",
                     help="Record the private display to the run's playtest.mp4 (requires ffmpeg and ffprobe).")
    run.add_argument("--render-device", default="/dev/dri/renderD128",
                     help="Mesa GPU render node for --shared-visible (default: /dev/dri/renderD128).")
    run.add_argument("--render-threads", type=int, choices=range(1, 17), default=4,
                     help="Private-display software-renderer threads per instance (default: 4).")
    cache = run.add_mutually_exclusive_group()
    cache.add_argument("--cache-from", help="Copy shader caches from this completed run ID.")
    cache.add_argument("--cold", action="store_true", help="Do not seed shader caches from a completed run.")
    scenarios = run.add_mutually_exclusive_group()
    for scenario in DOWNFALL_SCENARIOS + DOWNFALL_INSPECTIONS + ("loss", "nondefect", "fool", "poison", "ancient", "saved-run", "relic-art", "enchantment-art", "violet-lotus", "stance-tooltips", "watcher-audio", "watcher-background", "previews", "media", "party", "party-1", "party-2", "party-3", "party-4", "party-layout", "party-layout-prototype", "attack-vfx", "deck-preview", "ending", "corruption", "stance-vfx", "encounters"):
        scenarios.add_argument("--" + scenario, dest="scenario", action="store_const", const=scenario)
    run.set_defaults(scenario="default")
    for action in ("status", "capture", "stop", "pointer", "click", "key", "_serve"):
        command = commands.add_parser(action, help="Internal sandbox entry point." if action == "_serve" else action)
        command.add_argument("run", help="Exact run-* ID from this worktree.")
        if action == "pointer":
            command.add_argument("x", type=int)
            command.add_argument("y", type=int)
        elif action == "click":
            command.add_argument("button", type=int, choices=(1, 2, 3))
        elif action == "key":
            command.add_argument("key")
    args = parser.parse_args()
    if args.action == "run":
        if args.save_template or args.save_input:
            if args.scenario != "default":
                parser.error("Save inputs cannot be combined with another scenario.")
            args.scenario = "save-template" if args.save_template else "save-input"
        if not re.fullmatch(r"[a-zA-Z0-9_-]{1,40}", args.label):
            parser.error("--label must be 1-40 letters, digits, underscores or hyphens.")
        return launch(args)
    return serve(args) if args.action == "_serve" else control(args)


if __name__ == "__main__":
    try:
        sys.exit(main())
    except (ValueError, OSError, subprocess.SubprocessError) as error:
        print(f"native-demo: {error}", file=sys.stderr)
        sys.exit(1)
