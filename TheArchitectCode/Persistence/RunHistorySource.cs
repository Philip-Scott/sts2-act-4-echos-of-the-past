using System.IO;
using System.Text.Json;
using System.Text.Json.Nodes;
using BaseLib.Abstracts;
using MegaCrit.Sts2.Core.Modding;
using MegaCrit.Sts2.Core.Models;
using MegaCrit.Sts2.Core.Models.Cards;
using MegaCrit.Sts2.Core.Runs;
using MegaCrit.Sts2.Core.Saves;
using MegaCrit.Sts2.Core.Saves.Runs;
using TheArchitect.TheArchitectCode.CorruptedPlayerCombat;

namespace TheArchitect.TheArchitectCode.Persistence;

// Successor Sources come from the game's own Run History, which every peer writes and Steam Cloud syncs.
internal static class RunHistorySource
{
    private const string ModifierSaveKey = "save_dict_List[BaseLib.Abstracts.CardModifier+ModifierSave]";
    private static readonly Dictionary<(int Profile, string Name), SuccessorRun?> Summaries = [];

    // Disposable playtests replace Run History with fixed sources instead of writing fake history files.
    internal static PlaytestSources? Playtest { get; set; }

    internal sealed record PlaytestSources(CorruptedPlayerSource? Solo, CorruptedPartySource? Party);

    internal static SuccessorMode? ModeFor(GameMode mode) => mode switch
    {
        GameMode.Standard => SuccessorMode.Standard,
        GameMode.Dread => SuccessorMode.Dread,
        GameMode.Blitz => SuccessorMode.Blitz,
        GameMode.Daily => SuccessorMode.Daily,
        _ => null
    };

    internal static CorruptedPlayerSource? Solo(GameMode mode)
    {
        if (Playtest is { } playtest)
            return playtest.Solo;
        if (Find(mode, [0]) is not { } found)
            return null;
        var snapshots = Convert(found.History);
        return snapshots == null ? null : new CorruptedPlayerSource
        {
            SourceStartTime = found.History.StartTime, Snapshot = snapshots[0].Snapshot
        };
    }

    internal static CorruptedPartySource? Party(GameMode mode, ulong[] players)
    {
        if (Playtest is { } playtest)
            return playtest.Party is { } party &&
                party.Members.Select(member => member.NetId).Order().SequenceEqual(players.Order()) ? party : null;
        if (Find(mode, players) is not { } found)
            return null;
        var members = Convert(found.History);
        return members == null ? null : new CorruptedPartySource
        {
            SourceStartTime = found.History.StartTime, Members = members.OrderBy(member => member.NetId).ToArray()
        };
    }

    // Records a Successor Reset for the current Successor Source; with no source there is nothing to set aside.
    internal static void Reset(GameMode mode, ulong[] players)
    {
        if (Playtest is { } playtest)
        {
            Playtest = players.Length == 1 ? playtest with { Solo = null } : playtest with { Party = null };
            return;
        }
        if (ModeFor(mode) is not { } successorMode)
            return;
        var group = SuccessorSelection.GroupKey(players);
        var resets = Resets();
        var source = SuccessorSelection.Select(Runs(), successorMode, players, resets.SkipThrough(successorMode, group));
        if (source != null)
            resets.Record(successorMode, group, source.StartTime);
    }

    private static (RunHistory History, SuccessorRun Run)? Find(GameMode mode, ulong[] players)
    {
        if (ModeFor(mode) is not { } successorMode)
            return null;
        var group = SuccessorSelection.GroupKey(players);
        long? skipThrough;
        try
        {
            skipThrough = Resets().SkipThrough(successorMode, group);
        }
        catch (Exception error) when (error is JsonException or IOException or UnauthorizedAccessException)
        {
            // An unreadable reset may hide an intended reset, so it never revives an older opponent.
            MainFile.Logger.Error($"Cannot read Successor Resets; using First Visit: {error.Message}");
            return null;
        }
        var source = SuccessorSelection.Select(Runs(), successorMode, players, skipThrough);
        if (source == null)
            return null;
        var result = SaveManager.Instance.LoadRunHistory(source.Name);
        if (!result.Success || result.SaveData == null)
        {
            MainFile.Logger.Warn($"Successor Source {source.Name} could not be loaded; using First Visit.");
            return null;
        }
        return (result.SaveData, source);
    }

    private static IEnumerable<SuccessorRun> Runs()
    {
        var profile = SaveManager.Instance.CurrentProfileId;
        foreach (var name in SaveManager.Instance.GetAllRunHistoryNames())
        {
            if (!Summaries.TryGetValue((profile, name), out var summary))
            {
                // History files are immutable and named by start time, so a summary never goes stale.
                var result = SaveManager.Instance.LoadRunHistory(name);
                summary = result is { Success: true, SaveData: { } history } ? Summarize(name, history) : null;
                Summaries[(profile, name)] = summary;
            }
            if (summary != null)
                yield return summary;
        }
    }

    private static SuccessorRun Summarize(string name, RunHistory history) => new(
        name, history.StartTime, ModeFor(history.GameMode), history.WasAbandoned,
        history.Players.Select(player => player.Id).ToArray(),
        history.MapPointHistory.Any(act => act.Any(point =>
            point.Rooms.Any(room => room.ModelId == ArchitectModels.EncounterId))));

    // Any removed character makes the whole visit a First Visit; removed cards become playable deprecated cards.
    private static CorruptedPartyMember[]? Convert(RunHistory history)
    {
        var architect = history.MapPointHistory.SelectMany(act => act)
            .Last(point => point.Rooms.Any(room => room.ModelId == ArchitectModels.EncounterId));
        var members = new List<CorruptedPartyMember>();
        foreach (var player in history.Players)
        {
            if (ModelDb.GetByIdOrNull<CharacterModel>(player.Character) == null)
            {
                MainFile.Logger.Warn($"Successor Source character {player.Character} is not installed; using First Visit.");
                return null;
            }
            var maxHp = architect.PlayerStats.FirstOrDefault(stats => stats.PlayerId == player.Id)?.MaxHp ?? 0;
            var cards = player.Deck.Select(Repair).ToArray();
            var problem = maxHp <= 0 ? "no maximum HP" : NativeCardSupport.Preflight(cards);
            if (problem != null)
            {
                MainFile.Logger.Warn($"Successor Source {history.StartTime} cannot be restored ({problem}); using First Visit.");
                return null;
            }
            var character = player.Character.ToString();
            members.Add(new CorruptedPartyMember(player.Id,
                new CorruptedPlayerSnapshot(character, maxHp, cards, CorruptedPlayerSnapshot.Hash(character, maxHp, cards))));
        }
        return members.Count == 0 ? null : members.ToArray();
    }

    private static JsonElement Repair(SerializableCard card)
    {
        if (card.Id == null || ModelDb.GetByIdOrNull<CardModel>(card.Id) == null)
            card = new SerializableCard
            {
                Id = ModelDb.Card<DeprecatedCard>().Id, FloorAddedToDeck = card.FloorAddedToDeck
            };
        else if (card.Enchantment is { } enchantment &&
            (enchantment.Id == null || ModelDb.GetByIdOrNull<EnchantmentModel>(enchantment.Id) == null))
            card.Enchantment = null;
        var element = JsonSerializer.SerializeToElement(card, JsonSerializationUtility.GetTypeInfo<SerializableCard>());
        if (!element.TryGetProperty(ModifierSaveKey, out var extension) || extension.ValueKind != JsonValueKind.Object ||
            !extension.TryGetProperty("BaseLibCardModifiers", out var modifiers) || modifiers.ValueKind != JsonValueKind.Array)
            return element;
        var installed = modifiers.EnumerateArray().Where(IsInstalledModifier).ToArray();
        if (installed.Length == modifiers.GetArrayLength())
            return element;
        var node = JsonNode.Parse(element.GetRawText())!.AsObject();
        node[ModifierSaveKey]!["BaseLibCardModifiers"] = new JsonArray(
            installed.Select(modifier => JsonNode.Parse(modifier.GetRawText())).ToArray());
        return JsonSerializer.SerializeToElement(node);
    }

    private static bool IsInstalledModifier(JsonElement modifier)
    {
        try
        {
            return modifier.ValueKind == JsonValueKind.Object && modifier.TryGetProperty("Id", out var id) &&
                id.Deserialize(JsonSerializationUtility.GetTypeInfo<ModelId>()) is { } model &&
                ModelDb.GetByIdOrNull<CardModifier>(model) != null;
        }
        catch (JsonException)
        {
            return false;
        }
    }

    private static SuccessorResets Resets()
    {
        var storage = ModStorage.For("TheArchitect");
        var name = $"successor-resets/profile{SaveManager.Instance.CurrentProfileId}.json";
        return new SuccessorResets(() => storage.ReadText(name), json => storage.WriteText(name, json));
    }
}
