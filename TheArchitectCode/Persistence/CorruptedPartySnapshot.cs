using System.Security.Cryptography;
using System.Text;
using System.Text.Json;
using System.Text.Json.Serialization;

namespace TheArchitect.TheArchitectCode.Persistence;

public sealed partial record CorruptedPlayerSnapshot(string CharacterId, int MaxHp, JsonElement[] Deck, string ContentHash)
{
    internal static string Hash(string character, int hp, JsonElement[] cards)
    {
        var content = character + "|" + hp.ToString(System.Globalization.CultureInfo.InvariantCulture) + "|" +
            string.Join("|", cards.Select(card => JsonSerializer.Serialize(card)));
        return Convert.ToHexStringLower(SHA256.HashData(Encoding.UTF8.GetBytes(content)));
    }

    public void Validate()
    {
        if (MaxHp <= 0 || string.IsNullOrWhiteSpace(CharacterId) || !CharacterId.Contains('.') ||
            Deck == null || Deck.Any(card => card.ValueKind != JsonValueKind.Object) ||
            ContentHash != Hash(CharacterId, MaxHp, Deck))
            throw new JsonException("Invalid Corrupted Player snapshot or content hash.");
    }
}

// A solo Corrupted Player frozen from its Successor Source.
public sealed record CorruptedPlayerSource
{
    public long SourceStartTime { get; init; }
    // Saves frozen before run-history sources keep their old lineage revision so their encounter seed is stable.
    public long Revision { get; init; }
    [JsonRequired] public CorruptedPlayerSnapshot? Snapshot { get; init; }

    [JsonIgnore] public long EncounterKey => SourceStartTime != 0 ? SourceStartTime : Revision;

    public void Validate()
    {
        if (SourceStartTime < 0 || Revision < 0 || Snapshot == null)
            throw new JsonException("Invalid Corrupted Player source.");
        Snapshot.Validate();
    }
}

public sealed record CorruptedPartyMember(ulong NetId, CorruptedPlayerSnapshot Snapshot);

// A Corrupted Party frozen from its Successor Source; every member is one of the current participants.
public sealed record CorruptedPartySource
{
    public long SourceStartTime { get; init; }
    public long Revision { get; init; }
    [JsonRequired] public CorruptedPartyMember[] Members { get; init; } = [];

    [JsonIgnore] public long EncounterKey => SourceStartTime != 0 ? SourceStartTime : Revision;

    public void Validate(IReadOnlyCollection<ulong> participants)
    {
        if (SourceStartTime < 0 || Revision < 0 || Members == null ||
            Members.Any(member => member == null || member.Snapshot == null) ||
            !Members.Select(member => member.NetId).Order().SequenceEqual(participants.Order()))
            throw new JsonException("The Corrupted Party does not match its participants.");
        foreach (var member in Members)
            member.Snapshot.Validate();
    }
}

public sealed record FrozenCorruptedParty
{
    public const int CurrentSchemaVersion = 2;

    [JsonRequired] public int SchemaVersion { get; init; } = CurrentSchemaVersion;
    [JsonRequired] public string RunId { get; init; } = "";
    [JsonRequired] public ulong HostNetId { get; init; }
    [JsonRequired] public ulong[] Participants { get; init; } = [];
    [JsonRequired] public CorruptedPartySource? Lineage { get; init; }

    [JsonIgnore] public string Digest => Convert.ToHexStringLower(
        SHA256.HashData(JsonSerializer.SerializeToUtf8Bytes(this)));

    public void Validate(IReadOnlyCollection<ulong> networkIds, ulong hostNetId)
    {
        if (SchemaVersion != CurrentSchemaVersion || string.IsNullOrWhiteSpace(RunId) || HostNetId != hostNetId ||
            Participants == null || Participants.Length is < 2 or > 4 ||
            Participants.Distinct().Count() != Participants.Length ||
            !Participants.Order().SequenceEqual(networkIds.Order()) || !Participants.Contains(HostNetId))
            throw new JsonException("The host's frozen party does not match the original run participants.");
        Lineage?.Validate(Participants);
    }
}
