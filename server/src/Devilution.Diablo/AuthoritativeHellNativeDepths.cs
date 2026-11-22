using Devilution.Domain;

namespace Devilution.Diablo;

/** Native L4 stairs/InitL4Triggers and CreateTown ENTRY_TWARPUP; population remains lazy. */
internal sealed class AuthoritativeHellNativeDepths
{
    internal const uint DungeonSeed = 2588;
    internal const AuthoritativeHellGenerationPolicy RoutingPolicy = AuthoritativeHellGenerationPolicy.QuestDisabledOpenHellStairs;
    private readonly Dictionary<uint, AuthoritativeCathedralLevel1RoutePoints> routes = [];
    private readonly (AuthoritativeCathedralPoint Trigger, AuthoritativeCathedralPoint Entry) townWarp;
    internal IReadOnlyList<AuthoritativeLevel> Levels { get; }
    internal string Fingerprint { get; }
    internal uint Seed { get; }

    internal AuthoritativeHellNativeDepths(AuthoritativeHellPopulationMetadata metadata, uint seed = DungeonSeed, AuthoritativeNativeCampaign? campaign = null)
    {
        Seed = seed;
        var levels = new List<AuthoritativeLevel>();
        (AuthoritativeCathedralPoint Trigger, AuthoritativeCathedralPoint Entry)? warp = null;
        foreach (var depth in NativeDungeonFamilies.Hell.Depths) {
            var warlord = AuthoritativeHellQuests.HasWarlord(campaign, depth);
            var generation = AuthoritativeHellGenerator.GenerateCampaign(depth, campaign?.SeedForDepth(depth) ?? Seed,
                AuthoritativeHellEntry.Main, metadata.SetPieces, null, RoutingPolicy, warlord);
            var level = AuthoritativeHellGeometryMaterializer.Materialize((uint)depth, generation, metadata,
                AuthoritativeNativeDungeonStairs.Symbol(depth), RoutingPolicy).Level;
            var main = generation.EntryPosition;
            // Native PlaceStairs: ordinary down stairs arrive at (7,5); the L15 pentagram at (6,5).
            var previous = generation.StairsDown is { } down
                ? new AuthoritativeCathedralPoint(16 + 2 * down.X + (depth == 15 ? 6 : 7), 16 + 2 * down.Y + (warlord ? 7 : 5)) : main;
            var up = Find(level, 82);
            var next = depth == 16 ? up : Find(level, depth == 15 ? (ushort)369 : (ushort)119);
            routes.Add((uint)depth, new(up, next, main, previous));
            var arrivals = new List<AuthoritativeCathedralPoint> { main, previous };
            if (generation.TownWarpStairs is { } origin) {
                warp = (Find(level, 421), new(16 + 2 * origin.X + 6, 16 + 2 * origin.Y + 6));
                arrivals.Add(warp.Value.Entry);
            }
            if (arrivals.Any(p => !level.IsWalkable(p.X, p.Y)))
                throw new InvalidDataException("A native Hell arrival must be walkable.");
            levels.Add(new((uint)depth, level.Width, level.Height) { StableSymbol = level.StableSymbol });
        }
        townWarp = warp ?? throw new InvalidDataException("L13 requires the native Town warp stairs.");
        Levels = levels.AsReadOnly();
        Fingerprint = AuthoritativeCathedralNativeProgression.ComputeFingerprint(new {
            RunId = "native-hell-l13-l16-open-stairs-v1", Seed, Metadata = metadata.Fingerprint, Policy = RoutingPolicy,
            Routes = routes.OrderBy(p => p.Key).Select(p => new { p.Key, p.Value }).ToArray(), TownWarp = new { townWarp.Trigger, townWarp.Entry },
        });
    }

    internal IReadOnlyList<AuthoritativeWarpTarget> CreateWarps(AuthoritativeCathedralLevel1RoutePoints level12, bool multiplayer)
    {
        var warps = AuthoritativeNativeDungeonStairs.Create(NativeDungeonFamilies.Hell, routes, level12);
        // Native CheckTriggers: Hell's multiplayer shortcut needs clvl 17; CreateTown returns at (41,81).
        warps.Add(new(1205, 0, 41, 80, 13, townWarp.Entry.X, townWarp.Entry.Y) {
            StableSymbol = "town_warp_to_hell_depth_13", RequiredCharacterLevel = multiplayer ? 17U : 0U,
            RequiredTownWarp = AuthoritativeTownWarpUnlocks.Hell, FirstEntry = AuthoritativeCatacombsEntry.TownWarpDown,
        });
        warps.Add(new(1206, 13, townWarp.Trigger.X, townWarp.Trigger.Y, 0, 41, 81) {
            StableSymbol = "hell_depth_13_town_warp_up", UnlocksTownWarp = AuthoritativeTownWarpUnlocks.Hell,
        });
        return warps;
    }

    private static AuthoritativeCathedralPoint Find(AuthoritativeLevel level, ushort piece)
    {
        var cells = Enumerable.Range(0, level.NativePieceLayer.Count).Where(i => level.NativePieceLayer[i] == piece).ToArray();
        if (cells.Length != 1) throw new InvalidDataException($"Hell requires exactly one trigger piece {piece}.");
        return new(cells[0] % level.Width, cells[0] / level.Width);
    }
}
