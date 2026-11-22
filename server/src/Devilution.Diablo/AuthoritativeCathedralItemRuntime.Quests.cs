namespace Devilution.Diablo;

public partial class AuthoritativeCathedralItemRuntime
{
    internal AuthoritativeCathedralItemDeathTransaction PrepareQuestSign(uint levelId,
        int x, int y, uint randomState, AuthoritativeCathedralItemOccupancyContext occupancy,
        AuthoritativeCathedralThemeItemPlayerContext player)
    {
        var policy = profile.ItemPolicy with { Depth = 4, CurrentDungeonLevel = 4 };
        var request = new AuthoritativeCathedralThemeItemWorldRequest(BuildWorldState(levelId, occupancy),
            profile.ItemCatalog, policy, randomState, x, y, OnlyGood: false, PreGenerate: false, Player: player);
        var loot = AuthoritativeCathedralThemeItemWorldGenerator.CreateQuestItem(request, AuthoritativeCathedralQuestItems.Sign);
        return PrepareQuestOrDeathLoot(GetLevel(levelId), AuthoritativeCathedralMonsterLootGenerator.FromWorld(loot, randomState));
    }

    internal (uint Seed, AuthoritativeItemState State) CreateOgdenCrest(int x, int y, AuthoritativeLegacyRandom random,
        AuthoritativeCathedralThemeItemPlayerContext player)
    {
        const int harlequinUnique = 5; // items.cpp SpawnUnique(UITEM_HARCREST)
        var item = AuthoritativeCathedralThemeItemGenerator.GenerateFixedQuestItem(
            new() { PositionX = x, PositionY = y }, AuthoritativeCathedralQuestItems.Crest,
            harlequinUnique, 0, random, profile.ItemCatalog, profile.ItemPolicy, player);
        if (uniqueItemFlags.Add(harlequinUnique)) uniqueHistoryVersion++;
        var projection = ProjectNativeItem(0, 0, item.Seed, PriceFor(item), item, GetBinding(item.ItemIndex),
            profile.ContentInventoryDimensions);
        return (item.Seed, projection.State);
    }
}
