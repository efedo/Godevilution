namespace Devilution.Diablo;

internal static class AuthoritativeCavesQuestItems
{
    private static readonly (uint ItemId, int NativeIndex)[] Items = [
        (2138, AuthoritativeCavesQuests.AnvilItem), (2139, AuthoritativeCavesQuests.MushroomItem),
        (2140, AuthoritativeCavesQuests.Brain), (2141, AuthoritativeCavesQuests.FungalTome),
        (2142, AuthoritativeCavesQuests.SpectralElixir),
        (AuthoritativeCavesQuests.GriswoldEdgeStableId, AuthoritativeCavesQuests.GriswoldEdgeItem),
    ];

    internal static AuthoritativeItemCatalog Bind(AuthoritativeItemCatalog items,
        AuthoritativeCathedralThemeItemCatalog source, AuthoritativeCathedralNativeItemSidecars sidecars)
    {
        var definitions = new Dictionary<uint, AuthoritativeItemDefinition>();
        foreach (var (id, index) in Items) {
            var item = items.GetRequired(id);
            var raw = source.Items.Single(value => value.NativeItemIndex == index);
            var isEdge = id == AuthoritativeCavesQuests.GriswoldEdgeStableId;
            // Published content has 32 in this one stable row. SpawnUnique uses the GRISWOLD base at 31.
            var legacyEdgeIndex = isEdge && item.NativeItemIndex == 32;
            if ((item.NativeItemIndex != index && !legacyEdgeIndex) || !raw.Available
                || !sidecars.Footprints.TryGetValue(index, out var footprint)
                || footprint.NativeCursorId != raw.CursorGraphic + 12)
                throw new InvalidDataException($"Native Caves quest item {id} has an invalid native item or footprint for index {index}.");
            if (isEdge && raw.NativeItemId != source.Uniques.Single(unique =>
                    unique.NativeUniqueId == AuthoritativeCavesQuests.GriswoldEdge).NativeBaseItemId)
                throw new InvalidDataException("The native Griswold's Edge reward disagrees with its base item.");
            definitions.Add(id, item with {
                NativeItemIndex = index, NativeCursorGraphic = raw.CursorGraphic, InventoryWidth = footprint.InventoryWidth,
                InventoryHeight = footprint.InventoryHeight, MiscId = raw.MiscId, Flags = raw.Flags,
                EquipLocation = raw.EquipLocation, ItemClass = raw.ItemClass,
                MinimumStrength = raw.MinimumStrength, MinimumMagic = raw.MinimumMagic,
                MinimumDexterity = raw.MinimumDexterity,
            });
        }
        return items.WithNativePopulationOverlay(definitions, items.NativeGoldStackMetadata!, withCavesQuestBindings: true);
    }

    internal static IEnumerable<AuthoritativeCathedralItemContentBinding> Bindings(AuthoritativeItemCatalog items)
    {
        if (!items.HasNativeCavesQuestBindings) yield break;
        foreach (var (id, index) in Items) {
            var item = items.GetRequired(id);
            yield return new(index, id, item.StableSymbol, item.InventoryWidth, item.InventoryHeight,
                DiabloItemSpellSourceKind.None, item.ItemActionKind);
        }
    }

    internal static bool Is(AuthoritativeItemState state, int index)
        => state.ItemIndex == index && Items.Any(item => item.NativeIndex == index && item.ItemId == state.StableItemId);
}
