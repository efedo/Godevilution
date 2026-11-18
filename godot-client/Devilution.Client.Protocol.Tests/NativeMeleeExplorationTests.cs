using Devilution.Client.Acceptance;
using Devilution.Client.Protocol;
using Devilution.Protocol.V1;
using Xunit;

namespace Devilution.Client.Protocol.Tests;

public sealed class NativeMeleeExplorationTests
{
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
    public void OscillatingMovementAndSearchRetriesCannotRefundThePerFloorExplorationBudget()
    {
        var scene = Scene(13, 40, 40, 15, 15); var pursuit = new NativeMeleePursuit();
        for (var move = 0; move < NativeMeleePursuit.MaximumExplorationSteps; move++) {
            Assert.Null(Choose(pursuit, scene));
            Assert.NotNull(pursuit.Explore(scene, scene.Players[0], scene.LevelGeometry[0]));
            scene.Players[0].PositionX = move % 2 == 0 ? 16 : 15;
            pursuit.ExploredStep(scene.Players[0]);
        }
        var failure = Assert.Throws<NativeMeleeChaseBudgetException>(() => pursuit.Explore(scene, scene.Players[0], scene.LevelGeometry[0]));
        Assert.Contains("exceeded 64 steps", failure.Message);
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
