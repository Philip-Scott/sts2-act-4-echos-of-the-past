using System.Text.Json;

namespace TheArchitect.TheArchitectCode.Persistence;

// Custom runs belong to their underlying mode.
public enum SuccessorMode { Standard, Dread, Blitz, Daily }

// The parts of one Run History entry that decide whether it can be a Successor Source.
public sealed record SuccessorRun(string Name, long StartTime, SuccessorMode? Mode, bool Abandoned, ulong[] Players,
    bool FoughtArchitect);

public static class SuccessorSelection
{
    public const string SoloGroup = "solo";

    // Solo history records a placeholder player id, so every solo run forms one group per mode.
    public static string GroupKey(IReadOnlyCollection<ulong> players)
    {
        if (players.Count is < 1 or > 4 || players.Distinct().Count() != players.Count)
            throw new JsonException("A Successor Group requires one to four distinct participants.");
        return players.Count == 1 ? SoloGroup : string.Join(",", players.Order());
    }

    public static SuccessorRun? Select(IEnumerable<SuccessorRun> runs, SuccessorMode mode,
        IReadOnlyCollection<ulong> players, long? skipThroughStartTime)
    {
        var group = GroupKey(players);
        return runs
            .Where(run => run.Mode == mode && !run.Abandoned && run.FoughtArchitect &&
                run.StartTime > (skipThroughStartTime ?? long.MinValue) &&
                run.Players.Length > 0 && run.Players.Distinct().Count() == run.Players.Length &&
                (group == SoloGroup ? run.Players.Length == 1 : GroupKey(run.Players) == group))
            .MaxBy(run => run.StartTime);
    }
}
