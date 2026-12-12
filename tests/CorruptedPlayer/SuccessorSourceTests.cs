using System.Text.Json;
using TheArchitect.TheArchitectCode.Persistence;

internal static class SuccessorSourceTests
{
    internal static void Run(Action<string, Action> test)
    {
        static void Check(bool value, string message = "Successor source assertion failed.")
        {
            if (!value) throw new InvalidOperationException(message);
        }
        static SuccessorRun Run(long start, SuccessorMode? mode = SuccessorMode.Standard, ulong[]? players = null,
            bool abandoned = false, bool architect = true) =>
            new($"{start}.run", start, mode, abandoned, players ?? [1], architect);
        ulong[] party = [30, 10, 20];

        test("solo selection takes the newest Architect run in its mode, whatever its placeholder id", () =>
        {
            var runs = new[] { Run(1), Run(3, players: [76561198000000000]), Run(2) };
            Check(SuccessorSelection.Select(runs, SuccessorMode.Standard, [99], null)?.StartTime == 3);
        });
        test("Successor Modes are separate, unknown modes never count, and custom runs use their mode", () =>
        {
            var runs = new[]
            {
                Run(1), Run(2, SuccessorMode.Dread), Run(3, SuccessorMode.Blitz), Run(4, SuccessorMode.Daily), Run(5, mode: null)
            };
            Check(SuccessorSelection.Select(runs, SuccessorMode.Standard, [1], null)?.StartTime == 1);
            Check(SuccessorSelection.Select(runs, SuccessorMode.Dread, [1], null)?.StartTime == 2);
            Check(SuccessorSelection.Select(runs, SuccessorMode.Blitz, [1], null)?.StartTime == 3);
            Check(SuccessorSelection.Select(runs, SuccessorMode.Daily, [1], null)?.StartTime == 4);
        });
        test("abandoned runs and runs that never fought the Architect are not sources", () =>
        {
            var runs = new[] { Run(1), Run(2, abandoned: true), Run(3, architect: false) };
            Check(SuccessorSelection.Select(runs, SuccessorMode.Standard, [1], null)?.StartTime == 1);
        });
        test("parties match the exact order-independent set of player accounts", () =>
        {
            var runs = new[]
            {
                Run(1, players: [10, 20, 30]), Run(2, players: [10, 20]), Run(3, players: [10, 20, 30, 40]),
                Run(4, players: [10]), Run(5, players: [10, 10, 20])
            };
            Check(SuccessorSelection.Select(runs, SuccessorMode.Standard, party, null)?.StartTime == 1);
            Check(SuccessorSelection.Select(runs, SuccessorMode.Standard, [20, 10], null)?.StartTime == 2);
            Check(SuccessorSelection.Select(runs, SuccessorMode.Standard, [10, 50], null) == null);
            Check(SuccessorSelection.GroupKey(party) == SuccessorSelection.GroupKey([20, 30, 10]));
            Check(SuccessorSelection.GroupKey([10]) == SuccessorSelection.SoloGroup);
        });
        test("a Successor Reset skips every source through its start time", () =>
        {
            var runs = new[] { Run(1), Run(2), Run(3) };
            Check(SuccessorSelection.Select(runs, SuccessorMode.Standard, [1], 3) == null);
            Check(SuccessorSelection.Select(runs, SuccessorMode.Standard, [1], 2)?.StartTime == 3);
        });
        test("reset markers are scoped by mode and group and only move forward", () =>
        {
            string? file = null;
            var resets = new SuccessorResets(() => file, json => { file = json; return true; });
            Check(resets.SkipThrough(SuccessorMode.Standard, "solo") == null);
            resets.Record(SuccessorMode.Standard, "solo", 5);
            resets.Record(SuccessorMode.Dread, "10,20", 7);
            resets.Record(SuccessorMode.Standard, "solo", 3);
            var reloaded = new SuccessorResets(() => file, _ => true);
            Check(reloaded.SkipThrough(SuccessorMode.Standard, "solo") == 5);
            Check(reloaded.SkipThrough(SuccessorMode.Dread, "10,20") == 7);
            Check(reloaded.SkipThrough(SuccessorMode.Dread, "solo") == null);
            Check(reloaded.SkipThrough(SuccessorMode.Blitz, "10,20") == null);
            Check(file!.Contains("\"Standard\""), "Modes are stored by name.");
        });
        test("reset marker write failures and corrupt files are reported", () =>
        {
            var failing = new SuccessorResets(() => null, _ => false);
            try { failing.Record(SuccessorMode.Standard, "solo", 1); throw new InvalidOperationException("No failure."); }
            catch (IOException) { }
            var corrupt = new SuccessorResets(() => "{broken", _ => true);
            try { corrupt.SkipThrough(SuccessorMode.Standard, "solo"); throw new InvalidOperationException("No failure."); }
            catch (JsonException) { }
        });
    }
}
