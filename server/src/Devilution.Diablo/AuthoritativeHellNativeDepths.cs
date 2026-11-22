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
    internal AuthoritativeCathedralPoint? BetrayerEntrance { get; }
    private readonly bool hasBetrayer;

    internal AuthoritativeHellNativeDepths(AuthoritativeHellPopulationMetadata metadata, uint seed = DungeonSeed, AuthoritativeNativeCampaign? campaign = null)
    {
        Seed = seed;
        hasBetrayer = campaign?.UsesBetrayer == true;
        var levels = new List<AuthoritativeLevel>();
        (AuthoritativeCathedralPoint Trigger, AuthoritativeCathedralPoint Entry)? warp = null;
        foreach (var depth in NativeDungeonFamilies.Hell.Depths) {
            var warlord = AuthoritativeHellQuests.HasWarlord(campaign, depth);
            var betrayerFloor = hasBetrayer && depth == 15;
            var multiplayerQuests = betrayerFloor && campaign!.Mode == NativeQuestMode.Multiplayer;
            var generation = AuthoritativeHellGenerator.GenerateCampaign(depth, campaign?.SeedForDepth(depth) ?? Seed,
                AuthoritativeHellEntry.Main, metadata.SetPieces, null,
                betrayerFloor ? AuthoritativeHellGenerationPolicy.QuestDisabledOriginalDiabloStairs : RoutingPolicy,
                warlord, multiplayerQuests);
            var level = AuthoritativeHellGeometryMaterializer.Materialize((uint)depth, generation, metadata,
                AuthoritativeNativeDungeonStairs.Symbol(depth), RoutingPolicy).Level;
            var main = generation.EntryPosition;
            // Native PlaceStairs: ordinary down stairs arrive at (7,5); the L15 pentagram at (6,5).
            var previous = generation.StairsDown is { } down
                ? new AuthoritativeCathedralPoint(16 + 2 * down.X + (depth == 15 ? 6 : 7), 16 + 2 * down.Y + (warlord ? 7 : 5)) : main;
            var up = Find(level, 82);
            var downLevel = betrayerFloor
                ? AuthoritativeHellGeometryMaterializer.OpenPentagram((uint)depth, generation, metadata, level.StableSymbol)
                : level;
            var next = depth == 16 ? up : Find(downLevel, depth == 15 ? (ushort)369 : (ushort)119);
            if (betrayerFloor && !multiplayerQuests) {
                var gate = generation.StairsDown!.Value;
                // level_l4.cpp GenerateLevel: L4PENTA's 98 is the north tile, one mega tile in.
                BetrayerEntrance = new(18 + 2 * gate.X, 18 + 2 * gate.Y);
            }
            // PlaceStairs sets view origins before L4 Substitution. A substituted floor can be solid
            // at the view origin; Player::syncInitialPosition finds the landing after the level loads.
            routes.Add((uint)depth, new(up, next, main, previous));
            (AuthoritativeCathedralPoint Trigger, AuthoritativeCathedralPoint Entry)? fromTown = null;
            if (generation.TownWarpStairs is { } origin)
                warp = fromTown = (Find(level, 421), new(16 + 2 * origin.X + 6, 16 + 2 * origin.Y + 6));

            if (generation.StairsDown is not null)
                RequireArrival(downLevel, previous, AuthoritativeHellEntry.Previous);
            RequireArrival(level, main, AuthoritativeHellEntry.Main);
            if (fromTown is { } town)
                RequireArrival(level, town.Entry, AuthoritativeHellEntry.TownWarpDown);
            levels.Add(new((uint)depth, level.Width, level.Height) { StableSymbol = level.StableSymbol });

            void RequireArrival(AuthoritativeLevel map, AuthoritativeCathedralPoint view, AuthoritativeHellEntry entry)
            {
                if (AuthoritativeNativeDungeonStairs.FindArrival(view.X, view.Y, map.IsWalkable, AllowsCrawl) is null)
                    throw new InvalidDataException($"Native Hell L{depth} {entry} view ({view.X},{view.Y}) has no walkable landing.");
            }

            bool AllowsCrawl(int x, int y)
            {
                var cell = new AuthoritativeCathedralPoint(x, y);
                return cell != up && cell != next && cell != fromTown?.Trigger;
            }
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
        if (hasBetrayer) {
            var slot = warps.FindIndex(warp => warp.SourceLevelId == 15 && warp.TargetLevelId == 16);
            var gate = warps[slot];
            warps[slot] = new(gate.WarpId, gate.SourceLevelId, gate.TriggerX, gate.TriggerY,
                gate.TargetLevelId, gate.TargetX, gate.TargetY, AuthoritativeBetrayer.QuestId, requiredQuestCompleted: true) {
                StableSymbol = gate.StableSymbol,
            };
        }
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
