using System.Text.Json;
using Devilution.Diablo;

namespace Devilution.Server.Gameplay;

/**
 * Acceptance-only played-character start for native profiles: class, level,
 * experience, base attributes, and equipment/belt slots by stable item symbol.
 * Optional equipment rolls reproduce ordinary native magic gear without drawing gameplay RNG.
 * Supplied only through --test-participant; normal launches never set it.
 */
public sealed record NativeTestParticipant(
    string ClassSymbol,
    uint CharacterLevel,
    uint Experience,
    int Strength,
    int Magic,
    int Dexterity,
    int Vitality,
    IReadOnlyDictionary<uint, string>? Equipment = null,
    IReadOnlyDictionary<uint, string>? Belt = null,
    uint? Gold = null)
{
    /** Native saved Player.pTownWarps: Catacombs=1, Caves=2, Hell=4; absent means a fresh hero. */
    public AuthoritativeTownWarpUnlocks TownWarpUnlocks { get; init; }

    public sealed record EquipmentRoll(uint Seed, int ItemLevel);
    public IReadOnlyDictionary<uint, EquipmentRoll>? EquipmentRolls { get; init; }

    private static readonly JsonSerializerOptions Json = new() { PropertyNameCaseInsensitive = true };

    public static NativeTestParticipant Parse(string json)
    {
        var participant = JsonSerializer.Deserialize<NativeTestParticipant>(json, Json)
            ?? throw new InvalidDataException("The test participant definition is empty.");
        if (string.IsNullOrWhiteSpace(participant.ClassSymbol)
            || participant.CharacterLevel is < 1 or > AuthoritativePlayerLoadoutCatalog.MaximumNativeCharacterLevel
            || new[] { participant.Strength, participant.Magic, participant.Dexterity, participant.Vitality }.Any(value => value is < 1 or > 255))
            throw new InvalidDataException("The test participant needs a class, a native character level and positive base attributes.");
        if ((participant.TownWarpUnlocks & ~(AuthoritativeTownWarpUnlocks.Catacombs | AuthoritativeTownWarpUnlocks.Caves | AuthoritativeTownWarpUnlocks.Hell)) != 0)
            throw new InvalidDataException("The test participant has invalid native Town warp flags.");
        return participant;
    }

    public DiabloPlayerTestStart ToTestStart(AuthoritativeItemCatalog items) => ToTestStart(items, null);

    public DiabloPlayerTestStart ToTestStart(AuthoritativeItemCatalog items, DiabloContentActivation? nativeContent)
    {
        ArgumentNullException.ThrowIfNull(items);
        uint ItemId(string symbol) => items.Definitions.SingleOrDefault(item => item.StableSymbol == symbol)?.ItemId
            ?? throw new InvalidDataException($"The test participant names unknown item '{symbol}'.");
        PlayerAttributeState Attribute(int value) => new(value, value);
        var generated = new Dictionary<uint, EquippedStoreItem>();
        foreach (var (slot, roll) in EquipmentRolls ?? new Dictionary<uint, EquipmentRoll>()) {
            if (roll is null || Equipment is null || !Equipment.TryGetValue(slot, out var symbol)
                || roll.Seed == 0 || roll.ItemLevel is < 1 or > 50 || roll.ItemLevel > CharacterLevel
                || nativeContent is null)
                throw new InvalidDataException("Native test equipment needs a matching slot, legal item level, seed and native content.");
            generated[slot] = nativeContent.CreateNativeTestEquipment(slot, ItemId(symbol), roll.Seed, roll.ItemLevel);
        }
        return new DiabloPlayerTestStart(CharacterLevel, Experience,
            new PlayerAttributesState(Attribute(Strength), Attribute(Magic), Attribute(Dexterity), Attribute(Vitality)),
            (Equipment ?? new Dictionary<uint, string>()).ToDictionary(pair => pair.Key, pair => ItemId(pair.Value)),
            (Belt ?? new Dictionary<uint, string>()).ToDictionary(pair => pair.Key, pair => ItemId(pair.Value)),
            Gold) { GeneratedEquipment = generated.Count == 0 ? null : generated };
    }
}
