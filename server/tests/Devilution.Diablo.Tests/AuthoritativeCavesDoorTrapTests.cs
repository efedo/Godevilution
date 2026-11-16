using Devilution.Tests;
using Xunit;

namespace Devilution.Diablo.Tests;

public sealed class AuthoritativeCavesDoorTrapTests
{
    [Theory] [InlineData(74)] [InlineData(75)]
    public void CavesDoorsUseTheNativeClosedFlagAndOneShotRules(int nativeDoor)
    {
        Assert.False(DiabloWorldState.UpdateTrapState(0, nativeDoor, 0, true, true));
        Assert.True(DiabloWorldState.UpdateTrapState(0, nativeDoor, 1, true, true));
        Assert.True(DiabloWorldState.UpdateTrapState(0, nativeDoor, 2, true, true));
        Assert.True(DiabloWorldState.UpdateTrapState(0, nativeDoor, 0, true, false));
        Assert.False(DiabloWorldState.UpdateTrapState(1, nativeDoor, 1, false, false));
        Assert.False(DiabloWorldState.UpdateTrapState(0, 96, 1, false, false));
    }

    [Theory] [InlineData(74)] [InlineData(75)] [Trait("Category", "Slow")]
    public void GeneratedTrappedCavesDoorFiresOnTheNextObjectTickOnlyOnce(int nativeDoor)
    {
        var activation = CavesRunTestFixture.Activate(cavesSeed: 1);
        var simulation = activation.Simulation;
        var (_, player) = AuthoritativeCavesRoutingTests.Start(activation, 0);
        for (uint level = 0; level < 12; level++)
            AuthoritativeCavesRoutingTests.Use(simulation, player, level, level + 1);
        var world = simulation.WorldState;
        var link = world.CaptureNativeTraps()!.First(t => t.Facts.TriggerNativeTypeId == nativeDoor);
        var facts = link.Facts;
        var door = world.Objects[facts.TriggerEntityId];
        Assert.Equal(DiabloNativeTrapDisposition.Armed, link.Disposition);
        Assert.True(door.TrapArmed);
        Assert.True(world.TryGetNativeCatacombsDoorState(door.EntityId, out var closed));
        Assert.Equal(AuthoritativeCatacombsDoorStatus.Closed, closed.Status);
        player.LevelId = facts.LevelId;
        player.CurrentAction = null; player.NativeWalkPath = null;
        player.CombatMode = DiabloPlayerCombatMode.Stand; player.CombatModeEndTick = 0;
        var offset = new[] { (1, 0), (-1, 0), (0, 1), (0, -1) }.First(d =>
            world.IsWalkable(facts.LevelId, door.PositionX + d.Item1, door.PositionY + d.Item2)
            && !world.IsOccupied(facts.LevelId, door.PositionX + d.Item1, door.PositionY + d.Item2, [player], player.EntityId));
        player.PositionX = door.PositionX + offset.Item1; player.PositionY = door.PositionY + offset.Item2;
        Assert.Empty(world.ConsumeReadyNativeTraps([player], 6));
        var result = AuthoritativeCavesRoutingTests.Commands(simulation)
            .Execute(player, new DiabloOperateObjectIntent(door.EntityId), 7, [player]);
        Assert.True(result.Succeeded, result.Failure.ToString());
        Assert.True(world.TryGetNativeCatacombsDoorState(door.EntityId, out var opened));
        Assert.Equal(AuthoritativeCatacombsDoorStatus.Open, opened.Status);
        Assert.True(door.TrapArmed); // Opening precedes ProcessObjects consuming the linked trap.
        var combat = new DiabloCombatCommandProcessor(world, simulation.Spells!, simulation.CombatRules,
            new Devilution.Engine.DeterministicLegacyRandom(2588));
        combat.AdvanceTick(8, [player]);
        var fired = world.CaptureNativeTraps()!.Single(t => t.Facts.TrapEntityId == facts.TrapEntityId);
        Assert.Equal(DiabloNativeTrapDisposition.Fired, fired.Disposition);
        Assert.Equal(8UL, fired.FiredTick);
        Assert.Equal(1, fired.TrapVar4);
        Assert.False(door.TrapArmed);
        Assert.False(fired.TriggerTrapArmed);
        Assert.Contains(world.Projectiles.Values, p => p.SourceEntityId == facts.TrapEntityId
            && p.NativeTrapArrow?.MissileTypeId == facts.MissileTypeId);
        Assert.Empty(world.ConsumeReadyNativeTraps([player], 9));
        Assert.Equal(fired, world.CaptureNativeTraps()!.Single(t => t.Facts.TrapEntityId == facts.TrapEntityId));
        world.NativePopulationForLevel(facts.LevelId)!.ValidateWorld(world);
    }
}
