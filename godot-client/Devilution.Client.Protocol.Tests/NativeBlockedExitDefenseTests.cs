using Devilution.Client.Acceptance;
using Devilution.Protocol.V1;
using Xunit;

namespace Devilution.Client.Protocol.Tests;

public sealed class NativeBlockedExitDefenseTests
{
    [Theory]
    [InlineData(1U)] [InlineData(4U)] [InlineData(5U)] [InlineData(8U)]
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
        Assert.True(await NativeCavesExitDefense.ClearAsync(() => scene, true, false, (target, budget) => {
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
    public async Task DeepRetreatKeepsItsSingleAttemptAndNormalDeepClearingIsUnchanged(uint level)
    {
        var scene = Scene(level); var calls = 0;
        Task<int> Fight(uint _, int budget) { calls++; Assert.Equal(8, budget); return Task.FromResult(1); }
        Assert.True(await NativeCavesExitDefense.ClearAsync(() => scene, true, true, Fight));
        Assert.Equal(1, calls);
        Assert.False(await NativeCavesExitDefense.ClearAsync(() => scene, true, false, Fight));
        Assert.Equal(1, calls);
    }

    [Fact]
    public async Task MissesAndNewTargetsCannotRefundTheEightSwingBound()
    {
        var scene = Scene(1); var remaining = new List<int>();
        Assert.True(await NativeCavesExitDefense.ClearAsync(() => scene, true, false, (_, budget) => {
            remaining.Add(budget);
            return Task.FromResult(1);
        }));
        Assert.Equal(Enumerable.Range(1, 8).Reverse(), remaining);
    }

    [Fact]
    public async Task UnattackableTargetDoesNotSpinWithoutQueuingAnyAttack()
    {
        var scene = Scene(1); var calls = 0;
        Assert.True(await NativeCavesExitDefense.ClearAsync(() => scene, true, false, (_, _) => {
            calls++; return Task.FromResult(0);
        }));
        Assert.Equal(1, calls);
    }

    [Fact]
    public async Task DeathFailsBeforeAnotherCombatOrRouteClick()
    {
        var scene = Scene(1); scene.Players[0].Life = 0;
        var error = await Assert.ThrowsAsync<InvalidOperationException>(() => NativeCavesExitDefense.ClearAsync(() => scene, true, false,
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
