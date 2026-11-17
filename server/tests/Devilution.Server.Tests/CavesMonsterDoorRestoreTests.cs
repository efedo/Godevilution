using System.Reflection;
using Devilution.Diablo;
using Devilution.Engine;
using Devilution.Protocol.V1;
using Devilution.Server.Host;
using Devilution.Server.Protocol;
using Devilution.Server.Snapshots;
using Devilution.Server.Stores;
using Devilution.Tests;
using Devilution.Client.Protocol;
using Google.Protobuf;
using Xunit;

namespace Devilution.Server.Tests;

public sealed class CavesMonsterDoorRestoreTests
{
    [Theory] [InlineData(74)] [InlineData(75)] [Trait("Category", "Slow")]
    public void MonsterOpenedTrappedCavesDoorPublishesAndRestoresOnAFreshHost(int type)
    {
        var activation = CavesRunTestFixture.Activate(cavesSeed: 1); var simulation = activation.Simulation;
        var runtime = simulation.CreateRuntime(activation.PlayerLoadouts.CreateTemplate("monster-door", 0, null, null, null, 0));
        runtime.Write("monster-door", p => p.EntityId = 0x70000001);
        var player = runtime.Read("monster-door", p => p);
        var commands = (DiabloWorldCommandProcessor)typeof(DiabloSimulation)
            .GetField("worldCommands", BindingFlags.Instance | BindingFlags.NonPublic)!.GetValue(simulation)!;
        for (uint level = 0; level < 12; level++) {
            var route = simulation.WorldState.World!.WarpTargets.Single(w => w.SourceLevelId == level && w.TargetLevelId == level + 1);
            player.CurrentAction = null; player.NativeWalkPath = null; player.CombatMode = DiabloPlayerCombatMode.Stand; player.CombatModeEndTick = 0;
            player.PositionX = route.TriggerX; player.PositionY = route.TriggerY;
            Assert.True(commands.ExecuteLevelTrigger(player, 0, [player]).Succeeded);
        }
        var world = simulation.WorldState;
        var candidates = from trap in world.CaptureNativeTraps()!
            where trap.Facts.TriggerNativeTypeId == type
            from actor in world.CombatTargets.Values
            where actor.LevelId == trap.Facts.LevelId && actor.LeaderEntityId == 0
                && actor.NativeAi is "Storm" or "Mega" or "Magma" or "Rhino" or "GoatMelee"
                && (actor.NativeInitialization!.InitialState.Flags & 768) == 768
            from direction in new[] { (X: 1, Y: 0), (X: -1, Y: 0), (X: 0, Y: 1), (X: 0, Y: -1) }
            let door = world.Objects[trap.Facts.TriggerEntityId]
            let x = door.PositionX + direction.X
            let y = door.PositionY + direction.Y
            let px = door.PositionX - direction.X
            let py = door.PositionY - direction.Y
            where world.IsWalkable(actor.LevelId, x, y) && world.IsWalkable(actor.LevelId, px, py)
                && !world.IsOccupied(actor.LevelId, x, y, [], actor.EntityId)
                && !world.IsOccupied(actor.LevelId, px, py, [], actor.EntityId)
            select (Trap: trap, Actor: actor, Door: door, X: x, Y: y, PX: px, PY: py);
        var selected = candidates.First();
        foreach (var actor in world.CombatTargets.Values) actor.IsPetrified = true;
        var monster = selected.Actor;
        monster.IsPetrified = false; monster.CancelMovement(); monster.RestoreNativeMeleeCursor(null);
        monster.RestoreNativeAiVars(null); monster.RestoreActiveForTicks(255);
        monster.ApplyKnockback(selected.X, selected.Y);
        player.CurrentAction = null; player.NativeWalkPath = null; player.CombatMode = DiabloPlayerCombatMode.Stand; player.CombatModeEndTick = 0;
        player.LevelId = monster.LevelId; player.PositionX = selected.PX; player.PositionY = selected.PY;
        var initialFrame = selected.Door.AnimationFrame;
        runtime.AdvanceTo(1);
        Assert.True(world.TryGetNativeCatacombsDoorState(selected.Door.EntityId, out var opened));
        Assert.NotEqual(AuthoritativeCatacombsDoorStatus.Closed, opened.Status);
        Assert.Equal(initialFrame + 2, opened.AnimationFrame);
        var fired = world.CaptureNativeTraps()!.Single(t => t.Facts.TrapEntityId == selected.Trap.Facts.TrapEntityId);
        Assert.Equal(DiabloNativeTrapDisposition.Fired, fired.Disposition); Assert.Equal(1UL, fired.FiredTick);
        Assert.False(selected.Door.TrapArmed);
        Assert.Empty(world.ConsumeReadyNativeTraps([player], 2));
        var before = DiabloProtocolMapper.ToProtocolSnapshot(simulation.CapturePresentationSnapshot(player, 1),
            [simulation.CapturePlayerState(player)], player.PlayerClass?.Flags.HasFlag(DiabloPlayerClassFlags.TrapSense) ?? true,
            simulation.Spells, simulation.SpellBooks, simulation.Items, world.CapturePresentationLevelGeometry(),
            world.PublishedWarpTargets, monsterMissiles: simulation.MonsterMissiles);
        Admit(before);
        var state = simulation.CaptureCohortState(runtime); var codec = new DiabloCohortCodec();
        var bytes = codec.Serialize(state);
        Assert.Equal(bytes, codec.Serialize(codec.Deserialize(bytes)));
        var module = new AuthoritativeModuleCohortState("devilution.diablo", 1, state.Tick,
            state.Participants.Select(p => new AuthoritativeModuleCohortParticipant(p.SessionId, p.EntityId)).ToArray(), bytes);
        var fresh = CavesRunTestFixture.Activate(cavesSeed: 1);
        var host = new StoreSimulationExecutor(fresh, (session, classId) => fresh.PlayerLoadouts.CreateTemplate(session, classId ?? 0, null, null, null, 0));
        using (var prepared = host.PrepareCohortRestore(module)) host.CommitCohortRestore(prepared);
        Assert.Equal(bytes, host.CaptureCohortState().SerializedState);
        var restored = host.CreateSnapshot("monster-door", player.EntityId, 1); Admit(restored);
        Assert.Equal(SnapshotStateHasher.Compute(before), SnapshotStateHasher.Compute(restored));
        var restoredDoor = restored.Objects.Single(o => o.EntityId == selected.Door.EntityId);
        Assert.Equal(opened.AnimationFrame, (int)restoredDoor.AnimationFrame); Assert.True(restoredDoor.MissilePassable);
        Assert.False(restoredDoor.TrapArmed);
        Assert.Equal(fired, codec.Deserialize(host.CaptureCohortState().SerializedState).NativeTraps!
            .Single(t => t.Facts.TrapEntityId == fired.Facts.TrapEntityId));
        host.AdvanceTo(2);
        var next = host.CreateSnapshot("monster-door", player.EntityId, 2); Admit(next);
        Assert.Equal(restoredDoor.AnimationFrame, next.Objects.Single(o => o.EntityId == selected.Door.EntityId).AnimationFrame);
        Assert.Equal(fired, codec.Deserialize(host.CaptureCohortState().SerializedState).NativeTraps!
            .Single(t => t.Facts.TrapEntityId == fired.Facts.TrapEntityId));
        var legacy = state with { CombatTargets = state.CombatTargets.Select(target => target.Monster.EntityId == monster.EntityId
            ? target with { Monster = target.Monster with { NativeAiVars = new(0, 0, false, 1, 0, 0) } } : target).ToArray() };
        var oldBytes = codec.Serialize(legacy);
        var oldTree = System.Text.Json.Nodes.JsonNode.Parse(oldBytes)!;
        var oldActor = oldTree["CombatTargets"]!.AsArray().Single(t => t!["Monster"]!["EntityId"]!.GetValue<uint>() == monster.EntityId)!;
        Assert.False(oldActor["Monster"]!["NativeAiVars"]!.AsObject().ContainsKey("PathCount"));
        Assert.Equal(oldBytes, codec.Serialize(codec.Deserialize(oldBytes)));
    }

    private static void Admit(Snapshot snapshot)
    {
        AuthoritativeSnapshotValidator.Validate(snapshot);
        var wire = Snapshot.Parser.ParseFrom(snapshot.ToByteArray());
        new AuthoritativeClientModel().Apply(new AuthoritativeClientMessage(Snapshot: wire));
    }
}
