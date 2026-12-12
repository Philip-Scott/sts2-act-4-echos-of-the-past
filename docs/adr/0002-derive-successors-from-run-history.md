---
status: accepted
supersedes: 0001
---

# Derive successors from the game's Run History

Mod-owned snapshot and lineage files, along with the random per-profile identity, were local-only. A host who
resumed a run on another PC could no longer prove ownership of their seat, which blocked the whole party at Act 4.
We now derive every Successor Source from the game's own Run History. The game writes it on every peer, it lists
every player's deck by platform account, and it syncs through Steam Cloud. Successor Groups are identified by
those platform accounts instead of mod UUIDs. The host still selects from its own history and freezes the
Corrupted Party into the run save for all peers.

## Considered Options

- **Keep files, relax the identity check (host adopts the saved seat's UUID):** fixes the crash but leaves
  lineages stranded on one PC.
- **Patch private cloud-save internals to sync mod files:** unsupported and fragile across game updates.

## Consequences

- Steam Cloud keeps only the newest 100 history files (5 MB). On a fresh PC, older Successor Sources are
  unavailable and that group gets a First Visit.
- The Successor Reset marker is the one remaining local file, kept in the game's `ModStorage` (account-wide, so
  named per profile slot). A reset does not follow the player to another PC.
- Dread and Daily become their own Successor Modes; custom runs use their mode.
- A missing card becomes a deprecated card instead of blocking entry, and the Corrupted Player plays it like any
  other card. A missing character makes the whole visit a First Visit.
