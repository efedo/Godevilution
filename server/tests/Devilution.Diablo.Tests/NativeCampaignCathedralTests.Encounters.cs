using Devilution.Data;
using Devilution.Domain;
using Devilution.Engine;
using Devilution.Server.Gameplay;
using Devilution.Server.Protocol;
using Devilution.Server.Stores;
using Devilution.Tests;
using Xunit;

namespace Devilution.Diablo.Tests;

public sealed partial class NativeCampaignCathedralTests
{
    [Fact]
    public void GeneratedButcherRemainsACombatEncounterAndDropsHisCleaver()
    {
        var active = ActivateCathedral(0, NativeQuestMode.Full);
        var runtime = Start(active);
        var simulation = active.Simulation;
        var player = runtime.Read("quest-cathedral", value => value);
        var tick = 1UL;
        Enter(simulation, runtime, player, 1, ref tick);
        Enter(simulation, runtime, player, 2, ref tick);
        simulation.WorldState.EnableNativeAudio();
        var butcher = Unique(simulation, AuthoritativeCathedralQuestFloor.ButcherUnique);
        Assert.Equal(51, butcher.NativeInitialization!.Binding.NativeTypeId);
        Assert.True(simulation.WorldState.CathedralQuestSites(2)!.Floor.Butcher is not null);
        var deathTick = Defeat(simulation, runtime, player, butcher, ref tick);
        Assert.True(simulation.WorldState.Quests[3007].Completed);
        var cleaver = Assert.Single(simulation.WorldState.WorldItems.Values, item => item.State.ItemIndex == 6 && item.State.UniqueId == 0);
        Assert.DoesNotContain(butcher.EntityId, simulation.WorldState.CombatTargets.Keys);
        VerifyDeathReply(simulation, runtime, player, deathTick, "TheSpiritsOfTheDeadAreNowAvenged");
        ValidatePublication(simulation, player, runtime.LastAdvancedTick);

        StandBy(simulation, player, cleaver.PositionX, cleaver.PositionY);
        Assert.True(simulation.Execute(player, new DiabloPickupWorldItemIntent(cleaver.EntityId),
            runtime.LastAdvancedTick, [player]).Succeeded);
        var savedHero = simulation.CapturePlayerState(player);
        var ordinary = ActivateCathedral(0, null);
        runtime = Start(ordinary);
        var hero = runtime.Read("quest-cathedral", value => value);
        ordinary.Simulation.RestoreNewGameHero(hero, savedHero);
        Assert.Null(ordinary.Simulation.WorldState.NativeCampaign);
        tick = 1;
        Enter(ordinary.Simulation, runtime, hero, 1, ref tick);
        Enter(ordinary.Simulation, runtime, hero, 2, ref tick);
        var item = Assert.Single(hero.Inventory, value => value.ItemSeed == cleaver.ItemSeed);
        Assert.Equal((AuthoritativeCathedralQuestItems.Cleaver, AuthoritativeCathedralQuestItems.CleaverStableId),
            (item.State.ItemIndex, item.State.StableItemId));
        ValidatePublication(ordinary.Simulation, hero, tick);
    }

    [Fact]
    public void CathedralCheckpointAcceptsRangedSkeletonEmergence()
    {
        var active = ActivateCathedral(0, NativeQuestMode.Full);
        var runtime = Start(active);
        var sim = active.Simulation;
        var player = runtime.Read("quest-cathedral", value => value);
        var tick = 1UL;
        Enter(sim, runtime, player, 1, ref tick);
        Enter(sim, runtime, player, 2, ref tick);

        // A skeleton-room archer uses AI 3 in SpecialStand, just as a melee
        // skeleton uses AI 2. Write that admitted phase into a real L2 cohort.
        var state = sim.CaptureCohortState(runtime);
        var target = state.CombatTargets.First(candidate => candidate.Monster.LevelId == 2
            && candidate.NativeInitialization!.InitialState.Ai == 3);
        var native = target.NativeInitialization!;
        var tile = native.InitialState.Tile;
        var ranged = new AuthoritativeNativeInitialSpecialStand(native.Binding.NativeSlot, target.Monster.EntityId, 2,
            FrameCount: 3, TicksPerFrame: 2, FrameIndex: 1, TickCounter: 1);
        var emerging = target with {
            NativeInitialization = native with {
                SpecialAttackEffectFrame = 0,
                InitialState = native.InitialState with { Mode = 11, Flags = 0,
                    AnimTicksPerFrame = 2, AnimTickCounter = 1, AnimNumberOfFrames = 3, AnimCurrentFrame = 1 },
            },
            Monster = target.Monster with { PositionX = tile.X, PositionY = tile.Y, FuturePositionX = tile.X,
                FuturePositionY = tile.Y, Moving = false, NativeMeleeCursor = null },
        };
        var checkpoint = state with {
            CombatTargets = state.CombatTargets.Select(value => value == target ? emerging : value).ToArray(),
            NativeProgression = state.NativeProgression! with {
                InitialSpecialStand = state.NativeProgression.InitialSpecialStand.Append(ranged)
                    .OrderBy(value => value.LevelId).ThenBy(value => value.NativeSlot).ToArray(),
            },
        };

        var codec = new DiabloCohortCodec();
        var bytes = codec.Serialize(checkpoint);
        var loaded = codec.Deserialize(bytes);
        Assert.Contains(ranged, loaded.NativeProgression!.InitialSpecialStand);
        Assert.Equal(bytes, codec.Serialize(loaded));
        var wrongAi = emerging with {
            NativeInitialization = emerging.NativeInitialization! with { InitialState = emerging.NativeInitialization.InitialState with { Ai = 4 } },
        };
        Assert.Throws<InvalidDataException>(() => codec.Serialize(checkpoint with {
            CombatTargets = checkpoint.CombatTargets.Select(value => value == emerging ? wrongAi : value).ToArray(),
        }));
    }

    [Fact]
    public void BannerResyncUsesTheNativeRectanglesAndLoadsEarlierCheckpoints()
    {
        const ushort replacementTile = 22;
        var back = (X: 7, Y: 7);
        var front = (X: 6, Y: 2);
        var inside = (X: 6, Y: 3);
        // The archive-free Banner fixture has zeroes in the first two resync rectangles.
        // Add a nonzero tile to each rectangle to exercise the same native bounds.
        var pack = AuthoritativeCathedralQuestPieces.CreatePack(path => {
            var bytes = ReadQuestAsset(path);
            if (path.EndsWith("/banner1.dun", StringComparison.Ordinal)) {
                foreach (var (x, y) in new[] { back, front, inside })
                    System.Buffers.Binary.BinaryPrimitives.WriteUInt16LittleEndian(bytes.AsSpan((2 + y * 8 + x) * 2), replacementTile);
            }
            return bytes;
        }, Speech);
        var active = ActivateCathedral(1, NativeQuestMode.Full, pack);
        var runtime = Start(active);
        var sim = active.Simulation;
        var player = runtime.Read("quest-cathedral", value => value);
        var tick = 1UL;
        for (uint depth = 1; depth <= 3; depth++) Enter(sim, runtime, player, depth, ref tick);
        var codec = new DiabloCohortCodec();
        var beforeBanner = codec.Deserialize(codec.Serialize(sim.CaptureCohortState(runtime)));

        Enter(sim, runtime, player, 4, ref tick);
        var world = sim.WorldState;
        var policy = world.NativePopulationForLevel(4)!.CathedralPolicy!;
        var sites = policy.QuestSites!;
        var baseline = world.World!.Levels.Single(value => value.LevelId == 4);
        AssertTile(back, replaced: true);
        AssertTile(front, replaced: false);
        AssertTile(inside, replaced: false);

        var snotspill = Unique(sim, AuthoritativeCathedralQuestFloor.SnotspillUnique);
        Talk(sim, player, snotspill, 3008, 20, tick);
        Assert.Equal(2, world.NativeBannerPhase);
        AssertTile(back, replaced: true);
        AssertTile(front, replaced: true);
        AssertTile(inside, replaced: false);
        var checkpoint = codec.Serialize(sim.CaptureCohortState(runtime));
        var restored = active.CohortCandidateFactory!(codec.Deserialize(checkpoint));
        Assert.Equal(checkpoint, codec.Serialize(restored.Simulation.CaptureCohortState(restored.CreateRuntime())));

        var chest = Assert.Single(world.Objects.Values, item => item.NativeObjectId == 97);
        StandBy(sim, player, chest.PositionX, chest.PositionY);
        Assert.True(sim.Execute(player, new DiabloOperateObjectIntent(chest.EntityId), tick, [player]).Succeeded);
        var sign = Assert.Single(world.WorldItems.Values, item => item.State.ItemIndex == AuthoritativeCathedralQuestItems.Sign);
        StandBy(sim, player, sign.PositionX, sign.PositionY);
        Assert.True(sim.Execute(player, new DiabloPickupWorldItemIntent(sign.EntityId), tick, [player]).Succeeded);
        Talk(sim, player, snotspill, 3008, 22, tick);
        runtime.AdvanceTo(tick + (ulong)sites.Floor.SnotspillSpeechTicks + 1);
        Assert.Equal(3, world.NativeBannerPhase);
        AssertTile(inside, replaced: true);

        var legacy = active.CohortCandidateFactory!(beforeBanner);
        var legacySim = legacy.Simulation;
        legacySim.UseSoundRandomForReplay(8);
        runtime = legacy.CreateRuntime(forReplay: true);
        player = runtime.Read("quest-cathedral", value => value);
        tick = beforeBanner.Tick;
        Enter(legacySim, runtime, player, 4, ref tick);
        Talk(legacySim, player, Unique(legacySim, AuthoritativeCathedralQuestFloor.SnotspillUnique), 3008, 20, tick);
        var oldBytes = codec.Serialize(legacySim.CaptureCohortState(runtime));
        Assert.Equal(baseline.NativePieceLayer, legacySim.WorldState.FindLevelGeometry(4)!.NativePieceLayer);
        var old = active.CohortCandidateFactory!(codec.Deserialize(oldBytes));
        runtime = old.CreateRuntime();
        Assert.Equal(oldBytes, codec.Serialize(old.Simulation.CaptureCohortState(runtime)));
        Assert.Equal(policy.Bindings.AutomapTiles,
            old.Simulation.WorldState.CapturePresentationLevelGeometry().Single(level => level.LevelId == 4).NativeAutomapTiles);
        player = runtime.Read("quest-cathedral", value => value);
        tick = runtime.LastAdvancedTick;
        Enter(old.Simulation, runtime, player, 3, ref tick);
        Enter(old.Simulation, runtime, player, 4, ref tick);
        Assert.Equal(restored.Simulation.WorldState.FindLevelGeometry(4)!.NativePieceLayer,
            old.Simulation.WorldState.FindLevelGeometry(4)!.NativePieceLayer);

        void AssertTile((int X, int Y) tile, bool replaced)
        {
            var raw = sites.RoomWorld(tile.X * 2, tile.Y * 2);
            Assert.True(policy.QuestGeometry!.Pieces.TryGet(replacementTile - 1, out var piece));
            var position = raw.Y * baseline.Width + raw.X;
            Assert.NotEqual(piece.NorthWestPieceId, baseline.NativePieceLayer[position]);
            var revealed = world.FindLevelGeometry(4)!;
            Assert.Equal(replaced ? piece.NorthWestPieceId : baseline.NativePieceLayer[position],
                revealed.NativePieceLayer[position]);
            Assert.Equal(replaced, revealed.BlockedCells.Contains(position));
            var automap = world.CapturePresentationLevelGeometry().Single(level => level.LevelId == 4).NativeAutomapTiles;
            var mapCell = (sites.Room!.Value.Y + tile.Y) * 40 + sites.Room.Value.X + tile.X;
            Assert.Equal(replaced ? replacementTile : policy.Bindings.AutomapTiles[mapCell], automap[mapCell]);
        }
    }

    [Theory]
    [InlineData(false, 0U)]
    [InlineData(true, 1U)]
    public void BannerBranchesColdResumeWithTheOpenedRoomAndNoSecondReward(bool giveSnotspill, uint seed)
    {
        var active = ActivateCathedral(seed, NativeQuestMode.Full);
        var runtime = Start(active);
        var simulation = active.Simulation;
        var player = runtime.Read("quest-cathedral", value => value);
        var tick = 1UL;
        for (uint depth = 1; depth <= 4; depth++) Enter(simulation, runtime, player, depth, ref tick);

        var world = simulation.WorldState;
        var closed = world.CapturePresentationLevelGeometry().Single(level => level.LevelId == 4);
        var snotspill = Unique(simulation, AuthoritativeCathedralQuestFloor.SnotspillUnique);
        var chest = Assert.Single(world.Objects.Values, item => item.NativeObjectId == 97);
        StandBy(simulation, player, chest.PositionX, chest.PositionY);
        Assert.False(simulation.Execute(player, new DiabloOperateObjectIntent(chest.EntityId), tick, [player]).Succeeded);
        Talk(simulation, player, snotspill, 3008, 20, tick);
        Assert.Equal(2, world.Quests[3008].Variable1);
        Assert.False(closed.NativeTransparency.SequenceEqual(world.FindLevelGeometry(4)!.NativeTransparency));
        StandBy(simulation, player, chest.PositionX, chest.PositionY);
        Assert.True(simulation.Execute(player, new DiabloOperateObjectIntent(chest.EntityId), tick, [player]).Succeeded);
        Assert.True(chest.Activated);
        var sign = Assert.Single(world.WorldItems.Values, item => item.State.ItemIndex == AuthoritativeCathedralQuestItems.Sign);
        StandBy(simulation, player, sign.PositionX, sign.PositionY);
        Assert.True(simulation.Execute(player, new DiabloPickupWorldItemIntent(sign.EntityId), tick, [player]).Succeeded);
        Assert.Contains(player.Inventory, item => item.State.ItemIndex == AuthoritativeCathedralQuestItems.Sign);

        if (giveSnotspill) {
            Talk(simulation, player, snotspill, 3008, 22, tick);
            Assert.Equal(2, world.Quests[3008].Variable1);
            runtime.AdvanceTo(++tick);
            Assert.Equal(2, world.Quests[3008].Variable1);
            tick += 4;
            runtime.AdvanceTo(tick);
            Assert.Equal(3, world.Quests[3008].Variable1);
            Assert.Equal(AuthoritativeMonsterDialogueState.Combat, snotspill.DialogueState);
        } else {
            player.PositionX = snotspill.PositionX < 55 ? 94 : 18;
            player.PositionY = snotspill.PositionY;
            runtime.AdvanceTo(++tick);
            Assert.Equal(21, snotspill.DialogueMessageId);
            for (uint depth = 3; ; depth--) {
                Enter(simulation, runtime, player, depth, ref tick);
                if (depth == 0) break;
            }
            StandBy(simulation, player, 55, 62);
            var ogden = new DiabloTalkToTownerIntent(3);
            Assert.Equal(1, simulation.Execute(player, ogden, tick, [player]).Events.Single().MessageId);
            Assert.Equal(12, simulation.Execute(player, ogden, tick, [player]).Events.Single().MessageId);
            Assert.Equal(13, simulation.Execute(player, ogden, tick, [player]).Events.Single().MessageId);
            var crest = Assert.Single(world.WorldItems.Values, item => item.State.ItemIndex == AuthoritativeCathedralQuestItems.Crest);
            Assert.Equal(-3, crest.State.ArmorClass);
            Assert.Equal(3, AuthoritativeEquipmentStatRules.CalculateArmorClass(0, 30,
                [new EquippedStoreItem(0, crest.ItemSeed, crest.State with { StatFlag = true })], items: simulation.Items));
        }

        Assert.DoesNotContain(player.Inventory, item => item.State.ItemIndex == 12);
        Assert.True(world.Quests[3008].Completed);
        Assert.Equal(3, world.Quests[3008].Variable1);
        var codec = new DiabloCohortCodec();
        var bytes = codec.Serialize(simulation.CaptureCohortState(runtime));
        var restored = ActivateCathedral(seed, null).CohortCandidateFactory!(codec.Deserialize(bytes));
        var freshRuntime = restored.CreateRuntime();
        Assert.Equal(bytes, codec.Serialize(restored.Simulation.CaptureCohortState(freshRuntime)));
        var fresh = restored.Simulation;
        var hero = freshRuntime.Read("quest-cathedral", value => value);
        var openedRoom = world.CapturePresentationLevelGeometry().Single(level => level.LevelId == 4);
        Assert.False(closed.NativeAutomapTiles.SequenceEqual(openedRoom.NativeAutomapTiles));
        var restoredRoom = fresh.WorldState.CapturePresentationLevelGeometry().Single(level => level.LevelId == 4);
        Assert.Equal(openedRoom.NativePieceLayer, restoredRoom.NativePieceLayer);
        Assert.Equal(openedRoom.NativeTransparency, restoredRoom.NativeTransparency);
        Assert.Equal(openedRoom.NativeAutomapTiles, restoredRoom.NativeAutomapTiles);
        ValidatePublication(fresh, hero, tick);
        Assert.True(fresh.WorldState.Objects[chest.EntityId].Activated);
        Assert.True(fresh.WorldState.Quests[3008].Completed);
        if (giveSnotspill) {
            StandBy(fresh, hero, chest.PositionX, chest.PositionY);
            Assert.False(fresh.Execute(hero, new DiabloOperateObjectIntent(chest.EntityId), ++tick, [hero]).Succeeded);
            var restoredSnotspill = fresh.WorldState.CombatTargets[snotspill.EntityId];
            StandBy(fresh, hero, restoredSnotspill.PositionX, restoredSnotspill.PositionY);
            Assert.InRange(Math.Max(Math.Abs(hero.PositionX - restoredSnotspill.PositionX),
                Math.Abs(hero.PositionY - restoredSnotspill.PositionY)), 1, 1);
            Assert.False(fresh.Execute(hero, new DiabloTalkToQuestIntent(3008, restoredSnotspill.EntityId), tick, [hero]).Succeeded);
            Assert.DoesNotContain(fresh.WorldState.WorldItems.Values, item => item.State.ItemIndex == 12);
        } else {
            Assert.DoesNotContain(fresh.Execute(hero, new DiabloTalkToTownerIntent(3), ++tick, [hero]).Events,
                line => line.MessageId == 13);
            Assert.Single(fresh.WorldState.WorldItems.Values, item => item.State.ItemIndex == 13);

            // Keep the end of BANNER11 outside vision independently of the arrival stair's position.
            var restoredSnotspill = fresh.WorldState.CombatTargets[snotspill.EntityId];
            hero.LevelId = restoredSnotspill.LevelId;
            var position = (restoredSnotspill.PositionX, restoredSnotspill.PositionY);
            hero.PositionX = position.PositionX < 55 ? 94 : 18;
            hero.PositionY = position.PositionY;
            restoredSnotspill.RestoreActiveForTicks(0);
            freshRuntime.AdvanceTo(++tick);
            Assert.Equal(AuthoritativeMonsterDialogueState.Combat, restoredSnotspill.DialogueState);
            Assert.Equal(0, restoredSnotspill.DialogueMessageId);
            Assert.Equal(0, restoredSnotspill.ActiveForTicks);

            // A prior sighting can leave an activity window. FallenAi still must not run.
            restoredSnotspill.RestoreActiveForTicks(200);
            restoredSnotspill.RestoreFallenRally(20);
            for (var step = 0; step < 12; step++)
                freshRuntime.AdvanceTo(++tick);
            Assert.Equal(position, (restoredSnotspill.PositionX, restoredSnotspill.PositionY));
            Assert.Equal(position, (restoredSnotspill.FuturePositionX, restoredSnotspill.FuturePositionY));
            Assert.Equal(20, restoredSnotspill.FallenRallyTicks);
        }
    }

    [Fact]
    public void GharbadGivesOneItemThenSpeaksAndDiesInCombat()
    {
        var active = ActivateCathedral(0, NativeQuestMode.Full);
        var runtime = Start(active);
        var sim = active.Simulation;
        var player = runtime.Read("quest-cathedral", value => value);
        var tick = 1UL;
        for (uint depth = 1; depth <= 4; depth++) Enter(sim, runtime, player, depth, ref tick);
        var gharbad = Unique(sim, AuthoritativeCathedralQuestFloor.GharbadUnique);
        var quest = sim.WorldState.Quests[3003];
        Assert.Equal(144, gharbad.DialogueMessageId);
        Assert.False(quest.Logged);
        Talk(sim, player, gharbad, 3003, 144, tick);
        Assert.True(quest.Logged);
        var initialItems = sim.WorldState.WorldItems.Keys.ToHashSet();
        var itemCount = initialItems.Count;
        LeaveSight(145);
        Talk(sim, player, gharbad, 3003, 145, tick);
        Assert.Equal(itemCount + 1, sim.WorldState.WorldItems.Count);
        ValidatePublication(sim, player, tick);
        Assert.Equal(2, quest.Variable1);
        var gift = Assert.Single(sim.WorldState.WorldItems.Values, item => !initialItems.Contains(item.EntityId));
        var codec = new DiabloCohortCodec();
        var bytes = codec.Serialize(sim.CaptureCohortState(runtime));
        var restored = ActivateCathedral(0, null).CohortCandidateFactory!(codec.Deserialize(bytes));
        sim = restored.Simulation;
        runtime = restored.CreateRuntime();
        Assert.Equal(bytes, codec.Serialize(sim.CaptureCohortState(runtime)));
        player = runtime.Read("quest-cathedral", value => value);
        gharbad = Unique(sim, AuthoritativeCathedralQuestFloor.GharbadUnique);
        quest = sim.WorldState.Quests[3003];
        StandBy(sim, player, gharbad.PositionX, gharbad.PositionY);
        Assert.False(sim.Execute(player, new DiabloTalkToQuestIntent(3003, gharbad.EntityId), tick, [player]).Succeeded);
        var retainedGift = Assert.Single(sim.WorldState.WorldItems.Values, item => !initialItems.Contains(item.EntityId));
        Assert.Equal((gift.EntityId, gift.ItemSeed, gift.State.StableItemId),
            (retainedGift.EntityId, retainedGift.ItemSeed, retainedGift.State.StableItemId));
        LeaveSight(146);
        Talk(sim, player, gharbad, 3003, 146, tick);
        LeaveSight(147);
        Talk(sim, player, gharbad, 3003, 147, tick);
        runtime.AdvanceTo(++tick);
        Assert.Equal(4, quest.Variable1);
        tick += 3;
        runtime.AdvanceTo(tick);
        Assert.Equal(5, quest.Variable1);
        Assert.Equal(AuthoritativeMonsterDialogueState.Combat, gharbad.DialogueState);
        sim.WorldState.EnableNativeAudio();
        var deathTick = Defeat(sim, runtime, player, gharbad, ref tick);
        Assert.True(quest.Completed);
        Assert.Equal(itemCount + 2, sim.WorldState.WorldItems.Count);
        VerifyDeathReply(sim, runtime, player, deathTick, "ImNotImpressed");

        void LeaveSight(int expectedMessage)
        {
            player.PositionX = gharbad.PositionX < 55 ? 94 : 18;
            player.PositionY = gharbad.PositionY;
            runtime.AdvanceTo(++tick);
            Assert.Equal(expectedMessage, gharbad.DialogueMessageId);
        }
    }

    private static DiabloContentActivation ActivateCathedral(uint seed, NativeQuestMode? mode, ContentPack? questPack = null)
    {
        var source = CavesRunTestFixture.Content.Manifest;
        var packs = source.Packs.Where(pack => !pack.Tables.Any(table =>
            table.SourcePath.StartsWith("native_catacombs_population/", StringComparison.Ordinal)
            || table.SourcePath.StartsWith("native_caves_population/", StringComparison.Ordinal)))
            .Select(AddTestQuestFootprints).Append(questPack ?? QuestPack).ToArray();
        var content = ComposedContent.Compose(new(source.Id, source.Version, packs));
        return DiabloModule.Instance.CathedralNativeTownProgressionContentBootstrap
            .ActivateNativeTownClass(content, 0, seed, DiabloGameMode.SinglePlayer, mode);
    }

    internal static ContentPack AddTestQuestFootprints(ContentPack pack)
    {
        var footprints = pack.Tables.SingleOrDefault(table => table.SourcePath.EndsWith("native-rogue-l1-inventory.tsv", StringComparison.Ordinal));
        if (footprints is null) return pack;
        var indices = new[] { AuthoritativeCathedralQuestItems.Cleaver, AuthoritativeCathedralQuestItems.Sign, AuthoritativeCathedralQuestItems.Crest };
        var source = NativeShrineTestFixture.CreateCathedralMetadata().Items.Catalog.Items;
        var replacement = TsvTable.Parse(footprints.SourcePath, footprints.ToCanonicalTsv()
            + string.Concat(indices.Where(index => !footprints.Rows.Any(row => row.RequiredInt32("native_item_index") == index))
                .Select(index => $"{index}\t{source.Single(item => item.NativeItemIndex == index).CursorGraphic + 12}\t28\t28\t1\t1\n")));
        return new(pack.Id, pack.Version, pack.Tables.Select(table => table == footprints ? replacement : table).ToArray(),
            pack.Dependencies, pack.Overlays, pack.Schema, pack.DependencyConstraints, pack.Assets);
    }

    private static AuthoritativeSimulationRuntime<AuthoritativePlayerState, DiabloGameplayEvent> Start(DiabloContentActivation active)
    {
        var heroPath = Path.GetFullPath(Path.Combine(Fixtures, "..", "..", "tools", "native-test-heroes", "warrior-l8.json"));
        var hero = NativeTestParticipant.Parse(File.ReadAllText(heroPath)).ToTestStart(active.Simulation.Items!, active);
        var template = active.PlayerLoadouts.CreateTemplate("quest-cathedral", 0, null, null, null,
            startingLevelId: 0, startingPositionX: 24, startingPositionY: 31, testStart: hero);
        var runtime = active.Simulation.CreateRuntime(template);
        runtime.Write("quest-cathedral", player => player.EntityId = 0x70000001);
        return runtime;
    }

    private static void Enter(DiabloSimulation sim, AuthoritativeSimulationRuntime<AuthoritativePlayerState, DiabloGameplayEvent> runtime,
        AuthoritativePlayerState player, uint depth, ref ulong tick)
    {
        var world = sim.WorldState;
        var route = world.World!.WarpTargets.Single(warp => warp.SourceLevelId == player.LevelId && warp.TargetLevelId == depth);
        StandBy(sim, player, route.TriggerX, route.TriggerY);
        var result = sim.Execute(player, new DiabloMoveIntent(route.TriggerX - player.PositionX, route.TriggerY - player.PositionY),
            ++tick, [player]);
        Assert.True(result.Succeeded, $"L{player.LevelId}->L{depth} {result.Failure}");
        tick += 12;
        runtime.AdvanceTo(tick);
        Assert.Equal(depth, player.LevelId);
    }

    internal static void ValidatePublication(DiabloSimulation simulation, AuthoritativePlayerState player, ulong tick)
    {
        var world = simulation.WorldState;
        var scene = DiabloProtocolMapper.ToProtocolSnapshot(simulation.CaptureSnapshot(player, tick),
            spells: simulation.Spells, items: simulation.Items, levelGeometry: world.CapturePresentationLevelGeometry(),
            warpTargets: world.World!.WarpTargets);
        AuthoritativeSnapshotValidator.Validate(scene);
        if (scene.WorldItems.SingleOrDefault(item => item.State.StableItemId == AuthoritativeCathedralQuestItems.CrestStableId) is { } crest) {
            Assert.Equal(-3, crest.State.ArmorClass);
            crest.State.ArmorClass = -4;
            Assert.Throws<InvalidDataException>(() => AuthoritativeSnapshotValidator.Validate(scene));
        }
    }

    private static AuthoritativeCombatTarget Unique(DiabloSimulation sim, int id)
        => Assert.Single(sim.WorldState.CombatTargets.Values, target => target.NativeInitialization!.Binding.NativeUniqueId == id);

    private static void StandBy(DiabloSimulation sim, AuthoritativePlayerState player, int x, int y)
    {
        var world = sim.WorldState;
        var cell = (from dx in new[] { 0, -1, 1 } from dy in new[] { -1, 1, 0 }
                    let position = (X: x + dx, Y: y + dy)
                    where (dx != 0 || dy != 0) && world.IsWalkable(player.LevelId, position.X, position.Y)
                        && !world.IsOccupied(player.LevelId, position.X, position.Y, [player], player.EntityId)
                    select position).First();
        player.PositionX = cell.X;
        player.PositionY = cell.Y;
    }

    private static void Talk(DiabloSimulation sim, AuthoritativePlayerState player, AuthoritativeCombatTarget target,
        uint quest, int message, ulong tick)
    {
        StandBy(sim, player, target.PositionX, target.PositionY);
        var result = sim.Execute(player, new DiabloTalkToQuestIntent(quest, target.EntityId), tick, [player]);
        Assert.True(result.Succeeded, $"Quest {quest} message {message}: {result.Failure}");
        Assert.Equal(message, Assert.Single(result.Events).MessageId);
    }

    internal static ulong Defeat(DiabloSimulation sim, AuthoritativeSimulationRuntime<AuthoritativePlayerState, DiabloGameplayEvent> runtime,
        AuthoritativePlayerState player, AuthoritativeCombatTarget target, ref ulong tick)
    {
        target.RestoreHitPointsQ6(64, target.MaxHitPointsQ6);
        player.Life = player.LifeMaximum;
        ulong? deathTick = null;
        for (var swing = 0; swing < 30 && sim.WorldState.CombatTargets.ContainsKey(target.EntityId); swing++) {
            if (player.CombatMode != DiabloPlayerCombatMode.Stand) {
                // Let an ordinary hit/block settle out of the monster's attack range before trying again.
                player.PositionX = target.PositionX < 55 ? 94 : 18;
                player.PositionY = target.PositionY;
                runtime.AdvanceTo(tick += 12);
            }
            player.Life = player.LifeMaximum;
            StandBy(sim, player, target.FuturePositionX, target.FuturePositionY);
            var result = sim.Execute(player, new DiabloAttackIntent(target.EntityId), ++tick, [player]);
            Assert.True(result.Succeeded || result.Failure is DiabloRuleFailure.InvalidTarget or DiabloRuleFailure.NotAllowed,
                $"Unexpected attack rejection {result.Failure} at tick {tick}.");
            var endTick = tick + 16;
            while (tick < endTick) {
                runtime.AdvanceTo(++tick);
                if (target.HitPointsQ6 == 0) deathTick ??= tick;
                if (sim.WorldState.Corpses.ContainsKey(target.EntityId))
                    return deathTick ?? throw new InvalidOperationException("The corpse appeared before the lethal hit.");
            }
        }
        Assert.Fail($"Native monster {target.EntityId} survived the melee encounter.");
        return 0;
    }

    private static void VerifyDeathReply(DiabloSimulation sim,
        AuthoritativeSimulationRuntime<AuthoritativePlayerState, DiabloGameplayEvent> runtime,
        AuthoritativePlayerState player, ulong deathTick, string speech)
    {
        var voice = DiabloNativeAudioCatalog.Hero(player.CharacterClassId, speech);
        Assert.False(string.IsNullOrEmpty(voice) || voice == "None");
        var sound = "sfx/" + voice;
        runtime.AdvanceTo(deathTick + 29);
        Assert.DoesNotContain(sim.WorldState.DrainNativeAudio(player.EntityId), cue => cue.SoundId == sound);
        runtime.AdvanceTo(deathTick + 30);
        var reply = Assert.Single(sim.WorldState.DrainNativeAudio(player.EntityId), cue => cue.SoundId == sound);
        Assert.Equal((deathTick + 30, player.EntityId, player.LevelId), (reply.Tick, reply.RecipientId, reply.LevelId));
    }
}
