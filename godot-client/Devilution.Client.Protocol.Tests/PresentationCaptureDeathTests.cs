using Devilution.Client.Acceptance;
using Devilution.Protocol.V1;
using Xunit;

namespace Devilution.Client.Protocol.Tests;

public sealed class PresentationCaptureDeathTests
{
    [Fact]
    public void GivingAnAdjacentEnemyTimeToHitDoesNotCommitToThatStandCell()
    {
        var (snapshot, player, geometry) = Cathedral(2, 2);
        snapshot.Monsters.Add(Enemy(3, 2));
        var death = new PresentationCaptureDeath(20);

        Assert.True(Observe(death, snapshot, player, 100));
        Assert.True(Observe(death, snapshot, player, 199));
        Assert.False(Observe(death, snapshot, player, 200));
        Assert.False(Observe(death, snapshot, player, 201));

        var walk = Assert.IsType<PresentationCaptureDeath.Walk>(death.ChooseWalk(snapshot, player, geometry, _ => true));
        Assert.NotEqual((2, 2), walk.Goal);
        (player.PositionX, player.PositionY) = walk.Goal;
        Assert.True(Observe(death, snapshot, player, 220));
    }

    [Fact]
    public void LosingContactReplansAndRealDamageRenewsTheWait()
    {
        var (snapshot, player, _) = Cathedral(2, 2);
        var monster = Enemy(3, 2);
        snapshot.Monsters.Add(monster);
        var death = new PresentationCaptureDeath(20);

        Assert.True(Observe(death, snapshot, player, 10));
        monster.PositionX = 6;
        Assert.False(Observe(death, snapshot, player, 40));
        player.Life -= 64;
        Assert.True(Observe(death, snapshot, player, 90));
        Assert.True(Observe(death, snapshot, player, 189));
        Assert.False(Observe(death, snapshot, player, 190));
    }

    [Fact]
    public void WalkPrefersReachableNearbyPackAndUsesItsObservedFutureCell()
    {
        var (snapshot, player, geometry) = Cathedral(2, 3);
        snapshot.Monsters.Add(Enemy(2, 1));
        var moving = Enemy(6, 2);
        moving.Moving = true;
        moving.FuturePositionX = 5;
        moving.FuturePositionY = 2;
        snapshot.Monsters.Add(moving);
        snapshot.Monsters.Add(Enemy(5, 4));

        var death = new PresentationCaptureDeath(20);
        var walk = Assert.IsType<PresentationCaptureDeath.Walk>(death.ChooseWalk(snapshot, player, geometry, _ => true));
        Assert.Equal((4, 3), walk.Goal);
        Assert.Equal(2, walk.Attackers);
        Assert.Equal(1U, walk.Level);
    }

    [Fact]
    public void RepeatedWeakHitsStillPermitSeekingADeeperEncounter()
    {
        var (snapshot, player, geometry) = Cathedral(2, 2);
        snapshot.Monsters.Add(Enemy(3, 2));
        geometry.WarpTriggers.Add(new WarpTriggerSnapshot {
            WarpId = 2, Available = true, TriggerX = 2, TriggerY = 4, TargetLevelId = 2,
        });
        var death = new PresentationCaptureDeath(20);

        Assert.True(Observe(death, snapshot, player, 1));
        player.Life -= 64;
        Assert.True(Observe(death, snapshot, player, 399));
        Assert.False(Observe(death, snapshot, player, 401));

        var walk = Assert.IsType<PresentationCaptureDeath.Walk>(death.ChooseWalk(snapshot, player, geometry, _ => true));
        Assert.Equal(new PresentationCaptureDeath.Walk((2, 3), (2, 4), 2, 0), walk);

        player.Life -= 64;
        Assert.True(Observe(death, snapshot, player, 405));
    }

    [Fact]
    public void NoReachableEnemyUsesOnlyTheWalkableDownStair()
    {
        var (snapshot, player, geometry) = Cathedral(1, 2);
        for (var y = 0; y < geometry.Height; y++) geometry.BlockedCells.Add(y * geometry.Width + 3);
        snapshot.Monsters.Add(Enemy(6, 2));
        var friendly = Enemy(0, 2);
        friendly.IsPlayerMinion = true;
        snapshot.Monsters.Add(friendly);
        var dead = Enemy(0, 3);
        dead.Alive = false;
        snapshot.Monsters.Add(dead);
        geometry.WarpTriggers.Add(new WarpTriggerSnapshot {
            WarpId = 1, Available = true, TriggerX = 2, TriggerY = 2, TargetLevelId = 0,
        });
        geometry.WarpTriggers.Add(new WarpTriggerSnapshot {
            WarpId = 2, Available = true, TriggerX = 1, TriggerY = 0, TargetLevelId = 2,
        });

        var death = new PresentationCaptureDeath(20);
        var walk = Assert.IsType<PresentationCaptureDeath.Walk>(death.ChooseWalk(snapshot, player, geometry, _ => true));
        Assert.Equal(new PresentationCaptureDeath.Walk((1, 1), (1, 0), 2, 0), walk);

        geometry.BlockedCells.Add(1); // A warp entry does not override a solid tile.
        Assert.Null(death.ChooseWalk(snapshot, player, geometry, _ => true));
    }

    [Fact]
    public void LifeSamplesKeepFloorChangesPeriodicProgressAndLethalDamage()
    {
        var (snapshot, player, _) = Cathedral(2, 2);
        var death = new PresentationCaptureDeath(20);

        Assert.False(Observe(death, snapshot, player, 0));
        player.Life = 2 * 64;
        Assert.True(Observe(death, snapshot, player, 90));
        Assert.True(Observe(death, snapshot, player, 100));
        player.LevelId = 2;
        Assert.False(Observe(death, snapshot, player, 110));
        player.Life = 0;
        Assert.True(Observe(death, snapshot, player, 115));

        Assert.Equal(new ulong[] { 0, 100, 110, 115 }, death.Samples.Select(sample => sample.Tick));
        Assert.Equal(new uint[] { 1, 1, 2, 2 }, death.Samples.Select(sample => sample.Level));
        Assert.Equal(new[] { 4 * 64, 2 * 64, 2 * 64, 0 }, death.Samples.Select(sample => sample.Life));
    }

    private static (Snapshot Snapshot, PlayerSnapshot Player, LevelGeometrySnapshot Geometry) Cathedral(int x, int y)
    {
        var player = new PlayerSnapshot { EntityId = 1, LevelId = 1, PositionX = x, PositionY = y, Life = 4 * 64, LifeMaximum = 4 * 64 };
        var geometry = new LevelGeometrySnapshot { LevelId = 1, Width = 8, Height = 8 };
        var snapshot = new Snapshot { Players = { player }, LevelGeometry = { geometry } };
        return (snapshot, player, geometry);
    }

    private static MonsterSnapshot Enemy(int x, int y)
        => new() { Alive = true, LevelId = 1, PositionX = x, PositionY = y };

    private static bool Observe(PresentationCaptureDeath death, Snapshot snapshot, PlayerSnapshot player, ulong tick)
    {
        snapshot.Tick = tick;
        return death.Observe(snapshot, player, TimeSpan.FromSeconds(tick / 20d));
    }
}
