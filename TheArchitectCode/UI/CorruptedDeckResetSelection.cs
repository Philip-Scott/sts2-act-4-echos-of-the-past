using System.Text.Json;
using System.Text.Json.Nodes;
using TheArchitect.TheArchitectCode.Persistence;

namespace TheArchitect.TheArchitectCode.UI;

internal sealed record CorruptedDeckResetSelection(string Json)
{
    internal static CorruptedDeckResetSelection Create(string? json, ulong[] players, ulong? host = null)
    {
        var root = string.IsNullOrEmpty(json) ? new JsonObject() : ArchitectRunMigration.Upgrade(json);
        root[nameof(ArchitectRun.EntrySnapshot)] = null;
        root[nameof(ArchitectRun.PlaytestOpponents)] = null;

        // Discard decks before deserializing. The failsafe must work even when their contents are invalid.
        foreach (var key in new[] { nameof(ArchitectRun.PendingParty), nameof(ArchitectRun.EntryParty) })
        {
            if (root[key] is JsonObject party)
                party[nameof(FrozenCorruptedParty.Lineage)] = null;
        }
        var state = root.Deserialize<ArchitectRun>() ?? throw new JsonException("Architect run state is null.");
        root[nameof(ArchitectRun.Id)] = state.Id;
        if (players.Length == 1)
        {
            if (host != null || state.StartingHostNetId != null || state.EntryParty != null || state.PendingParty != null)
                throw new JsonException("Cannot reset a multiplayer opponent as a solo run.");
            return new(root.ToJsonString());
        }

        if (host == null || state.StartingHostNetId is { } startingHost && startingHost != host)
            throw new InvalidOperationException("Only the starting host can reset this saved party.");
        state.BindNetworkOrigin(players, host.Value);
        root[nameof(ArchitectRun.StartingHostNetId)] = state.StartingHostNetId;
        root[nameof(ArchitectRun.OriginalNetworkIds)] = JsonSerializer.SerializeToNode(state.OriginalNetworkIds);
        foreach (var party in new[] { state.EntryParty, state.PendingParty }.OfType<FrozenCorruptedParty>())
        {
            party.Validate(players, host.Value);
            if (party.RunId != state.Id)
                throw new JsonException("The saved opponent belongs to a different run.");
        }
        // Keep an explicit First Visit selection so resume cannot select a Successor Source again.
        var selectedKey = state.Entered ? nameof(ArchitectRun.EntryParty) : nameof(ArchitectRun.PendingParty);
        root[selectedKey] ??= JsonSerializer.SerializeToNode(new FrozenCorruptedParty
        {
            RunId = state.Id, HostNetId = host.Value, Participants = players.Order().ToArray(), Lineage = null
        });
        if (state.Entered)
            root[nameof(ArchitectRun.PendingParty)] = null;
        return new(root.ToJsonString());
    }
}
