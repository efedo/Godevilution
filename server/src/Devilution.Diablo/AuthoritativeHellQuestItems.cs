using static Devilution.Diablo.AuthoritativeHellQuests;

namespace Devilution.Diablo;

internal static class AuthoritativeHellQuestItems
{
    private static readonly (int Index, uint Id, string Symbol)[] Definitions = [
        (GoldenElixir, GoldenElixirStableId, "golden_elixir"),
        (VeilOfSteel, VeilStableId, "veil_of_steel"),
    ];

    internal static AuthoritativeItemCatalog Bind(AuthoritativeItemCatalog items,
        AuthoritativeCathedralThemeItemCatalog source, AuthoritativeCathedralNativeItemSidecars sidecars, bool questItems)
    {
        var additions = new List<AuthoritativeItemDefinition>();
        foreach (var (index, id, symbol) in Definitions) {
            if (!sidecars.Footprints.TryGetValue(index, out var footprint) && !questItems)
                continue;
            var row = source.Items.Single(item => item.NativeItemIndex == index);
            if (footprint is null || footprint.NativeCursorId != row.CursorGraphic + 12)
                throw new InvalidDataException("A native Hell quest item has no matching cursor footprint.");
            additions.Add(new(id, row.ItemType, row.Value, row.Value, row.MinimumDamage, row.MaximumDamage,
                row.MinimumArmorClass, row.Durability, row.Durability, footprint.InventoryWidth, footprint.InventoryHeight, false) {
                StableSymbol = symbol, NativeItemIndex = index, NativeCursorGraphic = row.CursorGraphic,
                Name = row.Name, IdentifiedName = row.Name, EquipLocation = row.EquipLocation, ItemClass = row.ItemClass,
                MinArmorClass = row.MinimumArmorClass, MaxArmorClass = row.MaximumArmorClass,
                MiscId = row.MiscId, Flags = row.Flags, MinimumStrength = row.MinimumStrength,
                MinimumDexterity = row.MinimumDexterity, MinimumMagic = row.MinimumMagic,
                MinimumMonsterLevel = row.MinimumMonsterLevel, DropRate = row.DropRate,
                GenerationTags = index == VeilOfSteel
                    ? new HashSet<string>(StringComparer.OrdinalIgnoreCase) { "Armor", "Helmet" }
                    : new HashSet<string>(StringComparer.OrdinalIgnoreCase) { "Misc", "Quest" },
            });
        }
        return additions.Count == 0 ? items
            : items.WithNativePopulationOverlay(new Dictionary<uint, AuthoritativeItemDefinition>(),
                items.NativeGoldStackMetadata!, additions, withHellQuestBindings: questItems);
    }

    internal static IEnumerable<AuthoritativeCathedralItemContentBinding> Bindings(AuthoritativeItemCatalog items)
    {
        if (!items.HasNativeHellQuestBindings) yield break;
        foreach (var (index, id, _) in Definitions)
            yield return Binding(index, items.GetRequired(id));
    }

    // A carried reward can enter a legacy floor without adding to its generation identity.
    internal static AuthoritativeCathedralItemContentBinding? CarriedItem(AuthoritativeItemCatalog items, int index)
    {
        var id = index == VeilOfSteel ? VeilStableId : GoldenElixirStableId;
        return index is VeilOfSteel or GoldenElixir && items.TryGet(id, out var item) && item.NativeItemIndex == index
            ? Binding(index, item) : null;
    }

    private static AuthoritativeCathedralItemContentBinding Binding(int index, AuthoritativeItemDefinition item)
        => new(index, item.ItemId, item.StableSymbol, item.InventoryWidth, item.InventoryHeight,
            DiabloItemSpellSourceKind.None, DiabloItemActionKind.None);
}
