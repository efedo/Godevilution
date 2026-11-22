using Devilution.Domain;

namespace Devilution.Diablo;

/** Detached native L13-L16 result. The shared raw level state owns every pool, tile and light. */
public sealed class AuthoritativeHellPopulationResult
{
    internal AuthoritativeHellPopulationResult(AuthoritativeHellPopulationMetadata metadata,
        AuthoritativeHellGeometry geometry, AuthoritativeNativeInitialPopulationView initial,
        AuthoritativeNativeFullPopulationOutput output, AuthoritativeCathedralPlayerPreparation preparation,
        AuthoritativeNativeFreshLevelView fresh, AuthoritativeCathedralThemeItemPolicy itemPolicy,
        AuthoritativeCatacombsFreshLevelHeroContext hero, uint? retainedElixirRandomState)
    { Metadata = metadata; Geometry = geometry; Initial = initial; Output = output;
        PlayerPreparation = preparation; Fresh = fresh; ItemPolicy = itemPolicy; Hero = hero with { };
        RetainedElixirRandomState = retainedElixirRandomState; }
    public AuthoritativeHellPopulationMetadata Metadata { get; }
    public AuthoritativeCatacombsFreshLevelHeroContext Hero { get; }
    public AuthoritativeHellGeometry Geometry { get; }
    public AuthoritativeCathedralBestiaryResult Bestiary => Initial.Bestiary;
    public AuthoritativeCathedralThemeResult Themes => Initial.Themes;
    public AuthoritativeCathedralPopulationResult Objects => Initial.Population;
    public AuthoritativeCathedralEncounterResult Encounters => Output.Encounters;
    public AuthoritativeCathedralInitialItemResult InitialItems => Output.InitialItems;
    public AuthoritativeCathedralThemeRoomResult ThemeRooms => Output.ThemeRooms;
    public AuthoritativeCathedralThemeRoomState State => Output.ThemeRooms.State;
    public uint FinalRandomState => Output.ThemeRooms.FinalRandomState;
    public AuthoritativeCathedralPlayerPreparation PlayerPreparation { get; }
    internal AuthoritativeNativeInitialPopulationView Initial { get; }
    internal AuthoritativeNativeFullPopulationOutput Output { get; }
    internal AuthoritativeNativeFreshLevelView Fresh { get; }
    internal AuthoritativeCathedralThemeItemPolicy ItemPolicy { get; }
    internal uint? RetainedElixirRandomState { get; }
}

/** Native GetLevelMTypes, InitThemes/HoldThemeRooms, InitGolems/InitObjects, InitMonsters, InitItems, CreateThemeRooms.
 * Ordinary uniques and fixed Diablo quad placements retain native depth/pool gating. */
public static class AuthoritativeHellPopulationGenerator
{
    private const int Cells = 112 * 112;
    public static AuthoritativeHellPopulationResult Generate(AuthoritativeHellPopulationMetadata metadata,
        int depth, uint dungeonSeed, uint storySeed, AuthoritativeCatacombsFreshLevelHeroContext hero,
        AuthoritativeHellEntry entry = AuthoritativeHellEntry.Main, uint? retainedLevelSeed = null,
        IReadOnlySet<int>? initialUniqueItemFlags = null, DiabloGameMode gameMode = DiabloGameMode.SinglePlayer,
        int maximumPlacementAttempts = 1_000_000,
        AuthoritativeHellGenerationPolicy generationPolicy = AuthoritativeHellGenerationPolicy.QuestDisabledOriginalDiabloStairs)
        => GenerateCampaign(metadata, depth, dungeonSeed, storySeed, hero, entry, retainedLevelSeed,
            initialUniqueItemFlags, gameMode, maximumPlacementAttempts, generationPolicy, null);

    internal static AuthoritativeHellPopulationResult GenerateCampaign(AuthoritativeHellPopulationMetadata metadata,
        int depth, uint dungeonSeed, uint storySeed, AuthoritativeCatacombsFreshLevelHeroContext hero,
        AuthoritativeHellEntry entry, uint? retainedLevelSeed, IReadOnlySet<int>? initialUniqueItemFlags,
        DiabloGameMode gameMode, int maximumPlacementAttempts,
        AuthoritativeHellGenerationPolicy generationPolicy, AuthoritativeNativeCampaign? campaign)
    {
        ArgumentNullException.ThrowIfNull(metadata); ArgumentNullException.ThrowIfNull(hero);
        var context = AuthoritativeNativeDungeonFamilyContext.Hell(depth);
        if (gameMode is not (DiabloGameMode.SinglePlayer or DiabloGameMode.Multiplayer)
            || maximumPlacementAttempts <= 0 || !hero.LevelLoading || !hero.LevelChanging
            || hero.MaximumLifeBase <= 0 || hero.MaximumManaBase < 0 || hero.LightRadius is < 2 or > 15
            || hero.IdleFrames is < 1 or > 127)
            throw new InvalidDataException("Fresh Hell requires a valid native class/entry context.");
        var history = initialUniqueItemFlags?.ToHashSet() ?? [];
        if (history.Any(v => v is < 0 or >= AuthoritativeCathedralInitialItemGenerator.PoolCapacity)) throw new InvalidDataException("Invalid unique-item history.");
        var warlord = AuthoritativeHellQuests.HasWarlord(campaign, depth);
        var lachdanan = AuthoritativeHellQuests.HasLachdanan(campaign, depth);
        var betrayerFloor = depth == 15 && campaign?.UsesBetrayer == true;
        var betrayerMultiplayer = betrayerFloor && campaign!.Mode == NativeQuestMode.Multiplayer;
        if (betrayerFloor) generationPolicy = AuthoritativeHellGenerationPolicy.QuestDisabledOriginalDiabloStairs;
        var generation = AuthoritativeHellGenerator.GenerateCampaign(depth, dungeonSeed, entry, metadata.SetPieces,
            retainedLevelSeed, generationPolicy, warlord, betrayerMultiplayer);
        var geometry = AuthoritativeHellGeometryMaterializer.Materialize((uint)depth, generation, metadata, $"hell{depth}", generationPolicy);
        var level = geometry.Level;
        var layout = new AuthoritativeHellPopulationLayout(generation, metadata.SetPieces, warlord, lachdanan) {
            StaffStand = betrayerFloor && !betrayerMultiplayer, BetrayerMultiplayer = betrayerMultiplayer,
        };
        var triggers = geometry.Triggers.Select(t => new AuthoritativeCathedralPopulationPoint(t.X, t.Y)).ToArray();
        var triggerCount = depth == 13 ? 3 : depth == 16 || depth == 15 && generationPolicy == AuthoritativeHellGenerationPolicy.QuestDisabledOriginalDiabloStairs ? 1 : 2;
        if (triggers.Length != triggerCount || triggers.Distinct().Count() != triggers.Length)
            throw new InvalidDataException("Hell requires its exact native stair/warp triggers.");
        // Native CreateLevel Freeupstairs reserves each trigger's 5x5 before theme selection/objects.
        var populated = generation.NativeTileFlags.Select(v => (v & 8) != 0).ToArray();
        foreach (var t in triggers) for (var dy = -2; dy <= 2; dy++) for (var dx = -2; dx <= 2; dx++) {
            if ((uint)(t.X + dx) >= 112 || (uint)(t.Y + dy) >= 112) throw new InvalidDataException("Hell trigger crosses grid.");
            populated[(t.Y + dy) * 112 + t.X + dx] = true;
        }
        var preTheme = new AuthoritativeCathedralPopulationGeometry(level.NativePieceLayer,
            new byte[Cells], generation.NativeTransparency, metadata.EffectivePieceProperties,
            populated, new bool[Cells], new bool[Cells]);
        var bestiary = AuthoritativeCathedralBestiaryGenerator.Generate(new(depth, dungeonSeed,
            metadata.Population.Monsters, context), context, hellQuestType: warlord ? AuthoritativeHellQuests.WarlordType
                : lachdanan ? AuthoritativeHellQuests.LachdananType : null);
        if (depth == 16) bestiary = layout.AddMapTypes(bestiary, metadata.Population.Monsters);
        var themeInput = new AuthoritativeCathedralThemeParameters(depth, preTheme.Pieces,
            preTheme.Transparency, preTheme.PieceProperties, populated, new bool[Cells],
            generation.NextTransparencyValue, [], bestiary.SelectedNativeTypes, bestiary.FinalRandomState,
            maximumPlacementAttempts, context);
        var themes = AuthoritativeCathedralThemeGenerator.GenerateCatacombs(themeInput, context,
            generation.Themes.Select(r => new AuthoritativeCatacombsThemeRoom(r.X, r.Y, r.Width, r.Height, r.Transparency)).ToArray(),
            bestiary.SelectedNativeTypes, bestiary.FinalRandomState).Themes;
        var tile = new AuthoritativeCathedralPopulationPoint(generation.EntryPosition.X, generation.EntryPosition.Y);
        var player = new AuthoritativeCathedralPopulationPlayer(0, depth, true, hero.LevelChanging, tile, hero.PreEntryFuture);
        var held = new AuthoritativeCathedralPopulationGeometry(preTheme.Pieces, preTheme.Special,
            preTheme.Transparency, preTheme.PieceProperties, themes.HeldPopulatedCells, new bool[Cells], new bool[Cells]);
        var rule = metadata.RuleForDepth(depth);
        var parameters = new AuthoritativeCathedralPopulationParameters(depth, dungeonSeed, storySeed, held,
            metadata.Population.Objects, bestiary.PopulationDefinitions, player, rule.TrapPercent,
            new int[] { 0, 0, 0 }, maximumPlacementAttempts, context) { Multiplayer = gameMode == DiabloGameMode.Multiplayer, HellLayout = layout };
        var objects = AuthoritativeCathedralPopulationGenerator.Generate(parameters, context);
        if (warlord || lachdanan || betrayerMultiplayer) bestiary = layout.AddMapTypes(bestiary, metadata.Population.Monsters);
        var initial = new AuthoritativeNativeInitialPopulationView(context, depth, dungeonSeed, storySeed, preTheme,
            parameters.Objects, player, rule.TrapPercent, new int[] { 0, 0, 0 }, maximumPlacementAttempts, bestiary, themes, objects) { HellLayout = layout };
        var light = Enumerable.Repeat((byte)15, Cells).ToArray();
        var preLight = new byte[Cells];
        var records = Enumerable.Range(0, 32).Select(i => new AuthoritativeCathedralEncounterLightState(i,
            new(0, 0), new(0, 0), 0, 0, 0, 0, false, false)).ToArray();
        records[0] = new(0, tile, tile, 0, 0, hero.LightRadius, hero.LightRadius, false, true);
        var allocator = new AuthoritativeCathedralEncounterLightAllocator(Enumerable.Range(0, 32).ToArray(), 1, records, true, false);
        var policy = new AuthoritativeCathedralThemeItemPolicy(depth, gameMode, DiabloDifficulty.Normal,
            false, false, false, false, true, depth);
        var potionRows = metadata.Items.Catalog.Items.Where(r => r.NativeItemIndex is 24 or 25)
            .Select(r => new AuthoritativeCathedralInitialItemDefinition(r.NativeItemIndex, r.ItemType,
                r.CursorGraphic, r.Name, r.Name, r.EquipLocation, r.ItemClass, r.MinimumDamage, r.MaximumDamage,
                r.MinimumArmorClass, r.MaximumArmorClass, r.Flags, r.MiscId, r.SpellId, r.Value, r.Durability,
                r.MinimumStrength, r.MinimumMagic, r.MinimumDexterity, r.AnimationFrameCount, r.AnimationTicksPerFrame)).ToArray();
        var full = new AuthoritativeNativeFullPopulationInputView(context, dungeonSeed,
            new int[Cells], new int[Cells], generation.NativeTileFlags.Select((v, i) => populated[i] ? (byte)(v | 8) : v).ToArray(),
            new byte[Cells], light, preLight, allocator, triggers, metadata.UniqueMonsters.Definitions,
            rule.MonsterDensityDivisor, metadata.ShrineAvailable, metadata.Items.Catalog, policy,
            new(true, hero.LevelLoading, hero.MaximumManaBase, hero.MaximumLifeBase),
            Enumerable.Range(0, AuthoritativeCathedralInitialItemGenerator.PoolCapacity).Select(_ => new AuthoritativeCathedralInitialItemState()).ToArray(),
            Enumerable.Range(0, AuthoritativeCathedralInitialItemGenerator.ActiveCapacity).ToArray(), 0, history,
            Enumerable.Range(0, Cells).Select(_ => new AuthoritativeCathedralInitialItemTile()).ToArray(),
            potionRows, maximumPlacementAttempts, maximumPlacementAttempts, new bool[256]);
        // items.cpp InitItems: multiplayer pregenerates the Elixir before AddInitItems.
        AuthoritativeCavesQuestSpawn? elixir = gameMode == DiabloGameMode.Multiplayer
            && AuthoritativeHellQuests.HasLachdanan(campaign, depth - 1)
            ? new(AuthoritativeHellQuests.GoldenElixir, 0, 0, CavesQuestItemPlacement.RandomArea, Settled: true, PreGenerated: true)
            : null;
        var output = AuthoritativeCathedralFullPopulationGenerator.GenerateAfterInitial(full, initial, null, elixir);
        var animationRandom = new AuthoritativeLegacyRandom(themes.FinalRandomState);
        var frame = animationRandom.GenerateRnd(hero.IdleFrames - 1); var count = animationRandom.GenerateRnd(3);
        var preparation = new AuthoritativeCathedralPlayerPreparation(hero.IdleFrames, frame, count, 4,
            themes.FinalRandomState, animationRandom.State, false);
        var vision = Enumerable.Range(0, 4).Select(i => new AuthoritativeCathedralEncounterLightState(i,
            new(0, 0), new(0, 0), 0, 0, 0, 0, false, false)).ToArray();
        vision[0] = new(0, tile, new(0, 0), 0, 0, hero.LightRadius, 0, false, false);
        var fresh = new AuthoritativeNativeFreshLevelView(context, output.ThemeRooms.State, player, bestiary,
            generation.MegaTiles, triggers, vision, new[] { true, false, false, false }, true,
            hero.LightRadius, hero.LevelChanging, output.ThemeRooms.FinalRandomState,
            AuthoritativeCathedralMonsterPoolInitializer.CreateFresh(dungeonSeed).FinalRandomState);
        uint? retainedElixirRandomState = depth == 15 && gameMode == DiabloGameMode.SinglePlayer
            && AuthoritativeHellQuests.HasLachdanan(campaign, depth - 1)
            ? InitRetainedL15Monsters(parameters, initial, full, geometry, output.ClearedMonsterPool)
            : null;
        return new(metadata, geometry, initial, output, preparation, fresh, policy, hero, retainedElixirRandomState);
    }

    // diablo.cpp LoadGameLevelDungeon: on a retained floor, reseed and run HoldThemeRooms,
    // InitGolems and InitMonsters on the unoccupied map. LoadLevel restores the real actors
    // and objects after this, so only the resulting RNG state is needed.
    private static uint InitRetainedL15Monsters(AuthoritativeCathedralPopulationParameters parameters,
        AuthoritativeNativeInitialPopulationView initial, AuthoritativeNativeFullPopulationInputView full,
        AuthoritativeHellGeometry geometry, AuthoritativeCathedralFreshMonsterPool cleared)
    {
        var reserved = AuthoritativeCathedralPopulationGenerator.ReserveGolems(parameters);
        var slots = cleared.Monsters.ToArray();
        foreach (var golem in reserved.Monsters)
            slots[golem.Slot] = golem;
        var flags = full.InitialTileFlags.Select((value, index) =>
            (byte)(value | (initial.Themes.HeldPopulatedCells[index] ? 8 : 0))).ToArray();
        // monsters.cpp InitMonsters uses only the first trigger on L15. InitL4Triggers
        // appends the pentagram after the up stairs, regardless of their map order.
        var up = geometry.Triggers.Single(trigger => trigger.Kind == AuthoritativeCatacombsTriggerKind.PreviousLevel);
        return AuthoritativeCathedralEncounterGenerator.Generate(new(parameters, reserved,
            full.InitialMonsterTileRefs, flags.Select(value => (value & 2) != 0).ToArray(),
            [new(up.X, up.Y)], [], full.OrderedUniqueDefinitions, full.MonsterDensityDivisor, full.LightAllocator,
            full.MaximumPlacementAttempts, full.InitialVisibleTransparencyRegions, initialMonsterSlots: slots,
            initialTileFlags: flags, composedBestiary: initial.Bestiary)).FinalRandomState;
    }

    internal static AuthoritativeNativeLevelReadyOutput Prepare(AuthoritativeHellPopulationResult fresh,
        AuthoritativeCathedralLevelReadyPlayerContext player)
    {
        ArgumentNullException.ThrowIfNull(fresh); ArgumentNullException.ThrowIfNull(player);
        if (player.LifeCurrentQ6 <= 0 || !player.PriorMissilesEmpty || player.SpellFlags is < 0 or > 255
            || player.Last.X is < 0 or > 255 || player.Last.Y is < 0 or > 255
            || player.Temp.X is < 0 or > 255 || player.Temp.Y is < 0 or > 255)
            throw new InvalidDataException("Hell level-ready requires a living, bounded pre-join player and no retained missiles.");
        var words = fresh.Metadata.AutomapSourceWords;
        var definitions = Enumerable.Range(0, 256).Select(i => i == 0 || i > words.Count
            ? new AuthoritativeCathedralAutomapTileDefinition((byte)i, 0, 0)
            : new AuthoritativeCathedralAutomapTileDefinition((byte)i,
                (AuthoritativeCathedralAutomapTileType)(words[i - 1] & 0xFF),
                (AuthoritativeCathedralAutomapTileFlags)(words[i - 1] >> 8))).ToArray();
        var automap = new AuthoritativeNativeAutomapExploration(definitions, 137, "Hell");
        return AuthoritativeCathedralLevelReadyGenerator.GenerateCore(fresh.Fresh, player, true,
            (coarse, x, y, explorer, result) => automap.Project(coarse, x, y, explorer, result));
    }
}
