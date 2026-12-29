using Devilution.Protocol;
using Devilution.Client.Acceptance;
using Devilution.Protocol.V1;
using Xunit;

namespace Devilution.Client.Protocol.Tests;

public sealed class NativeRetreatRouteTests
{
    [Theory]
    [InlineData(1U, 0U)] [InlineData(4U, 3U)] [InlineData(5U, 0U)] [InlineData(8U, 7U)]
    public void ReturningShallowHeroesDoNotStartOptionalRangedPackPursuits(uint level, uint destination)
    {
        // 28al sarc: after the required L4 kill, clearing before L4->L3 walked
        // northwest into archers instead of toward the up stairs, spending the remaining seven potions.
        Assert.False(NativeRetreatRoute.ClearBeforeTravel(level, destination, escaping: false));
        Assert.True(NativeRetreatRoute.ClearBeforeTravel(level, level + 1, escaping: false));
    }

    [Theory]
    [InlineData(4U, 5U, false, true)] [InlineData(8U, 9U, false, true)]
    [InlineData(9U, 0U, false, true)] [InlineData(13U, 0U, false, true)]
    [InlineData(4U, 3U, true, false)] [InlineData(13U, 0U, true, false)]
    public void DescentAndDeepTransitKeepTheirExistingThreatPolicy(uint level, uint destination, bool fleeing, bool clear)
        => Assert.Equal(clear, NativeRetreatRoute.ClearBeforeTravel(level, destination, fleeing));

    [Theory]
    [InlineData(NativeSetLevelPresentation.BetrayerLevelId, 15U)] [InlineData(NativeSetLevelPresentation.LeoricLevelId, 3U)]
    [InlineData(NativeSetLevelPresentation.BoneChamberLevelId, 6U)] [InlineData(NativeSetLevelPresentation.PoisonedWaterLevelId, 2U)]
    public void LeavingASetLevelFightsTheMonstersInItsCorridors(uint level, uint parent)
    {
        Assert.True(NativeRetreatRoute.ClearBeforeTravel(level, parent, escaping: false));
        Assert.False(NativeRetreatRoute.ClearBeforeTravel(level, parent, escaping: true));
    }

    [Theory]
    [InlineData(4U, 3U, true, true)]
    [InlineData(7U, 6U, true, true)]
    [InlineData(9U, 10U, true, false)]
    [InlineData(13U, 14U, false, true)]
    [InlineData(13U, 14U, true, true)]
    [InlineData(16U, 15U, true, true)]
    [InlineData(0U, 13U, true, false)]
    public void EscapesAndHellDescentUseShortPlannedSteps(uint from, uint to, bool fleeing, bool use)
        => Assert.Equal(use, NativeRetreatRoute.UseForTransit(from, to, fleeing));

    [Theory]
    [InlineData(false)]
    [InlineData(true)]
    public async Task RecordedThemeReturnUsesShortWalksToReachItsActualTownWarp(bool acid)
    {
        // Sequence 673 was a valid exit with a 157-direction minimum and two pursuers at the arrival stairs.
        // Preserve the observed endpoints, pursuers and path length in a synthetic corridor.
        var player = new PlayerSnapshot { EntityId = 1, LevelId = 5, PositionX = 26, PositionY = 72,
            Life = 9848, LifeMaximum = 11776, LightRadius = 10 };
        var geometry = new LevelGeometrySnapshot { LevelId = 5, Width = 112, Height = 112 };
        var scene = new Snapshot { Tick = 42152, Players = { player }, LevelGeometry = { geometry } };
        Exit(scene, 1, 0, 46, 25);
        Exit(scene, 2, 6, 26, 71);
        scene.Monsters.Add(new MonsterSnapshot { EntityId = 151261233, LevelId = 5, Alive = true, PositionX = 27,
            PositionY = 72, FuturePositionX = 28, FuturePositionY = 72, Moving = true, HitPointsQ6 = 1088 });
        scene.Monsters.Add(new MonsterSnapshot { EntityId = 151261234, LevelId = 5, Alive = true, PositionX = 26,
            PositionY = 73, FuturePositionX = 25, FuturePositionY = 73, Moving = true, HitPointsQ6 = 896 });
        for (var y = 0; y < 112; y++)
            for (var x = 0; x < 112; x++)
                if (!((x == 25 && y is >= 66 and <= 73) || (y == 66 && x is >= 25 and <= 90)
                    || (x == 90 && y is >= 25 and <= 66) || (y == 25 && x is >= 46 and <= 90)
                    || (y == 72 && x is >= 26 and <= 28) || (x == 26 && y is 71 or 73)))
                    geometry.BlockedCells.Add(y * 112 + x);
        if (acid)
            scene.Projectiles.Add(new ProjectileSnapshot { LevelId = 5, PositionX = 25, PositionY = 72,
                Behavior = (int)Devilution.Protocol.AuthoritativeProjectileBehavior.AcidPuddle });

        Assert.False(NativeRetreatRoute.UseForTransit(5, 0, escaping: false));
        Assert.True(NativeRetreatRoute.UseForTransit(5, 0, escaping: false, wholePathRejected: true));
        var route = new NativeRetreatRoute();
        var plan = Assert.IsType<NativeRetreatRoute.Plan>(route.Choose(scene, 0));
        Assert.Equal(157, plan.Path.Count);
        Assert.Equal((25, 72), plan.Path[0]);
        Assert.DoesNotContain((26, 71), plan.Path);
        var commands = 0;
        var arrived = await route.WalkAsync(() => scene, () => Task.CompletedTask, step => {
            var distance = Math.Abs(step.X - player.PositionX) + Math.Abs(step.Y - player.PositionY);
            Assert.InRange(distance, 1, 6);
            (player.PositionX, player.PositionY) = step;
            if (step == (46, 25)) player.LevelId = 0;
            commands++;
            return Task.CompletedTask;
        }, () => throw new InvalidOperationException("The corridor was open; do not swing at a pursuer."), 0);
        Assert.Equal(0U, arrived);
        Assert.InRange(commands, 2, plan.Path.Count - 1);
    }

    [Fact]
    public async Task ShallowShortReturnDefersAVisibleDistantBlockerToTheStairApproach()
    {
        var scene = Scene(7);
        Exit(scene, 1, 6, 12, 8);
        var player = scene.Players.Single();
        var geometry = scene.LevelGeometry.Single();
        for (var y = 1; y < 19; y++) {
            if (y == 8) continue;
            for (var x = 1; x < 29; x++) geometry.BlockedCells.Add(y * 30 + x);
        }
        var monster = new MonsterSnapshot { EntityId = 10, LevelId = 7, Alive = true, HitPoints = 2, PositionX = 7, PositionY = 8 };
        scene.Monsters.Add(monster);
        var route = new NativeRetreatRoute();
        Task<bool> ClearAdjacent()
        {
            if (NativeCavesExitDefense.Target(scene, player, true) != monster.EntityId) return Task.FromResult(false);
            monster.Alive = false;
            return Task.FromResult(true);
        }
        Assert.Null(route.Choose(scene, 6));
        Assert.Null(await route.WalkAsync(() => scene, () => Task.CompletedTask,
            _ => throw new InvalidOperationException("The visible monster seals the route."),
            ClearAdjacent, 6, allowStairApproach: true));
        var approach = NativeObjectApproachPath.RouteWaypoint(scene, geometry, 12, 8);
        Assert.Equal((6, 8), approach);
        Assert.True(monster.Alive);
        (player.PositionX, player.PositionY) = approach!.Value;
        var arrived = await route.WalkAsync(() => scene, () => Task.CompletedTask, cell => {
            (player.PositionX, player.PositionY) = cell;
            if (cell == (12, 8)) player.LevelId = 6;
            return Task.CompletedTask;
        }, ClearAdjacent, 6, allowStairApproach: true);
        Assert.Equal(6U, arrived);
        Assert.False(monster.Alive);
    }

    [Fact]
    public async Task HellStairSearchTakesAnotherFirstStepAfterANativeWalkIsRefused()
    {
        var scene = Scene(13);
        var player = scene.Players.Single();
        Exit(scene, 1, 14, 10, 8);
        Exit(scene, 2, 0, 2, 7);
        var requests = new List<(int X, int Y)>();

        var result = await new NativeRetreatRoute().WalkAsync(() => scene, () => Task.CompletedTask, waypoint => {
            requests.Add(waypoint);
            // The host reports InvalidTarget; the next snapshot puts the Warrior on the same tile.
            if (requests.Count == 1) return Task.CompletedTask;
            Assert.NotEqual((2, 7), waypoint);
            (player.PositionX, player.PositionY) = waypoint;
            if (waypoint == (10, 8)) player.LevelId = 14;
            return Task.CompletedTask;
        }, () => throw new InvalidOperationException("There is a walk around the blocked step."), 14, approachBlockedStair: true);

        Assert.Equal(14U, result);
        Assert.InRange(requests.Count, 2, 6);
        Assert.Equal((8, 8), requests[0]);
        Assert.NotEqual(requests[0], requests[1]);
        Assert.Equal((10, 8), requests[^1]);
    }

    [Fact]
    public async Task HellStairSearchClosesOnTheVisibleBlockerBeforeTakingTheExactTrigger()
    {
        var scene = Scene(13);
        var player = scene.Players.Single();
        Exit(scene, 1, 14, 12, 8);
        var floor = scene.LevelGeometry.Single();
        for (var y = 1; y < floor.Height - 1; y++)
            if (y != 8)
                for (var x = 1; x < floor.Width - 1; x++) floor.BlockedCells.Add(y * floor.Width + x);
        var blocker = new MonsterSnapshot { EntityId = 151785513, LevelId = 13, PositionX = 7, PositionY = 8,
            Alive = true, NativeAi = "Succubus", HitPoints = 87 };
        scene.Monsters.Add(blocker);
        var route = new NativeRetreatRoute();
        Assert.Null(route.Choose(scene, 14));
        var approach = Assert.IsType<NativeRetreatRoute.Plan>(route.Choose(scene, 14, approachBlockedStair: true));
        Assert.False(approach.ReachesExit);
        Assert.Equal((6, 8), approach.Path[^1]);

        var result = await route.WalkAsync(() => scene, () => Task.CompletedTask, waypoint => {
            (player.PositionX, player.PositionY) = waypoint;
            if (waypoint == (12, 8)) player.LevelId = 14;
            return Task.CompletedTask;
        }, () => {
            Assert.Equal((6, 8), (player.PositionX, player.PositionY));
            Assert.Equal(blocker.EntityId, NativeCavesExitDefense.Target(scene, player, true));
            blocker.Alive = false;
            return Task.FromResult(true);
        }, 14, approachBlockedStair: true);

        Assert.Equal(14U, result);
        Assert.False(blocker.Alive);
    }

    [Theory]
    [InlineData(true)]
    [InlineData(false)]
    public async Task HellStairSearchWaitsForAnOccupiedCorridorWithinItsProgressBudget(bool movesAway)
    {
        var scene = Scene(13);
        var player = scene.Players.Single();
        var floor = scene.LevelGeometry.Single();
        Exit(scene, 1, 14, 12, 8);
        // The blocker reserves the next tile, but its current tile is outside attack range.
        var blocker = new MonsterSnapshot { EntityId = 10, LevelId = 13, Alive = true,
            PositionX = 4, PositionY = 9, Moving = true, FuturePositionX = 3, FuturePositionY = 8 };
        scene.Monsters.Add(blocker);
        for (var y = 1; y < floor.Height - 1; y++)
            if (y != 8)
                for (var x = 1; x < floor.Width - 1; x++)
                    if ((x, y) != (4, 9)) floor.BlockedCells.Add(y * floor.Width + x);

        var route = new NativeRetreatRoute();
        var initial = Assert.IsType<NativeRetreatRoute.Plan>(route.Choose(scene, 14, approachBlockedStair: true));
        Assert.False(initial.ReachesExit);
        Assert.Empty(initial.Path);
        var waits = 0;
        var steps = 0;
        Task<uint?> Walk() => route.WalkAsync(() => scene, () => Task.CompletedTask, waypoint => {
            Assert.True(movesAway);
            Assert.Equal(1, waits);
            steps++;
            (player.PositionX, player.PositionY) = waypoint;
            if (waypoint == (12, 8)) player.LevelId = 14;
            return Task.CompletedTask;
        }, () => Task.FromResult(false), 14, approachBlockedStair: true, waitForPassage: tick => {
            Assert.Equal(scene.Tick, tick);
            waits++;
            scene.Tick++;
            if (movesAway) blocker.Moving = false;
            return Task.CompletedTask;
        });

        if (movesAway) {
            Assert.Equal(14U, await Walk());
            Assert.True(steps > 0);
        } else {
            var failure = await Assert.ThrowsAsync<InvalidOperationException>(Walk);
            Assert.Contains("no route progress over 24 settled steps", failure.Message);
            Assert.Equal(24, waits);
            Assert.Equal(0, steps);
        }
    }

    /**
     * The 2026-12-14 L14 stops: no adjacent monster, a reachable stair, yet no new tile in 24 steps. A threat that
     * reappears beside the hero's chosen arm turns it back and forth; after eight such steps it takes the shortest arm.
     */
    [Theory]
    [InlineData(true)]
    [InlineData(false)]
    public async Task AThreatShadowingEachArmOfALoopCannotTurnTheHellDescentBackAndForth(bool stairSearch)
    {
        var scene = Scene(14);
        var player = scene.Players.Single();
        var floor = scene.LevelGeometry.Single();
        Exit(scene, 1, 15, 12, 8);
        // Ring: the direct rows 8-9 (10 steps) or up column 2, along rows 2-3 and down column 12 (20 steps).
        var open = new HashSet<(int X, int Y)>();
        for (var x = 2; x <= 12; x++) foreach (var y in new[] { 2, 3, 8, 9 }) open.Add((x, y));
        for (var y = 3; y <= 8; y++) { open.Add((2, y)); open.Add((12, y)); }
        for (var y = 1; y < floor.Height - 1; y++)
            for (var x = 1; x < floor.Width - 1; x++)
                if (!open.Contains((x, y))) floor.BlockedCells.Add(y * floor.Width + x);
        var shadow = new MonsterSnapshot { EntityId = 151851050, LevelId = 14, Alive = true, HitPoints = 120,
            NativeMonsterType = 94, NativeAi = "SkeletonMelee", PositionX = 7, PositionY = 9 };
        scene.Monsters.Add(shadow);
        var route = new NativeRetreatRoute();
        Assert.Equal((2, 7), route.Choose(scene, 15)!.Path[0]);
        var steps = 0;

        Task<uint?> Walk() => route.WalkAsync(() => scene, () => Task.CompletedTask, waypoint => {
            steps++;
            scene.Tick += 30;
            player.PositionX += Math.Sign(waypoint.X - player.PositionX);
            player.PositionY += Math.Sign(waypoint.Y - player.PositionY);
            if ((player.PositionX, player.PositionY) == (12, 8)) player.LevelId = 15;
            // The monster reappears beside whichever arm the hero now stands on.
            (shadow.PositionX, shadow.PositionY) = player.PositionY == 8 ? (7, 9) : (7, 2);
            return Task.CompletedTask;
        }, () => Task.FromResult(false), 15, approachBlockedStair: stairSearch);

        if (!stairSearch) {
            // Other transit (escapes, shallow returns) never commits past remembered threats; its stall guard still stops it.
            var stall = await Assert.ThrowsAsync<InvalidOperationException>(Walk);
            Assert.Contains("no route progress over 24 settled steps", stall.Message);
            Assert.False(route.Committed);
            return;
        }
        Assert.Equal(15U, await Walk());
        Assert.True(route.Committed);
        // Up the new column, eight steps back over walked tiles, then straight to the stair (30 in all), not 24 stalled.
        Assert.InRange(steps, NativeRetreatRoute.CommitAfterStalledSteps + 10, 32);
    }

    [Fact]
    public void L13DescentRequiresTheSteelTomeWhileTheSelectedWarlordArmoryHidesTheStairs()
    {
        var scene = Scene(13);
        Exit(scene, 1, 14, 12, 8);
        var floor = scene.LevelGeometry.Single();
        for (var y = 1; y < floor.Height - 1; y++) floor.BlockedCells.Add(y * floor.Width + 8);
        var quest = new QuestSnapshot { QuestId = 3012, Initial = true };
        var tome = new ObjectSnapshot { EntityId = 40, LevelId = 13, NativeObjectId = 88, QuestId = 3012, PositionX = 5, PositionY = 9 };
        scene.Quests.Add(quest);
        scene.Objects.Add(tome);
        var route = new NativeRetreatRoute();

        Assert.Null(route.Choose(scene, 14, approachBlockedStair: true));
        Assert.Same(tome, NativeRetreatRoute.ClosedHellArmoryTome(scene, 14));
        Assert.Null(NativeRetreatRoute.ClosedHellArmoryTome(scene, 0));
        quest.Unavailable = true;
        Assert.Null(NativeRetreatRoute.ClosedHellArmoryTome(scene, 14));
        quest.Unavailable = false;
        Assert.True(floor.BlockedCells.Remove(8 * floor.Width + 8));
        quest.Variable1 = 1;
        Assert.Null(NativeRetreatRoute.ClosedHellArmoryTome(scene, 14));
        AssertPath(scene, Assert.IsType<NativeRetreatRoute.Plan>(route.Choose(scene, 14, approachBlockedStair: true)));
    }

    [Fact]
    public void RetainedHellTransitRequiresTheDownstairsWhileTownEscapeStillChoosesAnUpwardExit()
    {
        var scene = Scene(13);
        Exit(scene, 1, 0, 2, 9);
        Exit(scene, 2, 14, 15, 8);
        Exit(scene, 3, 12, 3, 8); // A much closer stair on the direct path.
        var route = new NativeRetreatRoute();
        Assert.Equal(0U, route.Choose(scene, minimumLevel: 13)!.Exit.TargetLevelId);
        var descent = route.Choose(scene, 14)!;
        Assert.Equal(14U, descent.Exit.TargetLevelId);
        Assert.DoesNotContain((3, 8), descent.Path);
        Assert.DoesNotContain((2, 9), descent.Path);
        AssertPath(scene, descent);
    }

    [Fact]
    public async Task ShallowEscapeTakesTheOpenedGapBeforeSpendingAnotherSwingOnAPursuer()
    {
        var scene = Scene(7);
        Exit(scene, 1, 6, 8, 8);
        var geometry = scene.LevelGeometry.Single();
        for (var y = 1; y < geometry.Height - 1; y++) {
            if (y == 8) continue;
            for (var x = 1; x < geometry.Width - 1; x++) geometry.BlockedCells.Add(y * geometry.Width + x);
        }
        var blocker = new MonsterSnapshot { EntityId = 10, LevelId = 7, Alive = true, HitPoints = 2, PositionX = 3, PositionY = 8 };
        var pursuer = new MonsterSnapshot { EntityId = 11, LevelId = 7, Alive = true, HitPoints = 5, PositionX = 1, PositionY = 8 };
        scene.Monsters.Add(blocker);
        scene.Monsters.Add(pursuer);
        var route = new NativeRetreatRoute();
        Assert.Null(route.Choose(scene, 6));
        var attacks = 0;

        Assert.True(await NativeCavesExitDefense.ClearAsync(() => scene, true, true, () => Task.CompletedTask, (target, budget) => {
            Assert.Equal(10U, target);
            Assert.Equal(1, budget);
            blocker.Alive = false;
            attacks++;
            return Task.FromResult(1);
        }, canWalk: current => route.Choose(current, 6) is { } plan && !route.NeedsDefense(current, plan)));

        Assert.Equal(1, attacks);
        Assert.True(pursuer.Alive);
        Assert.Equal((3, 8), route.Choose(scene, 6)!.Path[0]);
    }

    [Fact]
    public void ThreeAcceptedHellHealsDoNotExhaustTransitWhileWalkingNewGroundTowardTheStairs()
    {
        var scene = new Snapshot {
            Players = { new PlayerSnapshot { EntityId = 1, LevelId = 13, PositionX = 48, PositionY = 78,
                Life = 15488, LifeMaximum = 15488 } },
            LevelGeometry = { new LevelGeometrySnapshot { LevelId = 13, Width = 112, Height = 112 } },
        };
        Exit(scene, 1, 0, 47, 78);
        Exit(scene, 2, 14, 64, 41);
        var player = scene.Players.Single();
        var route = new NativeRetreatRoute();
        var progress = new NativeRetreatRoute.Progress(player);
        var budget = new NativeCavesCombatBudget(scene, 16);
        var supply = 16;

        // The middle waypoint was a detour. All three are previously unvisited.
        foreach (var (x, y) in new[] { (69, 63), (76, 65), (81, 45) }) {
            player.PositionX = x;
            player.PositionY = y;
            var advanced = progress.Advanced(player, route.Choose(scene, 14));
            Assert.True(advanced);
            Assert.False(budget.Exhausted(scene, --supply, transitProgress: advanced));
        }
        Assert.Equal(0, budget.ProgressRevision); // Transit cannot refund the per-floor combat/restock limit.
        Assert.Equal(0, budget.Spent);

        // Walking away and back cannot make the same ground count twice.
        foreach (var (x, y) in new[] { (76, 65), (81, 45) }) {
            player.PositionX = x;
            player.PositionY = y;
            Assert.False(progress.Advanced(player, route.Choose(scene, 14)));
            Assert.False(budget.Exhausted(scene, --supply));
        }
        Assert.True(budget.Exhausted(scene, --supply));
    }

    [Fact]
    public void HellResumeCountsTheSouthwardDetourBeforeSpendingAnotherPortalTrip()
    {
        var scene = PortalRetreatScene();
        var player = scene.Players.Single();
        (player.PositionX, player.PositionY) = (39, 69);
        scene.LevelGeometry.Add(new LevelGeometrySnapshot { LevelId = 13, Width = 112, Height = 112 });
        Exit(scene, 2, 14, 64, 41);
        var route = new NativeRetreatRoute();
        var progress = new NativeRetreatRoute.Progress(player);
        var budget = new NativeCavesCombatBudget(scene, 16);
        var supplies = new NativeRetreatSupplies(budget, new NativeCavesCombatRecovery());
        var earlier = Assert.IsType<NativeRetreatRoute.Plan>(route.Choose(scene, 14));

        (player.PositionX, player.PositionY, player.Life) = (57, 89, 15280);
        SetHealingSupply(player, 13);
        var detour = Assert.IsType<NativeRetreatRoute.Plan>(route.Choose(scene, 14));
        Assert.True(detour.Path.Count >= earlier.Path.Count);
        Assert.False(budget.Exhausted(scene, 13, transitProgress: progress.Advanced(player, detour)));
        Assert.False(supplies.Due(scene));
        Assert.False(progress.Advanced(player, detour));
    }

    [Theory]
    [InlineData(false)] [InlineData(true)]
    public async Task ALongWarpRetreatRestocksThroughItsPortalBeforeTheReserveOrNoDamageBudgetIsSpent(bool reserve)
    {
        var scene = PortalRetreatScene(); var player = scene.Players[0];
        var budget = new NativeCavesCombatBudget(scene, 16);
        var recovery = new NativeCavesCombatRecovery(); var supplies = new NativeRetreatSupplies(budget, recovery);
        var remaining = reserve ? 4 : 14;
        SetHealingSupply(player, remaining);
        // Full life is the post-potion snapshot, not a reason to keep walking under fire.
        Assert.True(supplies.Due(scene));
        var enterCalls = 0; var shops = 0;
        var result = await supplies.CheckAsync(() => scene, () => NativeTownPortalRetreat.RoundTripAsync(() => scene,
            () => Task.CompletedTask, () => {
                scene.Portals.Add(new PortalSnapshot { PortalId = 536870912, OwnerEntityId = 1,
                    SourceLevelId = 13, SourcePositionX = 27, SourcePositionY = 49, DestinationLevelId = 0,
                    DestinationPositionX = 57, DestinationPositionY = 40, Bidirectional = true, RemainingTicks = 1 });
                return Task.CompletedTask;
            }, portal => {
                Assert.Equal(536870912U, portal.PortalId); enterCalls++;
                player.LevelId = player.LevelId == 0 ? 13U : 0U;
                if (player.LevelId == 13) scene.Portals.Clear();
                return Task.CompletedTask;
            }, () => { shops++; SetHealingSupply(player, 16); return Task.CompletedTask; }));
        Assert.True(result); Assert.Equal(2, enterCalls); Assert.Equal(1, shops);
        Assert.Equal(13U, player.LevelId); Assert.Empty(scene.Portals);
        Assert.All(scene.Monsters, monster => Assert.Equal(80, monster.HitPoints));
        Assert.Equal(0, budget.Spent); Assert.False(supplies.Due(scene));
        // A portal detour does not prove the native Town-warp endpoint. The walk resumes on L13.
        var warp = new NativeTownWarpJourney.Observation(player.LevelId, false, player.PositionX, player.PositionY);
        var proof = await NativeTownWarpJourney.RunAsync(13, () => warp, destination => {
            warp = new(destination, true, destination == 0 ? 41 : 27, destination == 0 ? 81 : 49);
            return Task.CompletedTask;
        });
        Assert.True(proof.OpenedDuringLeg);
    }

    [Fact]
    public async Task PortalResuppliesKeepTheCumulativeTwoTripNoDamageGuard()
    {
        var scene = PortalRetreatScene(); var player = scene.Players[0];
        var budget = new NativeCavesCombatBudget(scene, 16); var recovery = new NativeCavesCombatRecovery();
        var supplies = new NativeRetreatSupplies(budget, recovery); var trips = 0;
        Task<bool> Restock() { trips++; SetHealingSupply(player, 16); return Task.FromResult(true); }
        for (var attempt = 0; attempt < 2; attempt++) {
            SetHealingSupply(player, 14);
            Assert.True(await supplies.CheckAsync(() => scene, Restock));
        }
        SetHealingSupply(player, 14);
        var error = await Assert.ThrowsAsync<InvalidOperationException>(() => supplies.CheckAsync(() => scene, Restock));
        Assert.Contains("no progress after two retreat/restock trips", error.Message);
        Assert.Equal(2, trips);
        Assert.All(scene.Monsters, monster => Assert.Equal(80, monster.HitPoints));
    }

    [Fact]
    public async Task AnImpossiblePortalFallsBackOnceWithoutRefundingTheOldPotionGuard()
    {
        var scene = PortalRetreatScene(); var player = scene.Players[0];
        var budget = new NativeCavesCombatBudget(scene, 16);
        var supplies = new NativeRetreatSupplies(budget, new NativeCavesCombatRecovery()); var tries = 0;
        SetHealingSupply(player, 14);
        Task<bool> Impossible() { tries++; return Task.FromResult(false); }
        Assert.False(await supplies.CheckAsync(() => scene, Impossible));
        Assert.False(await supplies.CheckAsync(() => scene, Impossible));
        Assert.Equal(1, tries); Assert.Equal(2, budget.Spent);
        SetHealingSupply(player, 13);
        Assert.True(budget.Exhausted(scene, 13));
    }

    [Theory]
    [InlineData("wrong-floor")] [InlineData("no-potions")]
    public async Task AReportedPortalRestockMustActuallyReturnWithReplenishedSupplies(string failure)
    {
        var scene = PortalRetreatScene(); var player = scene.Players[0];
        var supplies = new NativeRetreatSupplies(new NativeCavesCombatBudget(scene, 16), new NativeCavesCombatRecovery());
        SetHealingSupply(player, 4);
        var error = await Assert.ThrowsAsync<InvalidOperationException>(() => supplies.CheckAsync(() => scene, () => {
            if (failure == "wrong-floor") { player.LevelId = 0; SetHealingSupply(player, 16); }
            return Task.FromResult(true);
        }));
        Assert.Contains("return to its floor with replenished healing supplies", error.Message);
    }

    [Fact]
    public void HealthyShallowTravelAndDeepTravelWithSuppliesDoNotStartPortalRestockLoops()
    {
        var scene = PortalRetreatScene(); var player = scene.Players[0];
        var supplies = new NativeRetreatSupplies(new NativeCavesCombatBudget(scene, 16), new NativeCavesCombatRecovery());
        Assert.False(supplies.Due(scene)); // TP scrolls are present, but no healing has been spent.
        player.LevelId = 6; SetHealingSupply(player, 2);
        Assert.False(supplies.Due(scene));
        player.LevelId = 13; player.Inventory.Clear(); // Neither a scroll nor a return portal exists.
        Assert.False(supplies.Due(scene));
    }

    [Fact]
    public async Task ReachingTheReserveDuringAnActiveWalkInterruptsBeforeAnotherStepAndPreservesItsReceipt()
    {
        var scene = PortalRetreatScene(); var player = scene.Players[0];
        SetHealingSupply(player, 5); player.Life = 7200;
        player.CombatMode = PlayerCombatMode.WalkSouthwards;
        player.NativeWalkPathPending = true; player.CurrentAction = new PlayerActionSnapshot { Kind = PlayerActionKind.Move };
        var budget = new NativeCavesCombatBudget(scene, 5);
        var supplies = new NativeRetreatSupplies(budget, new NativeCavesCombatRecovery());
        var receipt = new CommandResult { ClientSequence = 10, AppliedTick = 100, Status = CommandStatus.Accepted };
        scene.Tick = 100;
        var boundary = new AcceptanceCommandBoundary.Observation(scene, receipt, 10, 0) { ReceiptIntentSequence = 10 };
        var healCalls = 0;
        var moveReceipt = await NativeDeepCombatWait.WaitAsync(() => boundary,
            () => throw new Exception("The reserve must interrupt before another walk frame"), () => {
                healCalls++; SetHealingSupply(player, 4); player.Life = 15488;
                return Task.CompletedTask;
            }, _ => true, _ => false, "Retreat walk", expectedIntent: 10,
            interrupt: snapshot => supplies.Due(snapshot));
        Assert.Equal(receipt, moveReceipt); Assert.Equal(1, healCalls);
        Assert.True(player.NativeWalkPathPending); // The real portal driver cancels this path before its cast.
        Assert.True(await supplies.CheckAsync(() => scene, () => {
            player.NativeWalkPathPending = false; player.CombatMode = PlayerCombatMode.Stand; player.CurrentAction = null;
            SetHealingSupply(player, 16); return Task.FromResult(true);
        }));
        Assert.Equal(0, budget.Spent);
    }

    private static Snapshot PortalRetreatScene()
    {
        var player = new PlayerSnapshot { EntityId = 1, LevelId = 13, PositionX = 27, PositionY = 49, Life = 15488, LifeMaximum = 15488 };
        player.Inventory.Add(new ItemSnapshot { ItemSeed = 99, State = new ItemStateSnapshot { StableItemId = 2127,
            SpellId = 39, SpellSourceKind = ItemSpellSourceKind.ConsumableItem } });
        SetHealingSupply(player, 16);
        var scene = new Snapshot { Players = { player } };
        foreach (var point in new[] { (25, 44), (26, 43), (27, 43) })
            scene.Monsters.Add(new MonsterSnapshot { EntityId = (uint)(point.Item2 * 112 + point.Item1), LevelId = 13,
                PositionX = point.Item1, PositionY = point.Item2, Alive = true, NativeMonsterType = 102, NativeAi = "Succubus", HitPoints = 80 });
        return scene;
    }

    private static void SetHealingSupply(PlayerSnapshot player, int count)
    {
        for (var index = player.Inventory.Count - 1; index >= 0; index--)
            if (player.Inventory[index].State.ItemActionKind == ItemActionKind.RestoreFullLife) player.Inventory.RemoveAt(index);
        for (var index = 0; index < count; index++) player.Inventory.Add(new ItemSnapshot { ItemSeed = (uint)(100 + index),
            State = new ItemStateSnapshot { StableItemId = 2181, ItemActionKind = ItemActionKind.RestoreFullLife } });
    }

    [Fact]
    public void ShallowRetreatRoutesAroundAcidAndUsesTheCellWhenThePuddleExpires()
    {
        var scene = Scene(6);
        var player = scene.Players[0];
        (player.PositionX, player.PositionY) = (5, 8);
        Exit(scene, 1, 5, 8, 8);
        scene.Projectiles.Add(new ProjectileSnapshot { LevelId = 6, PositionX = 6, PositionY = 8,
            Behavior = (int)Devilution.Protocol.AuthoritativeProjectileBehavior.AcidSplat });
        scene.Projectiles.Add(new ProjectileSnapshot { LevelId = 6, PositionX = 7, PositionY = 8,
            Behavior = (int)Devilution.Protocol.AuthoritativeProjectileBehavior.AcidPuddle });
        var route = new NativeRetreatRoute();
        var detour = route.Choose(scene, 5)!;
        Assert.DoesNotContain((6, 8), detour.Path);
        Assert.DoesNotContain((7, 8), detour.Path);
        AssertPath(scene, detour);
        scene.Projectiles.Clear();
        Assert.Equal((6, 8), route.Choose(scene, 5)!.Path[0]);
    }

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

    /**
     * L13 and L14 quest stops: the bot's own withdrawal left the hero on the same tile, so the first step counted
     * as refused and forced a detour that asked for a fight. The fighter judged the whole route, saw it open and
     * declined. Both answers repeated on one tick until the progress guard ended the journey.
     */
    [Fact]
    public async Task ADeclinedFightRetriesTheStepThatACancelledWalkLeftBehind()
    {
        var scene = Scene(13); var player = scene.Players[0]; player.PositionX = 8;
        Exit(scene, 1, 14, 26, 8); Pack(scene, 7, 8);
        scene.Monsters[1].PositionX = 7; scene.Monsters[1].PositionY = 7;
        var route = new NativeRetreatRoute();
        var walks = new List<(int X, int Y)>(); var declined = 0;
        var arrived = await route.WalkAsync(() => scene, () => Task.CompletedTask, cell => {
            walks.Add(cell);
            if (walks.Count == 1) return Task.CompletedTask; // Withdrawn to the same tile before the first step.
            (player.PositionX, player.PositionY) = cell;
            if (cell == (26, 8)) player.LevelId = 14;
            return Task.CompletedTask;
        }, () => {
            Assert.False(route.NeedsDefense(scene, 14)); // The live fighter's canWalk check.
            declined++;
            return Task.FromResult(false);
        }, 14, approachBlockedStair: true);

        Assert.Equal(14U, arrived);
        Assert.Equal(1, declined);
        Assert.Equal(walks[0], walks[1]);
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
        // Only a Hell stair search commits to the shortest route; this L13 escape keeps avoiding threats.
        Assert.Contains("stalled since tick 0, path=23/23, reaches=True, committed=False, refused steps=0, near=[]", error.Message);
        Assert.Contains("steps since the stall", error.Message);
        Assert.InRange(calls, 24, 27);
    }

    [Fact]
    public async Task KillsAtABoxedExitRefundTheStallGuardButTheFightStaysBounded()
    {
        // qb2 Betrayer: the Warrior cut through one L13 blocker after another at (40,40) without leaving its tile.
        var scene = Scene(13); Exit(scene, 1, 12, 26, 8);
        scene.Monsters.Add(new MonsterSnapshot { EntityId = 100, LevelId = 13, Alive = true, NativeMonsterType = 94, PositionX = 3, PositionY = 8 });
        foreach (var y in new[] { 7, 9 }) scene.LevelGeometry[0].BlockedCells.Add(y * 30 + 2);
        scene.LevelGeometry[0].BlockedCells.Add(8 * 30 + 1);
        var fights = 0;
        var error = await Assert.ThrowsAsync<InvalidOperationException>(() => new NativeRetreatRoute().WalkAsync(() => scene,
            () => Task.CompletedTask, _ => throw new Exception("The only way out is occupied"), () => {
                // Forty blockers die and are replaced at once; the forty-first cannot be killed.
                if (++fights <= 40) scene.Corpses.Add(new CorpseSnapshot { EntityId = 1000U + (uint)fights, LevelId = 13 });
                return Task.FromResult(true);
            }, 12, approachBlockedStair: true));
        Assert.Contains("Native retreat made no route progress over 24 settled steps on L13", error.Message);
        Assert.InRange(fights, 63, 66);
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

    [Theory] [InlineData(5U)] [InlineData(9U)] [InlineData(13U)]
    public void ASectionRetreatNeverChoosesTheEarlierFamilyEvenWhenItsStairsAreCloser(uint start)
    {
        var scene = Scene(start);
        Exit(scene, 1, start - 1, 3, 8);
        Assert.Equal(start - 1, new NativeRetreatRoute().Choose(scene)!.Exit.TargetLevelId);
        Assert.Null(new NativeRetreatRoute().Choose(scene, minimumLevel: start));
        Exit(scene, 2, 0, 12, 8);
        Assert.Equal(0U, new NativeRetreatRoute().Choose(scene, minimumLevel: start)!.Exit.TargetLevelId);
        scene.LevelGeometry[0].WarpTriggers.RemoveAt(1);
        Assert.Null(new NativeRetreatRoute().Choose(scene, minimumLevel: start));
    }

    [Fact]
    public async Task AnEscapeSealedByAVisibleBlockerClosesInAndFightsInsteadOfStopping()
    {
        // qm4 Leoric L3->L2 and Hell seed 1 L12->L11: visible actors sealed every stair route,
        // nobody was adjacent, and transit stopped with "no reachable route".
        var scene = Scene(3);
        Exit(scene, 1, 2, 12, 8);
        var player = scene.Players.Single();
        var geometry = scene.LevelGeometry.Single();
        for (var y = 1; y < 19; y++) {
            if (y == 8) continue;
            for (var x = 1; x < 29; x++) geometry.BlockedCells.Add(y * 30 + x);
        }
        var monster = new MonsterSnapshot { EntityId = 10, LevelId = 3, Alive = true, HitPoints = 2, PositionX = 7, PositionY = 8 };
        scene.Monsters.Add(monster);
        var route = new NativeRetreatRoute();
        Assert.Null(route.Choose(scene, 2));
        var fights = 0;
        Task<bool> ClearAdjacent()
        {
            if (NativeCavesExitDefense.Target(scene, player, true) != monster.EntityId) return Task.FromResult(false);
            fights++;
            monster.Alive = false;
            return Task.FromResult(true);
        }
        var arrived = await route.WalkAsync(() => scene, () => Task.CompletedTask, cell => {
            Assert.True(monster.Alive || cell.X > 6);
            (player.PositionX, player.PositionY) = cell;
            if (cell == (12, 8)) player.LevelId = 2;
            return Task.CompletedTask;
        }, ClearAdjacent, 2, waitForPassage: _ => Task.CompletedTask);
        Assert.Equal(2U, arrived);
        Assert.Equal(1, fights);
    }

    [Fact]
    public async Task ASealedEscapeFightsItsAdjacentAttackerBeforeClosingIn()
    {
        var scene = Scene(11);
        Exit(scene, 1, 10, 12, 8);
        var player = scene.Players.Single();
        (player.PositionX, player.PositionY) = (5, 8);
        var geometry = scene.LevelGeometry.Single();
        for (var y = 1; y < 19; y++) {
            if (y == 8) continue;
            for (var x = 1; x < 29; x++) geometry.BlockedCells.Add(y * 30 + x);
        }
        var pursuer = new MonsterSnapshot { EntityId = 10, LevelId = 11, Alive = true, HitPoints = 2, PositionX = 4, PositionY = 8 };
        var sealer = new MonsterSnapshot { EntityId = 11, LevelId = 11, Alive = true, HitPoints = 2, PositionX = 9, PositionY = 8 };
        scene.Monsters.Add(pursuer);
        scene.Monsters.Add(sealer);
        var route = new NativeRetreatRoute();
        Assert.Null(route.Choose(scene, 10));
        Assert.NotEmpty(route.Choose(scene, 10, approachBlockedStair: true)!.Path);
        var fights = new List<uint>();
        Task<bool> ClearAdjacent()
        {
            if (NativeCavesExitDefense.Target(scene, player, true) is not { } target) return Task.FromResult(false);
            fights.Add(target);
            scene.Monsters.Single(monster => monster.EntityId == target).Alive = false;
            return Task.FromResult(true);
        }
        var arrived = await route.WalkAsync(() => scene, () => Task.CompletedTask, cell => {
            Assert.False(pursuer.Alive); // The adjacent attacker is fought before any closing step.
            (player.PositionX, player.PositionY) = cell;
            if (cell == (12, 8)) player.LevelId = 10;
            return Task.CompletedTask;
        }, ClearAdjacent, 10, waitForPassage: _ => Task.CompletedTask);
        Assert.Equal(10U, arrived);
        Assert.Equal(new uint[] { 10, 11 }, fights);
    }

    [Fact]
    public async Task AnEscapeWhoseStairIsWalledOffStillReportsNoReachableRoute()
    {
        var scene = Scene(3);
        Exit(scene, 1, 2, 12, 8);
        var geometry = scene.LevelGeometry.Single();
        for (var y = 1; y < 19; y++) geometry.BlockedCells.Add(y * 30 + 10);
        var error = await Assert.ThrowsAsync<InvalidOperationException>(() => new NativeRetreatRoute().WalkAsync(() => scene,
            () => Task.CompletedTask, _ => throw new InvalidOperationException("No walk through a wall"),
            () => Task.FromResult(false), 2));
        Assert.Contains("Native transit has no reachable route on L3 to L2", error.Message);
    }

    [Fact]
    public void TheL15TransitWalksToTheRedPortalAndTheLairExitByTheirTargetLevels()
    {
        // qb8 Diablo: the Betrayer travels now use the Warrior's transit instead of a raw generated route,
        // so the plan must pick the red portal on L15 and the return portal in the lair, not a stair.
        const uint lair = Devilution.Protocol.NativeSetLevelPresentation.BetrayerLevelId;
        var floor = Scene(15);
        Exit(floor, 1113, 14, 3, 3);
        Exit(floor, 1016, 16, 27, 17);
        Exit(floor, 5, lair, 20, 8);
        Assert.True(NativeRetreatRoute.UseForTransit(15, lair, escaping: false));
        Assert.Equal(lair, new NativeRetreatRoute().Choose(floor, lair, approachBlockedStair: true)!.Exit.TargetLevelId);
        Assert.Equal(16U, new NativeRetreatRoute().Choose(floor, 16, approachBlockedStair: true)!.Exit.TargetLevelId);

        var chamber = Scene(lair);
        Exit(chamber, 6, 15, 20, 8);
        Assert.False(NativeRetreatRoute.UseForTransit(lair, 15, escaping: false)); // The ordinary route with retries.
        Assert.Equal(15U, new NativeRetreatRoute().Choose(chamber, 15)!.Exit.TargetLevelId);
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
