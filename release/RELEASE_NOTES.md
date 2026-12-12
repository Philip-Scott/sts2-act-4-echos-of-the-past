# Act 4: Echos of the Past 1.7.1

**Your past is the final boss.**

This update from **1.7.0** moves Corrupted Players onto the game's own run
history, so they follow you through Steam Cloud and co-op hosts can continue
a run from any computer.
Published to Steam Workshop on December 12, 2026.

## What's new

- Corrupted Players now come from the game's run history, which Steam Cloud syncs, instead of separate mod files. Opponents follow you to another computer.
- Co-op: a host who continues a run on a different computer no longer blocks the whole party at Act 4. Parties are matched by Steam account.
- Dread and Daily runs now keep their own Corrupted Players, separate from Standard.
- Cards from a missing mod become Deprecated Cards the Corrupted Player can still play. A missing character makes the visit a First Visit.
- The "View Corrupted Deck" reset (10 right clicks) now sets the opponent aside without deleting anything.

The internal ID, runtime filenames and installation folder remain `TheArchitect`.
Update the existing installation; do not install this as a second mod.
Your previous opponents carry over from your run history. Ongoing runs continue;
saves from 1.7.0 are upgraded when loaded. Use matching versions across the
entire party.

## Compatibility and limitations

**Compatibility:** public-beta **v0.115.0**, BaseLib **3.4.8**.
All co-op participants need matching versions. Disable other fourth-act mods.
BaseLib must be installed separately.
Downfall **0.1.16** remains optional; it is neither required nor bundled.

**Known limitations:** Steam Cloud keeps the newest 100 runs, so an opponent
older than that is unavailable on a new computer. Successor Resets are local to
the computer. Mod mechanics requiring human-only UI, relics or uncaptured custom
state may still need compatibility work. Changing hosts during an ongoing run is
unsupported. Avoid force-closing during the result transition; full
crash-transaction recovery is still tracked in issue #12. Verified by automated
tests and a real networked co-op run.

Use `TheArchitect-v1.7.1.zip` for manual installation, not GitHub's source archives.
Extract its `TheArchitect` folder into the game's `mods` folder with the game
closed. See `INSTALL.md` for details and `SHA256SUMS` for file hashes.
