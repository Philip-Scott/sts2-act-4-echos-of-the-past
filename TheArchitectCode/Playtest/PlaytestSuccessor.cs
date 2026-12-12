using System.IO;
using System.Text.Json;
using MegaCrit.Sts2.Core.Runs;
using TheArchitect.TheArchitectCode.Persistence;

namespace TheArchitect.TheArchitectCode.Playtest;

// Seeds Successor Sources for disposable playtests; production entries read the game's Run History.
internal static class PlaytestSuccessor
{
    internal static CorruptedPlayerSource Seed(CorruptedPlayerSnapshot snapshot, long sourceStartTime = 1)
    {
        var source = new CorruptedPlayerSource { SourceStartTime = sourceStartTime, Snapshot = snapshot };
        source.Validate();
        RunHistorySource.Playtest = (RunHistorySource.Playtest ?? new(null, null)) with { Solo = source };
        return source;
    }

    internal static CorruptedPartySource SeedParty(CorruptedPartyMember[] members, long sourceStartTime = 1)
    {
        var source = new CorruptedPartySource { SourceStartTime = sourceStartTime, Members = members };
        source.Validate(members.Select(member => member.NetId).ToArray());
        RunHistorySource.Playtest = (RunHistorySource.Playtest ?? new(null, null)) with { Party = source };
        return source;
    }

    // Snapshot inputs keep the pre-history envelope format: any object with a "Snapshot" member.
    internal static CorruptedPlayerSnapshot Read(string path) =>
        (JsonSerializer.Deserialize<CorruptedPlayerSource>(File.ReadAllText(path)) ??
            throw new InvalidDataException($"Snapshot input {path} is empty.")).Snapshot ??
        throw new InvalidDataException($"Snapshot input {path} has no snapshot.");

    // The game's own history entry for a finished run must be the next Successor Source.
    internal static bool RecordedAsSource(RunState run)
    {
        var playtest = RunHistorySource.Playtest;
        RunHistorySource.Playtest = null;
        try
        {
            var players = run.Players.Select(player => player.NetId).ToArray();
            var decks = run.Players.Count == 1
                ? RunHistorySource.Solo(run.GameMode) is { Snapshot: { } snapshot } ? [snapshot] : null
                : RunHistorySource.Party(run.GameMode, players)?.Members.Select(member => member.Snapshot).ToArray();
            return decks != null && decks.Length == run.Players.Count &&
                decks.Zip(run.Players.OrderBy(player => player.NetId)).All(pair =>
                    pair.First.CharacterId == pair.Second.Character.Id.ToString() &&
                    pair.First.Deck.Length == pair.Second.Deck.Cards.Count);
        }
        finally
        {
            RunHistorySource.Playtest = playtest;
        }
    }
}
