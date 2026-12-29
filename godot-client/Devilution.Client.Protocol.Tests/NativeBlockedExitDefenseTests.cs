using Devilution.Client.Acceptance;
using Devilution.Protocol.V1;
using Xunit;

namespace Devilution.Client.Protocol.Tests;

public sealed class NativeBlockedExitDefenseTests
{
    [Theory]
    [InlineData(1U)] [InlineData(4U)] [InlineData(5U)] [InlineData(8U)]
    // zc5: a pack held the Chamber of Bone's resumed hero while he clicked the stairs 17 times without a swing.
    [InlineData(Devilution.Protocol.NativeSetLevelPresentation.BoneChamberLevelId)]
    [InlineData(Devilution.Protocol.NativeSetLevelPresentation.LeoricLevelId)]
    [InlineData(Devilution.Protocol.NativeSetLevelPresentation.PoisonedWaterLevelId)]
    public void RecordedLowLifeNoPotionReturnFightsAnAdjacentBlockerInsteadOfRepeatingTheStairClick(uint level)
    {
        var scene = Scene(level); var player = scene.Players[0];
        Assert.Null(NativeCavesExitDefense.Target(scene, player, false, fleeing: false));
        var target = NativeCavesExitDefense.Target(scene, player, true, fleeing: false);
        Assert.Equal(150999096U, target);
        Assert.True(NativeCavesExitDefense.MustRetreat(player, 3, 0, 0, adjacentOnly: false));
        Assert.False(NativeCavesExitDefense.MustRetreat(player, 3, 0, 0, adjacentOnly: true));
        // One bounded adjacent fight opens a hole; its death must not choose a remote pursuer.
        scene.Monsters.Single(monster => monster.EntityId == target).Alive = false;
        Assert.Equal(150999097U, NativeCavesExitDefense.Target(scene, player, true, fleeing: false));
        foreach (var monster in scene.Monsters) if (monster.EntityId != 150999074) monster.Alive = false;
        Assert.Null(NativeCavesExitDefense.Target(scene, player, true, fleeing: false));
    }

    [Theory]
    [InlineData(9U)] [InlineData(12U)] [InlineData(13U)] [InlineData(16U)]
    public void DeepClearingAndRetreatThresholdsKeepTheirExistingBehavior(uint level)
    {
        var scene = Scene(level); var player = scene.Players[0];
        Assert.Null(NativeCavesExitDefense.Target(scene, player, true, fleeing: false));
        Assert.Equal(150999096U, NativeCavesExitDefense.Target(scene, player, true, fleeing: true));
        Assert.True(NativeCavesExitDefense.MustRetreat(player, 3, 0, 2, adjacentOnly: true));
        Assert.True(NativeCavesExitDefense.MustRetreat(player, 3, 0, 2, adjacentOnly: false));
        // Once boxed on the escape itself, another retreat cannot create a gap: finish one adjacent target.
        Assert.False(NativeCavesExitDefense.MustRetreat(player, 3, 0, 2, adjacentOnly: true, escaping: true));
        player.Life = player.LifeMaximum;
        Assert.False(NativeCavesExitDefense.MustRetreat(player, 3, 0, 2, adjacentOnly: true));
    }

    [Theory]
    [InlineData(0U)] [InlineData(17U)]
    public void ExitDefenseDoesNotCreateFightsInTownOrUnsupportedFloors(uint level)
    {
        var scene = Scene(level);
        Assert.Null(NativeCavesExitDefense.Target(scene, scene.Players[0], true, fleeing: false));
    }

    [Theory]
    [InlineData(1U)] [InlineData(4U)] [InlineData(8U)]
    public void LowLifeWithoutPotionsStopsForTheFirstAdjacentPursuerBeforeTheLongWalkCanPullABox(uint level)
    {
        var scene = Scene(level); var player = scene.Players[0];
        Assert.True(NativeCavesExitDefense.InterruptShallowTravel(scene, player, 0));
        Assert.False(NativeCavesExitDefense.InterruptShallowTravel(scene, player, 1));
        player.Life = player.LifeMaximum;
        Assert.False(NativeCavesExitDefense.InterruptShallowTravel(scene, player, 0));
        player.Life = 1959;
        foreach (var monster in scene.Monsters) monster.PositionY += 4;
        Assert.False(NativeCavesExitDefense.InterruptShallowTravel(scene, player, 0));
    }

    [Theory]
    [InlineData(9U)] [InlineData(13U)]
    public void TheShallowInterruptionDoesNotReplaceDeepPackHandling(uint level)
    {
        var scene = Scene(level);
        Assert.False(NativeCavesExitDefense.InterruptShallowTravel(scene, scene.Players[0], 0));
    }

    [Fact]
    public async Task WeakPursuersRefillingTheBoxAreClearedBeforeAnotherRouteMenuCycle()
    {
        var scene = Scene(1); var attacks = new List<uint>(); var budgets = new List<int>();
        Assert.True(await NativeCavesExitDefense.ClearAsync(() => scene, true, false, () => Task.CompletedTask, (target, budget) => {
            attacks.Add(target); budgets.Add(budget);
            scene.Monsters.Single(monster => monster.EntityId == target).Alive = false;
            if (attacks.Count == 1) {
                scene.Monsters[^1].PositionX = 64; scene.Monsters[^1].PositionY = 46;
            }
            return Task.FromResult(1);
        }));
        Assert.Equal(new uint[] { 150999096, 150999097, 150999059, 150999074 }, attacks);
        Assert.Equal(new[] { 8, 7, 6, 5 }, budgets);
        Assert.Equal(1404, scene.Players[0].Life);
    }

    [Theory]
    [InlineData(9U)] [InlineData(13U)]
    public async Task DeepRetreatFinishesItsWeakestBlockerBeforeAnotherWalkEvenAfterEightSwings(uint level)
    {
        var scene = Scene(level); var calls = 0;
        var blocker = scene.Monsters.Single(monster => monster.EntityId == 150999096);
        blocker.HitPointsQ6 = 1200;
        foreach (var other in scene.Monsters.Where(monster => monster.EntityId != blocker.EntityId)) other.HitPointsQ6 = 2000;
        Assert.True(await NativeCavesExitDefense.ClearAsync(() => scene, true, true, () => Task.CompletedTask, (target, budget) => {
            Assert.Equal(blocker.EntityId, target); Assert.Equal(1, budget);
            calls++;
            // A new weaker neighbour must not steal focus halfway through this kill.
            scene.Monsters[1].HitPointsQ6 = 64;
            blocker.HitPointsQ6 -= 100;
            blocker.Alive = blocker.HitPointsQ6 > 0;
            return Task.FromResult(1);
        }));
        Assert.Equal(12, calls);
        Assert.False(blocker.Alive);
        Assert.True(scene.Monsters[1].Alive);
        Assert.False(await NativeCavesExitDefense.ClearAsync(() => scene, true, false, () => Task.CompletedTask,
            (_, _) => throw new InvalidOperationException("Ordinary deep clearing is separate")));
    }

    [Fact]
    public void TheProductionAdjacentOnlySelectorKeepsTheOriginalBlockerAndUsesRawHpForOlderRows()
    {
        var scene = Scene(13); var blocker = scene.Monsters[0];
        foreach (var monster in scene.Monsters) { monster.HitPointsQ6 = 0; monster.HitPoints = 83; }
        blocker.HitPoints = 60;
        Assert.Equal(blocker.EntityId, NativeCavesExitDefense.Target(scene, scene.Players[0], true));
        scene.Monsters[1].HitPoints = 1;
        Assert.Same(blocker, NativeCavesExitDefense.FocusedTarget(scene, scene.Players[0], blocker.EntityId));
        blocker.PositionX -= 5;
        Assert.Null(NativeCavesExitDefense.FocusedTarget(scene, scene.Players[0], blocker.EntityId));
    }

    [Fact]
    public async Task BoxedDoomGuardMissesHaveANamedBoundInsteadOfReturningToTheSameWalk()
    {
        var scene = Scene(13); var calls = 0;
        var error = await Assert.ThrowsAsync<InvalidOperationException>(() => NativeCavesExitDefense.ClearAsync(() => scene, true, true, () => Task.CompletedTask,
            (_, _) => { calls++; return Task.FromResult(1); }));
        Assert.Contains("Native exit defense made no damage", error.Message);
        Assert.Contains("L13", error.Message);
        Assert.Equal(24, calls);
    }

    [Fact]
    public async Task RegenerationAndOtherMonsterDamageCannotRefundTheFocusedNoProgressGuard()
    {
        var scene = Scene(13); var calls = 0;
        var blocker = scene.Monsters[0];
        var error = await Assert.ThrowsAsync<InvalidOperationException>(() => NativeCavesExitDefense.ClearAsync(() => scene, true, true, () => Task.CompletedTask, (_, _) => {
            calls++;
            blocker.HitPointsQ6 = calls % 2 == 0 ? 128 : 192;
            scene.Monsters[1].HitPointsQ6--;
            return Task.FromResult(1);
        }));
        Assert.Contains("Native exit defense made no damage", error.Message);
        Assert.Equal(24, calls);
    }

    [Fact]
    public async Task DamagingEverySwingStillHasAHardTotalBoundAndReserveEscapesPropagate()
    {
        var scene = Scene(13); var blocker = scene.Monsters[0]; blocker.HitPointsQ6 = 10000;
        foreach (var other in scene.Monsters.Skip(1)) other.HitPointsQ6 = 20000;
        var calls = 0;
        var error = await Assert.ThrowsAsync<InvalidOperationException>(() => NativeCavesExitDefense.ClearAsync(() => scene, true, true, () => Task.CompletedTask, (_, _) => {
            calls++; blocker.HitPointsQ6--; return Task.FromResult(1);
        }));
        Assert.Contains("128 attack attempts", error.Message);
        Assert.Equal(128, calls);
        var reserve = new InvalidOperationException("Hell escape reserve reached");
        Assert.Same(reserve, await Assert.ThrowsAsync<InvalidOperationException>(() => NativeCavesExitDefense.ClearAsync(() => scene, true, true, () => Task.CompletedTask,
            (_, _) => throw reserve)));
    }

    [Theory]
    [InlineData(13U)]
    public async Task ADeepPortalEscapeFightsTheMonsterOnThePortalAndStepsInAsSoonAsItOpens(uint level)
    {
        // qb2 Hell seed 1: beside its portal the Warrior spent nine potions on a neighbour that did not block it.
        var scene = Scene(level); var portal = new PortalSnapshot { SourceLevelId = level, SourcePositionX = 64, SourcePositionY = 45 };
        Assert.Equal(150999096U, NativeCavesExitDefense.Target(scene, scene.Players[0], true));
        Assert.Equal(150999097U, NativeTownPortalRetreat.PortalBlocker(scene, portal));
        var attacked = new List<uint>();
        Task<bool> Clear() => NativeCavesExitDefense.ClearAsync(() => scene, true, true, () => Task.CompletedTask, (target, _) => {
            attacked.Add(target);
            // Knocked back rather than killed: the gap is open while the target is still alive.
            if (attacked.Count == 2) scene.Monsters.Single(monster => monster.EntityId == target).PositionX = 60;
            else scene.Monsters.Single(monster => monster.EntityId == target).HitPointsQ6 -= 10;
            return Task.FromResult(1);
        }, current => NativeTownPortalRetreat.CanEnterAdjacentPortal(current, portal), current => NativeTownPortalRetreat.PortalBlocker(current, portal));
        Assert.True(await Clear());
        Assert.Equal([150999097U, 150999097U], attacked);
        Assert.Null(NativeTownPortalRetreat.PortalBlocker(scene, portal));
        Assert.False(await Clear()); // The portal is open: give ground instead of fighting the remaining neighbours.
        Assert.Equal(2, attacked.Count);
        portal.SourceLevelId = 12;
        Assert.Null(NativeTownPortalRetreat.PortalBlocker(scene, portal));
    }

    [Fact]
    public async Task MissesAndNewTargetsCannotRefundTheEightSwingBound()
    {
        var scene = Scene(1); var remaining = new List<int>();
        Assert.True(await NativeCavesExitDefense.ClearAsync(() => scene, true, false, () => Task.CompletedTask, (_, budget) => {
            remaining.Add(budget);
            return Task.FromResult(1);
        }));
        Assert.Equal(Enumerable.Range(1, 8).Reverse(), remaining);
    }

    [Fact]
    public async Task UnattackableTargetDoesNotSpinWithoutQueuingAnyAttack()
    {
        var scene = Scene(1); var calls = 0;
        Assert.True(await NativeCavesExitDefense.ClearAsync(() => scene, true, false, () => Task.CompletedTask, (_, _) => {
            calls++; return Task.FromResult(0);
        }));
        Assert.Equal(1, calls);
    }

    [Fact]
    public async Task DeathFailsBeforeAnotherCombatOrRouteClick()
    {
        var scene = Scene(1); scene.Players[0].Life = 0;
        var error = await Assert.ThrowsAsync<InvalidOperationException>(() => NativeCavesExitDefense.ClearAsync(() => scene, true, false, () => Task.CompletedTask,
            (_, _) => throw new InvalidOperationException("No input after death")));
        Assert.Contains("the character died on L1 at tick 24410", error.Message);
    }

    private static Snapshot Scene(uint level)
    {
        var scene = new Snapshot { Tick = 24410 };
        scene.Players.Add(new PlayerSnapshot { EntityId = 1, LevelId = level, PositionX = 65, PositionY = 45,
            Life = 1404, LifeMaximum = 11776 });
        var geometry = new LevelGeometrySnapshot { LevelId = level, Width = 112, Height = 112 };
        geometry.BlockedCells.Add(Enumerable.Range(58, 21).Select(x => 44 * 112 + x));
        geometry.BlockedCells.Add(Enumerable.Range(45, 4).Select(y => y * 112 + 66));
        scene.LevelGeometry.Add(geometry);
        scene.Monsters.Add(new MonsterSnapshot { EntityId = 150999096, LevelId = level, Alive = true,
            PositionX = 64, PositionY = 46, HitPointsQ6 = 128 });
        scene.Monsters.Add(new MonsterSnapshot { EntityId = 150999097, LevelId = level, Alive = true,
            PositionX = 64, PositionY = 45, HitPointsQ6 = 128 });
        scene.Monsters.Add(new MonsterSnapshot { EntityId = 150999059, LevelId = level, Alive = true,
            PositionX = 65, PositionY = 46, HitPointsQ6 = 160 });
        scene.Monsters.Add(new MonsterSnapshot { EntityId = 150999074, LevelId = level, Alive = true,
            PositionX = 65, PositionY = 48, HitPointsQ6 = 224 });
        return scene;
    }
}
