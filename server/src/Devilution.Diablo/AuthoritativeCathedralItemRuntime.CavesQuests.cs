namespace Devilution.Diablo;

public partial class AuthoritativeCathedralItemRuntime
{
    internal bool IsOrdinaryBrainSource(AuthoritativeCombatTarget target)
        => !target.IsUnique && (!target.IsPlayerMinion || target.IsBerserked)
            && target.NativeInitialization is { } native
            && !profile.MonsterCatalog.HasUniqueTreasure(native.Binding.NativeTypeId);

    internal AuthoritativeCathedralItemDeathTransaction PrepareCavesQuestItem(uint levelId,
        AuthoritativeCavesQuestSpawn spawn, uint seed, AuthoritativeCathedralItemOccupancyContext occupancy,
        AuthoritativeCathedralThemeItemPlayerContext player)
    {
        var level = GetLevel(levelId);
        var policy = profile.ItemPolicy with { Depth = (int)levelId, CurrentDungeonLevel = (int)levelId };
        var loot = AuthoritativeCathedralThemeItemWorldGenerator.CreateCavesQuestItem(
            new(BuildWorldState(levelId, occupancy), profile.ItemCatalog, policy, seed, spawn.X, spawn.Y,
                false, Player: player), spawn, NativeItemFamily(levelId));
        return PrepareQuestOrDeathLoot(level, AuthoritativeCathedralMonsterLootGenerator.FromWorld(loot, seed));
    }

    internal (uint Seed, AuthoritativeItemState State) CreateTownCavesQuestReward(int itemIndex, int uniqueId,
        int x, int y, AuthoritativeLegacyRandom random, AuthoritativeCathedralThemeItemPlayerContext player)
    {
        var item = uniqueId >= 0
            ? AuthoritativeCathedralThemeItemGenerator.GenerateFixedQuestItem(
                new() { PositionX = x, PositionY = y }, itemIndex, uniqueId, 0, random, profile.ItemCatalog, profile.ItemPolicy, player)
            : new AuthoritativeCavesQuestSpawn(itemIndex, x, y, CavesQuestItemPlacement.Exact)
                .Roll(x, y, random, profile.ItemCatalog, profile.ItemPolicy with { CurrentDungeonLevel = 0 }, player);
        if (uniqueId >= 0 && uniqueItemFlags.Add(uniqueId)) uniqueHistoryVersion++;
        var projection = ProjectNativeItem(0, 0, item.Seed, PriceFor(item), item, GetBinding(item.ItemIndex),
            profile.ContentInventoryDimensions);
        return (item.Seed, projection.State);
    }
}
