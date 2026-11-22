using Devilution.Data;
using Devilution.Domain;
using Devilution.Engine;
using Devilution.Server.Gameplay;
using Devilution.Server.Host;
using Devilution.Server.Protocol;
using Devilution.Server.Stores;
using Devilution.Tests;
using Godevilution.Tools.Setup;
using Xunit;

namespace Devilution.Diablo.Tests;

public sealed class NativeCampaignCavesTests
{
    private static readonly string Repository = CavesMetadataTestFixture.RepositoryRoot();
    private static readonly TsvTable Speech = TsvTable.Parse(AuthoritativeCathedralQuestPieces.SpeechTable,
        "gharbad_ticks\tsnotspill_ticks\n3\t4\n");
    private static readonly ContentPack QuestPack = AuthoritativeCathedralQuestPieces.CreatePack(ReadQuestAsset, Speech, includeCaves: true);

    [Fact]
    public void PublishedFootprintsActivateTheFullCampaignRuleset()
    {
        const uint seed = 0;
        using var profile = new NativeCampaignCatacombsTests.FloorAssetFixture();
        var ordinary = FullCampaignProfile(profile, seed);
        var footprints = ordinary.Packs.SelectMany(pack => pack.Tables).Single(table =>
            Path.GetFileName(table.SourcePath) == "native-rogue-l1-inventory.tsv");
        Assert.Contains(footprints.Rows, row => row.RequiredInt32("native_item_index") == 31);
        Assert.DoesNotContain(footprints.Rows, row => row.RequiredInt32("native_item_index") == 32);

        const AuthoritativeQuestMode mode = AuthoritativeQuestMode.Full;
        var questRoot = Path.Combine(profile.ProfileDirectory, AuthoritativeCathedralQuestPieces.SidecarDirectory);
        var manifest = BuiltInAuthoritativeGameHostAdapters.LoadCampaignContent(ordinary, questRoot, mode, null);
        Assert.NotNull(manifest);
        var adapters = BuiltInAuthoritativeGameHostAdapters.Create(DiabloAuthoritativeGameHostAdapterFactory.CathedralNativeAllClassTownId);
        var start = new AuthoritativePlayerStartConfiguration(null, null, null) {
            QuestMode = mode, RandomSeed = seed, StartingLevelId = 0,
        };
        var runtime = new GameplayRulesetRuntime<IAuthoritativeGameHostAdapter>(manifest, adapters.CreateBuiltInModules(),
            new DelegateAuthoritativeClock(() => 0), (content, registry) => adapters.Activate(registry, content, start));
        var adapter = runtime.Active.Target;
        adapter.InitializeParticipant("full-campaign", new(0) { EntityId = 1 });
        var snapshot = adapter.CreateSnapshot("full-campaign", 1, 0);
        Assert.Equal(0U, Assert.Single(snapshot.Players).LevelId);
        var availableQuests = snapshot.Quests.Where(row => !row.Unavailable).Select(row => row.QuestId).ToArray();
        foreach (var quest in new uint[] { 3001, 3002, 3003, 3004, 3005, 3006, 3011, 3012, 3013, 3014, 3015, 3016 })
            Assert.Contains(quest, availableQuests);
        foreach (var setLevel in NativeSetLevelRule.All)
            Assert.Contains(snapshot.LevelGeometry, level => level.LevelId == setLevel.LevelId && level.NativeSetLevel is not null);
        var hell = snapshot.LevelGeometry.Single(level => level.LevelId == 15);
        Assert.Equal(2, hell.WarpTriggers.Count(warp => !warp.Available && warp.RequiredQuestId == AuthoritativeBetrayer.QuestId));
        AuthoritativeSnapshotValidator.Validate(snapshot);

        var campaign = new DiabloContentBootstrap(DiabloSimulationFactory.Instance, AuthoritativeQuestPoolSelectionOrder.LegacyQuestIdSortedV1,
            enableCaves: true, enableHell: true).ActivateNativeTownClass(ComposedContent.Compose(manifest),
                0, seed, DiabloGameMode.SinglePlayer, NativeQuestMode.Full);
        var hero = campaign.PlayerLoadouts.CreateTemplate("diablo-activation", 0, null, null, null, startingLevelId: 0).CreatePlayer();
        hero.EntityId = 1;
        NativeCampaignDiabloTests.MaterializeFinalFloor(campaign.Simulation, hero);
        var world = campaign.Simulation.WorldState;
        Assert.Single(world.CombatTargets.Values, world.IsNativeDiablo);
        var seals = campaign.Simulation.CapturePresentationSnapshot(hero, 0).Objects.Where(value => value.QuestId == 3006);
        Assert.Equal(4, seals.Count(value => value.NativeObjectId == AuthoritativeDiabloQuads.SkullSwitch));
    }

    internal static ContentManifest FullCampaignProfile(NativeCampaignCatacombsTests.FloorAssetFixture profile,
        uint seed, bool betrayer = true)
    {
        NativeCampaignSetLevelsTests.WriteSetLevelAssets(profile.ProfileDirectory, includeBetrayer: betrayer);
        var hellSpeech = TsvTable.Parse(NativeCampaignContent.HellSpeechTable, "warlord_ticks\tlachdanan_ticks\n3\t4\n");
        NativeSetupBuilder.WriteCathedralQuestPack(profile.ProfileDirectory, ReadQuestAsset, Speech, includeCaves: true, hellSpeech);
        var source = HellRoutingTestFixture.Content.Manifest;
        var packs = source.Packs.Select(pack =>
            pack.Id == AuthoritativeHellPopulationMetadata.ProfileSidecarPackId
                ? HellMetadataTestFixture.QuestRoutingMetadata.ToProfileSidecar()
                : WithQuestFootprints(pack, (AuthoritativeHellQuests.VeilOfSteel, 2, 2),
                    (AuthoritativeHellQuests.GoldenElixir, 1, 1), (AuthoritativeBetrayer.StaffIndex, 2, 3)));
        return profile.Bind(new(source.Id, source.Version, packs), qualifyGameSeed: seed).Manifest;
    }

    [Fact]
    public void AnvilCampaignMatchesTheNativeFixtureOnBothEntries()
    {
        const uint seed = 879635115;
        var old = AuthoritativeCathedralQuestPieces.CreatePack(ReadQuestAsset, Speech);
        var stripped = NativeCampaignContent.WithoutCavesQuests(QuestPack);
        Assert.Equal(new ContentManifest(old.Id, old.Version, [old]).Sha256,
            new ContentManifest(stripped.Id, stripped.Version, [stripped]).Sha256);
        var content = ComposedContent.Compose(new(QuestPack.Id, QuestPack.Version, [QuestPack]));
        var selected = new AuthoritativeNativeCampaign(0, NativeQuestMode.Full, DiabloGameMode.SinglePlayer);
        var caves = AuthoritativeCavesQuests.Load(content, selected);
        Assert.NotNull(caves);
        Assert.True(caves.HasAnvil);
        var main = AuthoritativeCavesQuests.Generate(10, seed, AuthoritativeCavesEntry.Main, null, caves);
        var previous = AuthoritativeCavesQuests.Generate(10, seed, AuthoritativeCavesEntry.Previous, null, caves);
        var expected = ReadQuestAsset("diablo/10-879635115.dun");
        Assert.Equal(Enumerable.Range(0, 1600).Select(i => BitConverter.ToUInt16(expected, 4 + 2 * i)), main.MegaTiles);
        Assert.Equal(main.MegaTiles, previous.MegaTiles);
        Assert.Equal(main.FinalRandomState, previous.FinalRandomState);
        Assert.Equal(121, main.ProtectedMegaTiles.Count(value => value));
        var ordinary = AuthoritativeCavesQuests.Generate(10, seed, AuthoritativeCavesEntry.Main, null, null);
        Assert.False(ordinary.AnvilAvailable);
        Assert.NotEqual(ordinary.FinalRandomState, main.FinalRandomState);
    }

    [Fact]
    public void InitItemsDropsTheAnvilAfterTheNativeDiscardAndArmorDraw()
    {
        var fresh = Generate(10, 879635115, DiabloGameMode.SinglePlayer);
        var pool = fresh.InitialItems;
        var item = pool.Items[pool.ActiveItemIds[0]];
        // items.cpp InitItems discards once, then SpawnQuestItem draws AC and the item seed.
        uint seed = fresh.Encounters.FinalRandomState;
        for (var draw = 0; draw < 3; draw++)
            seed = unchecked(seed * 0x015A4E35 + 1);
        Assert.Equal(unchecked((uint)Math.Abs((int)seed)), item.Seed);
        Assert.Equal(16, item.ItemIndex);
        Assert.Equal(0x8000, item.CreateInfo);
        Assert.False(item.AnimFlag);
        var site = fresh.Geometry.GenerationResult.SetPiece;
        Assert.Equal((27 + site.X * 2, 27 + site.Y * 2), (item.PositionX, item.PositionY));
    }

    [Theory]
    [InlineData(NativeQuestMode.Full)]
    [InlineData(NativeQuestMode.Pooled)]
    public void MultiplayerPlacesThePatchAndPreGeneratedTomeBeforeThePotions(NativeQuestMode questMode)
    {
        var result = Generate(9, 262005438, DiabloGameMode.Multiplayer, questMode);
        Assert.Equal(questMode != NativeQuestMode.Full, result.Objects.Objects.Any(value => value.Type == 96));
        var patch = Assert.Single(result.Objects.Objects, value => value.Type == 94);
        int Slot(int x, int y) => result.Objects.TileObjectRefs[y * 112 + x];
        var x = patch.Position.X;
        var y = patch.Position.Y;
        Assert.Equal(patch.Slot + 1, Slot(x, y));
        Assert.Equal(-(patch.Slot + 1), Slot(x - 1, y));
        Assert.Equal(-(patch.Slot + 1), Slot(x, y - 1));
        Assert.Equal(-(patch.Slot + 1), Slot(x - 1, y - 1));
        var initial = result.InitialItems;
        var item = initial.Items[initial.ActiveItemIds[0]];
        Assert.Equal(19, item.ItemIndex);
        Assert.Equal(0x8000, item.CreateInfo);
    }

    private static AuthoritativeCavesPopulationResult Generate(int depth, uint seed, DiabloGameMode mode,
        NativeQuestMode questMode = NativeQuestMode.Full)
    {
        var campaign = Enumerable.Range(0, 8)
            .Select(value => new AuthoritativeNativeCampaign((uint)value, questMode, mode))
            .First(value => value.IsSelected(AuthoritativeCavesQuests.Mushroom));
        var content = ComposedContent.Compose(new(QuestPack.Id, QuestPack.Version, [QuestPack]));
        return AuthoritativeCavesPopulationGenerator.Generate(AuthoritativeCavesPopulationTests.Metadata, depth,
            seed, 0x13579BDF, new(11776, 1664, 10, 10, new(30, 31), true), AuthoritativeCavesEntry.Main,
            null, null, mode, 1_000_000, AuthoritativeCavesQuests.Load(content, campaign));
    }

    [Fact]
    [Trait("Category", "Slow")]
    public void BrainOffTheMushroomFloorAndBothRewardsSurviveColdRestarts()
    {
        var active = Activate(0, NativeQuestMode.Full);
        var sim = active.Simulation;
        var world = sim.WorldState;
        var fixture = NativeTestParticipant.Parse(File.ReadAllText(Path.Combine(Repository, "tools/native-test-heroes/warrior-l12.json")));
        var template = active.PlayerLoadouts.CreateTemplate("quest-caves", 0, null, null, null,
            startingLevelId: 0, startingPositionX: 24, startingPositionY: 31, testStart: fixture.ToTestStart(sim.Items!, active));
        var runtime = sim.CreateRuntime(template);
        runtime.Write("quest-caves", hero => hero.EntityId = 0x70000001);
        var player = runtime.Read("quest-caves", value => value);
        world.RestoreNativeHeroTownWarpUnlocks(fixture.TownWarpUnlocks);
        Assert.DoesNotContain(sim.CaptureSnapshot(player, 0).QuestTownerInteractions, row => row.QuestId is 3002 or 3011);
        var tick = 1UL;

        Enter(9);
        var patch = Assert.Single(world.Objects.Values, value => value.NativeObjectId == AuthoritativeCavesQuests.MushroomPatch);
        Assert.Equal(1, Mushroom().Variable1);
        StandBy(patch.PositionX, patch.PositionY);
        Assert.True(sim.Execute(player, new DiabloOperateObjectIntent(patch.EntityId), tick, [player]).Succeeded);
        Assert.False(patch.Activated);
        Pickup(19);
        Enter(0);
        Talk(6, 128);
        Assert.Null(player.ActiveStoreId);
        Talk(6, 129);
        Enter(9);
        Assert.DoesNotContain(world.WorldItems.Values, value => value.State.ItemIndex == 19);
        StandBy(patch.PositionX, patch.PositionY);
        Assert.True(sim.Execute(player, new DiabloOperateObjectIntent(patch.EntityId), tick, [player]).Succeeded);
        Assert.True(patch.Activated);
        Assert.Equal(3, Mushroom().Variable1);
        Advance(32);
        Pickup(17);
        Assert.Equal(4, Mushroom().Variable1);

        Enter(10);
        var anvil = Assert.Single(world.WorldItems.Values, value => value.State.ItemIndex == 16);
        var layout = AuthoritativeCavesQuests.Generate(10, world.NativeCampaign!.SeedForDepth(10), AuthoritativeCavesEntry.Main,
            null, world.NativeCampaign.CavesQuests).SetPiece;
        Assert.Equal((27 + layout.X * 2, 27 + layout.Y * 2), (anvil.PositionX, anvil.PositionY));
        var pool = sim.CaptureCohortState(runtime).CathedralItems!.Levels.Single(value => value.LevelId == 10);
        Assert.Equal(16, pool.Items[pool.ActiveItemIds[0]].ItemIndex);
        Pickup(16);
        Enter(9);
        Enter(0);
        Talk(0, 88);
        Talk(0, 90);
        var edge = Assert.Single(world.WorldItems.Values, value => value.State.UniqueId == AuthoritativeCavesQuests.GriswoldEdge
            && value.State.StableItemId == 119);
        Assert.Equal(31, edge.State.ItemIndex);
        Assert.Equal(61, edge.State.NativeCursorGraphic);
        Assert.Equal((1, 3), (sim.Items!.GetRequired(119).InventoryWidth, sim.Items.GetRequired(119).InventoryHeight));
        Talk(6, 130);
        Assert.Equal(5, Mushroom().Variable1);
        Assert.Contains(sim.CaptureCohortState(runtime).Projectiles, missile =>
            missile.LevelId is 9 or 10 && !missile.AuthoredArrowDistance.HasValue);
        Resume();
        Assert.Equal(5, Mushroom().Variable1);
        Assert.True(world.Objects[patch.EntityId].Activated);
        Assert.Equal(edge.State, world.WorldItems[edge.EntityId].State);

        Enter(9);
        Enter(10);
        DefeatOrdinary();
        var brain = Assert.Single(world.WorldItems.Values, value => value.State.ItemIndex == 18);
        Assert.Equal(10U, brain.LevelId);
        Assert.Equal(6, Mushroom().Variable1);
        DefeatOrdinary();
        Assert.Single(world.WorldItems.Values, value => value.State.ItemIndex == 18);
        Advance(32);
        Pickup(18);
        Enter(9);
        Enter(0);
        Talk(6, 131);
        Talk(1, 124);
        Assert.Equal(7, Mushroom().Variable1);
        Assert.True(sim.Execute(player, new DiabloUseConsumableIntent(new(DiabloPlayerItemLocation.Belt, 0)), ++tick).Succeeded);
        Pickup(20);
        var before = Attributes();
        Assert.False(Drink().Succeeded);
        Talk(6, 132);
        Assert.True(Mushroom().Completed);
        Assert.True(Drink().Succeeded);
        var boosted = (before.Strength + 3, before.Magic + 3, Math.Min(60, before.Dexterity + 3), before.Vitality + 3);
        Assert.Equal(boosted, Attributes());
        Assert.False(Drink().Succeeded);
        Resume();
        Assert.True(Mushroom().Completed);
        Assert.Equal(boosted, Attributes());
        Assert.True(world.Quests[3011].Completed);
        Assert.Single(world.WorldItems.Values, value => value.State.StableItemId == 119);
        Assert.DoesNotContain(world.WorldItems.Values, value => value.State.ItemIndex is 16 or 17 or 18 or 19 or 20);
        Assert.DoesNotContain(player.Inventory, value => value.State.ItemIndex is 16 or 17 or 18 or 19 or 20);
        Assert.False(Drink().Succeeded);

        (int Strength, int Magic, int Dexterity, int Vitality) Attributes()
            => (player.Attributes.Strength.Base, player.Attributes.Magic.Base, player.Attributes.Dexterity.Base, player.Attributes.Vitality.Base);
        AuthoritativeQuestState Mushroom() => world.Quests[3002];
        void Advance(ulong ticks) => runtime.AdvanceTo(tick += ticks);
        void StandBy(int x, int y)
        {
            var tile = (from dx in new[] { 0, -1, 1 } from dy in new[] { -1, 1, 0 }
                        where (dx != 0 || dy != 0) && world.IsWalkable(player.LevelId, x + dx, y + dy)
                            && !world.IsOccupied(player.LevelId, x + dx, y + dy, [player], player.EntityId)
                        select (X: x + dx, Y: y + dy)).First();
            player.PositionX = tile.X;
            player.PositionY = tile.Y;
        }
        void Enter(uint depth)
        {
            var origin = player.LevelId;
            var route = world.World!.WarpTargets.Single(warp => warp.SourceLevelId == origin && warp.TargetLevelId == depth);
            player.Life = player.LifeMaximum;
            player.CurrentAction = null;
            player.NativeWalkPath = null;
            player.CombatMode = DiabloPlayerCombatMode.Stand;
            player.CombatModeEndTick = 0;
            player.PositionX = route.TriggerX;
            player.PositionY = route.TriggerY;
            var result = AuthoritativeCavesRoutingTests.Commands(sim).ExecuteLevelTrigger(player, ++tick, [player]);
            Assert.True(result.Succeeded, $"L{origin}->L{depth} {result.Failure}, Town Caves flag={world.IsNativeTownWarpOpen(AuthoritativeTownWarpUnlocks.Caves)}");
            Assert.Equal(depth, player.LevelId);
            Advance(12);
        }
        void Pickup(int index)
        {
            var item = Assert.Single(world.WorldItems.Values, value => value.State.ItemIndex == index);
            StandBy(item.PositionX, item.PositionY);
            var result = sim.Execute(player, new DiabloPickupWorldItemIntent(item.EntityId), ++tick, [player]);
            Assert.True(result.Succeeded, $"Item {index}: {result.Failure}");
            Assert.Contains(player.Inventory, carried => carried.State.ItemIndex == index);
        }
        void Talk(int id, int message)
        {
            var greeting = active.TownerGreetings!.Definitions.Single(value => value.TownerId == id);
            StandBy(greeting.PositionX, greeting.PositionY);
            var line = Assert.Single(sim.Execute(player, new DiabloTalkToTownerIntent(id), ++tick, [player]).Events);
            Assert.Equal(message, line.MessageId);
        }
        void DefeatOrdinary()
        {
            var target = world.CombatTargets.Values.First(value => value.LevelId == player.LevelId && !value.IsUnique && !value.IsPlayerMinion);
            target.RestoreHitPointsQ6(64, target.MaxHitPointsQ6);
            for (var swing = 0; swing < 16 && world.CombatTargets.ContainsKey(target.EntityId); swing++) {
                player.Life = player.LifeMaximum;
                StandBy(target.FuturePositionX, target.FuturePositionY);
                _ = sim.Execute(player, new DiabloAttackIntent(target.EntityId), ++tick, [player]);
                Advance(16);
            }
            Assert.Contains(target.EntityId, world.Corpses.Keys);
        }
        DiabloIntentResult Drink()
        {
            var index = player.Inventory.FindIndex(value => value.State.ItemIndex == 20);
            return sim.Execute(player, new DiabloUseConsumableIntent(new(DiabloPlayerItemLocation.Inventory,
                checked((uint)Math.Max(index, 0)), 2142)), ++tick);
        }
        void Resume()
        {
            runtime.AdvanceTo(tick);
            var snapshot = DiabloProtocolMapper.ToProtocolSnapshot(sim.CaptureSnapshot(player, tick),
                spells: sim.Spells, items: sim.Items, levelGeometry: world.CapturePresentationLevelGeometry(),
                warpTargets: world.World!.WarpTargets);
            AuthoritativeSnapshotValidator.Validate(snapshot);
            var codec = new DiabloCohortCodec();
            var bytes = codec.Serialize(sim.CaptureCohortState(runtime));
            var restored = Activate(0, null).CohortCandidateFactory!(codec.Deserialize(bytes));
            runtime = restored.CreateRuntime();
            sim = restored.Simulation;
            world = sim.WorldState;
            player = runtime.Read("quest-caves", value => value);
            Assert.Equal(bytes, codec.Serialize(sim.CaptureCohortState(runtime)));
        }
    }

    private static byte[] ReadQuestAsset(string path) => File.ReadAllBytes(Path.Combine(Repository, "test/fixtures", path));

    private static DiabloContentActivation Activate(uint seed, NativeQuestMode? mode)
    {
        var source = CavesRunTestFixture.Content.Manifest;
        var packs = source.Packs.Select(pack => WithQuestFootprints(pack)).Append(QuestPack).ToArray();
        return new DiabloContentBootstrap(DiabloSimulationFactory.Instance,
            AuthoritativeQuestPoolSelectionOrder.LegacyQuestIdSortedV1, enableCaves: true)
            .ActivateNativeTownClass(ComposedContent.Compose(new(source.Id, source.Version, packs)), 0, seed,
                DiabloGameMode.SinglePlayer, mode);
    }

    internal static ContentPack WithQuestFootprints(ContentPack pack,
        params (int Index, int Width, int Height)[] additional)
    {
        var footprints = pack.Tables.SingleOrDefault(table => table.SourcePath.EndsWith("native-rogue-l1-inventory.tsv", StringComparison.Ordinal));
        if (footprints is null) return pack;
        // Match the published Diablo footprint rows for quest items. The Hellfire-only Bovine Plate has no row.
        (int Index, int Width, int Height)[] requested = [(6, 2, 3), (12, 2, 3), (13, 2, 2),
            (16, 2, 3), (17, 2, 2), (18, 1, 1), (19, 2, 2), (20, 1, 1), (AuthoritativeCavesQuests.GriswoldEdgeItem, 1, 3)];
        var rows = NativeShrineTestFixture.CreateCathedralMetadata().Items.Catalog.Items;
        var added = requested.Concat(additional).Where(item => !footprints.Rows.Any(row => row.RequiredInt32("native_item_index") == item.Index));
        var table = TsvTable.Parse(footprints.SourcePath, footprints.ToCanonicalTsv()
            + string.Concat(added.Select(item => $"{item.Index}\t{rows.Single(row => row.NativeItemIndex == item.Index).CursorGraphic + 12}"
                + $"\t{item.Width * 28}\t{item.Height * 28}\t{item.Width}\t{item.Height}\n")));
        return new(pack.Id, pack.Version, pack.Tables.Select(value => value == footprints ? table : value).ToArray(),
            pack.Dependencies, pack.Overlays, pack.Schema, pack.DependencyConstraints, pack.Assets);
    }
}
