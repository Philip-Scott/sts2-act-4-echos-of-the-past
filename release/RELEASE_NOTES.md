# Act 4: Echos of the Past 1.7.0

**Your past is the final boss.**

This update from **1.6.1** adds support for Slay the Spire 2 public-beta
**v0.115.0**. It does not run on v0.114.
Published to Steam Workshop on December 11, 2026.

## What's new

- Requires Slay the Spire 2 public-beta v0.115.0.
- Dying in Act 4 now unlocks the next Ascension.
- Blitz: new painted icons for the Watcher and the Architect.
- Multiplayer: clearer Act 4 sync errors.
- Multiplayer: no stale sync error after quitting to the menu.
- New flavor text for Orange Pearl.

The internal ID, runtime filenames and installation folder remain `TheArchitect`.
Update the existing installation; do not install this as a second mod.
Keep your saved opponent lineages. Back up ongoing runs before updating, and use
matching versions across the entire party.

## Compatibility and limitations

**Compatibility:** public-beta **v0.115.0**, BaseLib **3.4.8**.
All co-op participants need matching versions. Disable other fourth-act mods.
BaseLib must be installed separately.
Downfall **0.1.16** remains optional; it is neither required nor bundled.

**Known limitations:** mod mechanics requiring human-only UI, relics or uncaptured
custom state may still need compatibility work. Unrecognized saved extension
formats remain visibly **Unsupported** and unplayed; missing saved models block
entry rather than silently dropping cards. Unverified Downfall versions/API
layouts are explicitly Unsupported. Not all vanilla or modded combinations are
audited. Lineages are local, not Steam Cloud data. Changing hosts during an ongoing run is unsupported.
Avoid force-closing during the result transition; full crash-transaction recovery
is still tracked in issue #12.
The binding-circle animation has not been performance-benchmarked on
lower-end hardware. The v0.115.0 update was verified by automated tests and
isolated single-player and simulated-party playtests; real networked co-op was
not tested.

Use `TheArchitect-v1.7.0.zip` for manual installation, not GitHub's source archives.
Extract its `TheArchitect` folder into the game's `mods` folder with the game
closed. See `INSTALL.md` for details and `SHA256SUMS` for file hashes.
