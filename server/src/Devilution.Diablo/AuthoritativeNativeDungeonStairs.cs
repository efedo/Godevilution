using Devilution.Domain;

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

    internal static string Symbol(int depth) => depth == 1 ? "cathedral"
        : $"{NativeDungeonFamilies.At(depth)?.Location ?? "cathedral"}_depth_{depth}";
}
