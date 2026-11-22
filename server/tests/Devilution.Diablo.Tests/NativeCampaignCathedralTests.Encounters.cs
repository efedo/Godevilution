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
        var butcher = Unique(simulation, AuthoritativeCathedralQuestFloor.ButcherUnique);
        Assert.Equal(51, butcher.NativeInitialization!.Binding.NativeTypeId);
        Assert.True(simulation.WorldState.CathedralQuestSites(2)!.Floor.Butcher is not null);
        Defeat(simulation, runtime, player, butcher, ref tick);
        Assert.True(simulation.WorldState.Quests[3007].Completed);
        Assert.Single(simulation.WorldState.WorldItems.Values, item => item.State.ItemIndex == 6 && item.State.UniqueId == 0);
        Assert.DoesNotContain(butcher.EntityId, simulation.WorldState.CombatTargets.Keys);
        ValidatePublication(simulation, player, tick);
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
            Assert.False(fresh.Execute(hero, new DiabloTalkToQuestIntent(3008, snotspill.EntityId), tick, [hero]).Succeeded);
            Assert.DoesNotContain(fresh.WorldState.WorldItems.Values, item => item.State.ItemIndex == 12);
        } else {
            Assert.DoesNotContain(fresh.Execute(hero, new DiabloTalkToTownerIntent(3), ++tick, [hero]).Events,
                line => line.MessageId == 13);
            Assert.Single(fresh.WorldState.WorldItems.Values, item => item.State.ItemIndex == 13);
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
        var itemCount = sim.WorldState.WorldItems.Count;
        LeaveSight(145);
        Talk(sim, player, gharbad, 3003, 145, tick);
        Assert.Equal(itemCount + 1, sim.WorldState.WorldItems.Count);
        ValidatePublication(sim, player, tick);
        Assert.Equal(2, quest.Variable1);
        Assert.False(sim.Execute(player, new DiabloTalkToQuestIntent(3003, gharbad.EntityId), tick, [player]).Succeeded);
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
        Defeat(sim, runtime, player, gharbad, ref tick);
        Assert.True(quest.Completed);
        Assert.Equal(itemCount + 2, sim.WorldState.WorldItems.Count);

        void LeaveSight(int expectedMessage)
        {
            player.PositionX = gharbad.PositionX < 55 ? 94 : 18;
            player.PositionY = gharbad.PositionY;
            runtime.AdvanceTo(++tick);
            Assert.Equal(expectedMessage, gharbad.DialogueMessageId);
        }
    }

    private static DiabloContentActivation ActivateCathedral(uint seed, NativeQuestMode? mode)
    {
        var source = CavesRunTestFixture.Content.Manifest;
        var packs = source.Packs.Where(pack => !pack.Tables.Any(table =>
            table.SourcePath.StartsWith("native_catacombs_population/", StringComparison.Ordinal)
            || table.SourcePath.StartsWith("native_caves_population/", StringComparison.Ordinal)))
            .Select(AddTestQuestFootprints).Append(QuestPack).ToArray();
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

    private static void ValidatePublication(DiabloSimulation simulation, AuthoritativePlayerState player, ulong tick)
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

    private static void Defeat(DiabloSimulation sim, AuthoritativeSimulationRuntime<AuthoritativePlayerState, DiabloGameplayEvent> runtime,
        AuthoritativePlayerState player, AuthoritativeCombatTarget target, ref ulong tick)
    {
        target.RestoreHitPointsQ6(64, target.MaxHitPointsQ6);
        player.Life = player.LifeMaximum;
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
            runtime.AdvanceTo(tick += 16);
        }
        Assert.Contains(target.EntityId, sim.WorldState.Corpses.Keys);
    }
}
