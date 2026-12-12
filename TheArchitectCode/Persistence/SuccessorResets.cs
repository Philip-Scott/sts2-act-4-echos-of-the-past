using System.IO;
using System.Text.Json;
using System.Text.Json.Serialization;

namespace TheArchitect.TheArchitectCode.Persistence;

// Successor Resets set aside every Successor Source up to and including a recorded start time.
public sealed class SuccessorResets(Func<string?> read, Func<string, bool> write)
{
    private sealed record Reset(
        [property: JsonRequired] SuccessorMode Mode,
        [property: JsonRequired] string Group,
        [property: JsonRequired] long SkipThroughStartTime);

    private sealed record Markers
    {
        [JsonRequired] public int SchemaVersion { get; init; } = 1;
        [JsonRequired] public Reset[] Resets { get; init; } = [];
    }

    private static readonly JsonSerializerOptions Options = new()
    {
        WriteIndented = true,
        Converters = { new JsonStringEnumConverter() }
    };

    public long? SkipThrough(SuccessorMode mode, string group) =>
        Load().Resets.Where(reset => reset.Mode == mode && reset.Group == group)
            .Select(reset => (long?)reset.SkipThroughStartTime).Max();

    public void Record(SuccessorMode mode, string group, long startTime)
    {
        var markers = Load();
        if (SkipThrough(mode, group) >= startTime)
            return;
        var next = markers with
        {
            Resets = markers.Resets.Where(reset => reset.Mode != mode || reset.Group != group)
                .Append(new Reset(mode, group, startTime)).ToArray()
        };
        if (!write(JsonSerializer.Serialize(next, Options)))
            throw new IOException("The Successor Reset could not be saved.");
    }

    private Markers Load()
    {
        var json = read();
        if (string.IsNullOrEmpty(json))
            return new Markers();
        var markers = JsonSerializer.Deserialize<Markers>(json, Options) ??
            throw new JsonException("The Successor Reset file is empty.");
        if (markers.SchemaVersion != 1 || markers.Resets == null ||
            markers.Resets.Any(reset => reset == null || string.IsNullOrWhiteSpace(reset.Group)))
            throw new JsonException("The Successor Reset file is invalid.");
        return markers;
    }
}
