using System.Text.Json;
using System.Text.Json.Nodes;
using TheArchitect.TheArchitectCode.Persistence;
using TheArchitect.TheArchitectCode.UI;

internal static class CorruptedDeckResetSelectionTests
{
    internal static void Run(Action<string, Action> test)
    {
        test("solo reset removes malformed decks without resolving models or changing other run fields", () =>
        {
            const string json = """{"Id":"run","Entered":true,"EntrySnapshot":{"Snapshot":"broken"},"FutureField":{"keep":42}}""";
            var reset = CorruptedDeckResetSelection.Create(json, [10]);
            var root = JsonNode.Parse(reset.Json)!;
            Check(root["EntrySnapshot"] == null && root["Id"]!.GetValue<string>() == "run");
            Check(root["FutureField"]!["keep"]!.GetValue<int>() == 42);
            Check(ContinueRunPreviewSelection.Read(reset.Json, [10]).StatusKey == "FROZEN_FIRST_VISIT");
            Check(CorruptedDeckResetSelection.Create(reset.Json, [10]).Json == reset.Json);
        });
        test("resetting an unselected solo run does not prematurely enter Act 4", () =>
        {
            var reset = CorruptedDeckResetSelection.Create(null, [10]);
            Check(ContinueRunPreviewSelection.Read(reset.Json, [10]).StatusKey == "NOT_SELECTED");
        });
        foreach (int count in new[] { 2, 3, 4 })
        foreach (bool entered in new[] { true, false })
        {
            test($"reset keeps the {count}-player membership and freezes First Visit with entered={entered}", () =>
            {
                var state = State(count, entered);
                var root = JsonSerializer.SerializeToNode(state)!;
                var key = entered ? "EntryParty" : "PendingParty";
                root[key]!["Lineage"] = "unreadable deck data";
                var reset = CorruptedDeckResetSelection.Create(root.ToJsonString(), state.OriginalNetworkIds!, 10);
                var cleared = ArchitectRun.Deserialize(reset.Json);
                Check(cleared.Id == state.Id && cleared.StartingHostNetId == 10 && cleared.Entered == entered);
                Check(cleared.OriginalNetworkIds!.SequenceEqual(state.OriginalNetworkIds!));
                Check((cleared.EntryParty ?? cleared.PendingParty) is { Lineage: null });
                Check(cleared.EntrySnapshot == null);
                var selected = ContinueRunPreviewSelection.Read(reset.Json, state.OriginalNetworkIds!);
                Check(selected.Snapshots.Length == 0 && selected.StatusKey == "FROZEN_FIRST_VISIT");
            });
        }
        test("reset freezes First Visit for a party that has not reached Act 4 or lost its frozen party", () =>
        {
            var unselected = CorruptedDeckResetSelection.Create(null, [20, 10], 10);
            Check(ContinueRunPreviewSelection.Read(unselected.Json, [10, 20]).StatusKey == "FROZEN_FIRST_VISIT");
            var state = State(2, true);
            state.EntryParty = null;
            var reset = CorruptedDeckResetSelection.Create(JsonSerializer.Serialize(state), [10, 20], 10);
            Check(ContinueRunPreviewSelection.Read(reset.Json, [10, 20]).StatusKey == "FROZEN_FIRST_VISIT");
        });
        test("reset migrates a v1 save whose host changed PCs", () =>
        {
            const string json = """{"Id":"old","Entered":false,"StartingHostNetId":10,"OriginalNetworkIds":[10,20],"Origin":{"SchemaVersion":1,"RunId":"old","HostNetId":10,"HostProfileUuid":"99999999-0000-0000-0000-000000000000","GroupKey":"g","Participants":[{"NetId":10,"ProfileUuid":"99999999-0000-0000-0000-000000000000"},{"NetId":20,"ProfileUuid":"20000000-0000-0000-0000-000000000000"}],"Lineage":null}}""";
            var reset = CorruptedDeckResetSelection.Create(json, [10, 20], 10);
            Check(!reset.Json.Contains("Origin\"") && !reset.Json.Contains("Profile"));
            Check(ContinueRunPreviewSelection.Read(reset.Json, [10, 20]).StatusKey == "FROZEN_FIRST_VISIT");
        });
        test("only the starting host can reset a party and membership must match", () =>
        {
            var state = State(2, true);
            var json = JsonSerializer.Serialize(state);
            Reject(() => CorruptedDeckResetSelection.Create(json, [10, 20], 20));
            Reject(() => CorruptedDeckResetSelection.Create(json, [10, 20]));
            Reject(() => CorruptedDeckResetSelection.Create(json, [10, 30], 10));
            Reject(() => CorruptedDeckResetSelection.Create(json, [10]));
            Reject(() => CorruptedDeckResetSelection.Create("{", [10]));
        });
    }

    private static ArchitectRun State(int count, bool entered)
    {
        var players = Enumerable.Range(1, count).Select(index => (ulong)index * 10).ToArray();
        var state = new ArchitectRun { Id = "reset-run" };
        state.BindNetworkOrigin(players, 10);
        var party = new FrozenCorruptedParty { RunId = state.Id, HostNetId = 10, Participants = players };
        if (entered)
            state.EnterParty(party);
        else
            state.PendingParty = party;
        return state;
    }

    private static void Check(bool condition)
    {
        if (!condition)
            throw new InvalidOperationException("Corrupted deck reset assertion failed.");
    }

    private static void Reject(Action action)
    {
        try { action(); }
        catch (Exception error) when (error is JsonException or InvalidOperationException) { return; }
        throw new InvalidOperationException("Unsafe reset was not rejected.");
    }
}
