using Devilution.Client.Acceptance;
using Devilution.Protocol.V1;
using Xunit;

namespace Devilution.Client.Protocol.Tests;

public sealed class NativeMeleePursuitTests
{
    [Theory]
    [InlineData(Devilution.Protocol.NativeSetLevelPresentation.LeoricLevelId, true)]
    [InlineData(Devilution.Protocol.NativeSetLevelPresentation.PoisonedWaterLevelId, true)]
    [InlineData(68U, false)]
    public void SearchesNativeSetLevelsForAnOutOfSightQuestTarget(uint level, bool canExplore)
        => Assert.Equal(canExplore, new NativeMeleePursuit().CanExplore(level, requiredTarget: 123));

    [Theory]
    [InlineData(20U)] [InlineData(200U)]
    public void TownRestockingDoesNotSpendTheActiveChaseClockOrResetItsRemainingBounds(uint rate)
    {
        var scene = Scene(Monster(10, 10, 5)); scene.Tick = 1000;
        var pursuit = new NativeMeleePursuit(rate);
        Assert.NotNull(Choose(pursuit, scene)); pursuit.Stepped(10);
        var departed = scene.Tick + 2 * rate;
        var returned = departed + 15 * rate; // Recorded L16 escape/shop/return took about 2,900 ticks at 200 Hz.
        pursuit.ResumeAfterTown(departed, returned);
        scene.Tick = returned;
        Assert.NotNull(Choose(pursuit, scene));
        Assert.False(pursuit.LastSearchExhausted);
        scene.Tick += 12 * rate;
        Assert.Null(Choose(pursuit, scene)); Assert.True(pursuit.LastSearchExhausted);
    }

    [Fact]
    public void TownIntermissionsKeepThePerTargetStepAndExplorationBudgets()
    {
        var scene = Scene(Monster(10, 10, 5)); scene.Tick = 1000;
        var pursuit = new NativeMeleePursuit(maximumChaseSteps: 2);
        Assert.NotNull(Choose(pursuit, scene));
        pursuit.ExploredStep(scene.Players[0]);
        for (var i = 0; i < 7; i++) pursuit.Stepped(10); // Two pursuit steps plus the five-tile approach allowance.
        pursuit.ResumeAfterTown(1000, 2000); scene.Tick = 2000;
        Assert.Equal(1, pursuit.ExplorationSteps);
        Assert.Null(Choose(pursuit, scene)); Assert.True(pursuit.LastSearchExhausted);
    }

    [Fact]
    public void AnAlreadyExpiredChaseCannotBeRefundedByATownTrip()
    {
        var scene = Scene(Monster(10, 10, 5)); scene.Tick = 100;
        var pursuit = new NativeMeleePursuit(20);
        Assert.NotNull(Choose(pursuit, scene));
        scene.Tick += 20 * 12;
        var departed = scene.Tick; scene.Tick += 20 * 15;
        pursuit.ResumeAfterTown(departed, scene.Tick);
        Assert.Null(Choose(pursuit, scene)); Assert.True(pursuit.LastSearchExhausted);
        Assert.Throws<ArgumentOutOfRangeException>(() => pursuit.ResumeAfterTown(100, 99));
    }

    [Fact]
    public void RecordedL16AdvocateCanBePursuedAfterTownWhenItLeavesAdjacencyAgain()
    {
        var player = new PlayerSnapshot { EntityId = 1, LevelId = 16, PositionX = 52, PositionY = 32, Life = 15488 };
        var target = new MonsterSnapshot { EntityId = 151982178, LevelId = 16, NativeMonsterType = 108,
            NativeAi = "Counselor", Alive = true, PositionX = 50, PositionY = 29, HitPoints = 37 };
        var scene = new Snapshot { Tick = 46426, Players = { player }, Monsters = { target } };
        var geometry = new LevelGeometrySnapshot { LevelId = 16, Width = 112, Height = 112 };
        var pursuit = new NativeMeleePursuit(200);
        NativeMeleePursuit.Decision? Plan() => pursuit.Choose(scene, player, geometry,
            (x, y) => (uint)x < 112 && (uint)y < 112 && (x, y) != (target.PositionX, target.PositionY),
            monster => Math.Max(Math.Abs(monster.PositionX - player.PositionX), Math.Abs(monster.PositionY - player.PositionY)) <= 1);
        Assert.NotNull(Plan()); pursuit.Stepped(target.EntityId);
        scene.Tick = 46782; (player.PositionX, player.PositionY) = (50, 24);
        (target.PositionX, target.PositionY) = (51, 23);
        Assert.True(Plan()!.Attack);
        pursuit.ResumeAfterTown(46895, 49860);
        scene.Tick = 49893; (player.PositionX, player.PositionY) = (50, 23);
        (target.PositionX, target.PositionY) = (51, 24);
        Assert.True(Plan()!.Attack); // Recorded attack 549 after the exact portal return.
        scene.Tick = 49950; (target.PositionX, target.PositionY) = (52, 25); target.HitPoints = 62;
        Assert.NotNull(Plan()); Assert.False(pursuit.LastSearchExhausted);
    }

    [Fact]
    public void L8DoorFightAimsAtTheSameSneakAfterItMovesDuringInputPreparation()
    {
        var player = new PlayerSnapshot { EntityId = 1, LevelId = 8, PositionX = 59, PositionY = 61, Life = 11120 };
        var sneak = new MonsterSnapshot { EntityId = 151457813, LevelId = 8, Alive = true, NativeMonsterType = 32,
            NativeAi = "Sneak", PositionX = 58, PositionY = 61, HitPointsQ6 = 1344 };
        var faded = new MonsterSnapshot { EntityId = 151457814, LevelId = 8, Alive = true, NativeMonsterType = 32,
            NativeAi = "Sneak", PositionX = 58, PositionY = 60, HitPointsQ6 = 1312, SneakHidden = true };
        var scene = new Snapshot { Tick = 40524, Players = { player }, Monsters = { sneak, faded } };
        Assert.True(NativeMeleePursuit.IsAttackInRange(player, faded));
        Assert.False(NativeMeleePursuit.CanClickAttack(scene, player, faded));
        Assert.Same(sneak, NativeMeleePursuit.RefreshAttackAim(scene, player, sneak.EntityId));

        // The draw/controls wait completed at a later snapshot. The old tile no longer selects this Sneak.
        scene.Tick += 9;
        sneak.PositionY = 60;
        var aimed = Assert.IsType<MonsterSnapshot>(NativeMeleePursuit.RefreshAttackAim(scene, player, sneak.EntityId));
        Assert.Equal((58, 60), (aimed.PositionX, aimed.PositionY));
        sneak.Moving = true; sneak.FuturePositionX = 57; sneak.FuturePositionY = 60;
        Assert.Null(NativeMeleePursuit.RefreshAttackAim(scene, player, sneak.EntityId));
    }

    [Fact]
    public void RefusedL7SwingReacquiresTheSameMonsterAtItsNewTile()
    {
        var target = Monster(151392329, 49, 52);
        var alternate = Monster(151392334, 48, 51);
        var scene = Scene(target, alternate);
        var player = scene.Players.Single();
        (player.PositionX, player.PositionY) = (48, 52);
        var refusals = new NativeMeleePursuit.AttackRefusals();
        var aim = Assert.IsType<MonsterSnapshot>(NativeMeleePursuit.RefreshAttackAim(scene, player, target.EntityId));
        refusals.Record(player, aim);

        Assert.False(refusals.CanRetry(player, target));
        Assert.True(refusals.CanRetry(player, alternate));
        target.Moving = true;
        (target.FuturePositionX, target.FuturePositionY) = (49, 53);
        Assert.True(refusals.CanRetry(player, target));
        refusals.Record(player, target);
        target.Moving = false;
        (target.PositionX, target.PositionY) = (49, 53);
        Assert.True(refusals.CanRetry(player, target));
        Assert.Equal(53, NativeMeleePursuit.RefreshAttackAim(scene, player, target.EntityId)!.PositionY);
    }

    [Fact]
    public void ThemeAcidSidestepUsesADifferentDryTileWhenTheLastRefugeIsInReach()
    {
        var scene = Scene();
        var player = scene.Players.Single();
        var floor = new LevelGeometrySnapshot { LevelId = player.LevelId, Width = 20, Height = 20 };
        scene.LevelGeometry.Add(floor);
        (player.PositionX, player.PositionY) = (5, 5);
        var puddle = new ProjectileSnapshot { LevelId = player.LevelId, PositionX = 5, PositionY = 5,
            Behavior = (int)Devilution.Protocol.AuthoritativeProjectileBehavior.AcidPuddle };
        scene.Projectiles.Add(puddle);
        var pursuit = new NativeMeleePursuit(200, exploreShallow: true);
        Assert.Equal((5, 6), pursuit.TryLeaveShallowAcid(scene, player, floor));
        player.PositionY = puddle.PositionY = 6;
        floor.BlockedCells.Add(new[] { 7 * floor.Width + 5, 6 * floor.Width + 6 });
        Assert.Equal((4, 6), pursuit.TryLeaveShallowAcid(scene, player, floor));
    }

    [Fact]
    public void ThemePursuitLeavesTheAimedTileBeforeTheAcidVolleyLands()
    {
        var player = new PlayerSnapshot { EntityId = 1, LevelId = 6, PositionX = 49, PositionY = 48,
            Life = 8854, LifeMaximum = 11776, LightRadius = 10 };
        var geometry = new LevelGeometrySnapshot { LevelId = 6, Width = 112, Height = 112 };
        geometry.BlockedCells.Add(new[] { 48 * 112 + 48, 49 * 112 + 48 });
        geometry.NativeVisionBlockedCells.Add(geometry.BlockedCells);
        var scene = new Snapshot { Tick = 34810, Players = { player }, LevelGeometry = { geometry } };
        scene.Projectiles.Add(new[] {
            new ProjectileSnapshot { LevelId = 6, PositionX = 45, PositionY = 45, TargetX = 49, TargetY = 48,
                Behavior = (int)Devilution.Protocol.AuthoritativeProjectileBehavior.Acid },
            new ProjectileSnapshot { LevelId = 6, PositionX = 46, PositionY = 46, TargetX = 49, TargetY = 48,
                Behavior = (int)Devilution.Protocol.AuthoritativeProjectileBehavior.Acid },
        });
        Assert.True(NativeRouteHealingPolicy.ThresholdReachedInSnapshot(scene, false));
        var pursuit = new NativeMeleePursuit(200, exploreShallow: true);
        Assert.Equal((49, 49), pursuit.TryLeaveShallowAcid(scene, player, geometry));
        scene.Projectiles[1].TargetY = 47;
        Assert.Null(pursuit.TryLeaveShallowAcid(scene, player, geometry));
    }

    [Fact]
    public void ReachableMeleeTakesPriorityOverARetreatingArcher()
    {
        var ranged = Monster(10, 8, 5, "GoatRanged", 9, 5);
        var melee = Monster(11, 10, 8);
        var scene = Scene(ranged, melee);
        Assert.Equal(melee.EntityId, Choose(new(), scene)!.Target.EntityId);
    }

    [Fact]
    public void OnlyTargetAndCorneredTargetsRemainEligible()
    {
        var ranged = Monster(10, 8, 5, "SkeletonRanged", 9, 5);
        Assert.Equal(ranged.EntityId, Choose(new(), Scene(ranged))!.Target.EntityId);
        var melee = Monster(11, 13, 10);
        var scene = Scene(ranged, melee);
        var choice = Choose(new(), scene, (x, y) => x >= 10);
        Assert.Equal(ranged.EntityId, choice!.Target.EntityId);
        Assert.True(choice.Cornered);
    }

    [Fact]
    public void ACloserUnreachableMonsterDoesNotHideAReachableAlternative()
    {
        var blocked = Monster(10, 8, 5); var reachable = Monster(11, 5, 10);
        var scene = Scene(blocked, reachable);
        Assert.Equal(reachable.EntityId, Choose(new(), scene, (x, y) => x == 7)!.Target.EntityId);
    }

    public static IEnumerable<object[]> Directions => from x in new[] { -1, 0, 1 } from y in new[] { -1, 0, 1 }
        where x != 0 || y != 0 select new object[] { x, y };

    [Theory]
    [MemberData(nameof(Directions))]
    public void InterceptionUsesTheFutureTileAndCutsOffEachObservedRetreatDirection(int dx, int dy)
    {
        var target = Monster(10, 10, 10, "Counselor", 10 + dx, 10 + dy);
        var scene = Scene(target); scene.Players[0].PositionX = 10 - 4 * dx; scene.Players[0].PositionY = 10 - 4 * dy;
        var decision = Choose(new(), scene)!;
        Assert.True(decision.Retreating);
        Assert.False(decision.Cornered);
        Assert.True((decision.Goal.X - target.FuturePositionX) * dx + (decision.Goal.Y - target.FuturePositionY) * dy > 0);
        Assert.InRange(Math.Max(Math.Abs(decision.Goal.X - target.FuturePositionX), Math.Abs(decision.Goal.Y - target.FuturePositionY)), 1, 1);
        Assert.NotEqual((target.PositionX, target.PositionY), decision.Goal);
    }

    [Theory]
    [MemberData(nameof(Directions))]
    public void EveryAdjacentDirectionInterruptsTheChaseForAnAttack(int dx, int dy)
    {
        var initial = Monster(10, 12, 5); var adjacent = Monster(11, 5 + dx, 5 + dy, "GoatRanged");
        var pursuit = new NativeMeleePursuit(preferredTarget: initial.EntityId);
        var scene = Scene(initial);
        Assert.False(Choose(pursuit, scene)!.Attack);
        scene.Monsters.Add(adjacent); scene.Players[0].CurrentAction = new PlayerActionSnapshot { Kind = PlayerActionKind.Move };
        var choice = Choose(pursuit, scene)!;
        Assert.True(choice.Attack);
        Assert.Equal(adjacent.EntityId, choice.Target.EntityId);
        Assert.Null(choice.Step);
    }

    [Fact]
    public void StepsAreBoundedPerTargetAndTheNextTargetIsSelected()
    {
        var scene = Scene(Monster(10, 10, 5), Monster(11, 11, 8));
        var pursuit = new NativeMeleePursuit(maximumChaseSteps: 2);
        Assert.Equal(10U, Choose(pursuit, scene)!.Target.EntityId);
        for (var step = 0; step < 10 && Choose(pursuit, scene)!.Target.EntityId == 10; step++) pursuit.Stepped(10);
        Assert.Equal(11U, Choose(pursuit, scene)!.Target.EntityId);
        for (var step = 0; step < 10 && Choose(pursuit, scene) is not null; step++) pursuit.Stepped(11);
        Assert.Null(Choose(pursuit, scene)); Assert.True(pursuit.LastSearchExhausted);
        scene.Monsters[0].PositionX = 6;
        Assert.True(Choose(pursuit, scene)!.Attack); // An exhausted chase never prevents an available attack.
    }

    [Theory]
    [InlineData(20U)] [InlineData(200U)]
    public void TickBoundScalesWithTheHostClockAndSwitchesTargets(uint rate)
    {
        var scene = Scene(Monster(10, 10, 5), Monster(11, 11, 8)); scene.Tick = 10;
        var pursuit = new NativeMeleePursuit(rate);
        Assert.Equal(10U, Choose(pursuit, scene)!.Target.EntityId);
        scene.Tick += 12 * rate;
        Assert.Equal(11U, Choose(pursuit, scene)!.Target.EntityId);
    }

    [Fact]
    public void ASettledStepReevaluatesNewReachableMeleeInsteadOfKeepingAnEvasiveTarget()
    {
        var ranged = Monster(10, 9, 5, "Magma", 10, 5);
        var scene = Scene(ranged); var pursuit = new NativeMeleePursuit();
        Assert.Equal(10U, Choose(pursuit, scene)!.Target.EntityId);
        pursuit.Stepped(10); scene.Tick++;
        scene.Monsters.Add(Monster(11, 7, 7));
        Assert.Equal(11U, Choose(pursuit, scene)!.Target.EntityId);
    }

    [Fact]
    public void PublishedOpenDoorsAndOccupiedFutureTilesUseTheSameConservativeWalkGrid()
    {
        var scene = Scene(Monster(10, 8, 5, "GoatRanged", 9, 5));
        var geometry = new LevelGeometrySnapshot { Width = 20, Height = 20 };
        geometry.StaticObjectBlockedCells.Add(7 * 20 + 7);
        scene.Objects.Add(new ObjectSnapshot { EntityId = 30, LevelId = 5, NativeObjectId = 42, PositionX = 7, PositionY = 7, MissilePassable = true });
        scene.Monsters.Add(new MonsterSnapshot { EntityId = 11, LevelId = 5, Alive = true, IsPlayerMinion = true, PositionX = 5, PositionY = 6 });
        var blocked = NativeMeleePursuit.BlockedCells(scene, scene.Players[0], geometry);
        Assert.DoesNotContain(7 * 20 + 7, blocked);
        Assert.Contains(5 * 20 + 8, blocked); Assert.Contains(5 * 20 + 9, blocked);
        Assert.Contains(6 * 20 + 5, blocked);
        scene.Objects[0].MissilePassable = false;
        Assert.Contains(7 * 20 + 7, NativeMeleePursuit.BlockedCells(scene, scene.Players[0], geometry));
    }

    [Theory]
    [InlineData(74U)]
    [InlineData(75U)]
    public void AnOpenedCavesDoorAllowsPursuitAndAClosedOneStillBlocks(uint nativeType)
    {
        var scene = Scene(Monster(10, 8, 5));
        scene.Players[0].LevelId = scene.Monsters[0].LevelId = 11;
        var geometry = new LevelGeometrySnapshot { Width = 20, Height = 20 };
        geometry.StaticObjectBlockedCells.Add(5 * 20 + 6);
        scene.Objects.Add(new ObjectSnapshot { EntityId = 30, LevelId = 11, NativeObjectId = nativeType,
            PositionX = 6, PositionY = 5, MissilePassable = true });
        Assert.DoesNotContain(5 * 20 + 6, NativeMeleePursuit.BlockedCells(scene, scene.Players[0], geometry));
        scene.Objects[0].MissilePassable = false;
        Assert.Contains(5 * 20 + 6, NativeMeleePursuit.BlockedCells(scene, scene.Players[0], geometry));
    }

    [Fact]
    public void WoundedCavesGargoyleIsPursuedPastHealthyAdjacentAttackersAndRetainsFocusAfterHealing()
    {
        // The recorded L11 target lost more than half its HP, moved one cell out of
        // range, and was permanently excluded while the bot attacked the rest of the pack.
        var wounded = Monster(10, 7, 5, "Gargoyle");
        wounded.HitPointsQ6 = 1142; wounded.MaxHitPointsQ6 = 2880;
        var healthy = Monster(11, 6, 4, "Gargoyle");
        healthy.HitPointsQ6 = healthy.MaxHitPointsQ6 = 3200;
        var scene = Scene(wounded, healthy);
        scene.Players[0].LevelId = wounded.LevelId = healthy.LevelId = 11;
        var pursuit = new NativeMeleePursuit(preferredTarget: wounded.EntityId);

        var decision = Choose(pursuit, scene)!;
        Assert.False(decision.Attack);
        Assert.Equal(wounded.EntityId, decision.Target.EntityId);
        Assert.Equal((6, 5), decision.Step);
        Assert.False(pursuit.AcceptsAttackBoundary(healthy.EntityId));
        Assert.True(pursuit.AcceptsAttackBoundary(wounded.EntityId));
        scene.Tick += 80;
        wounded.HitPointsQ6 = wounded.MaxHitPointsQ6;
        Assert.Equal(wounded.EntityId, Choose(pursuit, scene)!.Target.EntityId);
        scene.Players[0].PositionX = 6;
        decision = Choose(pursuit, scene)!;
        Assert.True(decision.Attack);
        Assert.Equal(wounded.EntityId, decision.Target.EntityId);
    }

    [Fact]
    public void AFocusedGargoyleBehindAnImpassableWallDoesNotHideAnAdjacentAttacker()
    {
        var wounded = Monster(10, 8, 5, "Gargoyle");
        wounded.HitPointsQ6 = 100; wounded.MaxHitPointsQ6 = 1000;
        var adjacent = Monster(11, 5, 6);
        var scene = Scene(wounded, adjacent);
        scene.Players[0].LevelId = wounded.LevelId = adjacent.LevelId = 11;
        var decision = Choose(new(preferredTarget: wounded.EntityId), scene, (x, y) => x == 7)!;
        Assert.True(decision.Attack);
        Assert.Equal(adjacent.EntityId, decision.Target.EntityId);
    }

    private static MonsterSnapshot Monster(uint id, int x, int y, string ai = "Zombie", int? futureX = null, int? futureY = null)
        => new() { EntityId = id, LevelId = 5, PositionX = x, PositionY = y, Alive = true, NativeAi = ai,
            HitPoints = 10, MaxHitPoints = 10, Moving = futureX.HasValue, FuturePositionX = futureX ?? x, FuturePositionY = futureY ?? y };
    [Theory]
    [InlineData(9U)] [InlineData(13U)]
    public void NativePathPursuitWalksContinuouslyToItsInterceptionInsteadOfPayingALeadForEveryTile(uint level)
    {
        var target = Monster(10, 12, 5, "GoatRanged", 13, 5);
        var scene = Scene(target); scene.Players[0].LevelId = target.LevelId = level;
        var choice = Choose(new(), scene)!;
        Assert.False(choice.Attack);
        Assert.True(choice.Retreating);
        Assert.Equal(choice.Goal, choice.Step);
        Assert.True(Math.Max(Math.Abs(choice.Step!.Value.X - 5), Math.Abs(choice.Step.Value.Y - 5)) > 1);
        // At 200 Hz an 80-tick command lead dominated the native eight-frame Warrior walk.
        // One click now submits the whole ordinary native path, allowing an adjacent-attack interrupt.
    }

    [Fact]
    public void ALongInterceptionOutsideTheWorldControlUsesAVisibleFirstStepInsteadOfClickingTheHud()
    {
        var target = Monster(10, 12, 5, "GoatRanged", 13, 5);
        var scene = Scene(target); scene.Players[0].LevelId = target.LevelId = 13;
        var choice = Choose(new(), scene)!;
        Assert.Equal(choice.Goal, choice.ClickPoint(_ => true));
        Assert.Equal(choice.FirstStep, choice.ClickPoint(cell => cell.X <= 8));
        Assert.Throws<InvalidOperationException>(() => choice.ClickPoint(_ => false));
    }

    [Fact]
    public void DeepPursuitChoosesTheExposedEdgeRatherThanEnteringTheCentreOfAShooterPack()
    {
        var scene = Scene(Monster(10, 10, 10, "GoatRanged")); scene.Players[0].LevelId = 13;
        scene.Players[0].PositionX = 10; scene.Players[0].PositionY = 5;
        scene.Monsters[0].LevelId = 13;
        scene.Monsters.Add(Enumerable.Range(0, 6).Select(i => new MonsterSnapshot {
            EntityId = (uint)i + 20, LevelId = 13, Alive = true, NativeAi = "GoatRanged", PositionX = 9 + i % 3, PositionY = 12 + i / 3,
        }));
        var choice = Choose(new(preferredTarget: 10), scene)!;
        Assert.Equal(10U, choice.Target.EntityId);
        Assert.True(choice.Goal.Y < choice.Target.PositionY);
    }

    [Theory]
    [InlineData(15488, 0, 7, false, true)]
    [InlineData(11008, 2, 7, false, true)]
    [InlineData(7500, 8, 7, false, true)]
    [InlineData(14000, 8, 7, false, false)]
    [InlineData(14000, 0, 7, true, false)]
    [InlineData(14000, 0, 1, false, false)]
    public void SnowWitchPursuitStopsForAnUnsafeReserveWithoutDisablingHealthyMelee(
        int life, int supply, int ranged, bool adjacentAttack, bool withdraw)
        => Assert.Equal(withdraw, NativeMeleePursuit.ShouldWithdraw(new PlayerSnapshot {
            LevelId = 13, Life = life, LifeMaximum = 15488,
        }, supply, ranged, adjacentAttack));

    [Theory]
    [InlineData(2147483659U, true)] [InlineData(2147483651U, false)]
    public void LazarussLairPursuitWithdrawsAtTheHellMargin(uint level, bool withdraw)
        => Assert.Equal(withdraw, NativeMeleePursuit.ShouldWithdraw(new PlayerSnapshot {
            LevelId = level, Life = 7000, LifeMaximum = 15488,
        }, 6, 0, false));

    private static Snapshot Swinging(ulong tick, bool hit, params MonsterSnapshot[] monsters)
    {
        var scene = Scene(monsters); scene.Tick = tick;
        scene.Players[0].CombatMode = PlayerCombatMode.Attack;
        scene.Players[0].CurrentAction = new() { Kind = PlayerActionKind.Attack, StartedAtTick = 100, EffectTick = 108,
            ReadyTick = 109, EndTick = 115, EffectApplied = hit };
        return scene;
    }

    [Theory]
    [InlineData(107UL, false, false)] [InlineData(108UL, true, false)] [InlineData(109UL, true, true)] [InlineData(112UL, true, true)]
    public void TheNextSwingMayApplyOnlyFromTheRepeatBoundaryOfAHeldAttack(ulong tick, bool hit, bool ready)
    {
        var scene = Swinging(tick, hit, Monster(10, 6, 5));
        Assert.Equal(ready, NativeMeleePursuit.SwingReady(scene.Players[0], tick));
        Assert.Equal(ready, NativeMeleePursuit.SwingComplete(scene, new HashSet<uint> { 10 }, tick));
        // The client's own held attack uses the same boundary.
        var held = new HeldEntityAttackController();
        var before = new HeldEntityAttackObservation(1, 1, true, true, true, 0, 1, 100, 5, 99, PlayerCombatMode.Stand, false, default, false, 0, 0, 0);
        Assert.True(held.Begin(1, 1, 5, 10, before));
        held.ObserveResult(new() { ClientSequence = 5, AppliedTick = 100, Status = CommandStatus.Accepted });
        Assert.Equal(ready, held.TryPrepareFollowUp(before with { Tick = tick, CombatMode = PlayerCombatMode.Attack, HasCurrentAction = true,
            CurrentActionKind = PlayerActionKind.Attack, ActionEffectApplied = hit, ActionStartedAtTick = 100, ActionReadyTick = 109,
            ActionTargetEntityId = 10 }, 10, out _));
    }

    [Fact]
    public void TheNextSwingWaitsForTheHitButNotForStand()
    {
        var attacked = new HashSet<uint> { 10 };
        // Swing applied at 100. Its outcome is unknown until the hit, however late the next command would apply.
        Assert.False(NativeMeleePursuit.SwingComplete(Swinging(100, false, Monster(10, 6, 5)), attacked, commandTick: 140));
        var hit = Swinging(108, true, Monster(10, 6, 5));
        Assert.False(NativeMeleePursuit.SwingComplete(hit, attacked, commandTick: 108));
        Assert.True(NativeMeleePursuit.SwingComplete(hit, attacked, commandTick: 109));
        hit.Players[0].Life = 0;
        Assert.False(NativeMeleePursuit.SwingComplete(hit, attacked, commandTick: 140));
    }

    [Fact]
    public void AfterAPendingSwingKillsItsTargetTheNextClickGoesToALiveOne()
    {
        var attacked = new HashSet<uint> { 10 };
        var pending = Swinging(104, false, Monster(10, 6, 5), Monster(11, 5, 6));
        Assert.False(NativeMeleePursuit.SwingComplete(pending, attacked, commandTick: 144));
        var dead = Monster(10, 6, 5); dead.Alive = false; dead.HitPoints = 0;
        var killed = Swinging(108, true, dead, Monster(11, 5, 6));
        Assert.Null(NativeMeleePursuit.RefreshAttackAim(killed, killed.Players[0], 10));
        Assert.Equal(11U, NativeMeleePursuit.RefreshAttackAim(killed, killed.Players[0], 11)!.EntityId);
        Assert.Equal(11U, Choose(new(), killed)!.Target.EntityId);
        // Only the live attacker may be repeated on; a lone dead target leaves nothing to click.
        Assert.True(NativeMeleePursuit.SwingComplete(killed, attacked, commandTick: 148));
        Assert.False(NativeMeleePursuit.SwingComplete(Swinging(108, true, dead.Clone()), attacked, commandTick: 148));
    }

    [Fact]
    public void AKillAnEmptyReachOrAnotherActionStillWaitsForStand()
    {
        var attacked = new HashSet<uint> { 10 };
        var killed = Swinging(110, true, Monster(11, 6, 5)); killed.Corpses.Add(new CorpseSnapshot { EntityId = 10, LevelId = 5 });
        Assert.False(NativeMeleePursuit.SwingComplete(killed, attacked, 110));
        Assert.False(NativeMeleePursuit.SwingComplete(Swinging(110, true, Monster(10, 9, 5)), attacked, 110));
        var recovering = Swinging(110, true, Monster(10, 6, 5)); recovering.Players[0].CombatMode = PlayerCombatMode.GotHit;
        Assert.False(NativeMeleePursuit.SwingComplete(recovering, attacked, 110));
        var standing = Scene(Monster(10, 9, 5)); standing.Players[0].CombatMode = PlayerCombatMode.Stand;
        Assert.True(NativeMeleePursuit.SwingComplete(standing, attacked, 110));
    }

    private static Snapshot Scene(params MonsterSnapshot[] monsters)
    {
        var result = new Snapshot { Tick = 1 }; result.Players.Add(new PlayerSnapshot { EntityId = 1, LevelId = 5, PositionX = 5, PositionY = 5, Life = 100 });
        result.Monsters.Add(monsters); return result;
    }
    private static NativeMeleePursuit.Decision? Choose(NativeMeleePursuit pursuit, Snapshot scene, Func<int, int, bool>? wall = null)
    {
        var player = scene.Players[0];
        bool Open(int x, int y) => x >= 0 && y >= 0 && x < 20 && y < 20 && wall?.Invoke(x, y) != true
            && !scene.Monsters.Any(monster => monster.Alive && (monster.PositionX == x && monster.PositionY == y
                || monster.Moving && monster.FuturePositionX == x && monster.FuturePositionY == y));
        return pursuit.Choose(scene, player, new LevelGeometrySnapshot { Width = 20, Height = 20 }, Open,
            monster => Math.Max(Math.Abs(player.PositionX - monster.PositionX), Math.Abs(player.PositionY - monster.PositionY)) <= 1);
    }
}
