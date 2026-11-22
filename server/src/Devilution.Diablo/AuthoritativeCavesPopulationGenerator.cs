namespace Devilution.Diablo;

/** Detached native L9-L12 result. The shared raw level state owns every pool, tile and light. */
public sealed class AuthoritativeCavesPopulationResult
{
    internal AuthoritativeCavesPopulationResult(AuthoritativeCavesPopulationMetadata metadata,
        AuthoritativeCavesGeometry geometry, AuthoritativeNativeInitialPopulationView initial,
        AuthoritativeNativeFullPopulationOutput output, AuthoritativeCathedralPlayerPreparation preparation,
        AuthoritativeNativeFreshLevelView fresh, AuthoritativeCathedralThemeItemPolicy itemPolicy,
        AuthoritativeCatacombsFreshLevelHeroContext hero)
    { Metadata = metadata; Geometry = geometry; Initial = initial; Output = output;
        PlayerPreparation = preparation; Fresh = fresh; ItemPolicy = itemPolicy; Hero = hero with { }; }
    public AuthoritativeCavesPopulationMetadata Metadata { get; }
    public AuthoritativeCatacombsFreshLevelHeroContext Hero { get; }
    public AuthoritativeCavesGeometry Geometry { get; }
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
}

/** Native GetLevelMTypes, InitThemes/HoldThemeRooms, InitGolems/InitObjects, InitMonsters, InitItems, CreateThemeRooms.
 * The Caves campaign supplies the Anvil and Mushroom branches. */
public static class AuthoritativeCavesPopulationGenerator
{
    private const int Cells = 112 * 112;
    public static AuthoritativeCavesPopulationResult Generate(AuthoritativeCavesPopulationMetadata metadata,
        int depth, uint dungeonSeed, uint storySeed, AuthoritativeCatacombsFreshLevelHeroContext hero,
        AuthoritativeCavesEntry entry = AuthoritativeCavesEntry.Main, uint? retainedLevelSeed = null,
        IReadOnlySet<int>? initialUniqueItemFlags = null, DiabloGameMode gameMode = DiabloGameMode.SinglePlayer,
        int maximumPlacementAttempts = 1_000_000)
        => Generate(metadata, depth, dungeonSeed, storySeed, hero, entry, retainedLevelSeed,
            initialUniqueItemFlags, gameMode, maximumPlacementAttempts, quests: null);

    internal static AuthoritativeCavesPopulationResult Generate(AuthoritativeCavesPopulationMetadata metadata,
        int depth, uint dungeonSeed, uint storySeed, AuthoritativeCatacombsFreshLevelHeroContext hero,
        AuthoritativeCavesEntry entry, uint? retainedLevelSeed, IReadOnlySet<int>? initialUniqueItemFlags,
        DiabloGameMode gameMode, int maximumPlacementAttempts, AuthoritativeCavesQuests? quests)
    {
        ArgumentNullException.ThrowIfNull(metadata); ArgumentNullException.ThrowIfNull(hero);
        var context = AuthoritativeNativeDungeonFamilyContext.Caves(depth);
        if (gameMode is not (DiabloGameMode.SinglePlayer or DiabloGameMode.Multiplayer)
            || maximumPlacementAttempts <= 0 || !hero.LevelLoading || !hero.LevelChanging
            || hero.MaximumLifeBase <= 0 || hero.MaximumManaBase < 0 || hero.LightRadius is < 2 or > 15
            || hero.IdleFrames is < 1 or > 127)
            throw new InvalidDataException("Fresh Caves requires a valid native class/entry context.");
        var history = initialUniqueItemFlags?.ToHashSet() ?? [];
        if (history.Any(v => v is < 0 or >= AuthoritativeCathedralInitialItemGenerator.PoolCapacity)) throw new InvalidDataException("Invalid unique-item history.");
        var generation = AuthoritativeCavesQuests.Generate(depth, dungeonSeed, entry, retainedLevelSeed, quests);
        var geometry = AuthoritativeCavesGeometryMaterializer.Materialize((uint)depth, generation, metadata, $"caves{depth}");
        var level = geometry.Level;
        var triggers = geometry.Triggers.Select(t => new AuthoritativeCathedralPopulationPoint(t.X, t.Y)).ToArray();
        if (triggers.Length != (depth == 9 ? 3 : 2) || triggers.Distinct().Count() != triggers.Length)
            throw new InvalidDataException("Caves requires its exact native stair/warp triggers.");
        // Native CreateLevel Freeupstairs reserves each trigger's 5x5 before theme selection/objects.
        var populated = generation.NativeTileFlags.Select(flags => (flags & 8) != 0).ToArray();
        foreach (var t in triggers) for (var dy = -2; dy <= 2; dy++) for (var dx = -2; dx <= 2; dx++) {
            if ((uint)(t.X + dx) >= 112 || (uint)(t.Y + dy) >= 112) throw new InvalidDataException("Caves trigger crosses grid.");
            populated[(t.Y + dy) * 112 + t.X + dx] = true;
        }
        var preTheme = new AuthoritativeCathedralPopulationGeometry(level.NativePieceLayer,
            new byte[Cells], generation.NativeTransparency, metadata.EffectivePieceProperties,
            populated, new bool[Cells], new bool[Cells]);
        var bestiary = AuthoritativeCathedralBestiaryGenerator.Generate(new(depth, dungeonSeed,
            metadata.Population.Monsters, context), context);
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
            metadata.StoryMessages, maximumPlacementAttempts, context) {
            Multiplayer = gameMode == DiabloGameMode.Multiplayer,
            MushroomPatch = depth == 9 && quests?.HasMushroom == true,
            MultiplayerQuests = quests?.MultiplayerQuests == true,
        };
        var objects = AuthoritativeCathedralPopulationGenerator.Generate(parameters, context);
        var initial = new AuthoritativeNativeInitialPopulationView(context, depth, dungeonSeed, storySeed, preTheme,
            parameters.Objects, player, rule.TrapPercent, metadata.StoryMessages, maximumPlacementAttempts, bestiary, themes, objects);
        var light = Enumerable.Repeat((byte)15, Cells).ToArray();
        var preLight = new byte[Cells];
        // level_l3.cpp PlaceCaveLights: lava uses direct static lighting, not indexed light slots or RNG.
        for (var cell = 0; cell < Cells; cell++) {
            var p = preTheme.Pieces[cell];
            if (p is >= 55 and <= 146 or >= 153 and <= 160 or 149 or 151)
                AuthoritativeCathedralThemeStaticLighting.Apply(light, preLight, new(cell % 112, cell / 112), 7, false);
        }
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
            new int[Cells], new int[Cells], populated.Select(v => v ? (byte)8 : (byte)0).ToArray(),
            new byte[Cells], light, preLight, allocator, triggers, metadata.UniqueMonsters.Definitions,
            rule.MonsterDensityDivisor, metadata.ShrineAvailable, metadata.Items.Catalog, policy,
            new(true, hero.LevelLoading, hero.MaximumManaBase, hero.MaximumLifeBase),
            Enumerable.Range(0, AuthoritativeCathedralInitialItemGenerator.PoolCapacity).Select(_ => new AuthoritativeCathedralInitialItemState()).ToArray(),
            Enumerable.Range(0, AuthoritativeCathedralInitialItemGenerator.ActiveCapacity).ToArray(), 0, history,
            Enumerable.Range(0, Cells).Select(_ => new AuthoritativeCathedralInitialItemTile()).ToArray(),
            potionRows, maximumPlacementAttempts, maximumPlacementAttempts, new bool[256]);
        // items.cpp InitItems: Anvil is fixed; multiplayer spawns the Tome before AddInitItems.
        var site = generation.SetPiece;
        AuthoritativeCavesQuestSpawn? questItem = generation.AnvilAvailable
            ? new(AuthoritativeCavesQuests.AnvilItem, 27 + 2 * site.X, 27 + 2 * site.Y,
                CavesQuestItemPlacement.Exact, Settled: true, PreGenerated: true)
            : depth == 9 && gameMode == DiabloGameMode.Multiplayer && quests?.HasMushroom == true
                ? new(AuthoritativeCavesQuests.FungalTome, 0, 0, CavesQuestItemPlacement.RandomArea,
                    Settled: true, PreGenerated: true)
                : null;
        var output = AuthoritativeCathedralFullPopulationGenerator.GenerateAfterInitial(full, initial, cavesQuestItem: questItem);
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
        return new(metadata, geometry, initial, output, preparation, fresh, policy, hero);
    }

    internal static AuthoritativeNativeLevelReadyOutput Prepare(AuthoritativeCavesPopulationResult fresh,
        AuthoritativeCathedralLevelReadyPlayerContext player)
    {
        ArgumentNullException.ThrowIfNull(fresh); ArgumentNullException.ThrowIfNull(player);
        if (player.LifeCurrentQ6 <= 0 || !player.PriorMissilesEmpty || player.SpellFlags is < 0 or > 255
            || player.Last.X is < 0 or > 255 || player.Last.Y is < 0 or > 255
            || player.Temp.X is < 0 or > 255 || player.Temp.Y is < 0 or > 255)
            throw new InvalidDataException("Caves level-ready requires a living, bounded pre-join player and no retained missiles.");
        var words = fresh.Metadata.AutomapSourceWords;
        var definitions = Enumerable.Range(0, 256).Select(i => i == 0 || i > words.Count
            ? new AuthoritativeCathedralAutomapTileDefinition((byte)i, 0, 0)
            : new AuthoritativeCathedralAutomapTileDefinition((byte)i,
                (AuthoritativeCathedralAutomapTileType)(words[i - 1] & 0xFF),
                (AuthoritativeCathedralAutomapTileFlags)(words[i - 1] >> 8))).ToArray();
        var automap = new AuthoritativeNativeAutomapExploration(definitions, 156, "Caves");
        return AuthoritativeCathedralLevelReadyGenerator.GenerateCore(fresh.Fresh, player, true,
            (coarse, x, y, explorer, result) => automap.Project(coarse, x, y, explorer, result));
    }
}
