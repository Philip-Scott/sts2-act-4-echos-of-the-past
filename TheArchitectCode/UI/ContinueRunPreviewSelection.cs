using System.Text.Json;
using TheArchitect.TheArchitectCode.Persistence;

namespace TheArchitect.TheArchitectCode.UI;

// NeedsSource means nothing is frozen yet, so the preview shows the current Successor Source instead.
internal sealed record ContinueRunPreviewSelection(CorruptedPlayerSnapshot[] Snapshots, string? StatusKey,
    bool NeedsSource = false)
{
    internal const string SaveKey = "TheArchitect.Run.v1";

    internal static ContinueRunPreviewSelection Read(string? json, IReadOnlyCollection<ulong> players)
    {
        if (string.IsNullOrEmpty(json))
            return new([], "NOT_SELECTED", true);
        var state = ArchitectRun.Deserialize(json);
        state.ValidatePlaytestOpponents();
        if (state.PlaytestOpponents is { } opponents)
        {
            if (players.Count != 1)
                throw new JsonException("Local playtest opponents cannot be continued as a co-op save.");
            return Selected(opponents);
        }
        if (players.Count > 1)
        {
            var party = state.EntryParty ?? state.PendingParty;
            if (party == null)
            {
                if (state.Entered)
                    throw new JsonException("The saved multiplayer run is missing its frozen Corrupted Party.");
                return new([], "NOT_SELECTED", true);
            }
            party.Validate(players, state.StartingHostNetId ??
                throw new JsonException("The saved multiplayer run is missing its starting host."));
            if (state.Id != party.RunId || (state.EntryParty != null) != state.Entered)
                throw new JsonException("The saved Corrupted Party does not match its run.");
            return Selected(party.Lineage?.Members.Select(member => member.Snapshot).ToArray() ?? []);
        }
        if (state.EntryParty != null || state.PendingParty != null || state.StartingHostNetId != null)
            throw new JsonException("A saved multiplayer lineage cannot be previewed as a solo run.");
        if (!state.Entered)
            return new([], "NOT_SELECTED", true);
        if (state.EntrySnapshot is not { } source)
            return Selected([]);
        source.Validate();
        return Selected([source.Snapshot!]);
    }

    private static ContinueRunPreviewSelection Selected(CorruptedPlayerSnapshot[] snapshots) =>
        new(snapshots, snapshots.Length == 0 ? "FROZEN_FIRST_VISIT" : null);
}
