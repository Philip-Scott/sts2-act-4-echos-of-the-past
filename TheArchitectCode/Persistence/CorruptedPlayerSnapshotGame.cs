using System.Text.Json;
using MegaCrit.Sts2.Core.Entities.Players;
using MegaCrit.Sts2.Core.Models;
using MegaCrit.Sts2.Core.Saves;
using MegaCrit.Sts2.Core.Saves.Runs;
using TheArchitect.TheArchitectCode.CorruptedPlayerCombat;

namespace TheArchitect.TheArchitectCode.Persistence;

public sealed partial record CorruptedPlayerSnapshot
{
    public static CorruptedPlayerSnapshot Capture(Player player)
    {
        var cards = player.Deck.Cards.Select(card =>
            JsonSerializer.SerializeToElement(
                NativeCardSerialization.ToSerializable(card),
                JsonSerializationUtility.GetTypeInfo<SerializableCard>())).ToArray();
        var character = player.Character.Id.ToString();
        var hp = (int)player.Creature.MaxHp;
        return new(character, hp, cards, Hash(character, hp, cards));
    }

    public List<SerializableCard> RestoreDeck() => Deck.Select(card =>
        card.Deserialize(JsonSerializationUtility.GetTypeInfo<SerializableCard>()) ??
        throw new JsonException("Snapshot contains a null card.")).ToList();

    public CharacterModel? ResolveCharacter() =>
        ModelDb.GetByIdOrNull<CharacterModel>(ModelId.Deserialize(CharacterId));
}
