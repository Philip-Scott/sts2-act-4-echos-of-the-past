using System.Text.Json;
using TheArchitect.TheArchitectCode.Persistence;
using TheArchitect.TheArchitectCode.UI;

internal static class ContinueRunPreviewTests
{
    internal static void Run(Action<string, Action> test)
    {
        test("continue solo preview uses the frozen snapshot and preserves unknown card fields", () =>
        {
            var snapshot = Snapshot(80);
            var state = new ArchitectRun
            {
                Entered = true,
                EntrySnapshot = new CorruptedPlayerSource { SourceStartTime = 4, Snapshot = snapshot }
            };
            var json = JsonSerializer.Serialize(state);
            var result = ContinueRunPreviewSelection.Read(json, [10]);
            Check(result.StatusKey == null && !result.NeedsSource && result.Snapshots.Single().ContentHash == snapshot.ContentHash);
            Check(result.Snapshots[0].Deck[0].GetProperty("custom").GetString() == "preserved");
            Check(JsonSerializer.Serialize(state) == json);
        });
        test("continue solo First Visit remains frozen even without an entry snapshot", () =>
        {
            var result = Read(new ArchitectRun { Entered = true }, [10]);
            Check(result.Snapshots.Length == 0 && result.StatusKey == "FROZEN_FIRST_VISIT" && !result.NeedsSource);
        });
        test("continue preview previews the current Successor Source before anything is frozen", () =>
        {
            Check(ContinueRunPreviewSelection.Read(null, [10]) is { StatusKey: "NOT_SELECTED", NeedsSource: true });
            Check(Read(new ArchitectRun(), [10]) is { StatusKey: "NOT_SELECTED", NeedsSource: true });
            var state = PartyState(2);
            var before = JsonSerializer.Serialize(state);
            Check(Read(state, [10, 20]) is { StatusKey: "NOT_SELECTED", NeedsSource: true, Snapshots.Length: 0 });
            Check(JsonSerializer.Serialize(state) == before && state.PendingParty == null && !state.Entered);
        });
        foreach (var count in new[] { 2, 3, 4 })
        {
            test($"continue {count}-player preview uses the full saved party regardless of connected lobby size", () =>
            {
                var state = PartyState(count);
                var frozen = Party(state, withLineage: true);
                state.EnterParty(frozen);
                var json = JsonSerializer.Serialize(state);
                var result = ContinueRunPreviewSelection.Read(json, state.OriginalNetworkIds!.Reverse().ToArray());
                Check(result.StatusKey == null && !result.NeedsSource && result.Snapshots.Length == count);
                Check(result.Snapshots.Select(snapshot => snapshot.ContentHash)
                    .SequenceEqual(frozen.Lineage!.Members.Select(member => member.Snapshot.ContentHash)));
                Check(JsonSerializer.Serialize(state) == json && state.EntryParty!.Digest == frozen.Digest);
            });
        }
        test("continue multiplayer preview preserves a saved pending selection before entry commits", () =>
        {
            var state = PartyState(2);
            state.PendingParty = Party(state, withLineage: true);
            Check(Read(state, [10, 20]) is { Snapshots.Length: 2, NeedsSource: false });
            Check(!state.Entered && state.EntryParty == null && state.PendingParty != null);
        });
        test("continue multiplayer frozen First Visit takes precedence over other saved data", () =>
        {
            var state = PartyState(2);
            state.EnterParty(Party(state, withLineage: false));
            var result = Read(state, [10, 20]);
            Check(result.Snapshots.Length == 0 && result.StatusKey == "FROZEN_FIRST_VISIT" && !result.NeedsSource);
        });
        test("continue preview rejects missing or mismatched frozen multiplayer data", () =>
        {
            var state = PartyState(2);
            state.Entered = true;
            Reject(() => Read(state, [10, 20]));
            state.Entered = false;
            state.EnterParty(Party(state, withLineage: true));
            Reject(() => Read(state, [10, 30]));
            Reject(() => Read(state, [10]));
            state.Id = "another-run";
            Reject(() => Read(state, [10, 20]));
            state = PartyState(2);
            state.PendingParty = Party(state, withLineage: true);
            state.StartingHostNetId = null;
            Reject(() => Read(state, [10, 20]));
        });
        test("continue preview rejects invalid snapshots without silently selecting another source", () =>
        {
            var state = new ArchitectRun
            {
                Entered = true,
                EntrySnapshot = new CorruptedPlayerSource { Snapshot = Snapshot(80) with { MaxHp = 90 } }
            };
            Reject(() => Read(state, [10]));
            Reject(() => ContinueRunPreviewSelection.Read("null", [10]));
            Reject(() => ContinueRunPreviewSelection.Read("{", [10]));
        });
        test("continue preview retains unavailable characters for actionable rendering instead of replacing the visit", () =>
        {
            var snapshot = Snapshot(80, "CHARACTER.MISSING_MOD");
            var result = Read(new ArchitectRun
            {
                Entered = true, EntrySnapshot = new CorruptedPlayerSource { Snapshot = snapshot }
            }, [10]);
            Check(result.StatusKey == null && result.Snapshots.Single().CharacterId == snapshot.CharacterId);
        });
    }

    private static ContinueRunPreviewSelection Read(ArchitectRun state, ulong[] players) =>
        ContinueRunPreviewSelection.Read(JsonSerializer.Serialize(state), players);

    private static ArchitectRun PartyState(int count)
    {
        var state = new ArchitectRun { Id = "saved-run" };
        state.BindNetworkOrigin(Enumerable.Range(1, count).Select(index => (ulong)index * 10).ToArray(), 10);
        return state;
    }

    private static FrozenCorruptedParty Party(ArchitectRun state, bool withLineage) => new()
    {
        RunId = state.Id, HostNetId = 10, Participants = state.OriginalNetworkIds!,
        Lineage = withLineage ? new CorruptedPartySource
        {
            SourceStartTime = 3,
            Members = state.OriginalNetworkIds!.Select((player, index) => new CorruptedPartyMember(player, Snapshot(80 + index))).ToArray()
        } : null
    };

    private static CorruptedPlayerSnapshot Snapshot(int hp, string character = "CHARACTER.IRONCLAD")
    {
        var cards = new[] { JsonSerializer.Deserialize<JsonElement>("""{"id":"CARD.STRIKE_IRONCLAD","custom":"preserved"}""") };
        return new(character, hp, cards, CorruptedPlayerSnapshot.Hash(character, hp, cards));
    }

    private static void Check(bool condition)
    {
        if (!condition)
            throw new InvalidOperationException("Continue-run preview assertion failed.");
    }

    private static void Reject(Action action)
    {
        try { action(); }
        catch (JsonException) { return; }
        throw new InvalidOperationException("Expected invalid continue-run preview data to be rejected.");
    }
}
