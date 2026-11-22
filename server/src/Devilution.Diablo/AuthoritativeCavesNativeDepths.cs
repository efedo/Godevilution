using Devilution.Domain;

namespace Devilution.Diablo;

/** Native PlaceCaveStairs/InitL3Triggers and CreateTown ENTRY_TWARPUP. Geometry only; owners remain lazy. */
internal sealed class AuthoritativeCavesNativeDepths
{
    internal const uint DungeonSeed = 2588;
    private readonly Dictionary<uint, AuthoritativeCathedralLevel1RoutePoints> routes = [];
    private readonly (AuthoritativeCathedralPoint Trigger, AuthoritativeCathedralPoint Entry) townWarp;
    internal IReadOnlyList<AuthoritativeLevel> Levels { get; }
    internal string Fingerprint { get; }
    internal uint Seed { get; }
    internal AuthoritativeCathedralLevel1RoutePoints LastRoutes => routes[(uint)NativeDungeonFamilies.Caves.LastDepth];

    internal AuthoritativeCavesNativeDepths(AuthoritativeCavesPopulationMetadata metadata, uint seed = DungeonSeed, AuthoritativeNativeCampaign? campaign = null)
    {
        Seed = seed;
        var levels = new List<AuthoritativeLevel>();
        (AuthoritativeCathedralPoint Trigger, AuthoritativeCathedralPoint Entry)? warp = null;
        foreach (var depth in NativeDungeonFamilies.Caves.Depths) {
            var generation = AuthoritativeCavesQuests.Generate(depth, campaign?.SeedForDepth(depth) ?? Seed,
                AuthoritativeCavesEntry.Main, null, campaign?.CavesQuests);
            var level = AuthoritativeCavesGeometryMaterializer.Materialize((uint)depth, generation, metadata,
                AuthoritativeNativeDungeonStairs.Symbol(depth)).Level;
            var main = generation.EntryPosition;
            var previous = new AuthoritativeCathedralPoint(16 + 2 * generation.StairsDown.X + 3, 16 + 2 * generation.StairsDown.Y + 1);
            routes.Add((uint)depth, new(Find(level, 170), Find(level, 167), main, previous));
            var arrivals = new List<AuthoritativeCathedralPoint> { main, previous };
            if (generation.TownWarpStairs is { } origin) {
                warp = (Find(level, 548), new(16 + 2 * origin.X + 1, 16 + 2 * origin.Y + 3));
                arrivals.Add(warp.Value.Entry);
            }
            if (arrivals.Any(p => !level.IsWalkable(p.X, p.Y)))
                throw new InvalidDataException("A native Caves arrival must be walkable.");
            levels.Add(new((uint)depth, level.Width, level.Height) { StableSymbol = level.StableSymbol });
        }
        townWarp = warp ?? throw new InvalidDataException("L9 requires the native Town warp stairs.");
        Levels = levels.AsReadOnly();
        Fingerprint = AuthoritativeCathedralNativeProgression.ComputeFingerprint(new {
            RunId = "native-caves-l9-l12-v1", Seed, Metadata = metadata.Fingerprint,
            Routes = routes.OrderBy(p => p.Key).Select(p => new { p.Key, p.Value }).ToArray(), TownWarp = new { townWarp.Trigger, townWarp.Entry },
        });
    }

    internal IReadOnlyList<AuthoritativeWarpTarget> CreateWarps(AuthoritativeCathedralLevel1RoutePoints level8, bool multiplayer)
    {
        var warps = AuthoritativeNativeDungeonStairs.Create(NativeDungeonFamilies.Caves, routes, level8);
        warps.Add(new(1203, 0, 17, 69, 9, townWarp.Entry.X, townWarp.Entry.Y) {
            StableSymbol = "town_warp_to_caves_depth_9", RequiredCharacterLevel = multiplayer ? 13U : 0U,
            RequiredTownWarp = AuthoritativeTownWarpUnlocks.Caves, FirstEntry = AuthoritativeCatacombsEntry.TownWarpDown,
        });
        warps.Add(new(1204, 9, townWarp.Trigger.X, townWarp.Trigger.Y, 0, 18, 69) {
            StableSymbol = "caves_depth_9_town_warp_up", UnlocksTownWarp = AuthoritativeTownWarpUnlocks.Caves,
        });
        return warps;
    }

    private static AuthoritativeCathedralPoint Find(AuthoritativeLevel level, ushort piece)
    {
        var cells = Enumerable.Range(0, level.NativePieceLayer.Count).Where(i => level.NativePieceLayer[i] == piece).ToArray();
        if (cells.Length != 1) throw new InvalidDataException($"Caves requires exactly one trigger piece {piece}.");
        return new(cells[0] % level.Width, cells[0] / level.Width);
    }
}
