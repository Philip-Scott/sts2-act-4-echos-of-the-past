# Act 4: Echoes of the Past

![Act 4: Echoes of the Past - Your past is the final boss](docs/media/release-banner.jpg)

Meet The Watcher and choose an Ancient gift before fighting the Architect.
On later visits, you first fight a Corrupted Player that uses your previous deck.
Play solo or with a party of 2-4 players.

Version 1.5.1 is available on
[Steam Workshop](https://steamcommunity.com/sharedfiles/filedetails/?id=3799307965).

## Gameplay and compatibility

After Act 3, visit The Watcher, a Rest Site, and a Shop before the boss.

On your first visit, you fight only the Architect. Later visits begin with your
saved Corrupted Player, whose deck keeps its upgrades and enchantments. Its upcoming
hand is visible during your turn. In co-op, the entire last saved party fights
together in a separate Elite fight between the Shop and the Architect.
That Elite node appears only when the run has saved corrupted opponents.
Defeating them grants normal Elite rewards and returns you to the map.
Losing this Elite fight ends the run normally without corrupting your party or
replacing the saved opponents.
The Architect then starts a fresh combat with new hands, energy, and combat effects.
Use "View Corrupted Deck" or "View Corrupted Decks" on the character-select
screen to preview your saved opponents.
When continuing co-op, the preview uses the full party recorded in the save,
even before anyone else rejoins. Before Act 4, it shows that party's current
opponent history from the original host. After the encounter is selected, it
shows the frozen decks saved with the run instead. Previewing does not change
the saved encounter.

If a saved opponent crashes or cannot load, right-click its "View Corrupted Deck"
button 10 times in a row. Exhaust effects start on the fourth click; the tenth
burns the button and sets that opponent aside, so the next Act 4 is a First Visit
until another run fights the Architect. A left click, another input, or leaving
the screen cancels the sequence.
The solo button sets aside only the active profile's solo opponent. In co-op, only
the host can reset, and only that exact party is affected. Unready before
using the failsafe. A reset is remembered on that computer only.
Using a Continue-menu button also clears the opponent frozen in that ongoing
run, without deleting the run or changing the players' decks. Continue the run
to fight the Architect directly. A co-op Continue reset closes the lobby; reopen
it and have the party rejoin to receive the corrected save.

Whether you win or lose against the Architect, your final build becomes your
next opponent. The mod reads it from the game's own run history, which Steam
Cloud syncs, so your opponents follow you to another computer. Steam Cloud keeps
your newest 100 runs. Every co-op participant's history holds the complete party,
so anyone can host the next run with the same opponents. Changing a participant
starts a separate history. Dying to the Corrupted Player Elite keeps the previous
opponent. Standard, Dread, Blitz and Daily runs keep separate opponents, and
custom runs use their mode's opponents.
If an opponent's character mod is missing, Act 4 is a First Visit. Cards from a
missing mod become Deprecated Cards, which the Corrupted Player can still play.
Changing hosts during an ongoing run is not supported.

### Blitz

Blitz runs also get Act 4. Defeating the Act 3 boss in Blitz grants a Rare card
choice and a potion. Act 4 is a fixed line: The Watcher, a Rest Site, the free
Blitz Shop, the Corrupted Player Elite when you have saved opponents, and the
Architect. The Corrupted Player Elite grants normal Blitz Elite rewards.
Blitz keeps separate Corrupted Players from other runs, for solo and co-op.
The Blitz lobby's "View Corrupted Deck" button shows and resets them.
Corrupted Players gain more HP from Tough Enemies (Blitz Ascension 3) and Echo
Shard from Deadly Enemies (Blitz Ascension 4).

Installed modded cards use the game's card engine. Cards that need human input
or character data missing from the saved build may need compatibility work.

## The Watcher's gifts

**The Watcher** is the Act 4 ancient, and she offers a relic from one of these categories: **Preparation**, **Discipline**, and **Transcendence**.

| Category | Relic | Effect |
| --- | --- | --- |
| Preparation | The Last Wish | Gain 99 Gold, or a random relic in Blitz. Start combat with 4 Plating and 1 Strength. |
| Preparation | Golden Eye | Scry 8 at the start of combat. |
| Preparation | Orange Pearl | Start combat with 1 Artifact. |
| Preparation | Medieval Meal | Gain 20 maximum HP and receive two potion rewards and one rare-card reward. |
| Discipline | Loose Thread | Draw +1 on your first three turns. |
| Discipline | Diamond Hand | After the opening draw, apply combat-only Glam to a random eligible unenchanted card in hand. |
| Discipline | Deus Ex Machina | Upon pickup, enchant 3 random eligible deck cards with Sown. |
| Discipline | Violet Lotus | Upon pickup, enchant 2 random deck cards with Wrath and 2 other cards with Calm. |
| Transcendence | Nuremberg Egg | The 12th card played each combat is replayed twice, then the original Exhausts. Its counter hides after the replay sequence and returns next combat. |
| Transcendence | Forgotten Ritual | Start combat with 1 Ritual and 3 Vulnerable. |
| Transcendence | Deva Form | After the first mid-combat reshuffle, gain 1 additional Energy at the start of each subsequent turn. Does not stack. |
| Transcendence | Handheld Mirror | Acquire a copy of 3 random relics. |

## Developer requirements

- .NET SDK 9.0 or newer. The mod targets `net9.0`.
- Slay the Spire 2 installed through Steam, or a copy of `sts2.dll` and `0Harmony.dll`.
- Podman, if you build in the provided container instead of installing the SDK locally.
- MegaDot / Godot 4.5.1 mono, required only for a full Godot export when publishing.
  The game will not load a `.pck` exported with a newer Godot version.

## Setup

1. Clone the repository.
2. Copy `Directory.Build.props.example` to `Directory.Build.props`. Set `GodotPath`
   to your MegaDot/Godot mono executable. If automatic discovery cannot find the
   game, uncomment and set `Sts2Path`. Git ignores this machine-specific file.
3. Open `TheArchitect.sln` in your IDE, or build from the command line.

`Sts2PathDiscovery.props` finds the game in the default Steam locations on
Windows, Linux, and macOS. The build references `sts2.dll` and `0Harmony.dll`
from that installation. Install the game before building.

## Building

On Linux or macOS:

```
scripts/build.sh
```

On Windows:

```powershell
./scripts/build.ps1
```

The script packs the assets into `TheArchitect.pck`. It then copies that file,
`TheArchitect.dll`, `TheArchitect.pdb`, and `TheArchitect.json` into the game's
`mods/TheArchitect/` folder. Install the matching BaseLib runtime files in `mods/BaseLib/`.
You need `BaseLib.dll`, `BaseLib.json`, and `BaseLib.pck`. Restart the game after rebuilding.

Add `--publish`, or `-Publish` in PowerShell, to run a full Godot export of the
assets in `TheArchitect/`. This requires Godot/MegaDot 4.5.1 mono.
Set its executable path through `GodotPath` in `Directory.Build.props` or `--godot`.

Both scripts accept the same options. Use `--help` for the shell script or
`Get-Help` in PowerShell for the full list.

| Option | Environment variable | Purpose |
| --- | --- | --- |
| `--configuration` | `CONFIGURATION` | Build configuration, defaults to `Debug` |
| `--sts2-path` | `STS2_PATH` | Game install directory, when auto-detection fails |
| `--sts2-data-dir` | `STS2_DATA_DIR` | Directory holding `sts2.dll` and `0Harmony.dll` |
| `--mods-path` | `MODS_PATH` | Where the built mod is copied, defaults to the game's `mods` folder |
| `--godot` | `GODOT_BIN` | Godot/MegaDot 4.5.1 mono executable |
| `--publish` | None | Also export the `.pck` |

You can also use `dotnet build` or `dotnet publish`. Both install the mod in the game
by default. For development, use `scripts/build.sh --mods-path artifacts/mods`.
Install only with the game closed.

### Act 4 playtests

Use `python3 scripts/setup-act4.py load --player decks/deck-1.yml --corrupted
decks/deck-2.yml decks/deck-3.yml --replace` to prepare modded Slot 2.
Builds are reusable YAML files, not fixed matchups. The Python script backs up
the target, edits a native save template, and launches at The Watcher.
It also supports independent player/opponent counts in the existing unsaved
fake-multiplayer mode. See [the playtest guide](docs/ACT4_PLAYTESTS.md).

### Building with Podman

`Dockerfile` describes a build environment with the .NET SDK, Godot 4.5.1 mono and the native
libraries Godot needs. It does not contain the game assemblies.
The build mounts the game installation read-only:

```
DOCKER=podman scripts/docker-build.sh
```

The helper builds the image, mounts the repository and the game, and writes the
mod to `artifacts/mods`. Set `STS2_PATH` to override the game location or
`OUTPUT_DIR` to change the output directory. The helper forwards extra arguments
to `scripts/build.sh`, for example `DOCKER=podman scripts/docker-build.sh --configuration Release`.

## Continuous integration

`.github/workflows/build.yml` runs on every push and pull request. It validates the mod manifest
with `scripts/validate_manifest.py`, builds the mod, uploads the result as a
workflow artifact, and builds the container image.

The repository cannot redistribute `sts2.dll` and `0Harmony.dll`.
Set the repository secret `STS2_ASSEMBLIES_URL` to the URL of a ZIP archive
containing those assemblies or API stubs with the same public types and members.
Without the secret, the workflow skips compilation and logs a warning.
It still validates the manifest and builds the container image.

## Layout

| Path | Purpose |
| --- | --- |
| `TheArchitect.json` | Mod manifest with ID, version, dependencies, and minimum game version |
| `TheArchitect/` | Images, localization, and other assets packed into the `.pck` |
| `TheArchitectCode/` | C# source. `MainFile.cs` is the mod entry point and applies Harmony patches |
| `project.godot`, `export_presets.cfg` | Godot project used for exporting the asset `.pck` |
| `Sts2PathDiscovery.props` | Locates the Slay the Spire 2 install |
| `scripts/` | Build helpers and manifest validation |
| `Dockerfile` | Reproducible build environment |
| `AnimatedPlayerHands/` | A separate mod, [Animated Player Hands](AnimatedPlayerHands/README.md). It builds on its own and neither mod depends on the other |

See the [template wiki](https://github.com/Alchyr/ModTemplate-StS2/wiki) for more about modding.
