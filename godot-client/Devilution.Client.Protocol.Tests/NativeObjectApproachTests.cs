using Devilution.Client.Acceptance;
using Devilution.Client.Protocol;
using Devilution.Protocol.V1;
using Xunit;

namespace Devilution.Client.Protocol.Tests;

public sealed class NativeObjectApproachTests
{
    [Fact]
    public void RejectedShallowRouteClearsItsVisibleCorridorBlockerBeyondTheLocalFourTileRadius()
    {
        // Synthetic corridor at the 28aj L6 coordinates: archers + chest seal row 60,
        // while the Warrior at (74,68) repeatedly requests the L7 stairs at (66,29).
        var player = new PlayerSnapshot { EntityId = 1, LevelId = 6, PositionX = 74, PositionY = 68, Life = 10773, LifeMaximum = 11776, LightRadius = 10 };
        var snapshot = new Snapshot { Tick = 13654, Players = { player } };
        var geometry = new LevelGeometrySnapshot { LevelId = 6, Width = 112, Height = 112,
            StaticObjectBlockedCells = { 60 * 112 + 70 } };
        for (var y = 0; y < 112; y++) for (var x = 0; x < 112; x++)
            if (!(x is >= 69 and <= 75 && y is >= 30 and <= 69 || y == 29 && x is >= 66 and <= 75))
                geometry.BlockedCells.Add(y * 112 + x);
        snapshot.LevelGeometry.Add(geometry);
        foreach (var x in new[] { 69, 71, 72, 73, 74, 75 })
            snapshot.Monsters.Add(new MonsterSnapshot { EntityId = (uint)(151326695 + x), LevelId = 6,
                Alive = true, PositionX = x, PositionY = 60, NativeAi = "GoatRanged", HitPoints = 22 });
        snapshot.Monsters.Add(new MonsterSnapshot { EntityId = 151326750, LevelId = 6, Alive = true,
            PositionX = 75, PositionY = 63, NativeAi = "GoatRanged", HitPoints = 24 });
        var stairs = new ObjectSnapshot { LevelId = 6, PositionX = 66, PositionY = 29 };
        Assert.DoesNotContain(snapshot.Monsters, monster => Math.Max(Math.Abs(monster.PositionX - player.PositionX), Math.Abs(monster.PositionY - player.PositionY)) <= 4);
        Assert.Null(NativeObjectApproachPath.Find(snapshot, geometry, stairs));
        Assert.NotNull(NativeObjectApproachPath.Find(snapshot, geometry, stairs, ignoreActors: true));
        var terrain = geometry.BlockedCells.ToHashSet();
        var objects = geometry.StaticObjectBlockedCells.ToHashSet();
        bool Open(int x, int y) => (uint)x < geometry.Width && (uint)y < geometry.Height
            && !terrain.Contains(y * geometry.Width + x) && !objects.Contains(y * geometry.Width + x);
        bool Corner(int x, int y, int tx, int ty) => x == tx || y == ty
            || !terrain.Contains(y * geometry.Width + tx) && !terrain.Contains(ty * geometry.Width + x);
        int[] NativePath(bool includeActors) => NativeWalkPredictionPathfinder.FindPath(74, 68, 66, 29, 100,
            (x, y) => Open(x, y) && (!includeActors || !snapshot.Monsters.Any(monster => monster.PositionX == x && monster.PositionY == y)), Corner);
        // The shared native FindPath translation rejects the occupied corridor too;
        // this is independent of the interaction settlement clock or the command ACK.
        Assert.Empty(NativePath(true)); Assert.NotEmpty(NativePath(false));
        var blocker = NativeObjectApproachPath.FirstRouteBlocker(snapshot, geometry, 66, 29);
        Assert.NotNull(blocker); Assert.Equal(60, blocker.PositionY);
        Assert.Equal(8, Math.Max(Math.Abs(blocker.PositionX - player.PositionX), Math.Abs(blocker.PositionY - player.PositionY)));
        snapshot.Monsters.Remove(blocker);
        Assert.NotEmpty(NativePath(true));
        Assert.NotNull(NativeObjectApproachPath.Find(snapshot, geometry, stairs));
        Assert.Null(NativeObjectApproachPath.FirstRouteBlocker(snapshot, geometry, 66, 29));
    }

    [Theory]
    [InlineData("hidden")] [InlineData("minion")] [InlineData("off-level")]
    [InlineData("dead")] [InlineData("terrain")] [InlineData("out-of-range")]
    public void RouteRecoveryDoesNotInventAnEligibleThreat(string reason)
    {
        var player = new PlayerSnapshot { EntityId = 1, LevelId = 6, PositionX = 2, PositionY = 12, LightRadius = 15, Life = 64 };
        var scene = new Snapshot { Players = { player } };
        var geometry = new LevelGeometrySnapshot { LevelId = 6, Width = 5, Height = 16 };
        for (var y = 0; y < 16; y++) for (var x = 0; x < 5; x++)
            if (x != 2) geometry.BlockedCells.Add(y * 5 + x);
        var monster = new MonsterSnapshot { EntityId = 10, LevelId = 6, PositionX = 2, PositionY = 5, Alive = true };
        scene.Monsters.Add(monster);
        switch (reason) {
        case "hidden": monster.SneakHidden = true; break;
        case "minion": monster.IsPlayerMinion = true; break;
        case "off-level": monster.LevelId = 5; break;
        case "dead": monster.Alive = false; break;
        case "terrain": geometry.BlockedCells.Add(6 * 5 + 2); break;
        case "out-of-range": monster.PositionY = 1; player.PositionY = 15; break;
        }
        Assert.Null(NativeObjectApproachPath.FirstRouteBlocker(scene, geometry, 2, 0));
    }

    [Fact]
    public void RouteRecoveryIncludesAMonstersReservedFutureCell()
    {
        var scene = new Snapshot { Players = { new PlayerSnapshot { EntityId = 1, LevelId = 6, PositionX = 2, PositionY = 12, Life = 64, LightRadius = 10 } } };
        var geometry = new LevelGeometrySnapshot { LevelId = 6, Width = 5, Height = 16 };
        for (var y = 0; y < 16; y++) for (var x = 0; x < 5; x++)
            if (x != 2 && (x != 3 || y != 5)) geometry.BlockedCells.Add(y * 5 + x);
        scene.Monsters.Add(new MonsterSnapshot { EntityId = 10, LevelId = 6, Alive = true, PositionX = 3, PositionY = 5,
            Moving = true, FuturePositionX = 2, FuturePositionY = 5 });
        Assert.Equal(10U, NativeObjectApproachPath.FirstRouteBlocker(scene, geometry, 2, 0)!.EntityId);
    }

    [Fact]
    public void DiagonalChestDropUsesNativePickupRangeWithoutAnotherWalkCommand()
    {
        var snapshot = new Snapshot { Players = { new PlayerSnapshot { EntityId = 1, LevelId = 5, PositionX = 66, PositionY = 23 } } };
        var geometry = new LevelGeometrySnapshot { LevelId = 5, Width = 112, Height = 112 };
        var drop = new ObjectSnapshot { EntityId = 20, LevelId = 5, PositionX = 65, PositionY = 24 };
        Assert.Empty(NativeObjectApproachPath.Find(snapshot, geometry, drop, pickup: true)!);
        Assert.Equal((66, 24), Assert.Single(NativeObjectApproachPath.Find(snapshot, geometry, drop)!));
        // Gold and open chests do not make pickup require standing on their tile.
        geometry.StaticObjectBlockedCells.Add(24 * 112 + 65);
        Assert.Empty(NativeObjectApproachPath.Find(snapshot, geometry, drop, pickup: true)!);
    }

    [Fact]
    public void PickupCanApproachAnAccessibleDiagonalEvenWhenEveryCardinalCellIsBlocked()
    {
        var snapshot = new Snapshot { Players = { new PlayerSnapshot { EntityId = 1, LevelId = 5, PositionX = 1, PositionY = 1 } } };
        var geometry = new LevelGeometrySnapshot { LevelId = 5, Width = 7, Height = 7,
            StaticObjectBlockedCells = { 2 * 7 + 3, 4 * 7 + 3, 3 * 7 + 2, 3 * 7 + 4 } };
        var drop = new ObjectSnapshot { LevelId = 5, PositionX = 3, PositionY = 3 };
        Assert.Null(NativeObjectApproachPath.Find(snapshot, geometry, drop));
        var path = NativeObjectApproachPath.Find(snapshot, geometry, drop, pickup: true);
        Assert.NotNull(path);
        Assert.Equal((2, 2), path![^1]);
    }

    [Fact]
    public void ABlockedDropDoesNotAcquireAPathByIgnoringWallsOrLiveActors()
    {
        var snapshot = new Snapshot { Players = { new PlayerSnapshot { EntityId = 1, LevelId = 5, PositionX = 1, PositionY = 1 } } };
        var geometry = new LevelGeometrySnapshot { LevelId = 5, Width = 5, Height = 5,
            BlockedCells = { 1, 5, 11 }, StaticObjectBlockedCells = { 7 } };
        var drop = new ObjectSnapshot { LevelId = 5, PositionX = 3, PositionY = 3 };
        Assert.Null(NativeObjectApproachPath.Find(snapshot, geometry, drop, pickup: true));
    }

    [Fact]
    public void WarriorObservesActualDoorTrapMissileWithoutSeeingItsArmedFlag()
    {
        var snapshot = DoorShot();
        Assert.False(snapshot.Objects[0].TrapArmed);
        Assert.False(snapshot.Objects[0].NativeTrapInteractable);
        var firing = Assert.Single(NativeCatacombsDoorTrapObservation.Find(snapshot));
        Assert.Equal(new NativeCatacombsDoorTrapObservation.Firing(7, 20, 21, 300), firing);
        snapshot.Projectiles.Clear();
        Assert.Empty(NativeCatacombsDoorTrapObservation.Find(snapshot));
    }

    [Fact]
    public void RetainedFiredLinkProvesTheDoorShotWhenSnapshotCadenceMissesTheWholeMissile()
    {
        var snapshot = DoorShot(); snapshot.Projectiles.Clear();
        Assert.Empty(NativeCatacombsDoorTrapObservation.Find(snapshot));
        snapshot.Objects[1].NativeTrapFiredTriggerEntityId = snapshot.Objects[0].EntityId;
        snapshot.Objects[1].NativeTrapFiredTick = 250;
        Assert.Equal(new NativeCatacombsDoorTrapObservation.Firing(7, 20, 21, 250),
            Assert.Single(NativeCatacombsDoorTrapObservation.Find(snapshot)));
        // Reclosing retains history on the server but cannot supply open-door evidence.
        snapshot.Objects[0].MissilePassable = false;
        Assert.Empty(NativeCatacombsDoorTrapObservation.Find(snapshot));
        snapshot.Objects[0].MissilePassable = true;
        snapshot.Projectiles.Add(DoorShot().Projectiles[0]);
        Assert.Single(NativeCatacombsDoorTrapObservation.Find(snapshot));
    }

    [Theory]
    [InlineData(0)]
    [InlineData(1)]
    [InlineData(2)]
    [InlineData(3)]
    [InlineData(4)]
    public void OpeningAnUntrappedDoorOrAnUnrelatedMissileDoesNotProveDoorTrapFiring(int corruption)
    {
        var snapshot = DoorShot();
        switch (corruption) {
        case 0: snapshot.Objects[0].MissilePassable = false; break;
        case 1: snapshot.Objects[1].NativeObjectId = 57; break;
        case 2: snapshot.Projectiles[0].SpellId = 1; break;
        case 3: snapshot.Projectiles[0].TargetEntityId = 999; break;
        case 4: snapshot.Objects[1].LevelId = 6; break;
        }
        Assert.Empty(NativeCatacombsDoorTrapObservation.Find(snapshot));
    }

    [Theory]
    [InlineData(53, 55, 52, 56)]
    [InlineData(54, 57, 55, 56)]
    public void ANewlyReservedMonsterCellBlocksReplanningEvenBeforeTheMonsterArrives(int x, int y, int oldX, int oldY)
    {
        var snapshot = new Snapshot {
            Players = { new PlayerSnapshot { EntityId = 1, LevelId = 6, PositionX = x - 1, PositionY = y } },
            Monsters = { new MonsterSnapshot { EntityId = 2, LevelId = 6, Alive = true,
                PositionX = oldX, PositionY = oldY, Moving = true, FuturePositionX = x, FuturePositionY = y } },
        };
        Assert.True(NativeObjectApproachPath.IsActorOccupied(snapshot, 6, x, y));
        var target = new ObjectSnapshot { LevelId = 6, PositionX = x + 3, PositionY = y };
        var path = NativeObjectApproachPath.Find(snapshot,
            new LevelGeometrySnapshot { LevelId = 6, Width = 112, Height = 112 }, target);
        Assert.NotNull(path);
        Assert.DoesNotContain((x, y), path!);
        snapshot.Monsters[0].Alive = false;
        Assert.False(NativeObjectApproachPath.IsActorOccupied(snapshot, 6, x, y));
    }

    [Fact]
    public void NormalApproachDoesNotWalkThroughAClosedDoorAndSeededRouteSelectsOnlyItsFirstNeededDoor()
    {
        var snapshot = new Snapshot {
            Players = { new PlayerSnapshot { EntityId = 1, LevelId = 7, PositionX = 1, PositionY = 2 } },
            Objects = {
                new ObjectSnapshot { EntityId = 10, LevelId = 7, NativeObjectId = 42, PositionX = 4, PositionY = 2 },
                new ObjectSnapshot { EntityId = 11, LevelId = 7, NativeObjectId = 43, PositionX = 1, PositionY = 3 },
                new ObjectSnapshot { EntityId = 12, LevelId = 7, NativeObjectId = 43, PositionX = 7, PositionY = 2 },
            },
        };
        var geometry = new LevelGeometrySnapshot { LevelId = 7, Width = 9, Height = 6 };
        for (var y = 0; y < geometry.Height; y++)
            for (var x = 0; x < geometry.Width; x++)
                if (y != 2) geometry.BlockedCells.Add(y * geometry.Width + x);
        var target = snapshot.Objects[2];
        Assert.Null(NativeObjectApproachPath.Find(snapshot, geometry, target));
        var route = NativeObjectApproachPath.Find(snapshot, geometry, target, allowClosedDoors: true, ignoreActors: true);
        Assert.NotNull(route);
        Assert.Equal(10U, NativeObjectApproachPath.FirstClosedDoorOnRoute(snapshot, 7, route!)!.EntityId);
        snapshot.Objects[0].MissilePassable = true;
        Assert.Null(NativeObjectApproachPath.FirstClosedDoorOnRoute(snapshot, 7, route!));
        Assert.NotNull(NativeObjectApproachPath.Find(snapshot, geometry, target));
    }

    [Fact]
    public void RequiredShrinePlanningRetainsAVisitBlockedByAMonsterAndARouteDoor()
    {
        var snapshot = new Snapshot {
            Players = { new PlayerSnapshot { EntityId = 1, LevelId = 5, PositionX = 1, PositionY = 2 } },
            Objects = {
                new ObjectSnapshot { EntityId = 20, LevelId = 5, NativeObjectId = 42, PositionX = 3, PositionY = 2 },
                new ObjectSnapshot { EntityId = 21, LevelId = 5, NativeObjectId = 59, PositionX = 7, PositionY = 2,
                    NativeShrineInteractable = true },
            },
            Monsters = { new MonsterSnapshot { EntityId = 30, LevelId = 5, Alive = true, PositionX = 6, PositionY = 2 } },
        };
        var geometry = new LevelGeometrySnapshot { LevelId = 5, Width = 9, Height = 5 };
        for (var y = 0; y < geometry.Height; y++)
            for (var x = 0; x < geometry.Width; x++)
                if (y != 2) geometry.BlockedCells.Add(y * geometry.Width + x);
        var shrine = snapshot.Objects[1];
        Assert.Null(NativeObjectApproachPath.FindForShrine(snapshot, geometry, shrine, required: false));
        var planned = NativeObjectApproachPath.FindForShrine(snapshot, geometry, shrine, required: true);
        Assert.NotNull(planned);
        Assert.Equal((6, 2), planned![^1]);
        Assert.Equal(20U, NativeObjectApproachPath.FirstClosedDoorOnRoute(snapshot, 5, planned)!.EntityId);
        snapshot.Objects[0].MissilePassable = true; snapshot.Monsters[0].Alive = false;
        Assert.Equal(planned, NativeObjectApproachPath.FindForShrine(snapshot, geometry, shrine, required: false));
    }

    [Fact]
    public void ChestPlanningCanClearAnActorButDoesNotOpenAClosedDoorForItsRoute()
    {
        var snapshot = new Snapshot {
            Players = { new PlayerSnapshot { EntityId = 1, LevelId = 8, PositionX = 1, PositionY = 2 } },
            Objects = { new ObjectSnapshot { EntityId = 20, LevelId = 8, NativeObjectId = 42, PositionX = 3, PositionY = 2 } },
            Monsters = { new MonsterSnapshot { EntityId = 30, LevelId = 8, Alive = true, PositionX = 6, PositionY = 2 } },
        };
        var geometry = new LevelGeometrySnapshot { LevelId = 8, Width = 9, Height = 5 };
        for (var y = 0; y < geometry.Height; y++)
            for (var x = 0; x < geometry.Width; x++)
                if (y != 2) geometry.BlockedCells.Add(y * geometry.Width + x);
        var chest = new ObjectSnapshot { EntityId = 40, LevelId = 8, NativeObjectId = 69, PositionX = 7, PositionY = 2 };
        Assert.Null(NativeObjectApproachPath.Find(snapshot, geometry, chest, ignoreActors: true));
        snapshot.Objects[0].MissilePassable = true;
        var planned = NativeObjectApproachPath.Find(snapshot, geometry, chest, ignoreActors: true);
        Assert.NotNull(planned);
        Assert.Null(NativeObjectApproachPath.Find(snapshot, geometry, chest));
        snapshot.Monsters[0].Alive = false;
        Assert.Equal(planned, NativeObjectApproachPath.Find(snapshot, geometry, chest));
    }

    [Theory]
    [InlineData(true)]
    [InlineData(false)]
    public void AcceptedWalkCanEndOneTilePastItsDestinationAfterNativeRhinoKnockback(bool losesLife)
    {
        var before = new Snapshot { Players = { new PlayerSnapshot { EntityId = 1, LevelId = 8,
            PositionX = 83, PositionY = 72, Life = 9000 } } };
        var after = new Snapshot {
            Players = { new PlayerSnapshot { EntityId = 1, LevelId = 8, PositionX = 85, PositionY = 73,
                Life = losesLife ? 8542 : 9000 } },
            Monsters = { new MonsterSnapshot { EntityId = 151457899, LevelId = 8, Alive = true,
                PositionX = 83, PositionY = 71, NativeAi = "Rhino" } },
        };
        Assert.True(NativeObjectApproachPath.WasCombatInterruptedMove(before, after, 84, 72));
        after.Monsters.Clear(); after.Players[0].Life = before.Players[0].Life;
        Assert.False(NativeObjectApproachPath.WasCombatInterruptedMove(before, after, 84, 72));
    }

    [Theory]
    [InlineData(0)]
    [InlineData(1)]
    [InlineData(2)]
    public void AnUnexpectedJumpDeathOrLevelChangeIsNotATransientChestApproachObstruction(int corruption)
    {
        var before = new Snapshot { Players = { new PlayerSnapshot { EntityId = 1, LevelId = 8,
            PositionX = 83, PositionY = 72, Life = 9000 } } };
        var after = before.Clone(); after.Players[0].Life = 8500;
        switch (corruption) {
        case 0: after.Players[0].PositionX = 90; break;
        case 1: after.Players[0].Life = 0; break;
        case 2: after.Players[0].LevelId = 7; break;
        }
        Assert.False(NativeObjectApproachPath.WasCombatInterruptedMove(before, after, 84, 72));
    }

    private static Snapshot DoorShot()
        => new() { Tick = 300,
            Objects = {
                new ObjectSnapshot { EntityId = 20, LevelId = 7, NativeObjectId = 42, MissilePassable = true },
                new ObjectSnapshot { EntityId = 21, LevelId = 7, NativeObjectId = 53 },
            },
            Projectiles = { new ProjectileSnapshot { EntityId = 30, LevelId = 7, SourceEntityId = 21, TargetEntityId = 20 } },
        };
}
