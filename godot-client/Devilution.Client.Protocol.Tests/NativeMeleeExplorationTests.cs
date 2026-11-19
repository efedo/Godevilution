using Devilution.Client.Acceptance;
using Devilution.Client.Protocol;
using Devilution.Protocol.V1;
using Xunit;

namespace Devilution.Client.Protocol.Tests;

public sealed class NativeMeleeExplorationTests
{
    [Theory]
    [InlineData(20U)] [InlineData(200U)]
    public async Task RecordedExplorationWaitDoesNotAttackFromItsOldTileWhileTheAdmittedWalkContinues(uint rate)
    {
        // 28am sequences 598/602/606 all reached (50,30); the old wait returned at (50,24)
        // and queued a stale attack which arrived after the six-tile walk had completed.
        var scene = Scene(16, 80, 64, 50, 24); var player = scene.Players[0]; scene.Tick = 54031;
        player.CombatMode = PlayerCombatMode.WalkNorthwards;
        player.CurrentAction = new() { Kind = PlayerActionKind.Move }; player.NativeWalkPathPending = true;
        var target = Monster(151982178, 16, 51, 23); target.NativeAi = "Counselor"; scene.Monsters.Add(target);
        var state = new AcceptanceCommandBoundary.Observation(scene,
            new() { ClientSequence = 598, AppliedTick = scene.Tick, Status = CommandStatus.Accepted }, 598, 0);
        var frames = 0; var heals = 0;
        var receipt = await NativeDeepCombatWait.WaitAsync(() => state, () => {
            frames++; scene.Tick += Math.Max(1U, rate / 25);
            player.PositionY = Math.Min(30, player.PositionY + 1);
            target.SneakHidden = true;
            if (player.PositionY == 27) player.Life = 7000;
            if (player.PositionY == 30) {
                player.CombatMode = PlayerCombatMode.Stand; player.CurrentAction = null; player.NativeWalkPathPending = false;
            }
            return Task.CompletedTask;
        }, () => {
            heals++; player.Life = player.LifeMaximum;
            state = state with { LastQueuedSequence = 599, Receipt = new() {
                ClientSequence = 599, AppliedTick = scene.Tick, Status = CommandStatus.Accepted } };
            return Task.CompletedTask;
        }, value => value.Life < 8000, _ => frames > 10, "recorded L16 exploration", 598,
            reached: current => NativeMeleePursuit.WalkBoundary(player, 0,
                AuthoritativeTargetSelector.SelectCombatTarget(current, 1, target.PositionX, target.PositionY) == target.EntityId,
                withdraw: false, explorationOrigin: (50, 24)));
        Assert.Equal(30, player.PositionY); Assert.Equal(6, frames); Assert.Equal(1, heals);
        Assert.Equal(598UL, receipt!.ClientSequence); // Healing cannot replace the walk's receipt.
    }

    [Theory]
    [InlineData(false, true, false, false)] [InlineData(true, true, false, true)]
    [InlineData(false, false, true, true)] [InlineData(false, false, false, false)]
    public void ExplorationCanInterruptAfterRealMovementOrForEscapeButNotForAnAttackAtItsStartingTile(
        bool moved, bool attack, bool withdraw, bool reached)
    {
        var player = new PlayerSnapshot { PositionX = 50, PositionY = moved ? 25 : 24,
            CombatMode = PlayerCombatMode.WalkNorthwards, CurrentAction = new() { Kind = PlayerActionKind.Move }, NativeWalkPathPending = true };
        Assert.Equal(reached, NativeMeleePursuit.WalkBoundary(player, 0, attack, withdraw, (50, 24)));
        Assert.True(NativeMeleePursuit.WalkBoundary(player, 0, true, false, null)); // Ordinary pursuit still intercepts.
        player.CombatMode = PlayerCombatMode.Stand; player.CurrentAction = null; player.NativeWalkPathPending = false;
        Assert.True(NativeMeleePursuit.WalkBoundary(player, 0, false, false, (50, 24)));
        Assert.False(NativeMeleePursuit.WalkBoundary(player, 1, false, false, (50, 24)));
    }

    [Theory]
    [InlineData(true)] [InlineData(false)]
    public async Task AWalkInterceptionSettlesAndReplansBeforeReturningAnAttackTarget(bool walking)
    {
        var player = new PlayerSnapshot { Life = 15488, NativeWalkPathPending = walking,
            CombatMode = walking ? PlayerCombatMode.WalkNorthwards : PlayerCombatMode.GotHit,
            CurrentAction = walking ? new() { Kind = PlayerActionKind.Move } : null };
        var stopped = 0; var settled = 0;
        Assert.False(await NativeMeleePursuit.PrepareAttackAsync(player, 0, () => {
            stopped++; return Task.CompletedTask;
        }, () => {
            settled++; player.CurrentAction = null; player.NativeWalkPathPending = false; player.CombatMode = PlayerCombatMode.Stand;
            player.PositionY = 30; return Task.CompletedTask;
        })); // Its target at the old origin must be selected again from the admitted stopped position.
        Assert.Equal(walking ? 1 : 0, stopped); Assert.Equal(1, settled);
        Assert.True(await NativeMeleePursuit.PrepareAttackAsync(player, 0,
            () => throw new InvalidOperationException("already stopped"), () => throw new InvalidOperationException("already settled")));
    }

    [Theory]
    [InlineData(9U)] [InlineData(16U)]
    public void AnExpiredCasterDoesNotSuppressOtherFrontiersOrReceiveAnotherChaseBudget(uint level)
    {
        var scene = Scene(level, 80, 64, 50, 30); var geometry = scene.LevelGeometry[0];
        var caster = Monster(151982178, level, 45, 30); caster.NativeAi = "Counselor";
        scene.Monsters.Add(caster); var pursuit = new NativeMeleePursuit(200);
        Assert.Equal(caster.EntityId, Choose(pursuit, scene)!.Target.EntityId);
        scene.Tick += 6000;
        Assert.Null(Choose(pursuit, scene)); Assert.True(pursuit.LastSearchExhausted);
        var fresh = Monster(20, level, 65, 44); scene.Monsters.Add(fresh);
        geometry.WarpTriggers.Add(new WarpTriggerSnapshot { Available = true, TargetLevelId = level + 1, TriggerX = 72, TriggerY = 50 });
        NativeMeleePursuit.Decision? target = null;
        for (var moves = 0; moves < NativeMeleePursuit.MaximumExplorationSteps; moves++) {
            var step = pursuit.ExploreAfterSearch(scene, scene.Players[0], geometry);
            Assert.NotNull(step); Move(scene, step.Value); pursuit.ExploredStep(scene.Players[0]);
            if ((target = Choose(pursuit, scene)) is not null) break;
        }
        Assert.Equal(fresh.EntityId, target?.Target.EntityId);
        fresh.Alive = false; scene.Players[0].PositionX = 50; scene.Players[0].PositionY = 30;
        Assert.Null(Choose(pursuit, scene)); Assert.True(pursuit.LastSearchExhausted);
    }

    [Fact]
    public void AVisibleButUnreachableExpiredMonsterIsNotReportedAsAnExhaustedReachableTarget()
    {
        var scene = Scene(16, 24, 24, 5, 5); var caster = Monster(10, 16, 10, 5);
        caster.NativeAi = "Counselor"; scene.Monsters.Add(caster); var pursuit = new NativeMeleePursuit(200);
        Assert.NotNull(Choose(pursuit, scene)); scene.Tick += 6000;
        scene.LevelGeometry[0].BlockedCells.Add(Enumerable.Range(0, 24).Select(y => y * 24 + 7));
        Assert.True(AuthoritativeMonsterPresentationVisibility.IsVisible(caster, 16, scene.LevelGeometry[0], 5, 5, 10));
        Assert.Null(Choose(pursuit, scene)); Assert.False(pursuit.LastSearchExhausted);
    }

    [Fact]
    public void AnExhaustedChaseStillFailsWhenTheSeenChamberHasNoOtherFrontier()
    {
        var scene = Scene(16, 14, 14, 5, 5); var geometry = scene.LevelGeometry[0];
        for (var y = 0; y < 14; y++) for (var x = 0; x < 14; x++)
            if (y != 5 || x is < 4 or > 7) geometry.BlockedCells.Add(y * 14 + x);
        scene.Monsters.Add(Monster(10, 16, 7, 5)); var pursuit = new NativeMeleePursuit(200);
        Assert.NotNull(Choose(pursuit, scene)); scene.Tick += 6000;
        Assert.Null(Choose(pursuit, scene)); Assert.True(pursuit.LastSearchExhausted);
        var error = Assert.Throws<NativeMeleeChaseBudgetException>(() => pursuit.ExploreAfterSearch(scene, scene.Players[0], geometry));
        Assert.Contains("exhausted their bounded chases", error.Message);
    }

    [Theory]
    [InlineData(9U)] [InlineData(13U)]
    public void EmptyArrivalVisionExploresUntilAReachableNativeMonsterIsVisible(uint level)
    {
        // Recorded L13 shape: arrival (48,40), radius 10, nearest monster (34,31).
        // This synthetic room uses no archive pieces or captured map data.
        var scene = Scene(level, 80, 64, 48, 40);
        var geometry = scene.LevelGeometry[0];
        BlockOutside(geometry, (x, y) => x is >= 30 and <= 53 && y is >= 20 and <= 47);
        scene.Monsters.Add(Monster(10, level, 34, 31));
        geometry.WarpTriggers.Add(new WarpTriggerSnapshot { Available = true, TargetLevelId = level + 1, TriggerX = 52, TriggerY = 41 });
        var pursuit = new NativeMeleePursuit(200);
        Assert.Null(Choose(pursuit, scene));
        NativeMeleePursuit.Decision? target = null;
        for (var moves = 0; moves < NativeMeleePursuit.MaximumExplorationSteps; moves++) {
            var step = pursuit.Explore(scene, scene.Players[0], geometry);
            Assert.NotNull(step);
            Move(scene, step.Value);
            pursuit.ExploredStep(scene.Players[0]);
            Assert.NotEqual((52, 41), step.Value); // Do not leave the floor before its kill.
            if ((target = Choose(pursuit, scene)) is not null) break;
        }
        Assert.NotNull(target);
        Assert.Equal(10U, target.Target.EntityId);
        Assert.InRange(pursuit.ExplorationSteps, 1, NativeMeleePursuit.MaximumExplorationSteps - 1);
    }

    [Fact]
    public void UnreachableVisibleTargetDoesNotPreventExploringToAReachableOne()
    {
        var scene = Scene(13, 24, 30, 5, 5); var geometry = scene.LevelGeometry[0];
        // A solid but see-through barrier, as distinct SOL Solid/BlockLight flags allow.
        geometry.BlockedCells.Add(Enumerable.Range(0, geometry.Height).Select(y => y * geometry.Width + 10));
        scene.Monsters.Add(Monster(10, 13, 12, 5));
        scene.Monsters.Add(Monster(11, 13, 5, 16));
        var pursuit = new NativeMeleePursuit(200);
        Assert.True(AuthoritativeMonsterPresentationVisibility.IsVisible(scene.Monsters[0], 13, geometry, 5, 5, 10));
        Assert.Null(Choose(pursuit, scene));
        NativeMeleePursuit.Decision? choice = null;
        for (var move = 0; move < NativeMeleePursuit.MaximumExplorationSteps; move++) {
            var step = pursuit.Explore(scene, scene.Players[0], geometry);
            Assert.NotNull(step);
            Assert.True(step.Value.X < 10);
            Move(scene, step.Value); pursuit.ExploredStep(scene.Players[0]);
            if ((choice = Choose(pursuit, scene)) is not null) break;
        }
        Assert.NotNull(choice);
        Assert.Equal(11U, choice.Target.EntityId);
    }

    [Fact]
    public void ExplorationDoesNotAimAtUnseenMonsters()
    {
        var first = Scene(13, 40, 40, 15, 15);
        first.Monsters.Add(Monster(10, 13, 35, 35));
        var second = first.Clone();
        second.Monsters[0].PositionX = 2; second.Monsters[0].PositionY = 2;
        var a = new NativeMeleePursuit(); var b = new NativeMeleePursuit();
        Assert.Null(Choose(a, first)); Assert.Null(Choose(b, second));
        Assert.Equal(a.Explore(first, first.Players[0], first.LevelGeometry[0]), b.Explore(second, second.Players[0], second.LevelGeometry[0]));
    }

    [Fact]
    public void ThreeAcceptedExplorationCommandsWithoutMovementFailTheNoProgressGuard()
    {
        var scene = Scene(13, 40, 40, 15, 15); var pursuit = new NativeMeleePursuit();
        for (var retry = 0; retry < 2; retry++) {
            Assert.Null(Choose(pursuit, scene));
            Assert.NotNull(pursuit.Explore(scene, scene.Players[0], scene.LevelGeometry[0]));
            pursuit.ExploredStep(scene.Players[0]);
        }
        Assert.NotNull(pursuit.Explore(scene, scene.Players[0], scene.LevelGeometry[0]));
        var failure = Assert.Throws<NativeMeleeChaseBudgetException>(() => pursuit.ExploredStep(scene.Players[0]));
        Assert.Contains("no progress after 3 accepted steps at (15,15)", failure.Message);
    }

    [Fact]
    public void OscillatingMovementAndSearchRetriesCannotRefundMeaningfulProgress()
    {
        var scene = Scene(13, 80, 80, 37, 42); var pursuit = new NativeMeleePursuit();
        var error = Assert.Throws<NativeMeleeChaseBudgetException>(() => {
            for (var move = 0; move < 32; move++) {
                Assert.Null(Choose(pursuit, scene));
                Assert.NotNull(pursuit.Explore(scene, scene.Players[0], scene.LevelGeometry[0]));
                scene.Players[0].PositionX = move % 2 == 0 ? 38 : 37;
                pursuit.ExploredStep(scene.Players[0]);
            }
        });
        Assert.Contains("no new terrain or shorter goal route", error.Message);
        Assert.InRange(pursuit.ExplorationSteps, 12, 31);
        scene.Players[0].LevelId = scene.LevelGeometry[0].LevelId = 14;
        Assert.NotNull(pursuit.Explore(scene, scene.Players[0], scene.LevelGeometry[0]));
        Assert.Equal(0, pursuit.ExplorationSteps);
    }

    [Fact]
    public void ACompletelySeenChamberDoesNotInventARouteAcrossSolidCorners()
    {
        var scene = Scene(13, 24, 24, 5, 5); var geometry = scene.LevelGeometry[0];
        BlockOutside(geometry, (x, y) => (x, y) == (5, 5) || x is >= 6 and <= 8 && y is >= 6 and <= 8);
        scene.Monsters.Add(Monster(10, 13, 20, 20));
        var pursuit = new NativeMeleePursuit();
        Assert.Null(Choose(pursuit, scene));
        Assert.Null(pursuit.Explore(scene, scene.Players[0], geometry));
        Assert.Equal(0, pursuit.ExplorationSteps);
    }

    [Theory]
    [InlineData(0U)] [InlineData(1U)] [InlineData(8U)]
    public void DeepExplorationLeavesEarlierJourneySearchesUnchanged(uint level)
    {
        var scene = Scene(level, 40, 40, 15, 15);
        Assert.Null(new NativeMeleePursuit().Explore(scene, scene.Players[0], scene.LevelGeometry[0]));
    }

    private static Snapshot Scene(uint level, int width, int height, int x, int y)
    {
        var scene = new Snapshot { Tick = 15104 };
        scene.Players.Add(new PlayerSnapshot { EntityId = 1, LevelId = level, PositionX = x, PositionY = y,
            Life = 13792, LifeMaximum = 15488, LightRadius = 10 });
        scene.LevelGeometry.Add(new LevelGeometrySnapshot { LevelId = level, Width = width, Height = height });
        scene.LevelGeometry[0].NativeVisionBlockedCells.Add(0); // Enable the native vision-radius/ray path.
        return scene;
    }

    private static MonsterSnapshot Monster(uint entity, uint level, int x, int y)
        => new() { EntityId = entity, LevelId = level, PositionX = x, PositionY = y, Alive = true, HitPointsQ6 = 4416 };

    private static void BlockOutside(LevelGeometrySnapshot geometry, Func<int, int, bool> open)
    {
        for (var y = 0; y < geometry.Height; y++)
            for (var x = 0; x < geometry.Width; x++)
                if (!open(x, y)) {
                    geometry.BlockedCells.Add(y * geometry.Width + x);
                    geometry.NativeVisionBlockedCells.Add(y * geometry.Width + x);
                }
    }

    private static void Move(Snapshot scene, (int X, int Y) step)
    {
        scene.Players[0].PositionX = step.X; scene.Players[0].PositionY = step.Y; scene.Tick += 8;
    }

    private static NativeMeleePursuit.Decision? Choose(NativeMeleePursuit pursuit, Snapshot scene)
    {
        var player = scene.Players[0]; var geometry = scene.LevelGeometry[0];
        var blocked = NativeMeleePursuit.BlockedCells(scene, player, geometry);
        bool Open(int x, int y) => (uint)x < geometry.Width && (uint)y < geometry.Height && !blocked.Contains(y * geometry.Width + x);
        return pursuit.Choose(scene, player, geometry, Open, monster => Math.Max(Math.Abs(player.PositionX - monster.PositionX),
            Math.Abs(player.PositionY - monster.PositionY)) <= 1);
    }
}
