using Devilution.Client.Acceptance;
using Devilution.Protocol.V1;
using Xunit;

namespace Devilution.Client.Protocol.Tests;

/** AiRanged's shooting pauses and the other witches in a pack must not restart an open-ground melee chase. */
public sealed class NativeHellCasterAvoidanceTests
{
    [Theory]
    [InlineData(101U, false)] [InlineData(102U, false)] [InlineData(103U, false)] [InlineData(104U, false)]
    [InlineData(101U, true)] [InlineData(102U, true)] [InlineData(103U, true)] [InlineData(104U, true)]
    public void ReachableMeleeWinsOverEvenAPreferredStationaryOrFleeingWitch(uint type, bool moving)
    {
        var scene = Scene(); var witch = Witch(10, 24, 20, type); witch.Moving = moving;
        witch.FuturePositionX = 25; witch.FuturePositionY = 20;
        scene.Monsters.Add(witch);
        scene.Monsters.Add(new MonsterSnapshot { EntityId = 11, LevelId = 13, Alive = true,
            NativeMonsterType = 94, NativeAi = "SkeletonMelee", PositionX = 20, PositionY = 27 });
        var choice = Choose(new(preferredTarget: 10), scene);
        Assert.NotNull(choice);
        Assert.Equal(11U, choice.Target.EntityId);
    }

    [Fact]
    public void TenShootingWitchesAreLeftAloneAndExplorationFindsADifferentKillAwayFromTheirPack()
    {
        var scene = Scene();
        scene.Monsters.Add(Enumerable.Range(0, 10).Select(i => Witch((uint)i + 10, 24 + i % 2, 17 + i / 2)));
        scene.Monsters.Add(new MonsterSnapshot { EntityId = 30, LevelId = 13, Alive = true,
            NativeMonsterType = 94, NativeAi = "SkeletonMelee", PositionX = 5, PositionY = 5 });
        var pursuit = new NativeMeleePursuit(200, preferredTarget: 10);
        Assert.Null(Choose(pursuit, scene));
        Assert.False(pursuit.LastSearchExhausted);
        NativeMeleePursuit.Decision? choice = null;
        for (var moves = 0; moves < NativeMeleePursuit.MaximumExplorationSteps; moves++) {
            var player = scene.Players[0];
            var step = pursuit.Explore(scene, player, scene.LevelGeometry[0]);
            Assert.NotNull(step);
            if (moves == 0) Assert.True(step.Value.X < player.PositionX);
            player.PositionX = step.Value.X; player.PositionY = step.Value.Y;
            scene.Tick += 8; pursuit.ExploredStep(player);
            if ((choice = Choose(pursuit, scene)) is not null) break;
        }
        Assert.NotNull(choice);
        Assert.Equal(30U, choice.Target.EntityId);
        Assert.InRange(pursuit.ExplorationSteps, 1, NativeMeleePursuit.MaximumExplorationSteps - 1);
    }

    [Theory]
    [InlineData(-1, -1)] [InlineData(-1, 0)] [InlineData(-1, 1)] [InlineData(0, -1)]
    [InlineData(0, 1)] [InlineData(1, -1)] [InlineData(1, 0)] [InlineData(1, 1)]
    public void EveryActuallyAdjacentWitchCanStillBeStruck(int dx, int dy)
    {
        var scene = Scene(); var witch = Witch(10, 20 + dx, 20 + dy); scene.Monsters.Add(witch);
        Assert.False(NativeMeleePursuit.IsOpenGroundCaster(witch, scene.Players[0], scene.LevelGeometry[0]));
        var choice = Choose(new(), scene);
        Assert.NotNull(choice); Assert.True(choice.Attack); Assert.Equal(10U, choice.Target.EntityId);
    }

    [Fact]
    public void OtherWitchesOccupyingEscapeCellsDoNotCountAsATerrainCorner()
    {
        var scene = Scene(); var witch = Witch(10, 24, 20); scene.Monsters.Add(witch);
        var id = 11U;
        for (var y = 19; y <= 21; y++)
            for (var x = 23; x <= 25; x++)
                if (x != 24 || y != 20) scene.Monsters.Add(Witch(id++, x, y));
        Assert.True(NativeMeleePursuit.IsOpenGroundCaster(witch, scene.Players[0], scene.LevelGeometry[0]));
        Assert.Null(Choose(new(), scene));
    }

    [Theory]
    [InlineData(false)] [InlineData(true)]
    public void ARealTerrainCornerPermitsTheWitchButAnotherReachableMeleeTargetStillTakesPriority(bool alternative)
    {
        var scene = Scene(); var witch = Witch(10, 24, 20); scene.Monsters.Add(witch);
        for (var y = 19; y <= 21; y++) scene.LevelGeometry[0].BlockedCells.Add(y * 50 + 25);
        scene.LevelGeometry[0].BlockedCells.Add(19 * 50 + 24);
        scene.LevelGeometry[0].BlockedCells.Add(21 * 50 + 24);
        Assert.False(NativeMeleePursuit.IsOpenGroundCaster(witch, scene.Players[0], scene.LevelGeometry[0]));
        if (alternative) scene.Monsters.Add(new MonsterSnapshot { EntityId = 11, LevelId = 13, Alive = true,
            NativeAi = "SkeletonMelee", NativeMonsterType = 94, PositionX = 20, PositionY = 27 });
        var choice = Choose(new(preferredTarget: 10), scene);
        Assert.NotNull(choice);
        Assert.Equal(alternative ? 11U : 10U, choice.Target.EntityId);
        Assert.Equal(!alternative, choice.Cornered);
    }

    [Fact]
    public void AFlatWallStillAllowsSidewaysRetreatAndDoesNotMakeTheWitchARequiredTarget()
    {
        var scene = Scene(); var witch = Witch(10, 24, 20); scene.Monsters.Add(witch);
        for (var y = 19; y <= 21; y++) scene.LevelGeometry[0].BlockedCells.Add(y * 50 + 25);
        Assert.True(NativeMeleePursuit.IsOpenGroundCaster(witch, scene.Players[0], scene.LevelGeometry[0]));
        Assert.Null(Choose(new(), scene));
    }

    [Fact]
    public void UnseenTerrainCannotClaimThatAMovingWitchIsCornered()
    {
        var scene = Scene(); var witch = Witch(10, 29, 20);
        witch.Moving = true; witch.FuturePositionX = 30; witch.FuturePositionY = 20;
        scene.Monsters.Add(witch);
        for (var y = 19; y <= 21; y++) scene.LevelGeometry[0].BlockedCells.Add(y * 50 + 31);
        scene.LevelGeometry[0].BlockedCells.Add(19 * 50 + 30);
        scene.LevelGeometry[0].BlockedCells.Add(21 * 50 + 30);
        Assert.True(NativeMeleePursuit.IsOpenGroundCaster(witch, scene.Players[0], scene.LevelGeometry[0]));
    }

    [Fact]
    public void CavesPursuitKeepsItsExistingBehavior()
    {
        var scene = Scene(); scene.Players[0].LevelId = scene.LevelGeometry[0].LevelId = 12;
        var witch = Witch(10, 24, 20, 101); witch.LevelId = 12; scene.Monsters.Add(witch);
        Assert.False(NativeMeleePursuit.IsOpenGroundCaster(witch, scene.Players[0], scene.LevelGeometry[0]));
        Assert.Equal(10U, Choose(new(), scene)!.Target.EntityId);
    }

    [Fact]
    public void ExplorationDoesNotSteerAwayFromUnseenWitches()
    {
        var scene = Scene(); var other = scene.Clone();
        scene.Monsters.Add(Witch(10, 36, 20)); other.Monsters.Add(Witch(10, 4, 20));
        var first = new NativeMeleePursuit(); var second = new NativeMeleePursuit();
        Assert.Null(Choose(first, scene)); Assert.Null(Choose(second, other));
        Assert.Equal(first.Explore(scene, scene.Players[0], scene.LevelGeometry[0]),
            second.Explore(other, other.Players[0], other.LevelGeometry[0]));
    }

    private static MonsterSnapshot Witch(uint id, int x, int y, uint type = 102)
        => new() { EntityId = id, LevelId = 13, PositionX = x, PositionY = y, Alive = true,
            NativeMonsterType = type, HitPointsQ6 = 4352, MaxHitPointsQ6 = 6400 };

    private static Snapshot Scene()
    {
        var scene = new Snapshot { Tick = 28000 };
        scene.Players.Add(new PlayerSnapshot { EntityId = 1, LevelId = 13, PositionX = 20, PositionY = 20,
            Life = 15488, LifeMaximum = 15488, LightRadius = 10 });
        scene.LevelGeometry.Add(new LevelGeometrySnapshot { LevelId = 13, Width = 50, Height = 50 });
        scene.LevelGeometry[0].NativeVisionBlockedCells.Add(0);
        return scene;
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
