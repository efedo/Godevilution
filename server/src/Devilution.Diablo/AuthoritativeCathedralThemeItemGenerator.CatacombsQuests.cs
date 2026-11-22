using Devilution.Engine;

namespace Devilution.Diablo;

public static partial class AuthoritativeCathedralThemeItemGenerator
{
    /** Original Diablo SpawnQuestItem and the Normal branch of SpawnUnique. */
    internal static AuthoritativeCathedralInitialItemState CreateCatacombsQuestItem(
        int x, int y, int nativeIndex, int uniqueIndex, AuthoritativeCathedralThemeItemCatalog catalog,
        AuthoritativeCathedralThemeItemPolicy policy, AuthoritativeCathedralThemeItemPlayerContext player,
        DeterministicLegacyRandom sharedRandom)
    {
        var random = new AuthoritativeLegacyRandom(sharedRandom.State);
        var unique = uniqueIndex < 0 ? null : catalog.Uniques.Single(row => row.NativeUniqueId == uniqueIndex);
        if (unique is not null)
            nativeIndex = catalog.Items.First(row => row.NativeItemId == unique.NativeBaseItemId).NativeItemIndex;
        var item = GetItemAttrs(new() { PositionX = x, PositionY = y }, nativeIndex, policy.Depth, random, catalog, policy);
        if (unique is not null)
            item = ApplyUnique(item, unique, random, catalog, player);
        item = SetupItem(item, nativeIndex, catalog, player, policy);
        if (unique is null) {
            var seed = unchecked((uint)random.AdvanceRndSeed());
            random.Restore(seed);
            item = item with {
                Seed = seed, AnimFlag = false, SelectionRegion = 1, PostDraw = true,
                Animation = item.Animation with { CurrentFrame = item.Animation.NumberOfFrames - 1 },
            };
        }
        sharedRandom.Restore(random.State);
        return item;
    }
}
