using Devilution.Client.Acceptance;
using Devilution.Protocol.V1;
using Xunit;

namespace Devilution.Client.Protocol.Tests;

public sealed class NativeRetreatRouteTests
{
    [Theory]
    [InlineData(9U)] [InlineData(13U)]
    public void ASafeFamilyTownWarpIsPreferredToWalkingBackThroughEveryFloor(uint level)
    {
        var scene = Scene(level);
        Exit(scene, 1, 0, 26, 8); Exit(scene, 2, level - 1, 3, 8);
        var plan = new NativeRetreatRoute().Choose(scene);
        Assert.Equal(0U, plan!.Exit.TargetLevelId);
        Assert.Equal(0, plan.ThreatCost);
        AssertPath(scene, plan);
    }

    [Fact]
    public void ADoomGuardPackAtTheHellWarpChoosesTheNearestSafeUpStairsInstead()
    {
        var scene = Scene(13);
        Exit(scene, 1, 0, 14, 8); Exit(scene, 2, 12, 3, 8); Exit(scene, 3, 12, 5, 15);
        Pack(scene, 13, 8);
        var plan = new NativeRetreatRoute().Choose(scene);
        Assert.Equal(2U, plan!.Exit.WarpId);
        Assert.Equal(12U, plan.Exit.TargetLevelId);
        AssertPath(scene, plan);
    }

    [Fact]
    public void AFixedWarpProofUsesALongerClearRouteInsteadOfTheShortestWalkThroughThePack()
    {
        var scene = Scene(13); Exit(scene, 1, 0, 26, 8); Pack(scene, 10, 8);
        var plan = new NativeRetreatRoute().Choose(scene, 0);
        Assert.NotNull(plan);
        Assert.True(plan.Path.Count > 24);
        Assert.DoesNotContain(plan.Path, cell => Math.Max(Math.Abs(cell.X - 10), Math.Abs(cell.Y - 8)) <= 3);
        AssertPath(scene, plan);
    }

    [Fact]
    public void AHiddenSnapshotRowCannotMoveTheRememberedPackOrRevealAnUnseenOne()
    {
        var scene = Scene(13); Exit(scene, 1, 0, 1, 8); Pack(scene, 7, 8);
        var route = new NativeRetreatRoute();
        route.Choose(scene);
        scene.Players[0].PositionX = 24; scene.Players[0].LightRadius = 3;
        foreach (var monster in scene.Monsters) { monster.PositionX = 3; monster.PositionY = 2; }
        var remembered = route.Choose(scene)!;
        var fresh = new NativeRetreatRoute().Choose(scene)!;
        Assert.DoesNotContain(remembered.Path, cell => Math.Max(Math.Abs(cell.X - 7), Math.Abs(cell.Y - 8)) <= 3);
        Assert.Contains((7, 8), fresh.Path);
        Assert.Equal(0, fresh.ThreatCost);
    }

    [Fact]
    public void DeathAndLevelTransitionsClearThreatMemoryButOrdinaryLossOfSightDoesNot()
    {
        var scene = Scene(13); Exit(scene, 1, 0, 16, 8); Pack(scene, 13, 8);
        var route = new NativeRetreatRoute(); Assert.True(route.Choose(scene)!.ThreatCost > 0);
        foreach (var monster in scene.Monsters) monster.Alive = false;
        Assert.Equal(0, route.Choose(scene)!.ThreatCost);
        foreach (var monster in scene.Monsters) monster.Alive = true;
        Assert.True(route.Choose(scene)!.ThreatCost > 0);
        scene.Players[0].LevelId = scene.LevelGeometry[0].LevelId = 12;
        Assert.Equal(0, route.Choose(scene)!.ThreatCost);
    }

    [Fact]
    public void DownStairsAndUnselectedTriggersAreNotWalkWaypoints()
    {
        var scene = Scene(13); Exit(scene, 1, 12, 5, 8); Exit(scene, 2, 14, 3, 8);
        Exit(scene, 3, 0, 4, 8);
        var plan = new NativeRetreatRoute().Choose(scene, 12)!;
        Assert.DoesNotContain((3, 8), plan.Path);
        Assert.DoesNotContain((4, 8), plan.Path);
        Assert.Equal((5, 8), plan.Path[^1]); AssertPath(scene, plan);
    }

    [Fact]
    public async Task EveryShortWalkAndTheArrivalAreSettledThroughTheHealingReceiptBoundary()
    {
        var scene = Scene(13); Exit(scene, 1, 12, 26, 8);
        var heals = 0; var walks = new List<(int X, int Y)>();
        var result = await new NativeRetreatRoute().WalkAsync(() => scene,
            () => { heals++; return Task.CompletedTask; }, cell => {
                walks.Add(cell); scene.Players[0].PositionX = cell.X; scene.Players[0].PositionY = cell.Y;
                if (cell == (26, 8)) scene.Players[0].LevelId = 12;
                return Task.CompletedTask;
            }, () => throw new InvalidOperationException("No blocker on this route"), 12);
        Assert.Equal(12U, result); Assert.Equal(4, walks.Count); Assert.Equal(5, heals);
        Assert.Equal(new[] { (8, 8), (14, 8), (20, 8), (26, 8) }, walks);
    }

    [Fact]
    public void ANewlyVisiblePackStopsAnApproachSegmentButNeverStopsAnEscapeAwayFromIt()
    {
        var scene = Scene(13); var player = scene.Players[0];
        player.CurrentAction = new PlayerActionSnapshot { Kind = PlayerActionKind.Move };
        var before = scene.Clone();
        Pack(scene, 7, 8);
        Assert.True(NativeRetreatRoute.NeedsReplan(scene, (8, 8), before));
        Assert.False(NativeRetreatRoute.NeedsReplan(scene, (8, 8), scene.Clone()));
        player.PositionX = 10;
        Assert.False(NativeRetreatRoute.NeedsReplan(scene, (16, 8)));
        foreach (var monster in scene.Monsters) monster.SneakHidden = true;
        Assert.False(NativeRetreatRoute.NeedsReplan(scene, (8, 8)));
    }

    [Fact]
    public async Task ABoxFinishesTheWeakestTargetBeforeAnyFurtherWalk()
    {
        var scene = Scene(13); Exit(scene, 1, 12, 1, 8);
        var player = scene.Players[0];
        foreach (var (x, y) in new[] { (2, 7), (3, 8), (2, 9), (1, 8) })
            scene.Monsters.Add(new MonsterSnapshot { EntityId = (uint)scene.Monsters.Count + 10, Alive = true,
                LevelId = 13, PositionX = x, PositionY = y, HitPointsQ6 = x == 1 ? 640 : 12800 });
        var swings = 0; var walked = false;
        await new NativeRetreatRoute().WalkAsync(() => scene, () => Task.CompletedTask, cell => {
            Assert.Equal(10, swings); walked = true; player.PositionX = cell.X; player.PositionY = cell.Y; player.LevelId = 12;
            return Task.CompletedTask;
        }, () => NativeCavesExitDefense.ClearAsync(() => scene, true, true, () => Task.CompletedTask, (target, _) => {
            Assert.False(walked); swings++;
            var monster = scene.Monsters.Single(row => row.EntityId == target);
            Assert.Equal(1, monster.PositionX); monster.HitPointsQ6 -= 64; monster.Alive = monster.HitPointsQ6 > 0;
            return Task.FromResult(1);
        }), 12);
        Assert.True(walked);
    }

    [Fact]
    public async Task AcceptedButInterruptedMovementFightsAnAdjacentBlockerEvenWhenTheOldMapRouteStillExists()
    {
        var scene = Scene(13); Exit(scene, 1, 12, 26, 8);
        scene.Monsters.Add(new MonsterSnapshot { EntityId = 10, LevelId = 13, Alive = true,
            PositionX = 1, PositionY = 8, HitPointsQ6 = 83 * 64 });
        var walks = 0; var fights = 0;
        await new NativeRetreatRoute().WalkAsync(() => scene, () => Task.CompletedTask, cell => {
            if (++walks == 1) return Task.CompletedTask; // Accepted, but hit recovery consumed the captured step.
            Assert.Equal(1, fights);
            scene.Players[0].PositionX = cell.X; scene.Players[0].PositionY = cell.Y;
            if (cell == (26, 8)) scene.Players[0].LevelId = 12;
            return Task.CompletedTask;
        }, () => {
            fights++; scene.Monsters[0].Alive = false; return Task.FromResult(true);
        }, 12);
        Assert.Equal(1, fights);
    }

    [Fact]
    public async Task ThreePursuersCannotForceEverLongerDetoursWithoutFighting()
    {
        var scene = Scene(13); Exit(scene, 1, 12, 26, 8); var walks = 0; var fights = 0;
        await new NativeRetreatRoute().WalkAsync(() => scene, () => Task.CompletedTask, cell => {
            if (++walks > 1) Assert.Equal(1, fights);
            scene.Players[0].PositionX = cell.X; scene.Players[0].PositionY = cell.Y;
            if (walks == 1) {
                Assert.Equal((8, 8), cell);
                Pack(scene, 7, 9); // Three pursuers behind the Warrior; north itself is open.
                scene.Monsters[2].PositionX = 9; scene.Monsters[2].PositionY = 9;
                for (var y = 5; y <= 18; y++) scene.LevelGeometry[0].BlockedCells.Add(y * 30 + 9);
            }
            if (cell == (26, 8)) scene.Players[0].LevelId = 12;
            return Task.CompletedTask;
        }, () => {
            fights++; scene.Monsters[0].Alive = false; return Task.FromResult(true);
        }, 12);
        Assert.Equal(1, fights);
    }

    [Fact]
    public async Task AnOpenEscapeThatReallyLeavesAdjacentPursuersCanStillRetreat()
    {
        var scene = Scene(13); var player = scene.Players[0]; player.PositionX = 8;
        Exit(scene, 1, 12, 8, 2); Pack(scene, 7, 9);
        scene.Monsters[2].PositionX = 9; scene.Monsters[2].PositionY = 9;
        Assert.False(new NativeRetreatRoute().NeedsDefense(scene, 12));
        await new NativeRetreatRoute().WalkAsync(() => scene, () => Task.CompletedTask, cell => {
            player.PositionX = cell.X; player.PositionY = cell.Y;
            if (cell == (8, 2)) player.LevelId = 12;
            return Task.CompletedTask;
        }, () => throw new Exception("The escape route is open and leads away from the pack"), 12);
    }

    [Fact]
    public async Task RejectedOrOscillatingStepsHaveANamedCumulativeNoProgressGuard()
    {
        var scene = Scene(13); Exit(scene, 1, 12, 26, 8);
        var calls = 0;
        var error = await Assert.ThrowsAsync<InvalidOperationException>(() => new NativeRetreatRoute().WalkAsync(() => scene,
            () => Task.CompletedTask, _ => {
                calls++; scene.Players[0].PositionX = calls % 2 == 0 ? 2 : 3; return Task.CompletedTask;
            }, () => Task.FromResult(false), 12));
        Assert.Contains("Native retreat made no route progress over 24 settled steps", error.Message);
        Assert.InRange(calls, 24, 27);
    }

    [Fact]
    public async Task DeathOrAReserveEscapeFailureIsNeverConvertedIntoAnotherWalk()
    {
        var scene = Scene(13); Exit(scene, 1, 12, 26, 8); scene.Players[0].Life = 0;
        var error = await Assert.ThrowsAsync<InvalidOperationException>(() => new NativeRetreatRoute().WalkAsync(() => scene,
            () => Task.CompletedTask, _ => throw new InvalidOperationException("No input after death"),
            () => Task.FromResult(false), 12));
        Assert.Contains("the character died on L13", error.Message);
        scene.Players[0].Life = 100;
        var reserve = new InvalidOperationException("escape reserve reached");
        Assert.Same(reserve, await Assert.ThrowsAsync<InvalidOperationException>(() => new NativeRetreatRoute().WalkAsync(() => scene,
            () => throw reserve, _ => Task.CompletedTask, () => Task.FromResult(false), 12)));
    }

    [Fact]
    public async Task ATownTripViaCavesUpStairsReturnsOverTheActualRouteAndKeepsTheRestockBound()
    {
        var recovery = new NativeCavesCombatRecovery(); var actions = new List<string>();
        Task Travel(uint level, bool flee) { actions.Add($"{level}/{flee}"); return Task.CompletedTask; }
        Task Restock() { actions.Add("restock"); return Task.CompletedTask; }
        Task<IReadOnlyList<uint>> Escape() { actions.Add("safe escape"); return Task.FromResult<IReadOnlyList<uint>>(new uint[] { 9, 10, 11, 12, 13 }); }
        await recovery.RestockAsync(13, Travel, Restock, Escape);
        Assert.Equal(new[] { "safe escape", "restock", "9/False", "10/False", "11/False", "12/False", "13/False" }, actions);
        await recovery.RestockAsync(13, Travel, Restock, Escape);
        var error = await Assert.ThrowsAsync<InvalidOperationException>(() => recovery.RestockAsync(13, Travel, Restock, Escape));
        Assert.Contains("two retreat/restock trips", error.Message);
    }

    [Fact(Explicit = true)]
    public void PrivateSavedHellArrivalHasARealWalkRouteToThePublishedTownWarp()
    {
        var path = Environment.GetEnvironmentVariable("GODEVILUTION_NATIVE_MELEE_ARRIVAL_SNAPSHOT");
        if (string.IsNullOrWhiteSpace(path)) Assert.Skip("Select a local L13 arrival Snapshot protobuf.");
        var scene = Snapshot.Parser.ParseFrom(File.ReadAllBytes(path!));
        Assert.Equal(13U, scene.Players.Single().LevelId);
        var plan = new NativeRetreatRoute().Choose(scene, 0);
        Assert.NotNull(plan);
        AssertPath(scene, plan);
        Assert.Equal(0U, plan.Exit.TargetLevelId);
    }

    private static Snapshot Scene(uint level)
    {
        var scene = new Snapshot();
        scene.Players.Add(new PlayerSnapshot { EntityId = 1, LevelId = level, PositionX = 2, PositionY = 8,
            Life = 15488, LifeMaximum = 15488, LightRadius = 15 });
        var geometry = new LevelGeometrySnapshot { LevelId = level, Width = 30, Height = 20 };
        for (var x = 0; x < 30; x++) { geometry.BlockedCells.Add(x); geometry.BlockedCells.Add(19 * 30 + x); }
        for (var y = 1; y < 19; y++) { geometry.BlockedCells.Add(y * 30); geometry.BlockedCells.Add(y * 30 + 29); }
        geometry.NativeTransparency.Add(Enumerable.Repeat(1U, geometry.Width * geometry.Height));
        scene.LevelGeometry.Add(geometry); return scene;
    }

    private static void Exit(Snapshot scene, uint id, uint target, int x, int y)
        => scene.LevelGeometry[0].WarpTriggers.Add(new WarpTriggerSnapshot { WarpId = id, Available = true,
            TargetLevelId = target, TriggerX = x, TriggerY = y });

    private static void Pack(Snapshot scene, int x, int y)
    {
        foreach (var (dx, dy) in new[] { (0, 0), (1, 0), (0, 1) })
            scene.Monsters.Add(new MonsterSnapshot { EntityId = (uint)scene.Monsters.Count + 10, LevelId = scene.Players[0].LevelId,
                Alive = true, NativeMonsterType = 94, NativeAi = "SkeletonMelee", PositionX = x + dx, PositionY = y + dy });
    }

    private static void AssertPath(Snapshot scene, NativeRetreatRoute.Plan plan)
    {
        var geometry = scene.LevelGeometry.Single(row => row.LevelId == scene.Players[0].LevelId);
        var blocked = NativeMeleePursuit.BlockedCells(scene, scene.Players[0], geometry, visibleActorsOnly: true, includeItems: false);
        blocked.Remove(plan.Exit.TriggerY * geometry.Width + plan.Exit.TriggerX);
        var previous = (X: scene.Players[0].PositionX, Y: scene.Players[0].PositionY);
        foreach (var cell in plan.Path) {
            Assert.Equal(1, Math.Abs(cell.X - previous.X) + Math.Abs(cell.Y - previous.Y));
            Assert.DoesNotContain(cell.Y * geometry.Width + cell.X, blocked);
            previous = cell;
        }
        Assert.Equal((plan.Exit.TriggerX, plan.Exit.TriggerY), plan.Path[^1]);
    }
}
