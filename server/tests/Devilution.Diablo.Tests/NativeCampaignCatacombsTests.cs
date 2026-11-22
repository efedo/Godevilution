using System.Buffers.Binary;
using System.Text.Json;
using Devilution.Data;
using Devilution.Domain;
using Devilution.Engine;
using Devilution.Server.Gameplay;
using Devilution.Server.Stores;
using Devilution.Tests;
using Godevilution.Tools;
using Xunit;
using static Devilution.Diablo.AuthoritativeCatacombsQuestAssets;

namespace Devilution.Diablo.Tests;

public sealed class NativeCampaignCatacombsTests
{
    [Fact]
    public void QuestInputsHaveNativeDimensionsAndDoNotChangeTheMountedContentIdentity()
    {
        using var fixture = new FloorAssetFixture();
        var source = CavesRunTestFixture.Content.Manifest;
        var revised = fixture.Bind(source);
        var withoutCompanion = new ContentManifest(revised.Manifest.Id, revised.Manifest.Version,
            revised.Manifest.Packs.Select(pack => pack.Id == AuthoritativeCatacombsPopulationMetadata.ProfileSidecarPackId
                ? new ContentPack(pack.Id, pack.Version, pack.Tables) : pack));
        Assert.Equal(withoutCompanion.Sha256, revised.Manifest.Sha256);
        Assert.Null(LoadProfile(withoutCompanion));
        var assets = Assert.IsType<AuthoritativeCatacombsQuestAssets>(LoadProfile(revised.Manifest));
        Assert.Equal(fixture.Fingerprint, assets.Fingerprint);

        var file = Path.Combine(fixture.AssetDirectory, "bonestr1.dun");
        File.WriteAllBytes(file, [0, 0, 0, 0]);
        Assert.Throws<InvalidDataException>(() => LoadProfile(revised.Manifest));
    }

    [Theory]
    [InlineData(5, Valor)]
    [InlineData(6, Chamber)]
    [InlineData(7, Blind)]
    public void QuestSetPiecesRetainTheNativeCurrentAndReplacementLayers(int depth, uint quest)
    {
        using var fixture = new FloorAssetFixture();
        var assets = LoadDirectory(fixture.AssetDirectory);
        var campaign = new AuthoritativeNativeCampaign(0, NativeQuestMode.Full, DiabloGameMode.SinglePlayer);
        var input = assets.ForDepth(depth, campaign);
        Assert.Equal(quest, input.SetPieceQuest);
        var seed = campaign.SeedForDepth(depth);
        var fresh = AuthoritativeCatacombsGenerator.Generate(depth, seed, AuthoritativeCatacombsEntry.Main, null, input);
        var fromBelow = AuthoritativeCatacombsGenerator.Generate(depth, seed, AuthoritativeCatacombsEntry.Previous, null, input);
        Assert.Equal(fresh.MegaTiles, fromBelow.MegaTiles);
        Assert.Equal(fresh.FinalRandomState, fromBelow.FinalRandomState);
        Assert.NotEqual(default, fresh.SetPiece);
        Assert.Equal((fresh.SetPieceRoom.X, fresh.SetPieceRoom.Y), (fresh.SetPiece.X, fresh.SetPiece.Y));
        var index = fresh.SetPiece.Y * 40 + fresh.SetPiece.X;
        if (quest == Blind) {
            Assert.Equal(154, fresh.MegaTiles[index + 40]);
            Assert.NotEqual(154, fresh.ReplacementMegaTiles[index + 40]);
        } else if (quest == Chamber) {
            Assert.Equal(80, fresh.MegaTiles[index]);
            Assert.NotEqual(80, fresh.ReplacementMegaTiles[index]);
            var entrance = WorldPoint(fresh.SetPiece, 6, 7);
            Assert.Equal(new AuthoritativeCathedralPoint(entrance.X, entrance.Y), fresh.ChamberEntrance);
        } else {
            Assert.Equal(154, fresh.MegaTiles[index + 3 * 40]);
            Assert.NotEqual(154, fresh.ReplacementMegaTiles[index + 3 * 40]);
        }
    }

    [Fact]
    public void QuestLayoutsMatchBundledNativeCases()
    {
        using var fixture = new FloorAssetFixture();
        var inputs = Path.Combine(CavesMetadataTestFixture.RepositoryRoot(), "test", "fixtures", "levels", "l2data");
        // The native level_l2_test.cpp loads these fixture overrides. Blind2 affects
        // the later book operation, so the generation cases use their synthetic copy.
        foreach (var map in FileNames.Where(name => name != "blind2.dun"))
            File.Copy(Path.Combine(inputs, map), Path.Combine(fixture.AssetDirectory, map), overwrite: true);
        var assets = LoadDirectory(fixture.AssetDirectory);
        var full = new AuthoritativeNativeCampaign(0, NativeQuestMode.Full, DiabloGameMode.SinglePlayer);
        (int Level, uint Seed, int MainX, int MainY, int PreviousX, int PreviousY)[] cases = [
            (5, 68685319, 37, 36, 44, 28),
            (6, 1824554527, 35, 36, 28, 76),
            (6, 2033265779, 27, 28, 64, 64),
            (7, 1607627156, 53, 26, 50, 88),
        ];
        NativeDungeonCaseRunner.Run(cases, row => $"L{row.Level}/{row.Seed}", row => {
            var path = Path.Combine(CavesMetadataTestFixture.RepositoryRoot(), "test", "fixtures", "diablo", $"{row.Level}-{row.Seed}.dun");
            var expected = AuthoritativeDunMapAsset.Load(path, File.ReadAllBytes(path));
            var input = assets.ForDepth(row.Level, full);
            Compare(AuthoritativeCatacombsEntry.Main, row.MainX, row.MainY);
            Compare(AuthoritativeCatacombsEntry.Previous, row.PreviousX, row.PreviousY);
            if (row.Level == 5) Compare(AuthoritativeCatacombsEntry.TownWarpDown, 45, 76);

            void Compare(AuthoritativeCatacombsEntry entry, int x, int y)
            {
                var actual = AuthoritativeCatacombsGenerator.Generate(row.Level, row.Seed, entry, null, input);
                Assert.Equal(expected.TileLayer, actual.MegaTiles);
                Assert.Equal(expected.TransparencyLayer,
                    Enumerable.Range(0, 6400).Select(cell => (ushort)actual.GetTransparency(16 + cell % 80, 16 + cell / 80)));
                Assert.Equal(new AuthoritativeCathedralPoint(x, y), actual.EntryPosition);
            }
        });
    }

    [Theory]
    [InlineData(null, false)]
    [InlineData(NativeQuestMode.Full, false)]
    [InlineData(NativeQuestMode.Full, true)]
    public void PreviousCohortsKeepTheirOriginalSeedAndRulesAfterPublishingQuestAssets(
        NativeQuestMode? mode, bool cathedralQuests)
    {
        using var fixture = new FloorAssetFixture();
        var current = fixture.Bind(CampaignManifest(cathedralQuests), qualifyGameSeed: 0);
        var pack = current.Manifest.Packs.Single(value => value.Id == AuthoritativeCatacombsPopulationMetadata.ProfileSidecarPackId);
        var old = ComposedContent.Compose(new(current.Manifest.Id, current.Manifest.Version,
            current.Manifest.Packs.Select(value => ReferenceEquals(value, pack)
                ? new ContentPack(pack.Id, pack.Version, pack.Tables) : value)));
        var baseline = Start(old, gameSeed: 0, mode);
        if (cathedralQuests) VerifyCathedralRoomAndReturn(baseline.Simulation, baseline.Player);
        EnterCatacombs(baseline.Simulation, baseline.Player);
        Assert.Null(baseline.Simulation.WorldState.NativePopulationForLevel(5)!.CatacombsQuests);
        var codec = new DiabloCohortCodec();
        var bytes = codec.Serialize(baseline.Simulation.CaptureCohortState(baseline.Runtime));
        var restored = Activate(current, 0, NativeQuestMode.Full).CohortCandidateFactory!(codec.Deserialize(bytes));
        Assert.Equal(bytes, codec.Serialize(restored.Simulation.CaptureCohortState(restored.CreateRuntime())));
    }

    [Fact]
    public void MissingLibraryRulesOutZharAtFirstEntry()
    {
        using var fixture = new FloorAssetFixture();
        var run = Start(fixture.Bind(CavesRunTestFixture.Content.Manifest, qualifyGameSeed: 0));
        EnterCatacombs(run.Simulation, run.Player);
        for (uint level = 6; level <= 8; level++)
            Stair(run.Simulation, run.Player, level);
        Assert.True(run.Simulation.WorldState.Quests[Zhar].Unavailable);
        Assert.DoesNotContain(run.Simulation.WorldState.CombatTargets.Values, actor => actor.UniqueIdentity == ZharIdentity);
    }

    [Theory]
    [InlineData(false)]
    [InlineData(true)]
    [Trait("Category", "Slow")]
    public void ZharDropsNativeUniqueLootAndStaysDeadOnColdResume(bool skipIntroduction)
    {
        using var fixture = new FloorAssetFixture();
        var content = fixture.Bind(CampaignManifest(cathedralQuests: true), qualifyGameSeed: 10, libraryTrapWalls: true);
        var run = Start(content, gameSeed: 10, combatHero: true);
        EnterCatacombs(run.Simulation, run.Player);
        for (uint depth = 6; depth <= 8; depth++) Stair(run.Simulation, run.Player, depth);
        var world = run.Simulation.WorldState;
        var zhar = Assert.Single(world.CombatTargets.Values, world.IsNativeCatacombsZhar);
        var tick = run.Runtime.LastAdvancedTick;
        if (!skipIntroduction) {
            PlaceNextTo(run.Player, zhar.PositionX, zhar.PositionY);
            var talk = run.Simulation.Execute(run.Player, new DiabloTalkToQuestIntent(Zhar, zhar.EntityId), tick, [run.Player]);
            Assert.Equal((Zhar, 148), Dialogue(talk.Events));
        }
        zhar.RestoreActiveForTicks(byte.MaxValue);
        var geometry = Geometry(run.Simulation, 8);
        var library = geometry.NativeTransparency[zhar.PositionY * 112 + zhar.PositionX];
        var bookcase = world.Objects.Values.First(value => value.LevelId == 8 && value.NativeObjectId is 62 or 63
            && geometry.NativeTransparency[value.PositionY * 112 + value.PositionX] == library
            && world.CanOperateNativeThemeItem(value));
        PlaceNextTo(run.Player, bookcase.PositionX, bookcase.PositionY);
        var anger = run.Simulation.Execute(run.Player, new DiabloOperateObjectIntent(bookcase.EntityId), tick, [run.Player]);
        Assert.True(anger.Succeeded, $"Operate the library bookcase: {anger.Failure}");
        Assert.Equal((Zhar, 149), Dialogue(anger.Events));
        Assert.Equal(!skipIntroduction, world.Quests[Zhar].Logged);
        Assert.Equal(!skipIntroduction, world.Quests[Zhar].Active);
        // The archive-free TIL uses synthetic wall pieces. Put the real
        // generated actor on an open combat lane without changing its binding.
        var arena = (from cell in Enumerable.Range(0, 112 * 112)
                     let tile = (X: cell % 112, Y: cell / 112)
                     where geometry.IsWalkable(tile.X, tile.Y) && geometry.IsWalkable(tile.X - 1, tile.Y)
                         && geometry.HasNativeVisionLineOfSight(tile.X - 1, tile.Y, tile.X, tile.Y)
                         && !world.IsOccupied(8, tile.X, tile.Y, [run.Player])
                         && !world.IsOccupied(8, tile.X - 1, tile.Y, [run.Player])
                     select tile).First();
        zhar.PositionX = arena.X;
        zhar.PositionY = arena.Y;
        zhar.CancelMovement();
        PlaceNextTo(run.Player, arena.X, arena.Y);
        tick += (ulong)world.NativePopulationForLevel(8)!.CatacombsQuests!.ZharSpeechTicks + 1;
        run.Runtime.AdvanceTo(tick);
        Assert.Equal(AuthoritativeMonsterDialogueState.Combat, zhar.DialogueState);
        var before = world.WorldItems.Keys.ToHashSet();
        NativeCampaignCathedralTests.Defeat(run.Simulation, run.Runtime, run.Player, zhar, ref tick);
        Assert.True(world.Quests[Zhar].Completed);
        var loot = Assert.Single(world.WorldItems.Values, item => item.LevelId == 8 && !before.Contains(item.EntityId));
        Assert.NotNull(loot.State.NativeCursorGraphic);
        NativeCampaignCathedralTests.ValidatePublication(run.Simulation, run.Player, tick);

        var codec = new DiabloCohortCodec();
        var bytes = codec.Serialize(run.Simulation.CaptureCohortState(run.Runtime));
        var resumed = Activate(content, 10, NativeQuestMode.Full).CohortCandidateFactory!(codec.Deserialize(bytes));
        var restored = resumed.CreateRuntime();
        Assert.Equal(bytes, codec.Serialize(resumed.Simulation.CaptureCohortState(restored)));
        Assert.Contains(zhar.EntityId, resumed.Simulation.WorldState.Corpses.Keys);
        Assert.Equal(loot.State, resumed.Simulation.WorldState.WorldItems[loot.EntityId].State);
        Assert.True(resumed.Simulation.WorldState.Quests[Zhar].Completed);
    }

    [Theory]
    [InlineData(false)]
    [InlineData(true)]
    public void BloodPedestalResumesWithNativeGeometryAndExactlyOneRemainingReward(bool cathedralQuests)
    {
        using var fixture = new FloorAssetFixture();
        VerifyValorAndRock(fixture.Bind(CampaignManifest(cathedralQuests), qualifyGameSeed: 0), gameSeed: 0,
            cathedralQuests);
    }

    internal static ContentManifest CampaignManifest(bool cathedralQuests)
    {
        var source = CavesRunTestFixture.Content.Manifest;
        return cathedralQuests ? new(source.Id, source.Version, source.Packs
            .Select(NativeCampaignCathedralTests.AddTestQuestFootprints)
            .Append(NativeCampaignCathedralTests.QuestPack)) : source;
    }

    [Fact]
    public void OgdenUsesLeoricQuestAndOldCohortsRetainThePriorRule()
    {
        using var fixture = new FloorAssetFixture();
        var content = fixture.Bind(CampaignManifest(cathedralQuests: true), qualifyGameSeed: 0);
        var current = Start(content);
        var oldActivation = new DiabloContentBootstrap(DiabloSimulationFactory.Instance) { LegacyLeoricQuest = true }
            .ActivateNativeTownClass(content, 0, 0, DiabloGameMode.SinglePlayer, NativeQuestMode.Full);
        var legacy = Start(content, activation: oldActivation);
        VisitAndTalk(current.Simulation, current.Player, 3013);
        Assert.False(current.Simulation.WorldState.Quests[MagicRock].Logged);
        Assert.Equal(0, current.Simulation.WorldState.Quests[MagicRock].Variable2);
        VisitAndTalk(legacy.Simulation, legacy.Player, MagicRock);

        var codec = new DiabloCohortCodec();
        var bytes = codec.Serialize(legacy.Simulation.CaptureCohortState(legacy.Runtime));
        var restored = Activate(content, 0, NativeQuestMode.Full).CohortCandidateFactory!(codec.Deserialize(bytes));
        Assert.True(restored.Simulation.WorldState.NativeCampaign!.LegacyLeoricQuest);
        Assert.Equal(bytes, codec.Serialize(restored.Simulation.CaptureCohortState(restored.CreateRuntime())));

        var packs = AuthoritativeCathedralQuestPieces.LoadOptional(content)!;
        var pooledSeed = Enumerable.Range(0, 100).Select(value => (uint)value).First(seed => {
            var selection = new AuthoritativeNativeCampaign(seed, NativeQuestMode.Pooled, DiabloGameMode.SinglePlayer);
            return selection.IsSelected(3013) != selection.IsSelected(MagicRock);
        });
        var pooled = new AuthoritativeNativeCampaign(pooledSeed, NativeQuestMode.Pooled, DiabloGameMode.SinglePlayer);
        var oldPool = new AuthoritativeNativeCampaign(pooledSeed, NativeQuestMode.Pooled, DiabloGameMode.SinglePlayer) {
            LegacyLeoricQuest = true,
        };
        Assert.Equal(pooled.IsSelected(3013), packs.ForDepth(pooled, 3).Leoric is not null);
        Assert.Equal(pooled.IsSelected(MagicRock), packs.ForDepth(oldPool, 3).Leoric is not null);

        static void VisitAndTalk(DiabloSimulation sim, AuthoritativePlayerState hero, uint quest)
        {
            Stair(sim, hero, 2);
            Stair(sim, hero, 3);
            Stair(sim, hero, 2);
            Stair(sim, hero, 1);
            Stair(sim, hero, 0);
            var ogden = sim.WorldState.NativeTownCatalog!.Roster.Residents.Single(value => value.TownerId == 3);
            PlaceNextTo(hero, ogden.PositionX, ogden.PositionY);
            Assert.Equal(quest, Dialogue(sim.Execute(hero, new DiabloTalkToTownerIntent(3), 1, [hero]).Events).QuestId);
        }
    }

    [Fact]
    public void RetainedCatacombsRewardsSurviveFreshCathedralAdmission()
    {
        using var fixture = new FloorAssetFixture();
        var content = fixture.Bind(CampaignManifest(cathedralQuests: true), qualifyGameSeed: 0);
        var previous = Start(content, combatHero: true);
        EnterCatacombs(previous.Simulation, previous.Player);
        var world = previous.Simulation.WorldState;
        var player = previous.Player;
        for (var index = 0; index < 3; index++) {
            var reward = new[] { NativeEmpyreanUnique, NativeOpticUnique, NativeValorUnique }[index];
            world.SpawnCatacombsQuestItem(player, [player], 5, player.PositionX + 1, player.PositionY + 1,
                -1, reward, () => 0x6100_0000 + (uint)index, new DeterministicLegacyRandom((uint)index + 1));
            Pickup(previous.Simulation, player, world.WorldItems[0x6100_0000 + (uint)index]);
        }
        var armor = Assert.Single(player.Inventory, item => item.State.ItemIndex == 28);
        var old = previous.Simulation.CapturePlayerState(player);
        var fresh = Start(content, mode: null, startingInTown: true);
        fresh.Simulation.RestoreNewGameHero(fresh.Player, old);
        var armorSlot = fresh.Player.Inventory.ToList().FindIndex(value => value.ItemSeed == armor.ItemSeed);
        Assert.True(armorSlot >= 0);
        Assert.True(fresh.Simulation.Execute(fresh.Player, new DiabloAutoEquipItemIntent(new(
            DiabloPlayerItemLocation.Inventory, (uint)armorSlot, armor.State.StableItemId)), 1).Succeeded);
        Stair(fresh.Simulation, fresh.Player, 1);
        Stair(fresh.Simulation, fresh.Player, 2);
        Assert.Contains(fresh.Player.Equipment, value => value.State.ItemIndex == 28);
        Assert.Contains(fresh.Player.Inventory, value => value.State.ItemIndex == 8);
        Assert.Contains(fresh.Player.Inventory, value => value.State.ItemIndex == 10);
        NativeCampaignCathedralTests.ValidatePublication(fresh.Simulation, fresh.Player, 1);
    }

    private static void VerifyCathedralRoomAndReturn(DiabloSimulation simulation, AuthoritativePlayerState player)
    {
        Stair(simulation, player, 2);
        var world = simulation.WorldState;
        Assert.NotNull(world.CathedralQuestSites(2)!.Floor.Butcher);
        Assert.Contains(world.CombatTargets.Values, actor => actor.LevelId == 2
            && actor.NativeInitialization?.Binding.NativeUniqueId == AuthoritativeCathedralQuestFloor.ButcherUnique);
        Stair(simulation, player, 1);
    }

    [Fact(Explicit = true)]
    [Trait("Category", "Slow")]
    public void PrivateArchiveSetPiecesRunThroughProductionOwners()
    {
        var directory = Environment.GetEnvironmentVariable("GODEVILUTION_Q3_PROFILE")
            ?? throw new InvalidOperationException("GODEVILUTION_Q3_PROFILE must name a setup-built profile.");
        var names = new[] { "content", "native_cathedral_population", "native_cathedral_runtime", "native_town_geometry",
            AuthoritativeCatacombsPopulationMetadata.ProfileSidecarDirectory };
        var profile = names.Select(name => ContentPackLoader.LoadManifestDirectory(Path.Combine(directory, name))).ToArray();
        var content = ComposedContent.Compose(new ContentManifest(profile[0].Id, profile[0].Version, profile));
        VerifyValorAndRock(content, gameSeed: 10);
        VerifyBlindChamberAndZhar(content, gameSeed: 10);

        var completeRoute = Start(content, 10);
        for (uint depth = 2; depth <= 8; depth++)
            Stair(completeRoute.Simulation, completeRoute.Player, depth);
        Assert.False(completeRoute.Simulation.WorldState.Quests[Zhar].Unavailable);
    }

    private static void VerifyValorAndRock(ComposedContent content, uint gameSeed, bool cathedralQuests = false)
    {
        var run = Start(content, gameSeed);
        if (cathedralQuests) VerifyCathedralRoomAndReturn(run.Simulation, run.Player);
        EnterCatacombs(run.Simulation, run.Player);
        var world = run.Simulation.WorldState;
        var rock = Assert.Single(world.WorldItems.Values, item => item.LevelId == 5 && item.State.ItemIndex == NativeRock);
        var stand = Assert.Single(world.Objects.Values, item => item.LevelId == 5 && item.NativeObjectId == RockStand);
        Assert.Equal((stand.PositionX, stand.PositionY, 0U), (rock.PositionX, rock.PositionY, rock.ItemSeed));
        var smith = world.NativeTownCatalog!.Roster.Residents.Single(resident => resident.TownerId == 0);
        if (cathedralQuests) {
            Stair(run.Simulation, run.Player, 0);
            PlaceNextTo(run.Player, smith.PositionX, smith.PositionY);
            Assert.Equal((MagicRock, 115), Dialogue(run.Simulation.Execute(run.Player,
                new DiabloTalkToTownerIntent(0), run.Runtime.LastAdvancedTick, [run.Player]).Events));
            Stair(run.Simulation, run.Player, 5);
        }
        world.EnableNativeAudio();
        var rockTick = run.Runtime.LastAdvancedTick;
        PlaceNextTo(run.Player, rock.PositionX, rock.PositionY);
        Assert.True(run.Simulation.Execute(run.Player, new DiabloPickupWorldItemIntent(rock.EntityId), rockTick, [run.Player]).Succeeded);
        Assert.True(world.Quests[MagicRock].Active);
        Assert.Equal(cathedralQuests, world.Quests[MagicRock].Logged);
        var line = "sfx/" + DiabloNativeAudioCatalog.Hero(0, "ThisMustBeWhatGriswoldWanted");
        run.Runtime.AdvanceTo(rockTick + 9);
        Assert.DoesNotContain(world.DrainNativeAudio(run.Player.EntityId), cue => cue.SoundId == line);
        run.Runtime.AdvanceTo(rockTick + 10);
        Assert.Equal(cathedralQuests, world.DrainNativeAudio(run.Player.EntityId).Any(cue => cue.SoundId == line));

        var book = Assert.Single(world.Objects.Values, value => value.NativeObjectId == BloodBook);
        var pedestal = Assert.Single(world.Objects.Values, value => value.NativeObjectId == Pedestal);
        PlaceNextTo(run.Player, pedestal.PositionX, pedestal.PositionY);
        Assert.False(run.Simulation.Execute(run.Player, new DiabloOperateObjectIntent(pedestal.EntityId), 0, [run.Player]).Succeeded);
        Assert.Equal(1, pedestal.AnimationFrame);

        var area = world.NativePopulationForLevel(5)!.CatacombsQuests!.Area;
        var before = Geometry(run.Simulation, 5);
        Operate(run.Simulation, run.Player, book);
        Operate(run.Simulation, run.Player, book);
        Pickup(run.Simulation, run.Player, Stone(world));
        Operate(run.Simulation, run.Player, pedestal);
        Assert.Equal(2, pedestal.AnimationFrame);
        var second = Stone(world);
        var secondPosition = WorldPoint(area, 3, 10);
        Assert.Equal((secondPosition.X, secondPosition.Y), (second.PositionX, second.PositionY));
        var partial = Geometry(run.Simulation, 5);
        Assert.NotEqual(before.NativePieceLayer.ToArray(), partial.NativePieceLayer.ToArray());

        var codec = new DiabloCohortCodec();
        var bytes = codec.Serialize(run.Simulation.CaptureCohortState(run.Runtime));
        var loaded = Activate(content, gameSeed, null).CohortCandidateFactory!(codec.Deserialize(bytes));
        var runtime = loaded.CreateRuntime();
        Assert.Equal(bytes, codec.Serialize(loaded.Simulation.CaptureCohortState(runtime)));
        var hero = runtime.Read("catacombs-quests", player => player);
        var restored = loaded.Simulation.WorldState;
        Assert.Equal(second.EntityId, Stone(restored).EntityId);
        Assert.Equal(partial.NativePieceLayer, Geometry(loaded.Simulation, 5).NativePieceLayer);
        Assert.Equal(partial.NativeTransparency, Geometry(loaded.Simulation, 5).NativeTransparency);
        pedestal = restored.Objects[pedestal.EntityId];

        Pickup(loaded.Simulation, hero, Stone(restored));
        var carriedStone = Assert.Single(hero.Inventory, item => item.State.ItemIndex == NativeStone);
        var third = WorldPoint(area, 15, 10);
        var blocker = new AuthoritativeWorldItem(0x6000_0010, 5, third.X, third.Y,
            carriedStone.ItemSeed, carriedStone.Price, carriedStone.State);
        restored.AddWorldItem(blocker);
        PlaceNextTo(hero, pedestal.PositionX, pedestal.PositionY);
        var blocked = loaded.Simulation.Execute(hero, new DiabloOperateObjectIntent(pedestal.EntityId), 0, [hero]);
        Assert.False(blocked.Succeeded);
        Assert.Contains(carriedStone, hero.Inventory);
        Assert.Equal(2, pedestal.AnimationFrame);
        Assert.False(pedestal.Activated);
        Assert.Equal(partial.NativePieceLayer, Geometry(loaded.Simulation, 5).NativePieceLayer);
        Assert.True(restored.RemoveWorldItem(blocker.EntityId));
        Operate(loaded.Simulation, hero, pedestal);
        Assert.Equal((third.X, third.Y), (Stone(restored).PositionX, Stone(restored).PositionY));
        Pickup(loaded.Simulation, hero, Stone(restored));
        Operate(loaded.Simulation, hero, pedestal);
        Assert.True(pedestal.Activated);
        Assert.DoesNotContain(restored.WorldItems.Values, item => item.State.ItemIndex == NativeStone);
        var valor = Assert.Single(restored.WorldItems.Values, item => item.State.ItemIndex == 28);
        Assert.Equal((118U, NativeValorUnique, 157, 2, 3),
            (valor.State.StableItemId, valor.State.UniqueId, valor.State.NativeCursorGraphic!.Value,
                valor.State.InventoryWidth, valor.State.InventoryHeight));
        Assert.Equal(25, valor.State.ArmorClass);
        Assert.False(loaded.Simulation.Execute(hero, new DiabloOperateObjectIntent(pedestal.EntityId), 0, [hero]).Succeeded);
        Assert.Equal(valor.EntityId, Assert.Single(restored.WorldItems.Values, item => item.State.ItemIndex == 28).EntityId);
        Pickup(loaded.Simulation, hero, valor);
        Assert.True(restored.Quests[Valor].Completed);

        Stair(loaded.Simulation, hero, 0);
        PlaceNextTo(hero, smith.PositionX, smith.PositionY);
        if (!cathedralQuests) {
            var intro = loaded.Simulation.Execute(hero, new DiabloTalkToTownerIntent(0), 0, [hero]);
            Assert.Equal((MagicRock, 115), Dialogue(intro.Events));
        }
        var expectedDrop = DropAt(smith.PositionX, smith.PositionY + 1);
        var oldOriginDrop = DropAt(smith.PositionX + 1, smith.PositionY);
        Assert.NotEqual(oldOriginDrop, expectedDrop);
        var reward = loaded.Simulation.Execute(hero, new DiabloTalkToTownerIntent(0), 0, [hero]);
        Assert.Equal((MagicRock, 117), Dialogue(reward.Events));
        Assert.True(restored.Quests[MagicRock].Completed);
        Assert.DoesNotContain(hero.Inventory, item => item.State.ItemIndex == NativeRock);
        var ring = Assert.Single(restored.WorldItems.Values, item => item.LevelId == 0 && item.State.ItemIndex == 8);
        Assert.Equal((2195U, NativeEmpyreanUnique), (ring.State.StableItemId, ring.State.UniqueId));
        Assert.Equal(expectedDrop, (ring.PositionX, ring.PositionY));

        (int X, int Y) DropAt(int x, int y)
        {
            var town = Geometry(loaded.Simulation, 0);
            var open = (from dy in Enumerable.Range(-1, 3)
                        from dx in Enumerable.Range(-1, 3)
                        let tile = (X: x + dx, Y: y + dy)
                        where town.IsWalkable(tile.X, tile.Y) && tile != (hero.PositionX, hero.PositionY)
                            && !restored.NativeTownCatalog!.Roster.IsOccupied(tile.X, tile.Y)
                            && !restored.WorldItems.Values.Any(item => item.LevelId == 0
                                && tile == (item.PositionX, item.PositionY))
                        select tile).ToArray();
            Assert.NotEmpty(open);
            var roll = new DiabloRandom(loaded.Simulation.RandomState).GenerateRnd(15);
            return open[roll % open.Length];
        }
    }

    private static void VerifyBlindChamberAndZhar(ComposedContent content, uint gameSeed)
    {
        var run = Start(content, gameSeed);
        EnterCatacombs(run.Simulation, run.Player);
        Stair(run.Simulation, run.Player, 6);
        var world = run.Simulation.WorldState;
        var chamber = world.NativePopulationForLevel(6)!.CatacombsQuests!;
        Assert.NotEqual(default, chamber.Area);
        Operate(run.Simulation, run.Player, Assert.Single(world.Objects.Values, value => value.NativeObjectId == ChamberBook));
        Assert.True(world.Quests[Chamber].Logged);

        Stair(run.Simulation, run.Player, 7);
        var before = Geometry(run.Simulation, 7).NativePieceLayer.ToArray();
        var book = Assert.Single(world.Objects.Values, value => value.NativeObjectId == BlindBook);
        Operate(run.Simulation, run.Player, book);
        Operate(run.Simulation, run.Player, book);
        Assert.NotEqual(before, Geometry(run.Simulation, 7).NativePieceLayer.ToArray());
        Pickup(run.Simulation, run.Player, Assert.Single(world.WorldItems.Values, item => item.State.ItemIndex == 10));
        Assert.True(world.Quests[Blind].Completed);

        Stair(run.Simulation, run.Player, 8);
        var zhar = Assert.Single(world.CombatTargets.Values, target => target.UniqueIdentity == ZharIdentity);
        PlaceNextTo(run.Player, zhar.PositionX, zhar.PositionY);
        var first = run.Simulation.Execute(run.Player, new DiabloTalkToQuestIntent(Zhar, zhar.EntityId), 0, [run.Player]);
        Assert.Equal((Zhar, 148), Dialogue(first.Events));
        var gift = Assert.Single(world.WorldItems.Values, item => item.LevelId == 8 && item.State.MiscId == 24);
        Assert.True(world.Quests[Zhar].Logged);
        Assert.Equal((Zhar, 148), Dialogue(run.Simulation.Execute(run.Player,
            new DiabloTalkToQuestIntent(Zhar, zhar.EntityId), 0, [run.Player]).Events));
        Assert.Equal(gift.EntityId, Assert.Single(world.WorldItems.Values,
            item => item.LevelId == 8 && item.State.MiscId == 24).EntityId);

        var level = Geometry(run.Simulation, 8);
        var far = Enumerable.Range(0, level.Width * level.Height)
            .Select(cell => (X: cell % level.Width, Y: cell / level.Width))
            .First(tile => level.IsWalkable(tile.X, tile.Y)
                && Math.Max(Math.Abs(tile.X - zhar.PositionX), Math.Abs(tile.Y - zhar.PositionY)) > 16);
        run.Player.PositionX = far.X;
        run.Player.PositionY = far.Y;
        run.Runtime.AdvanceTo(run.Runtime.LastAdvancedTick + 1);
        Assert.Equal(2, world.Quests[Zhar].Variable1);
        Assert.Equal(149, zhar.DialogueMessageId);

        var adjacent = AdjacentToZhar();
        PlaceNextTo(run.Player, adjacent.X + 1, adjacent.Y);
        var now = run.Runtime.LastAdvancedTick;
        Assert.Equal((Zhar, 149), Dialogue(run.Simulation.Execute(run.Player,
            new DiabloTalkToQuestIntent(Zhar, zhar.EntityId), now, [run.Player]).Events));
        var speechTicks = world.NativePopulationForLevel(8)!.CatacombsQuests!.ZharSpeechTicks;
        run.Runtime.AdvanceTo(now + (uint)speechTicks);
        Assert.Equal(149, zhar.DialogueMessageId);
        run.Runtime.AdvanceTo(now + (uint)speechTicks + 1);
        Assert.Equal(AuthoritativeMonsterDialogueState.Combat, zhar.DialogueState);
        Assert.Equal(3, world.Quests[Zhar].Variable1);
        Assert.True(run.Player.Life > 0);

        (int X, int Y) AdjacentToZhar()
            => Enumerable.Range(0, 9).Where(cell => cell != 4)
                .Select(cell => (X: zhar.PositionX + cell % 3 - 1, Y: zhar.PositionY + cell / 3 - 1))
                .First(tile => level.IsWalkable(tile.X, tile.Y)
                    && level.HasNativeVisionLineOfSight(tile.X, tile.Y, zhar.PositionX, zhar.PositionY));
    }

    private static (uint QuestId, int Message) Dialogue(IEnumerable<DiabloGameplayEvent> events)
    {
        var value = Assert.Single(events, value => value.Kind == DiabloGameplayEventKind.Dialogue);
        return (value.QuestId, value.MessageId);
    }

    private static AuthoritativeLevel Geometry(DiabloSimulation sim, uint level)
        => sim.WorldState.CapturePresentationLevelGeometry().Single(value => value.LevelId == level);

    private static AuthoritativeWorldItem Stone(DiabloWorldState world)
        => Assert.Single(world.WorldItems.Values, value => value.LevelId == 5 && value.State.ItemIndex == NativeStone);

    private static void Pickup(DiabloSimulation simulation, AuthoritativePlayerState player, AuthoritativeWorldItem item)
    {
        PlaceNextTo(player, item.PositionX, item.PositionY);
        var outcome = simulation.Execute(player, new DiabloPickupWorldItemIntent(item.EntityId), 0, [player]);
        Assert.True(outcome.Succeeded, $"Pickup native item {item.State.ItemIndex}: {outcome.Failure}");
    }

    private static void Operate(DiabloSimulation simulation, AuthoritativePlayerState player, AuthoritativeWorldObject target)
    {
        PlaceNextTo(player, target.PositionX, target.PositionY);
        var outcome = simulation.Execute(player, new DiabloOperateObjectIntent(target.EntityId), 0, [player]);
        Assert.True(outcome.Succeeded, $"Operate native object {target.NativeObjectId}: {outcome.Failure}");
    }

    private static void PlaceNextTo(AuthoritativePlayerState player, int x, int y)
    {
        player.CurrentAction = null;
        player.CombatMode = DiabloPlayerCombatMode.Stand;
        player.PositionX = x - 1;
        player.PositionY = y;
    }

    private static void EnterCatacombs(DiabloSimulation simulation, AuthoritativePlayerState player)
    {
        Stair(simulation, player, 0);
        simulation.WorldState.UnlockNativeTownWarp(AuthoritativeTownWarpUnlocks.Catacombs);
        Stair(simulation, player, 5);
    }

    internal static void Stair(DiabloSimulation simulation, AuthoritativePlayerState player, uint destination)
    {
        var command = (DiabloWorldCommandProcessor)typeof(DiabloSimulation)
            .GetField("worldCommands", System.Reflection.BindingFlags.Instance | System.Reflection.BindingFlags.NonPublic)!
            .GetValue(simulation)!;
        var from = player.LevelId;
        var exit = simulation.WorldState.World!.WarpTargets.Single(value => value.SourceLevelId == from && value.TargetLevelId == destination);
        player.CurrentAction = null;
        player.PositionX = exit.TriggerX;
        player.PositionY = exit.TriggerY;
        var result = command.ExecuteLevelTrigger(player, 0, [player]);
        Assert.True(result.Succeeded, $"Stair {from}->{destination}: {result.Failure}");
        Assert.Equal(destination, player.LevelId);
    }

    internal static DiabloContentActivation Activate(ComposedContent content, uint gameSeed, NativeQuestMode? mode)
        => DiabloModule.Instance.CathedralNativeTownProgressionContentBootstrap
            .ActivateNativeTownClass(content, 0, gameSeed, DiabloGameMode.SinglePlayer, mode);

    internal static (DiabloSimulation Simulation, Devilution.Engine.AuthoritativeSimulationRuntime<AuthoritativePlayerState, DiabloGameplayEvent> Runtime,
        AuthoritativePlayerState Player) Start(ComposedContent content, uint gameSeed = 0, NativeQuestMode? mode = NativeQuestMode.Full,
        bool combatHero = false, DiabloContentActivation? activation = null, bool startingInTown = false)
    {
        var active = activation ?? Activate(content, gameSeed, mode);
        var testStart = combatHero ? NativeTestParticipant.Parse(File.ReadAllText(Path.Combine(
            CavesMetadataTestFixture.RepositoryRoot(), "tools", "native-test-heroes", "warrior-l8.json")))
            .ToTestStart(active.Simulation.Items!, active) : null;
        // Start where a new native campaign actually starts, then use the
        // same floor admission as live play to get the exact starting tile.
        var world = active.Simulation.WorldState;
        var first = world.FindLevelGeometry(0)!;
        var spawn = DeterministicGridCrawl.FindClosestValidPosition(first.StartPositionX, first.StartPositionY, 0, 50,
            (x, y) => world.IsWalkable(0, x, y) && !world.IsOccupied(0, x, y, []));
        Assert.NotNull(spawn);
        var template = active.PlayerLoadouts.CreateTemplate("catacombs-quests", 0, null, null, null,
            startingLevelId: first.LevelId, startingPositionX: spawn.Value.X, startingPositionY: spawn.Value.Y,
            testStart: testStart);
        var runtime = active.Simulation.CreateRuntime(template);
        runtime.Write("catacombs-quests", player => player.EntityId = 0x70000001);
        runtime.AdvanceTo(1);
        var player = runtime.Read("catacombs-quests", value => value);
        if (!startingInTown) Stair(active.Simulation, player, 1);
        return (active.Simulation, runtime, player);
    }

    internal static string WriteSyntheticMaps(string profile)
    {
        var root = Directory.CreateDirectory(Path.Combine(profile, DirectoryName)).FullName;
        foreach (var name in FileNames) {
            var (width, height) = name.StartsWith("blind", StringComparison.Ordinal) ? (11, 11)
                : name.StartsWith("blood", StringComparison.Ordinal) ? (10, 16) : (7, 7);
            var bone = width == 7;
            var data = new byte[2 * (2 + width * height * (bone ? 13 : 17))];
            BinaryPrimitives.WriteUInt16LittleEndian(data, (ushort)width);
            BinaryPrimitives.WriteUInt16LittleEndian(data.AsSpan(2), (ushort)height);
            var cells = data.AsSpan(4);
            for (var i = 0; i < width * height; i++)
                BinaryPrimitives.WriteUInt16LittleEndian(cells[(2 * i)..], 3);
            if (name == "blood2.dun") {
                BinaryPrimitives.WriteUInt16LittleEndian(cells[(2 * 3 * width)..], 154);
                BinaryPrimitives.WriteUInt16LittleEndian(cells[(2 * (3 * width + 7))..], 154);
            }
            if (name == "bonestr1.dun")
                BinaryPrimitives.WriteUInt16LittleEndian(cells, 80);
            File.WriteAllBytes(Path.Combine(root, name), data);
        }
        File.WriteAllText(Path.Combine(root, ZharSpeechFileName), "60\r\n");
        return LoadDirectory(root).Fingerprint;
    }

    internal sealed class FloorAssetFixture : IDisposable
    {
        private readonly string root = Directory.CreateTempSubdirectory("catacombs-quests-").FullName;
        internal FloorAssetFixture() => Fingerprint = WriteSyntheticMaps(root);
        internal string ProfileDirectory => root;
        internal string AssetDirectory => Path.Combine(root, DirectoryName);
        internal string Fingerprint { get; }

        internal ComposedContent Bind(ContentManifest source, uint? qualifyGameSeed = null, bool libraryTrapWalls = false)
        {
            var sidecar = source.Packs.Single(pack => pack.Id == AuthoritativeCatacombsPopulationMetadata.ProfileSidecarPackId);
            var pack = sidecar;
            if (qualifyGameSeed is { } seed) {
                var assets = LoadDirectory(AssetDirectory);
                var campaign = new AuthoritativeNativeCampaign(seed, NativeQuestMode.Full, DiabloGameMode.SinglePlayer);
                var floors = Enumerable.Range(5, 4).SelectMany(depth => new[] {
                    AuthoritativeCatacombsGenerator.Generate(depth, campaign.SeedForDepth(depth), AuthoritativeCatacombsEntry.Main),
                    AuthoritativeCatacombsGenerator.Generate(depth, campaign.SeedForDepth(depth),
                        AuthoritativeCatacombsEntry.Main, null, assets.ForDepth(depth, campaign)),
                });
                pack = CavesRunTestFixture.Catacombs(NativeShrineTestFixture.CreateCathedralMetadata(), floors, libraryTrapWalls);
            }
            var mount = Directory.CreateDirectory(Path.Combine(root, "catacombs")).FullName;
            File.WriteAllText(Path.Combine(mount, ContentPackLoader.ManifestFileName),
                JsonSerializer.Serialize(new { sidecar.Id, sidecar.Version }));
            foreach (var table in pack.Tables) {
                var path = Path.Combine(mount, table.SourcePath);
                Directory.CreateDirectory(Path.GetDirectoryName(path)!);
                File.WriteAllText(path, table.ToCanonicalTsv());
            }
            var mounted = ContentPackLoader.LoadManifestDirectory(mount);
            return ComposedContent.Compose(new(source.Id, source.Version, source.Packs.Select(pack => pack == sidecar ? mounted
                : pack.Id == CathedralNativePopulationPlaytestCompiler.RuntimePackId ? AddQuestFootprints(pack) : pack)));
        }

        private static ContentPack AddQuestFootprints(ContentPack runtime)
        {
            const string path = "native-rogue-l1-inventory.tsv";
            var table = runtime.Tables.Single(row => Path.GetFileName(row.SourcePath) == path);
            var raw = NativeShrineTestFixture.CreateCathedralMetadata().Items.Catalog.Items;
            var rows = new[] { (7, 2, 2), (8, 1, 1), (10, 1, 1), (11, 1, 1), (28, 2, 3) }
                .Where(row => !table.Rows.Any(value => value.RequiredInt32("native_item_index") == row.Item1))
                .Select(row => $"{row.Item1}\t{raw.Single(value => value.NativeItemIndex == row.Item1).CursorGraphic + 12}\t{28 * row.Item2}\t{28 * row.Item3}\t{row.Item2}\t{row.Item3}");
            var footprints = TsvTable.Parse(table.SourcePath,
                table.ToCanonicalTsv() + string.Join("\n", rows));
            return new(runtime.Id, runtime.Version, runtime.Tables.Select(row => row == table ? footprints : row).ToArray(),
                runtime.Dependencies, runtime.Overlays, runtime.Schema, runtime.DependencyConstraints, runtime.Assets);
        }

        public void Dispose() => Directory.Delete(root, recursive: true);
    }
}
