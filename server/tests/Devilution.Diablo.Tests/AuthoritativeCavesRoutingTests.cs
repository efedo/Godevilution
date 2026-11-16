using Devilution.Data;
using Devilution.Domain;
using Devilution.Engine;
using Devilution.Server.Stores;
using Devilution.Tests;
using Xunit;

namespace Devilution.Diablo.Tests;

public sealed class AuthoritativeCavesRoutingTests
{
    [Theory] [InlineData(9)] [InlineData(10)] [InlineData(11)] [InlineData(12)]
    public void NativeStairTriggersAndBothArrivalDirectionsComeFromL3Minisets(int depth)
    {
        var metadata = CavesMetadataTestFixture.Load(CavesMetadataTestFixture.CreateTables(population: true));
        var caves = new AuthoritativeCavesNativeDepths(metadata);
        var l8 = new AuthoritativeCathedralLevel1RoutePoints(new(20, 20), new(30, 30), new(20, 21), new(30, 31));
        var warps = caves.CreateWarps(l8, false);
        Assert.Equal(10, warps.Count);
        var main = AuthoritativeCavesGenerator.Generate(depth, caves.Seed, AuthoritativeCavesEntry.Main);
        var previous = AuthoritativeCavesGenerator.Generate(depth, caves.Seed, AuthoritativeCavesEntry.Previous);
        var fine = AuthoritativeCavesGeometryMaterializer.Materialize((uint)depth, main, metadata, "test").Level;
        var down = warps.Single(w => w.SourceLevelId == depth - 1 && w.TargetLevelId == depth);
        Assert.Equal(main.EntryPosition, new(down.TargetX, down.TargetY));
        var up = warps.Single(w => w.SourceLevelId == depth && w.TargetLevelId == depth - 1);
        Assert.Equal((ushort)170, fine.NativePieceLayer[up.TriggerY * 112 + up.TriggerX]);
        if (depth == 9) Assert.Equal((30, 30), (down.TriggerX, down.TriggerY));
        else {
            var back = warps.Single(w => w.SourceLevelId == depth + 0 && w.TargetLevelId == depth - 1);
            var preceding = AuthoritativeCavesGenerator.Generate(depth - 1, caves.Seed, AuthoritativeCavesEntry.Previous);
            Assert.Equal(preceding.EntryPosition, new(back.TargetX, back.TargetY));
        }
        if (depth < 12) {
            var back = warps.Single(w => w.SourceLevelId == depth + 1 && w.TargetLevelId == depth);
            Assert.Equal(previous.EntryPosition, new(back.TargetX, back.TargetY));
        }
        Assert.DoesNotContain(warps, w => w.TargetLevelId == 13);
    }

    [Theory] [InlineData(0U)] [InlineData(1U)] [InlineData(2U)] [Trait("Category", "Slow")]
    public void AllClassesDescendToL12RestoreColdAndReturnByTheCavesTownWarp(uint classId)
    {
        var activation = CavesRunTestFixture.Activate(classId);
        var (runtime, player) = Start(activation, classId);
        var world = activation.Simulation.WorldState;
        Assert.False(world.IsNativeTownWarpOpen(AuthoritativeTownWarpUnlocks.Caves));
        Assert.DoesNotContain(world.PublishedWarpTargets!, w => w.SourceLevelId == 0 && w.TargetLevelId == 9);
        for (uint level = 0; level < 12; level++) Use(activation.Simulation, player, level, level + 1);
        Assert.Equal(Enumerable.Range(2, 11).Select(i => (uint)i), world.CaptureNativeFloorEntries()!.Select(e => e.LevelId));
        var door = world.Objects.Values.First(o => o.LevelId == 12 && o.NativeObjectId is 74 or 75);
        player.CurrentAction = null; player.CombatMode = DiabloPlayerCombatMode.Stand; player.CombatModeEndTick = 0;
        player.PositionX = door.PositionX + 1; player.PositionY = door.PositionY;
        Assert.True(Commands(activation.Simulation).Execute(player, new DiabloOperateObjectIntent(door.EntityId), 0, [player]).Succeeded);
        Assert.True(door.MissilePassable);
        var (fresh, restored, restoredPlayer) = Restore(activation, runtime);
        Assert.True(fresh.WorldState.Objects[door.EntityId].MissilePassable);
        for (uint level = 12; level > 8; level--) Use(fresh, restoredPlayer, level, level - 1);
        Use(fresh, restoredPlayer, 8, 9);
        Assert.False(fresh.WorldState.IsNativeTownWarpOpen(AuthoritativeTownWarpUnlocks.Caves));
        Use(fresh, restoredPlayer, 9, 0);
        Assert.Equal((18, 69), (restoredPlayer.PositionX, restoredPlayer.PositionY));
        Assert.True(fresh.WorldState.IsNativeTownWarpOpen(AuthoritativeTownWarpUnlocks.Caves));
        var warp = fresh.WorldState.World!.WarpTargets.Single(w => w.SourceLevelId == 0 && w.TargetLevelId == 9);
        var generated = AuthoritativeCavesGenerator.Generate(9, 2588, AuthoritativeCavesEntry.TownWarpDown);
        Assert.Equal(generated.EntryPosition, new(warp.TargetX, warp.TargetY));
        Use(fresh, restoredPlayer, 0, 9);
        Assert.Equal(1U, restoredPlayer.CharacterLevel); // Single-player has no clvl gate.
        Use(fresh, restoredPlayer, 9, 0);
        var last = new DiabloCohortCodec().Serialize(fresh.CaptureCohortState(restored));
        var cold = CavesRunTestFixture.Activate(classId).CohortCandidateFactory!(new DiabloCohortCodec().Deserialize(last));
        Assert.Equal(last, new DiabloCohortCodec().Serialize(cold.Simulation.CaptureCohortState(cold.CreateRuntime())));
    }

    [Theory] [InlineData(12U, false)] [InlineData(13U, true)] [Trait("Category", "Slow")]
    public void MultiplayerCavesShortcutUsesNativeLevel13GateAndEastRefusal(uint characterLevel, bool allowed)
    {
        var activation = CavesRunTestFixture.Activate(mode: DiabloGameMode.Multiplayer);
        var (runtime, player) = Start(activation, 0);
        player.CharacterLevel = characterLevel;
        var world = activation.Simulation.WorldState;
        var warp = world.PublishedWarpTargets!.Single(w => w.SourceLevelId == 0 && w.TargetLevelId == 9);
        Assert.Equal(13U, warp.RequiredCharacterLevel);
        player.PositionX = warp.TriggerX; player.PositionY = warp.TriggerY;
        var result = Commands(activation.Simulation).ExecuteLevelTrigger(player, 0, [player]);
        Assert.Equal(allowed, result.Succeeded);
        if (!allowed) {
            Assert.Equal(DiabloRuleFailure.NotAllowed, result.Failure);
            Assert.Equal(0U, player.LevelId);
            Assert.Empty(world.CaptureNativeFloorEntries()!);
            Assert.Equal((1, 0), AuthoritativeNativePlayerPathfinder.GetDisplacement(Assert.Single(player.NativeWalkPath!.Directions)));
        } else {
            Assert.Equal(9U, player.LevelId);
            Assert.Equal(AuthoritativeCatacombsEntry.TownWarpDown, Assert.Single(world.CaptureNativeFloorEntries()!).DungeonEntry);
            var (cold, resumed, joined) = Restore(activation, runtime);
            Use(cold, joined, 9, 8);
            var previous = Assert.Single(cold.WorldState.CaptureNativeFloorEntries()!, e => e.LevelId == 8);
            Assert.Equal(AuthoritativeCatacombsEntry.Previous, previous.DungeonEntry);
            var codec = new DiabloCohortCodec();
            var bytes = codec.Serialize(cold.CaptureCohortState(resumed));
            var again = CavesRunTestFixture.Activate(mode: DiabloGameMode.Multiplayer).CohortCandidateFactory!(codec.Deserialize(bytes));
            Assert.Equal(bytes, codec.Serialize(again.Simulation.CaptureCohortState(again.CreateRuntime())));
        }
    }

    [Fact] [Trait("Category", "Slow")]
    public void PreCavesRunRetainsItsExactCohortAndCanonicalHashOnTheNewProfile()
    {
        var legacy = CavesRunTestFixture.Activate(legacy: true);
        var (runtime, player) = Start(legacy, 0);
        for (uint level = 0; level < 8; level++) Use(legacy.Simulation, player, level, level + 1);
        var codec = new DiabloCohortCodec();
        var captured = legacy.Simulation.CaptureCohortState(runtime);
        var bytes = codec.Serialize(captured);
        Assert.DoesNotContain(legacy.Simulation.WorldState.World!.WarpTargets, w => w.TargetLevelId == 9);
        var fresh = CavesRunTestFixture.Activate();
        Assert.Contains(fresh.Simulation.WorldState.World!.WarpTargets, w => w.SourceLevelId == 8 && w.TargetLevelId == 9);
        var candidate = fresh.CohortCandidateFactory!(codec.Deserialize(bytes));
        var restored = candidate.Simulation.CaptureCohortState(candidate.CreateRuntime());
        Assert.Equal(bytes, codec.Serialize(restored));
        Assert.DoesNotContain(candidate.Simulation.WorldState.World!.WarpTargets, w => w.TargetLevelId == 9);
    }

    internal static (AuthoritativeSimulationRuntime<AuthoritativePlayerState, DiabloGameplayEvent>, AuthoritativePlayerState) Start(DiabloContentActivation activation, uint classId)
    {
        var runtime = activation.Simulation.CreateRuntime(activation.PlayerLoadouts.CreateTemplate("caves", classId, null, null, null, 0));
        runtime.Write("caves", p => p.EntityId = 0x70000001);
        return (runtime, runtime.Read("caves", p => p));
    }
    internal static void Use(DiabloSimulation simulation, AuthoritativePlayerState player, uint from, uint to)
    {
        Assert.Equal(from, player.LevelId);
        var route = simulation.WorldState.World!.WarpTargets.Single(w => w.SourceLevelId == from && w.TargetLevelId == to);
        player.CurrentAction = null; player.NativeWalkPath = null; player.CombatMode = DiabloPlayerCombatMode.Stand; player.CombatModeEndTick = 0;
        player.PositionX = route.TriggerX; player.PositionY = route.TriggerY;
        var result = Commands(simulation).ExecuteLevelTrigger(player, 0, [player]);
        Assert.True(result.Succeeded, $"Stair {from}->{to}: {result.Failure}");
        Assert.Equal(to, player.LevelId);
    }
    internal static DiabloWorldCommandProcessor Commands(DiabloSimulation simulation) => (DiabloWorldCommandProcessor)typeof(DiabloSimulation)
        .GetField("worldCommands", System.Reflection.BindingFlags.Instance | System.Reflection.BindingFlags.NonPublic)!.GetValue(simulation)!;
    private static (DiabloSimulation, AuthoritativeSimulationRuntime<AuthoritativePlayerState, DiabloGameplayEvent>, AuthoritativePlayerState) Restore(
        DiabloContentActivation activation, AuthoritativeSimulationRuntime<AuthoritativePlayerState, DiabloGameplayEvent> runtime)
    {
        var codec = new DiabloCohortCodec();
        var captured = activation.Simulation.CaptureCohortState(runtime);
        captured.ValidateShape();
        var bytes = codec.Serialize(captured);
        var fresh = CavesRunTestFixture.Activate(captured.Participants.Single().Player.CharacterClassId, captured.Configuration.GameMode);
        var candidate = fresh.CohortCandidateFactory!(codec.Deserialize(bytes));
        var restored = candidate.CreateRuntime();
        Assert.Equal(bytes, codec.Serialize(candidate.Simulation.CaptureCohortState(restored)));
        return (candidate.Simulation, restored, restored.Read("caves", p => p));
    }
}
