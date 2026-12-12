using System.Text.Json;
using System.Text.Json.Nodes;
using System.Text.Json.Serialization;

namespace TheArchitect.TheArchitectCode.Persistence;

public sealed partial class ArchitectRun
{
    public string Id { get; set; } = Guid.NewGuid().ToString("N");
    public bool Entered { get; set; }
    public CorruptedPlayerSource? EntrySnapshot { get; set; }
    public CorruptedPlayerSnapshot[]? PlaytestOpponents { get; set; }
    public ulong? StartingHostNetId { get; set; }
    public ulong[]? OriginalNetworkIds { get; set; }
    public FrozenCorruptedParty? PendingParty { get; set; }
    public FrozenCorruptedParty? EntryParty { get; set; }
    public string? Outcome { get; set; }

    [JsonIgnore]
    public IReadOnlyList<CorruptedPlayerSnapshot> EncounterSnapshots =>
        PlaytestOpponents is { } opponents ? opponents : EntryParty is { } party
            ? party.Lineage?.Members.Select(member => member.Snapshot).ToArray() ?? []
            : EntrySnapshot?.Snapshot is { } snapshot ? [snapshot] : [];

    // Seeds the Corrupted Player so every peer and every reload plays the same encounter.
    [JsonIgnore]
    public long EncounterSourceKey => EntryParty is { } party
        ? party.Lineage?.EncounterKey ?? 0
        : EntrySnapshot?.EncounterKey ?? 0;

    public ulong? EncounterCounterpartNetId(int index)
    {
        if (PlaytestOpponents != null || EntryParty == null)
            return null;
        var lineage = EntryParty.Lineage ??
            throw new InvalidOperationException("A First Visit has no Corrupted Player counterpart.");
        return lineage.Members[index].NetId;
    }

    public static ArchitectRun Deserialize(string json) =>
        ArchitectRunMigration.Upgrade(json).Deserialize<ArchitectRun>() ??
        throw new JsonException("Architect run state is null.");

    public void ValidatePlaytestOpponents()
    {
        if (PlaytestOpponents is not { } opponents)
            return;
        if (!Entered || opponents.Length is < 1 or > 4 || EntrySnapshot != null ||
            EntryParty != null || PendingParty != null || StartingHostNetId != null ||
            OriginalNetworkIds != null)
            throw new JsonException("Invalid local playtest opponents or conflicting multiplayer lineage.");
        foreach (var snapshot in opponents)
        {
            if (snapshot == null)
                throw new JsonException("A playtest opponent is null.");
            snapshot.Validate();
        }
    }

    public void BindNetworkOrigin(ulong[] participants, ulong host)
    {
        if (participants.Length is < 2 or > 4 || participants.Distinct().Count() != participants.Length ||
            !participants.Contains(host) || StartingHostNetId is { } previousHost && previousHost != host ||
            OriginalNetworkIds is { } previous && !previous.Order().SequenceEqual(participants.Order()))
            throw new JsonException("Architect original participants or starting host changed; host migration is not supported.");
        StartingHostNetId = host;
        OriginalNetworkIds = participants.Order().ToArray();
    }

    public void EnterParty(FrozenCorruptedParty party)
    {
        if (party.RunId != Id || StartingHostNetId is not { } host || party.HostNetId != host ||
            OriginalNetworkIds is not { } players || !party.Participants.Order().SequenceEqual(players))
            throw new JsonException("Frozen Corrupted Party does not match the starting host and original participants.");
        if (Entered && EntryParty?.Digest != party.Digest)
            throw new JsonException("A multiplayer save must reload its frozen entry party, never reselect it.");
        EntrySnapshot = null;
        EntryParty = party;
        PendingParty = null;
        Entered = true;
    }
}

// Saves written before run-history sources tied each seat to a local profile UUID. Seats are now native NetIds.
internal static class ArchitectRunMigration
{
    internal static JsonObject Upgrade(string json)
    {
        var root = JsonNode.Parse(json) as JsonObject ?? throw new JsonException("Architect run state is not an object.");
        root.Remove("Origin");
        root.Remove("SnapshotRevision");
        foreach (var key in new[] { nameof(ArchitectRun.PendingParty), nameof(ArchitectRun.EntryParty) })
        {
            if (root[key] is JsonObject party && party["SchemaVersion"]?.GetValue<int>() == 1)
                root[key] = UpgradeParty(party);
        }
        return root;
    }

    private static JsonObject UpgradeParty(JsonObject party)
    {
        var seats = new Dictionary<string, ulong>(StringComparer.OrdinalIgnoreCase);
        var participants = new JsonArray();
        foreach (var participant in party["Participants"] as JsonArray ?? throw new JsonException("Saved party has no participants."))
        {
            var netId = participant?["NetId"]?.GetValue<ulong>() ?? throw new JsonException("Saved participant has no NetId.");
            if (participant["ProfileUuid"]?.GetValue<string>() is { } profile)
                seats[Guid.Parse(profile).ToString("N")] = netId;
            participants.Add(netId);
        }
        JsonObject? lineage = null;
        if (party["Lineage"] is JsonObject old)
        {
            var members = new JsonArray();
            foreach (var member in old["Members"] as JsonArray ?? throw new JsonException("Saved lineage has no members."))
            {
                var profile = Guid.Parse(member?["ProfileUuid"]?.GetValue<string>() ??
                    throw new JsonException("Saved lineage member has no profile.")).ToString("N");
                if (!seats.TryGetValue(profile, out var netId))
                    throw new JsonException("Saved lineage member is not a participant.");
                members.Add(new JsonObject { ["NetId"] = netId, ["Snapshot"] = member["Snapshot"]?.DeepClone() });
            }
            lineage = new JsonObject
            {
                ["SourceStartTime"] = 0,
                ["Revision"] = old["Revision"]?.DeepClone() ?? 0,
                ["Members"] = members
            };
        }
        return new JsonObject
        {
            ["SchemaVersion"] = FrozenCorruptedParty.CurrentSchemaVersion,
            ["RunId"] = party["RunId"]?.DeepClone(),
            ["HostNetId"] = party["HostNetId"]?.DeepClone(),
            ["Participants"] = participants,
            ["Lineage"] = lineage
        };
    }
}
