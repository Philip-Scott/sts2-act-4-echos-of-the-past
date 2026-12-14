# Act 4: Echos of the Past 1.7.2

**Your past is the final boss.**

This bugfix update from **1.7.1** fixes Blitz runs stopping after the Act 3 boss
and co-op parties stalling at Act 4 entry.
Published to Steam Workshop on December 13, 2026.

## What's new

- Fixed Blitz runs stopping after the Act 3 boss: the rewards screen and Continue button never appeared, and loading the save failed.
- Co-op: Act 4 entry now recovers when a player misses the party data, instead of stalling and failing after 45 seconds.
- Co-op: fixed some players never receiving the mod's multiplayer messages, which blocked Act 4 and hid the Corrupted deck preview. Every player must update.

The internal ID, runtime filenames and installation folder remain `TheArchitect`.
Update the existing installation; do not install this as a second mod.
Ongoing runs and Corrupted Players carry over. Every co-op player must update:
the mod's multiplayer message ids changed, so 1.7.1 and 1.7.2 cannot play together.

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
tests.

Use `TheArchitect-v1.7.2.zip` for manual installation, not GitHub's source archives.
Extract its `TheArchitect` folder into the game's `mods` folder with the game
closed. See `INSTALL.md` for details and `SHA256SUMS` for file hashes.
