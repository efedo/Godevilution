namespace Devilution.Diablo;

/** Native IDI_CLEAVER, IDI_BANNER and IDI_HARCREST use the same item pool as ordinary loot. */
internal static class AuthoritativeCathedralQuestItems
{
    internal const int Cleaver = 6, Sign = 12, Crest = 13;
    internal const int Crown = 7;
    internal const uint CrownStableId = 111;
    internal const uint CleaverStableId = 2194, SignStableId = 2136, CrestStableId = 116;

    internal static AuthoritativeItemCatalog Bind(AuthoritativeItemCatalog items,
        AuthoritativeCathedralThemeItemCatalog source, AuthoritativeCathedralNativeItemSidecars sidecars,
        bool cathedralQuests, bool setLevels = false)
    {
        // Older profiles without this footprint could not award the Cleaver.
        if (!cathedralQuests && !setLevels && !sidecars.Footprints.ContainsKey(Cleaver))
            return items;
        var cleaver = Definition(Cleaver, CleaverStableId, "butchers_cleaver_base", ["Axe"]);
        var replacements = new Dictionary<uint, AuthoritativeItemDefinition>();
        if (cathedralQuests) {
            replacements[SignStableId] = Definition(Sign, SignStableId, "tavern_sign", ["Misc", "Quest"]);
            replacements[CrestStableId] = Definition(Crest, CrestStableId, "harlequin_crest", ["Armor", "Helmet"]);
        }
        var additions = new List<AuthoritativeItemDefinition> { cleaver };
        if (setLevels) {
            var crown = Definition(Crown, CrownStableId, "the_undead_crown", ["Armor", "Helmet"]);
            if (items.TryGet(CrownStableId, out _)) replacements[CrownStableId] = crown;
            else additions.Add(crown);
        }
        return items.WithNativePopulationOverlay(replacements, items.NativeGoldStackMetadata!, additions,
            withCathedralQuestBindings: cathedralQuests);

        AuthoritativeItemDefinition Definition(int index, uint id, string symbol, string[] tags)
        {
            var row = source.Items.Single(item => item.NativeItemIndex == index);
            var footprint = sidecars.Footprints[index];
            if (footprint.NativeCursorId != row.CursorGraphic + 12)
                throw new InvalidDataException("Native Cathedral quest item has an invalid footprint identity.");
            return new(id, index == Cleaver ? 1 : index == Crest ? 7 : row.ItemType, row.Value, row.Value,
                row.MinimumDamage, row.MaximumDamage, row.MinimumArmorClass, row.Durability, row.Durability,
                footprint.InventoryWidth, footprint.InventoryHeight, false) {
                StableSymbol = symbol, NativeItemIndex = index, NativeCursorGraphic = row.CursorGraphic,
                Name = row.Name, IdentifiedName = row.Name, EquipLocation = row.EquipLocation, ItemClass = row.ItemClass,
                MinArmorClass = row.MinimumArmorClass, MaxArmorClass = row.MaximumArmorClass,
                MiscId = row.MiscId, Flags = row.Flags, MinimumStrength = row.MinimumStrength,
                MinimumDexterity = row.MinimumDexterity, MinimumMagic = row.MinimumMagic,
                MinimumMonsterLevel = row.MinimumMonsterLevel, DropRate = row.DropRate, GenerationTags = tags.ToHashSet(),
            };
        }
    }

    internal static IEnumerable<AuthoritativeCathedralItemContentBinding> Bindings(AuthoritativeItemCatalog items)
    {
        if (!items.HasNativeCathedralQuestBindings) yield break;
        yield return Binding(items.GetRequired(CleaverStableId));
        yield return Binding(items.GetRequired(SignStableId));
        yield return Binding(items.GetRequired(CrestStableId));
    }

    internal static AuthoritativeCathedralItemContentBinding? CarriedCleaver(AuthoritativeItemCatalog items)
        => items.TryGet(CleaverStableId, out var cleaver) && cleaver.NativeItemIndex == Cleaver
            ? Binding(cleaver) : null;

    internal static AuthoritativeCathedralItemContentBinding? CarriedCrown(AuthoritativeItemCatalog items)
        => items.TryGet(CrownStableId, out var crown) && crown.NativeItemIndex == Crown
            ? Binding(crown) : null;

    private static AuthoritativeCathedralItemContentBinding Binding(AuthoritativeItemDefinition item)
        => new(item.NativeItemIndex, item.ItemId, item.StableSymbol, item.InventoryWidth, item.InventoryHeight,
            DiabloItemSpellSourceKind.None, DiabloItemActionKind.None);
}
