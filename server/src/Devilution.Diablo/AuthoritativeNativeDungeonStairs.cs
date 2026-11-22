using Devilution.Domain;
using Devilution.Engine;

namespace Devilution.Diablo;

/** The shared ordinary-depth stair chain; family generators supply only their native anchor positions. */
internal static class AuthoritativeNativeDungeonStairs
{
    internal static List<AuthoritativeWarpTarget> Create(NativeDungeonFamilyDescriptor descriptor,
        IReadOnlyDictionary<uint, AuthoritativeCathedralLevel1RoutePoints> routes,
        AuthoritativeCathedralLevel1RoutePoints previousFamily)
    {
        if (!descriptor.Available || descriptor.PreviousFamily is null
            || !routes.Keys.Order().SequenceEqual(descriptor.Depths.Select(depth => (uint)depth)))
            throw new InvalidDataException("A native stair chain requires the complete available family and its preceding floor.");
        var warps = new List<AuthoritativeWarpTarget>();
        foreach (var depth in descriptor.Depths) {
            var target = routes[(uint)depth];
            var source = depth == descriptor.FirstDepth ? previousFamily : routes[(uint)depth - 1];
            warps.Add(new((uint)(descriptor.DownWarpIdBase + depth - 1), (uint)depth - 1, source.DownTrigger.X, source.DownTrigger.Y,
                (uint)depth, target.MainEntry.X, target.MainEntry.Y) { StableSymbol = $"{Symbol(depth - 1)}_to_{Symbol(depth)}" });
            warps.Add(new((uint)(descriptor.UpWarpIdBase + depth - 1), (uint)depth, target.UpTrigger.X, target.UpTrigger.Y,
                (uint)depth - 1, source.PreviousEntry.X, source.PreviousEntry.Y) { StableSymbol = $"{Symbol(depth)}_to_{Symbol(depth - 1)}" });
        }
        return warps;
    }

    private static readonly (int X, int Y)[] InitialPositionOffsets =
        [(0, 0), (1, 0), (0, 1), (1, 1), (2, 0), (0, 2), (1, 2), (2, 1)];

    /** players.cpp Player::syncInitialPosition tries eight offsets before excluding triggers and portals in the crawl. */
    internal static (int X, int Y)? FindArrival(int x, int y,
        Func<int, int, bool> isAvailable, Func<int, int, bool> isAllowedInCrawl)
    {
        foreach (var (dx, dy) in InitialPositionOffsets)
            if (isAvailable(x + dx, y + dy)) return (x + dx, y + dy);
        return DeterministicGridCrawl.FindClosestValidPosition(x, y, 1, 50,
            (px, py) => isAvailable(px, py) && isAllowedInCrawl(px, py));
    }

    internal static string Symbol(int depth) => depth == 1 ? "cathedral"
        : $"{NativeDungeonFamilies.At(depth)?.Location ?? "cathedral"}_depth_{depth}";
}
