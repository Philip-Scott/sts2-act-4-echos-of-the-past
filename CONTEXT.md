# Architect

This context defines the recurring final-act challenge and the lineage it carries between completed runs.

## Language

**Architect Act**:
The mandatory fourth act presented to the player as **Act 4 — The Architect**, containing an Ancient, Rest Site, Shop, an optional Corrupted Player Elite, and the Architect boss.
_Avoid_: Bonus act, secret act

**The Watcher**:
The Act 4 Ancient, a keeper of forgotten lessons who equips challengers with one chosen Ancient Bonus drawn from relics of a previous climb.
_Avoid_: The Unwritten, replacement merchant

**Ancient Bonus**:
A custom relic offered by The Watcher as a Preparation, Discipline, or Transcendence gift.
_Avoid_: Permanent inheritance, extra reward entitlement

**Preparation**:
The Watcher's offer category for resources, foresight, and protection.
_Avoid_: Recovery slot

**Discipline**:
The Watcher's offer category for drawing and enchanting cards.
_Avoid_: Build slot

**Transcendence**:
The Watcher's offer category for repetition, scaling, and relic duplication.
_Avoid_: Bargain slot, guaranteed drawback

**First Visit**:
An Architect Act entered when there is no Successor Source, or when any of its characters is no longer available. Every Corrupted Player is skipped.
_Avoid_: First attempt, first run, empty lineage

**Successor Mode**:
The game-mode partition whose runs succeed each other: Standard, Dread, Blitz, or Daily. Custom runs belong to their mode.
_Avoid_: Blitz History, bucket, mode profile

**Repeat Visit**:
An Architect Act entered with a Successor Source, adding a separate Corrupted Player Elite before the Architect boss.
_Avoid_: Rematch, second visit

**Successor Source**:
The most recent completed, non-abandoned run that fought the Architect boss with the same Successor Mode and the same solo player or Successor Group, after any Successor Reset. Its final decks become the Corrupted Players.
_Avoid_: Lineage file, snapshot file, last run

**Successor Reset**:
A solo player's or host's choice to set aside the current Successor Source for one Successor Mode and group, so the next Architect Act is a First Visit until a newer run fights the Architect.
_Avoid_: Delete deck, wipe lineage

**Corrupted Player Snapshot**:
One participant's character identity, final deck including upgrades, and maximum health taken from a Successor Source. It excludes relics, current health, and defeat state.
_Avoid_: Run save, checkpoint, ghost, build

**Architect Outcome**:
The mod-owned result of the Act 4 fights, either Architect Win for defeating the Architect or Architect Loss for falling to the Corrupted Player Elite or Architect, distinct from the base game's victory result.
_Avoid_: Run result, Act 3 result

**Successor Lineage**:
The succession of Successor Sources for one Successor Mode and one solo player or Successor Group. Every participant's run history holds it, so changing the host between runs preserves it.
_Avoid_: Archive, lineage file

**Successor Group**:
An order-independent set of two to four participants identified by their platform accounts. Adding, removing, or swapping any account creates a different group.
_Avoid_: Lobby, party slot order, profile identity

**Corrupted Player**:
The corrupted version of a previous player character, restored from a compatible Corrupted Player Snapshot, that confronts the current party before the Architect. This is the enemy, not the human player challenging the Architect.
_Avoid_: Challenger, Corrupted Challenger, player clone, ghost player

**Corrupted Party**:
The complete set of Corrupted Players from a Successor Group's Successor Source, fought together in an Elite encounter before the separate Architect boss encounter.
_Avoid_: Random member, representative character

**Corrupted Player Simulation**:
The Corrupted Player's private, deterministic model of its snapshot deck, card piles, and energy. It resembles player combat enough to preserve deck identity but is not a live player or a complete emulation of one.
_Avoid_: Player simulation, hidden player

**Corrupted Player Plan**:
The immutable, player-visible sequence of card outcomes selected and resolved in monotonic left-to-right order for one Corrupted Player turn. Both telegraphing and execution derive from it; this order supersedes the prototype's historical right-to-left presentation behavior.
_Avoid_: Intent preview, move script

**Unplayed Card**:
A card that the Corrupted Player Plan does not select because it is unaffordable, intrinsically unplayable, or fails an adapter-proven eligibility condition.
_Avoid_: Unsupported card, skipped effect

**Unsupported Card**:
An otherwise eligible card whose complete effect cannot be translated safely; it remains visible and resolves as an explicit neutral no-op.
_Avoid_: Unplayed card, ignored card
