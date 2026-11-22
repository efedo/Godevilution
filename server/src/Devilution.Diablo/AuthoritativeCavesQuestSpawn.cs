using Devilution.Engine;

namespace Devilution.Diablo;

internal enum CavesQuestItemPlacement { Exact, Nearby, RandomArea }

/** items.cpp SpawnQuestItem: placement precedes allocation; attrs and animation precede the seed reset. */
internal readonly record struct AuthoritativeCavesQuestSpawn(
    int ItemIndex, int X, int Y, CavesQuestItemPlacement Placement, bool Settled = false, bool PreGenerated = false)
{
    internal (int X, int Y)? FindPosition(AuthoritativeLegacyRandom random, Func<int, int, bool> space)
    {
        if (Placement == CavesQuestItemPlacement.Exact) return (X, Y);
        if (Placement == CavesQuestItemPlacement.Nearby)
            return DeterministicGridCrawl.FindClosestValidPosition(X, Y, 1, 50, space);
        var area = 5;
        for (var tries = 1; tries <= 1_000_000; tries++) {
            if (tries > 1000 && area > 1) area--;
            var x = random.GenerateRnd(112);
            var y = random.GenerateRnd(112);
            var free = true;
            for (var i = 0; i < area && free; i++)
                for (var j = 0; j < area && free; j++)
                    free = space(x + i, y + j);
            if (free) return (x, y);
        }
        throw new InvalidDataException("Native Fungal Tome placement exhausted its safety bound.");
    }

    internal AuthoritativeCathedralInitialItemState Roll(int x, int y, AuthoritativeLegacyRandom random,
        AuthoritativeCathedralThemeItemCatalog catalog, AuthoritativeCathedralThemeItemPolicy policy,
        AuthoritativeCathedralThemeItemPlayerContext player)
    {
        var item = AuthoritativeCathedralThemeItemGenerator.GenerateFixedQuestItem(
            new() { PositionX = x, PositionY = y }, ItemIndex, -1, policy.CurrentDungeonLevel, random, catalog, policy, player);
        random.Restore(item.Seed);
        if (Settled)
            item = item with {
                SelectionRegion = 1, AnimFlag = false,
                Animation = item.Animation with { CurrentFrame = item.Animation.NumberOfFrames - 1 },
            };
        return PreGenerated ? item with { CreateInfo = (ushort)(item.CreateInfo | 0x8000) } : item;
    }
}
