# Design: Corrupted Players from Run History

Status: implemented. Decision record: [ADR 0002](../adr/0002-derive-successors-from-run-history.md).
Vocabulary: [CONTEXT.md](../../CONTEXT.md).

## 1. Problem

Corrupted Player Snapshots and Successor Lineages live in mod-owned JSON files written directly to the
profile directory. They bypass Steam Cloud, so they exist on one PC only. Multiplayer additionally
binds each seat to a random `profile_identity.json` UUID that is also local.

Observed failure (v1.7.0, 2026-12-11): the host resumed a multiplayer save on a different PC. Their
new PC minted a new profile UUID, which no longer matched the UUID frozen into the run's original
party. The host failed `PartySynchronizer.Start` ("The active profile does not own this saved run
participant"), broadcast the failure, and every peer was blocked at the Act 3 → Act 4 transition. The
run could not continue. Nothing about the decks was actually missing: every peer's game already held
the same data in its Run History.

## 2. Goals and non-goals

Goals

- The Successor Source follows the Steam account through Steam Cloud, on any PC.
- Remove persistent mod identity (`profile_identity.json`) and all snapshot/lineage files.
- Keep separate lineages per Successor Mode (Standard, Dread, Blitz, Daily) and per solo vs. exact party.
- Keep the in-game Successor Reset (10 clicks on "View Corrupted Deck").
- The host stays authoritative; every peer fights the identical frozen Corrupted Party.
- Unblock saves that are stuck like the incident above.

Non-goals

- Cloud-syncing the Successor Reset marker (see §7).
- Reconciling histories between peers; the host's history is used as-is.
- Supporting history entries older than the Steam Cloud window on a fresh PC (see §11).

## 3. Run History facts (game v0.115.0, schema v12)

Verified by decompiling `RunHistoryUtilities`, `RunHistorySaveManager`, `RunHistory`, and by reading
local history files.

| Fact | Source |
| --- | --- |
| Written by `RunHistoryUtilities.CreateRunHistoryEntry` at run end on **every** peer, from that peer's own `SerializableRun`, listing **all** players. | decompiled |
| Path `…/profileN/saves/history/{start_time}.run`, written through the cloud-aware `ISaveStore`. | `SaveHistory` |
| Steam Cloud retains the newest 100 files / 5 MB; older ones are forgotten from cloud (kept locally). | `ForgetFilesInDirectoryBeforeWritingIfNecessary(…, 5242880, 100)` |
| `players[]`: `id` (Steam ID in multiplayer, `1` in solo), `character`, `deck` (`List<SerializableCard>`, same type as the run save, including BaseLib card data), `relics`, `potions`. | `RunHistoryPlayer` |
| `game_mode` ∈ `none, standard, daily, dread, blitz`; `is_custom_game`; `was_abandoned`; `start_time`; `seed`; `acts`. | `RunHistory` |
| `map_point_history[act][point].rooms[].model_id` and `.player_stats[]` with `player_id`, `max_hp`, `current_hp`. | history files |
| Architect fight appears as a `boss` point with `ENCOUNTER.THEARCHITECT-ARCHITECT_ENCOUNTER`. Corrupted Elite deaths end at an `elite` point with `ENCOUNTER.THEARCHITECT-CORRUPTED_PLAYER_ENCOUNTER`. `win` is unreliable (the mod forces victory for Act 4). | history files |

`RunHistorySaveManager.LoadHistory` applies the game's schema migrations, so the mod reads through it
rather than parsing JSON itself.

## 4. Selecting the Successor Source

Inputs: active profile's Run History, the current run's Successor Mode, the current participants
(solo, or the set of Steam IDs), and the local Successor Reset markers.

```text
mode    = SuccessorMode(run.GameMode)            // Standard | Dread | Blitz | Daily; None → no lineage
group   = solo ? "solo" : sorted(distinct(SteamIds))
cutoff  = ResetMarkers[mode, group] ?? -∞

source = history
  .Where(h => SuccessorMode(h.GameMode) == mode)        // is_custom_game allowed
  .Where(h => !h.WasAbandoned)
  .Where(h => solo ? h.Players.Count == 1
                   : sorted(h.Players.Id) == group)
  .Where(h => FoughtArchitect(h))                       // a boss room with the Architect encounter in the final act
  .Where(h => h.StartTime > cutoff)
  .MaxBy(h => h.StartTime)
```

- Daily runs keep their own lineage; their modifiers make decks unlike other modes.
- Dying to the Corrupted Player Elite does not create a Successor Source; that run never fought the
  Architect. The previous source stays in effect.
- Solo matching ignores `players[0].id` because solo runs record `1`.
- History files are immutable and named by `start_time`. Cache a small per-file summary (mode, abandoned,
  sorted player IDs, fought-Architect, start time) keyed by file name. Fully load only the chosen file.

## 5. Converting a source into Corrupted Player Snapshots

For each player in the Successor Source:

| Field | Taken from |
| --- | --- |
| Character | `players[i].character` |
| Deck | `players[i].deck` (upgrades, enchantments and BaseLib card data included) |
| Max HP | `player_stats.max_hp` for that `player_id` at the Architect boss point |

Content rules:

1. **Removed character**: if any member's character no longer resolves, the whole Act 4 is a
   **First Visit**. In a party, all Corrupted Players are skipped, not just that member.
2. **Removed card**: during conversion, a card that no longer resolves is rewritten as the game's
   `DeprecatedCard` (its saved ID replaced), so the snapshot holds a real card. The native Corrupted
   Player **plays it** like any installed card, with its native effect: it costs 0, draws one card
   and exhausts. A missing enchantment or BaseLib card modifier is dropped from that card instead.
   (`GameCardDescriptorFactory` also marks `DeprecatedCard` as `missing-model`, but that planner path
   is not used by the native Corrupted Player.)
3. The snapshot keeps its content hash, computed after substitution, so every peer validates the
   same content.

If anything still cannot be restored (for example no maximum HP at the Architect point), the visit is
a First Visit and the reason is logged.

## 6. Flows

### 6.1 Solo

`ArchitectRun.Enter` selects the Successor Source from history instead of `CorruptedPlayerStore.Load`,
freezes the resulting snapshot into the run save (`EntrySnapshot`, cloud-synced as part of
`current_run.save`), and records `SourceStartTime`. Nothing is written at the Architect outcome. The
game's own history entry becomes the next source.

### 6.2 Multiplayer entry

```text
Host                                     Clients
────                                     ───────
select source from host history
build FrozenCorruptedParty
  { RunId, HostNetId, Participants[NetId],
    SourceStartTime, Members[NetId→Snapshot] | null }
store as PendingParty in run save
Prepare (chunks) ───────────────────────▶ validate shape + content hash
                                          ValidateContent (card/character load)
                 ◀─────────────────────── Acknowledge(digest)
Commit ─────────────────────────────────▶ EnterParty
```

- `Origin` binding, `IdentityRequest/Identity`, `EntryRequest(profile)` and every `ProfileUuid` check
  are removed. Seats are already the game's Steam `NetId`s, which survive PC changes.
- `PartyEntryConsensus`, chunking, digest and "never replace a saved encounter" rules stay.
- Host migration remains unsupported (`StartingHostNetId` unchanged).
- `RecordOutcome` / `CorruptedPartyStore.Commit` are deleted; the game's Run History records the outcome.

### 6.3 Lobby preview (character select)

The host computes the preview from its own history using the lobby's member Steam IDs and the lobby's
mode, then sends it to clients. There is no identity exchange. Clients show "First Visit" or the
host's preview.

### 6.4 Continue-run preview

If the save has a frozen party or snapshot, show it. This is unchanged. Otherwise the host computes it
from history as in §6.3.

## 7. Successor Reset

The trigger is unchanged: 10 clicks on "View Corrupted Deck". In a party, only the host can reset;
`CanReset` is already host-only.

Storage: the game's mod data API, `MegaCrit.Sts2.Core.Modding.ModStorage.For("TheArchitect")`, with
`WriteText`/`ReadText`. Facts from the decompiled API:

- Data lives under `user://{platform}/{userId}/mod_data/`, scoped to the **account**, not the profile slot,
  and outside Steam Cloud.
- `WriteText` replaces the file in one step through a temp file and retries transient locks, so the mod
  needs no atomic-write helper of its own.
- Names are relative, `/`-separated, at most 72 characters; refused calls return `false`/`null` and log.

Because storage is account-wide, the file name carries the profile slot:
`successor-resets/profile{SaveManager.Instance.CurrentProfileId}.json`. A failed write (`false`) surfaces
the existing reset error popup.

```json
{
  "SchemaVersion": 1,
  "Resets": [
    { "Mode": "Standard", "Group": "solo", "SkipThroughStartTime": 1792474056 },
    { "Mode": "Dread", "Group": "76561198201025681,76561198208741777,76561198349198157",
      "SkipThroughStartTime": 1791749159 }
  ]
}
```

- `SkipThroughStartTime` is the `start_time` of the Successor Source being set aside, not the
  wall-clock time. A run that is already in progress, started earlier, and finishes later still
  becomes the next source.
- With no current source, a reset writes nothing.
- A Continue-run reset also clears the save's pending/frozen party, as `CorruptedDeckReset.ResetSavedRun`
  does today.
- **Known limitation:** `ModStorage` is local. On another PC the old source reappears until a newer
  run fights the Architect. Accepted trade-off, as the game offers no cloud-synced mod storage.

## 8. Determinism

`CorruptedPlayerEncounter` seeds with `EncounterSourceKey`: the source's `SourceStartTime`, or the
legacy revision for older saves (0 for First Visit). It is shared, immutable, and frozen in the run
save, so peers stay in lockstep.

## 9. Save format and migration

- The run state keeps its save key, `TheArchitect.Run.v1`, so tooling such as `setup-act4.py` keeps
  working. Frozen parties move to `SchemaVersion` 2: `Participants` are NetIds, members are keyed by
  `NetId`, and the source records `SourceStartTime`. `Origin`, `SnapshotRevision`, profile UUIDs and
  group keys are dropped.
- Older states are upgraded on load (`ArchitectRunMigration`):
  - v1 `EntryParty`/`PendingParty` keep their frozen snapshots; members are mapped from profile UUID
    to `NetId` through the v1 `Participants`. A pending selection (including a reset First Visit) is
    kept rather than reselected.
  - Solo `EntrySnapshot` envelopes load as-is; their old `Revision` stays the encounter seed so a
    resumed fight is unchanged.
  - `Origin` is discarded. A run that had not frozen a party (the incident case) selects from history
    at Act 4. **This unblocks the stuck run.**
- Legacy files (`profile_identity.json`, `corrupted_player_snapshot.json*`, `challenger_snapshot.json*`,
  `blitz/`, `multiplayer/`) are left untouched and are no longer read. Their runs already exist in Run
  History, so continuity is preserved without import.
- Behavior change: Dread gets its own lineage. Previously it shared Standard. This needs no data
  migration because it is derived from history.

## 10. Code map

| Area | Role |
| --- | --- |
| `Persistence/SuccessorSelection.cs` | Pure §4 selection and group keys |
| `Persistence/SuccessorResets.cs` | Pure §7 marker format |
| `Persistence/RunHistorySource.cs` | Reads Run History (summary cache), §5 conversion, `ModStorage` markers, playtest seam |
| `Persistence/CorruptedPartySnapshot.cs` | `CorruptedPlayerSource`, `CorruptedPartySource`, NetId-keyed `FrozenCorruptedParty` |
| `Persistence/ArchitectRunState.cs` | Run state and `ArchitectRunMigration` |
| `Multiplayer/PartySynchronizer.cs` | Host selects and freezes; no identity or origin phase |
| `Multiplayer/LobbyPreviewSynchronizer.cs` | Host previews from its history; `Announce` replaces the identity handshake |
| `UI/*DeckPreview.cs`, `UI/CorruptedDeckReset*.cs` | Previews and resets through `RunHistorySource` |
| `Playtest/PlaytestSuccessor.cs` | Seeds sources in disposable playtests without writing history |

Removed: `CorruptedPlayerStore`, `CorruptedPartyStore`, `ProfileIdentityStore`, `AtomicSnapshotFile`,
`RecordOutcome`, and the snapshot commit at the Architect outcome.

## 11. Edge cases

| Scenario | Result |
| --- | --- |
| Host resumes on a new PC (the incident) | Works; NetIds unchanged, history is in cloud |
| Same party, different host than last time | Same source; every peer has that history entry |
| Party never fought the Architect together | First Visit |
| Party of A,B,C; last Architect run was A,B,C,D | First Visit (exact match only) |
| Last run died to the Corrupted Elite | Previous source still used |
| Source run abandoned | Skipped |
| Newest source older than the 100-file cloud window, fresh PC | First Visit on that PC |
| Character from a removed mod | First Visit for whole party |
| Card from a removed mod | `DeprecatedCard`; the Corrupted Player plays it (exhaust, draw 1) |
| Daily run | Uses and feeds the separate Daily lineage |
| Custom run | Uses its mode's lineage and counts as a source |
| Host resets, client later hosts the same party | Client's PC has no marker → old source returns. Accepted. |
| Peer's history differs from host's | Host's wins; clients only validate content |
| Non-Steam/LAN peer IDs | Matching works only if `NetId`s are stable across sessions; otherwise First Visit |

## 12. Test plan

Unit (`tests/CorruptedPlayer`):

- Selection: mode partitioning (Daily and Dread separate, custom included), abandoned, exact group
  match, solo `id=1`, Corrupted-Elite death ignored, newest wins, reset cutoff by `start_time`.
- Conversion: max HP from the boss point, missing character → First Visit (whole party), missing card
  → `DeprecatedCard`, deterministic hash.
- Simulation: a `DeprecatedCard` in a Corrupted Player deck is planned and played (exhausts, draws 1).
- v1 → v2 run state: entered save keeps snapshots; un-entered origin with mismatched UUIDs loads.
- Synchronizer: no identity messages; mismatched host profile no longer matters; consensus unchanged.

Manual:

- Reproduce the incident with two PCs or a wiped `TheArchitect/` folder on the host. Resume the save
  and enter Act 4.
- Run the 10-click reset in solo and as host, then start a new run → First Visit.

## 13. Open risks

- **Playtest runs:** native demos run in disposable data and seed sources in memory. A saved
  `setup-act4` run that is played to the Architect writes real history and becomes the next source,
  exactly as its terminal snapshot did before.
- **History load cost:** 100+ files at lobby time. The summary cache needs measuring on large histories.
- **Game schema changes:** rely on `LoadHistory` migrations. Fail closed to First Visit on unknown schema.
