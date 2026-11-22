using Devilution.Domain;
using Devilution.Data;

namespace Devilution.Diablo;

/**
 * L5-L8 below a native Cathedral run. Native CreateLevel/InitL2Triggers: each depth's
 * geometry depends only on its seed, so it is generated once at activation for the
 * stair routes; owners are built on first entry from the sampled hero.
 */
internal sealed class AuthoritativeCatacombsNativeDepths
{
    internal const int FirstDepth = NativeDungeonFamilies.CatacombsFirstDepth;
    internal const int LastDepth = NativeDungeonFamilies.CatacombsLastDepth;
    /** The qualified C2 oracle seed, as the Cathedral depths use fixed content seeds. */
    internal const uint DungeonSeed = 2588;
    private static uint TownWarpDownId => NativeDungeonFamilies.Catacombs.TownWarpDownId;
    private static uint TownWarpUpId => NativeDungeonFamilies.Catacombs.TownWarpUpId;
    /** Native InitTownTriggers and CreateTown ENTRY_TWARPUP for tWarpFrom 5. */
    private static readonly AuthoritativeCathedralPoint TownWarpTrigger = new(49, 21);
    private static readonly AuthoritativeCathedralPoint TownWarpArrival = new(49, 22);

    private readonly AuthoritativeCatacombsPopulationMetadata metadata;
    private readonly AuthoritativeCatacombsAutomapMetadata automap;
    private readonly uint storySeed;
    private readonly uint dungeonSeed;
    private readonly AuthoritativeNativeCampaign? campaign;
    private readonly AuthoritativeCatacombsQuestAssets? questAssets;
    private readonly IReadOnlyDictionary<uint, AuthoritativeCathedralLevel1RoutePoints> routes;
    /** L5's piece-558 warp-up trigger and its native ENTRY_TWARPDN view position. */
    private readonly (AuthoritativeCathedralPoint Trigger, AuthoritativeCathedralPoint Entry) townWarp;

    private AuthoritativeCatacombsNativeDepths(AuthoritativeCatacombsPopulationMetadata metadata,
        AuthoritativeCatacombsAutomapMetadata automap, uint storySeed, uint dungeonSeed, IReadOnlyList<AuthoritativeLevel> levels,
        IReadOnlyDictionary<uint, AuthoritativeCathedralLevel1RoutePoints> routes,
        (AuthoritativeCathedralPoint Trigger, AuthoritativeCathedralPoint Entry) townWarp, AuthoritativeNativeCampaign? campaign,
        AuthoritativeCatacombsQuestAssets? questAssets)
    {
        this.metadata = metadata;
        this.automap = automap;
        this.storySeed = storySeed;
        this.dungeonSeed = dungeonSeed;
        this.campaign = campaign;
        this.questAssets = questAssets;
        this.routes = routes;
        this.townWarp = townWarp;
        Levels = levels;
        Fingerprint = AuthoritativeCathedralNativeProgression.ComputeFingerprint(new {
            RunId = "native-catacombs-l5-l8-v1", Seed = dungeonSeed, StorySeed = storySeed,
            Metadata = metadata.Fingerprint, Automap = automap.Fingerprint,
            Routes = routes.OrderBy(entry => entry.Key).Select(entry => new { entry.Key, entry.Value }).ToArray(),
        });
        if (questAssets is not null)
            Fingerprint = AuthoritativeCathedralNativeProgression.ComputeFingerprint(new { Fingerprint, QuestAssets = questAssets.Fingerprint });
    }

    internal IReadOnlyList<AuthoritativeLevel> Levels { get; }
    internal string Fingerprint { get; }
    internal AuthoritativeCathedralPoint? ChamberEntrance { get; private init; }
    internal AuthoritativeCathedralLevel1RoutePoints LastRoutes => routes[(uint)LastDepth];
    internal static bool Owns(uint levelId) => NativeDungeonFamilies.Catacombs.Contains(levelId);

    internal static AuthoritativeCatacombsNativeDepths Create(AuthoritativeCatacombsPopulationMetadata metadata,
        AuthoritativeCatacombsAutomapMetadata automap, uint storySeed, AuthoritativeNativeCampaign? campaign = null,
        AuthoritativeCatacombsQuestAssets? questAssets = null)
    {
        ArgumentNullException.ThrowIfNull(metadata);
        ArgumentNullException.ThrowIfNull(automap);
        if (questAssets is not null) {
            ArgumentNullException.ThrowIfNull(campaign);
            storySeed = campaign.SeedForDepth(16);
        }
        // The existing journey launcher may select another native C2 seed; ordinary
        // launches and all existing saves keep 2588 and the same fingerprint bytes.
        var selected = campaign is null ? Environment.GetEnvironmentVariable("GODEVILUTION_NATIVE_CATACOMBS_SEED") : null;
        var dungeonSeed = DungeonSeed;
        if (selected is not null && !uint.TryParse(selected, System.Globalization.NumberStyles.None,
                System.Globalization.CultureInfo.InvariantCulture, out dungeonSeed))
            throw new InvalidDataException("The explicit native Catacombs seed must be a uint32.");
        var levels = new List<AuthoritativeLevel>();
        var routes = new Dictionary<uint, AuthoritativeCathedralLevel1RoutePoints>();
        (AuthoritativeCathedralPoint Trigger, AuthoritativeCathedralPoint Entry)? townWarp = null;
        AuthoritativeCathedralPoint? chamberEntrance = null;
        for (var depth = FirstDepth; depth <= LastDepth; depth++) {
            var generation = AuthoritativeCatacombsGenerator.Generate(depth, campaign?.SeedForDepth(depth) ?? dungeonSeed,
                AuthoritativeCatacombsEntry.Main, null, questAssets?.ForDepth(depth, campaign!));
            chamberEntrance ??= generation.ChamberEntrance;
            var materialized = AuthoritativeCatacombsGeometryMaterializer.Materialize((uint)depth, generation,
                metadata.Geometry.Pieces, metadata.EffectivePieceProperties, Symbol(depth));
            var level = materialized.Level;
            // Native entry formulas (DRLG_L2 ENTRY_MAIN / ENTRY_PREV) from the coarse stair anchors.
            var up = generation.StairsUp;
            var down = generation.StairsDown;
            var main = new AuthoritativeCathedralPoint(16 + 2 * up.X + 5, 16 + 2 * up.Y + 4);
            var previous = new AuthoritativeCathedralPoint(16 + 2 * down.X + 4, 16 + 2 * down.Y + 6);
            if (main != generation.EntryPosition)
                throw new InvalidDataException("Catacombs main entry does not match its generated stair anchor.");
            var points = new AuthoritativeCathedralLevel1RoutePoints(
                FindTrigger(materialized, AuthoritativeCatacombsTriggerKind.PreviousLevel),
                FindTrigger(materialized, AuthoritativeCatacombsTriggerKind.NextLevel), main, previous);
            var entries = new List<AuthoritativeCathedralPoint> { points.MainEntry, points.PreviousEntry };
            if (generation.TownWarpStairs is { } warp) {
                // Entry does not change the layout; DRLG_L2 derives ENTRY_TWARPDN from the WARPSTAIRS anchor.
                townWarp = (FindTrigger(materialized, AuthoritativeCatacombsTriggerKind.TownWarpUp), new(16 + 2 * warp.X + 5, 16 + 2 * warp.Y + 4));
                entries.Add(townWarp.Value.Entry);
            }
            foreach (var point in entries)
                if (!level.ContainsPosition(point.X, point.Y) || !level.IsWalkable(point.X, point.Y))
                    throw new InvalidDataException($"Catacombs L{depth} entry ({point.X},{point.Y}) is not walkable.");
            // Like the unvisited Cathedral depths, the world holds a plain level until first entry.
            levels.Add(new AuthoritativeLevel((uint)depth, level.Width, level.Height) { StableSymbol = level.StableSymbol });
            routes.Add((uint)depth, points);
        }
        return new(metadata, automap, storySeed, dungeonSeed, levels, routes,
            townWarp ?? throw new InvalidDataException("Native L5 requires its Town warp stair."), campaign, questAssets) {
                ChamberEntrance = chamberEntrance,
            };
    }

    /**
     * The native staircase L4<->L5<->...<->L8. Multiplayer adds the always-open Town warp
     * (clvl 8 gate) and L5's warp-up; the single-player unlock is not modelled yet.
     */
    /**
     * Stairs L4-L8 plus the Catacombs Town warp pair. The Town warp exists while the Town
     * opens it (multiplayer always, single-player once L5's warp-up was taken); native
     * multiplayer alone gates it at clvl 8.
     */
    internal IReadOnlyList<AuthoritativeWarpTarget> CreateWarps(AuthoritativeCathedralLevel1RoutePoints level4,
        bool multiplayer = false)
    {
        var warps = AuthoritativeNativeDungeonStairs.Create(NativeDungeonFamilies.Catacombs, routes, level4);
        warps.Add(new(TownWarpDownId, 0, TownWarpTrigger.X, TownWarpTrigger.Y, FirstDepth, townWarp.Entry.X, townWarp.Entry.Y) {
            StableSymbol = $"town_warp_to_{Symbol(FirstDepth)}", RequiredCharacterLevel = multiplayer ? 8U : 0U,
            FirstEntry = AuthoritativeCatacombsEntry.TownWarpDown, RequiredTownWarp = AuthoritativeTownWarpUnlocks.Catacombs,
        });
        warps.Add(new(TownWarpUpId, FirstDepth, townWarp.Trigger.X, townWarp.Trigger.Y, 0, TownWarpArrival.X, TownWarpArrival.Y) {
            StableSymbol = $"{Symbol(FirstDepth)}_town_warp_up", UnlocksTownWarp = AuthoritativeTownWarpUnlocks.Catacombs,
        });
        return warps;
    }

    /** Native LoadGameLevel for a first entry: the fresh floor, its ready phase and owners. */
    internal AuthoritativeCatacombsNativePopulationBuild Build(DiabloNativeFloorEntry entry,
        AuthoritativeCathedralNativeCharacterStart characterStart, AuthoritativeCathedralMonsterRuntimeCatalog runtime,
        AuthoritativePlayerClassCatalog classes, AuthoritativeMonsterTypeCatalog monsterTypes,
        AuthoritativeItemCatalog items, AuthoritativeSpellCatalog spells,
        IReadOnlyCollection<AuthoritativeItemState> storeItems, AuthoritativeCathedralNativeItemSidecars itemSidecars,
        DiabloGameMode gameMode = DiabloGameMode.SinglePlayer)
    {
        if (!Owns(entry.LevelId) || entry.CurrentLifeQ6 is not { } life)
            throw new InvalidDataException("A Catacombs first entry requires its depth and sampled life.");
        var depth = (int)entry.LevelId;
        var hero = new AuthoritativeCatacombsFreshLevelHeroContext(entry.Hero.MaximumLifeBase, entry.Hero.MaximumManaBase,
            entry.Hero.LightRadius, entry.Hero.IdleFrames, entry.Hero.PreEntryFuture, entry.Hero.LevelChanging,
            entry.Hero.LevelLoading);
        var request = AuthoritativeCatacombsFreshLevelGenerator.CreateRequest(metadata, depth,
            campaign?.SeedForDepth(depth) ?? dungeonSeed, storySeed,
            entry.DungeonEntry ?? AuthoritativeCatacombsEntry.Main, hero, Symbol(depth),
            initialUniqueItemFlags: entry.InitialUniqueItemFlags.ToHashSet(), gameMode: gameMode);
        var fresh = AuthoritativeCatacombsFreshLevelGenerator.Generate(request, questAssets?.ForDepth(depth, campaign!));
        var ready = AuthoritativeCatacombsLevelReadyGenerator.Generate(new(fresh,
            new(0, false, false, false, life, new(0, 0), new(0, 0), true), automap, portalsAbsent: true));
        return AuthoritativeCatacombsNativePopulationBuilder.Build(ready, entry.LevelId, characterStart, runtime,
            classes, monsterTypes, items, spells, [], storeItems, itemSidecars);
    }

    internal static string Symbol(int depth) => AuthoritativeNativeDungeonStairs.Symbol(depth);

    private static AuthoritativeCathedralPoint FindTrigger(AuthoritativeCatacombsGeometry geometry, AuthoritativeCatacombsTriggerKind kind)
    {
        var matches = geometry.Triggers.Where(trigger => trigger.Kind == kind).ToArray();
        if (matches.Length != 1)
            throw new InvalidDataException($"Native Catacombs requires exactly one {kind} trigger, found {matches.Length}.");
        return new(matches[0].X, matches[0].Y);
    }
}
