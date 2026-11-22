namespace Devilution.Diablo;

/** Keeps SpawnUnique's quest-only IDidx and footprint while retaining the existing stable reward identities. */
internal static class AuthoritativeCatacombsQuestItemBindings
{
    private sealed record Reward(int NativeIndex, int NativeUnique, uint StableId, string Symbol,
        int Width, int Height);

    private static readonly Reward[] Rewards = [
        new(8, AuthoritativeCatacombsQuestAssets.NativeEmpyreanUnique, 2195, "ring_level_5", 1, 1),
        new(10, AuthoritativeCatacombsQuestAssets.NativeOpticUnique, 114, "optic_amulet", 1, 1),
        new(28, AuthoritativeCatacombsQuestAssets.NativeValorUnique, 118, "arkaine_s_valor", 2, 3),
    ];

    internal static IReadOnlyDictionary<int, AuthoritativeCathedralItemContentBinding> Add(
        IReadOnlyDictionary<int, AuthoritativeCathedralItemContentBinding> current,
        AuthoritativeCathedralThemeItemCatalog native, AuthoritativeItemCatalog stable,
        IReadOnlyDictionary<int, AuthoritativeCathedralNativeItemFootprint> footprints)
    {
        var bindings = current.ToDictionary();
        foreach (var reward in Rewards) {
            var definition = stable.GetRequired(reward.StableId);
            var raw = native.Items.Single(row => row.NativeItemIndex == reward.NativeIndex);
            var unique = native.Uniques.Single(row => row.NativeUniqueId == reward.NativeUnique);
            var binding = new AuthoritativeCathedralItemContentBinding(reward.NativeIndex, definition.ItemId,
                definition.StableSymbol, reward.Width, reward.Height, DiabloItemSpellSourceKind.None, DiabloItemActionKind.None);
            footprints.TryGetValue(raw.NativeItemIndex, out var footprint);
            if (!Matches(reward, binding, definition) || raw.SpellId != 0 || raw.DropRate != 0
                || raw.ItemType != definition.ItemType || raw.EquipLocation != definition.EquipLocation
                || !raw.Available || unique.NativeBaseItemId != raw.NativeItemId || unique.Name != raw.Name
                || footprint is null || footprint.NativeCursorId != raw.CursorGraphic + 12
                || (footprint.InventoryWidth, footprint.InventoryHeight) != (reward.Width, reward.Height)
                || bindings.TryGetValue(reward.NativeIndex, out var previous) && previous != binding)
                throw new InvalidDataException($"Native Catacombs quest reward {raw.NativeItemIndex} has no exact stable binding. "
                    + $"Content={definition.ItemId}/{definition.NativeItemIndex}/{definition.StableSymbol}, "
                    + $"raw={raw.NativeItemId}/{raw.Name}/{raw.DropRate}/{raw.Available}/{raw.SpellId}, "
                    + $"unique={unique.NativeBaseItemId}/{unique.Name}, footprint={footprint}.");
            bindings[reward.NativeIndex] = binding;
        }
        return bindings;
    }

    internal static bool Matches(AuthoritativeCathedralItemContentBinding binding, AuthoritativeItemDefinition definition)
        => Rewards.Any(reward => Matches(reward, binding, definition));

    private static bool Matches(Reward reward, AuthoritativeCathedralItemContentBinding binding, AuthoritativeItemDefinition definition)
        => binding.NativeItemIndex == reward.NativeIndex && binding.StableItemId == reward.StableId
            && definition.ItemId == reward.StableId
            && binding.StableSymbol == reward.Symbol && definition.StableSymbol == reward.Symbol
            && (binding.InventoryWidth, binding.InventoryHeight) == (reward.Width, reward.Height)
            && binding.SpellSourceKind == DiabloItemSpellSourceKind.None && binding.ItemActionKind == DiabloItemActionKind.None;
}
