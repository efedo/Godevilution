using Devilution.Client.Acceptance;
using Devilution.Client.Protocol;
using Devilution.Protocol.V1;
using Xunit;

namespace Devilution.Client.Protocol.Tests;

public sealed class NativeObjectApproachTests
{
    [Fact]
    public void SarcophagusApproachPrefersTheLongerPathAroundThePack()
    {
        var scene = new Snapshot();
        var player = new PlayerSnapshot { EntityId = 1, LevelId = 4, PositionX = 41, PositionY = 75, Life = 6400, LightRadius = 10 };
        var floor = new LevelGeometrySnapshot { LevelId = 4, Width = 112, Height = 112 };
        scene.Players.Add(player);
        scene.LevelGeometry.Add(floor);
        floor.BlockedCells.Add(new[] { 75 * floor.Width + 42, 74 * floor.Width + 41 });
        // The direct westward approach crosses melee reach. The southward corridor leads around it.
        foreach (var (id, x, y) in new[] { (151195705U, 40, 74), (151195706U, 39, 74), (151195708U, 38, 74) })
            scene.Monsters.Add(new MonsterSnapshot { EntityId = id, LevelId = 4, PositionX = x, PositionY = y, Alive = true });
        var sarcophagus = new ObjectSnapshot { LevelId = 4, NativeObjectId = 48, PositionX = 35, PositionY = 75 };

        var direct = NativeObjectApproachPath.Find(scene, floor, sarcophagus)!;
        var covered = NativeObjectApproachPath.Find(scene, floor, sarcophagus, preferCover: true)!;

        Assert.Equal((40, 75), direct[0]);
        Assert.Equal((41, 76), covered[0]);
        Assert.True(covered.Count > direct.Count);
        Assert.DoesNotContain(covered, cell => cell.Y == 75 && cell.X is >= 36 and <= 40);
        Assert.True(NativeObjectApproachPath.IsInRange(covered[^1].X, covered[^1].Y, sarcophagus.PositionX, sarcophagus.PositionY, pickup: false));
    }

    [Fact]
    public void ARejectedStepStillReplansWhenTheNativeBatHasLeftBeforePublication()
    {
        // Private replay of 28al: Bat 151261230 occupied (44,42) at 10440-10462,
        // between the 10426 planning view and the 10508 publication. The drop remained present.
        var before = new Snapshot { Tick = 10426, Players = { new PlayerSnapshot { EntityId = 1, LevelId = 5,
            PositionX = 44, PositionY = 41, Life = 11776 } }, LevelGeometry = { new LevelGeometrySnapshot { LevelId = 5, Width = 112, Height = 112 } } };
        before.Monsters.Add(new MonsterSnapshot { EntityId = 151261230, Alive = true, LevelId = 5,
            PositionX = 45, PositionY = 43, NativeAi = "Bat" });
        before.WorldItems.Add(new WorldItemSnapshot { EntityId = 1073741826, LevelId = 5, PositionX = 42, PositionY = 41 });
        var after = before.Clone(); after.Tick = 10508;
        after.Monsters[0].PositionX = 46; after.Monsters[0].Moving = true;
        after.Monsters[0].FuturePositionX = 46; after.Monsters[0].FuturePositionY = 42;
        var refused = new CommandResult { ClientSequence = 123, AppliedTick = 10462,
            Status = CommandStatus.Rejected, RejectReason = CommandRejectReason.InvalidTarget };
        Assert.False(NativeObjectApproachPath.IsActorOccupied(before, 5, 44, 42));
        Assert.False(NativeObjectApproachPath.IsActorOccupied(after, 5, 44, 42));
        Assert.True(NativeObjectApproachPath.RetryRejectedStep(before, after, refused, 44, 42));
        Assert.False(AuthoritativeCommandAckValidator.IsAcceptedOrSuccessfulDuplicate(refused));
        Assert.Single(after.WorldItems); // A retry proves neither movement nor pickup.
    }

    [Theory]
    [InlineData(true, false)] [InlineData(false, true)] [InlineData(false, false)] [InlineData(true, true)]
    public void ARejectedStepReplansAfterAHitKnocksTheHeroOneTileBeforeTheStepApplies(bool losesLife, bool rhino)
    {
        // qb7 Chamber of Bone: west from (51,45) toward the (37,46) lever was planned at 12532; a Rhino north at
        // (51,44) knocked the hero to (51,46) (10480->9246), so the west key applied there at 12545 and was refused.
        var before = new Snapshot { Tick = 12532, Players = { new PlayerSnapshot { EntityId = 1, LevelId = 2147483653,
            PositionX = 51, PositionY = 45, Life = 10480 } } };
        var after = before.Clone(); after.Tick = 12545;
        after.Players[0].PositionY = 46;
        if (losesLife) after.Players[0].Life = 9246;
        if (rhino) after.Monsters.Add(new MonsterSnapshot { EntityId = 1359085579, LevelId = 2147483653, Alive = true,
            PositionX = 51, PositionY = 44, NativeAi = "Rhino" });
        var refused = new CommandResult { AppliedTick = 12545, Status = CommandStatus.Rejected, RejectReason = CommandRejectReason.InvalidTarget };
        Assert.Equal(losesLife || rhino, NativeObjectApproachPath.RetryRejectedStep(before, after, refused, 50, 45));
        after.Players[0].PositionY = 47; // Two tiles is no single knockback.
        Assert.False(NativeObjectApproachPath.RetryRejectedStep(before, after, refused, 50, 45));
    }

    [Theory]
    [InlineData("accepted")] [InlineData("other-reason")] [InlineData("dead")] [InlineData("moved")]
    [InlineData("other-level")] [InlineData("static-before")] [InlineData("static-after")]
    [InlineData("old-receipt")] [InlineData("unpublished")] [InlineData("non-cardinal")]
    public void ACollisionRetryCannotAcceptAnInvalidBoundaryOrAStaticWall(string cause)
    {
        var before = new Snapshot { Tick = 100, Players = { new PlayerSnapshot { EntityId = 1, LevelId = 5, PositionX = 4, PositionY = 4, Life = 64 } },
            LevelGeometry = { new LevelGeometrySnapshot { LevelId = 5, Width = 10, Height = 10 } } };
        var after = before.Clone(); after.Tick = 110;
        var result = new CommandResult { Status = CommandStatus.Rejected, RejectReason = CommandRejectReason.InvalidTarget, AppliedTick = 105 };
        var x = 4; var y = 5;
        switch (cause) {
        case "accepted": result.Status = CommandStatus.Accepted; break;
        case "other-reason": result.RejectReason = CommandRejectReason.Malformed; break;
        case "dead": after.Players[0].Life = 0; break;
        case "moved": after.Players[0].PositionX++; break;
        case "other-level": after.Players[0].LevelId++; break;
        case "static-before": before.LevelGeometry[0].BlockedCells.Add(54); break;
        case "static-after": after.LevelGeometry[0].StaticObjectBlockedCells.Add(54); break;
        case "old-receipt": result.AppliedTick = 99; break;
        case "unpublished": result.AppliedTick = 111; break;
        case "non-cardinal": x++; break;
        }
        Assert.False(NativeObjectApproachPath.RetryRejectedStep(before, after, result, x, y));
    }

    [Theory]
    [InlineData(false)] [InlineData(true)]
    public async Task ReturningHeroesApproachOnlyTheActualRouteBlockerThenResumeWalking(bool fleeing)
    {
        var scene = new Snapshot { Players = { new PlayerSnapshot { EntityId = 1, LevelId = 4, PositionX = 1, PositionY = 5,
            Life = 11776, LifeMaximum = 11776, LightRadius = 10 } } };
        var geometry = new LevelGeometrySnapshot { LevelId = 4, Width = 11, Height = 11 };
        for (var y = 0; y < 11; y++) for (var x = 0; x < 11; x++)
            if (y != 5 || x is 0 or 10) geometry.BlockedCells.Add(y * 11 + x);
        scene.LevelGeometry.Add(geometry);
        var blocker = new MonsterSnapshot { EntityId = 10, LevelId = 4, Alive = true, PositionX = 7, PositionY = 5, HitPoints = 2 };
        scene.Monsters.Add(blocker);
        scene.Monsters.Add(new MonsterSnapshot { EntityId = 11, LevelId = 4, Alive = true, PositionX = 4, PositionY = 2, NativeAi = "GoatRanged", HitPoints = 20 });
        Assert.False(NativeRetreatRoute.ClearBeforeTravel(4, 3, fleeing));
        Assert.Equal((6, 5), NativeObjectApproachPath.RouteWaypoint(scene, geometry, 9, 5));
        scene.Players[0].PositionX = 6;
        var attacked = new List<uint>();
        Assert.True(await NativeCavesExitDefense.ClearAsync(() => scene, true, false, () => Task.CompletedTask, (target, _) => {
            attacked.Add(target); Assert.Equal(blocker.EntityId, target); blocker.Alive = false;
            return Task.FromResult(1);
        }));
        Assert.Equal(new uint[] { 10 }, attacked);
        Assert.Equal((8, 5), NativeObjectApproachPath.RouteWaypoint(scene, geometry, 9, 5));
        Assert.True(scene.Monsters[1].Alive); // The off-route ranged pack is never a return-trip objective.
    }

    [Fact]
    public void AHiddenStairBlockerIsRevealedByShortRealWalkWaypointsBeforeItIsSelectedForCombat()
    {
        // 28ak L1 resume: the unseen Skeleton at (49,49) seals the stair throat.
        // Full movement to (49,48) is correctly refused, with no monster near (67,49).
        var player = new PlayerSnapshot { EntityId = 1, LevelId = 1, PositionX = 67, PositionY = 49, Life = 10880, LightRadius = 10 };
        var scene = new Snapshot { Players = { player } };
        var geometry = new LevelGeometrySnapshot { LevelId = 1, Width = 112, Height = 112 };
        for (var y = 0; y < 112; y++) for (var x = 0; x < 112; x++)
            if (!(y == 49 && x is >= 49 and <= 67 || y == 48 && x == 49)) geometry.BlockedCells.Add(y * 112 + x);
        geometry.NativeVisionBlockedCells.Add(geometry.BlockedCells);
        scene.LevelGeometry.Add(geometry);
        var blocker = new MonsterSnapshot { EntityId = 150999096, LevelId = 1, PositionX = 49, PositionY = 49,
            Alive = true, HitPoints = 2, NativeAi = "SkeletonMelee" };
        scene.Monsters.Add(blocker);
        var terrain = geometry.BlockedCells.ToHashSet();
        bool Open(int x, int y) => (uint)x < 112 && (uint)y < 112 && !terrain.Contains(y * 112 + x)
            && (!blocker.Alive || (x, y) != (blocker.PositionX, blocker.PositionY));
        int[] NativePath(int x, int y) => NativeWalkPredictionPathfinder.FindPath(player.PositionX, player.PositionY, x, y, 100, Open,
            (fx, fy, tx, ty) => fx == tx || fy == ty || !terrain.Contains(fy * 112 + tx) && !terrain.Contains(ty * 112 + fx));
        Assert.Empty(NativePath(49, 48));
        Assert.Null(NativeObjectApproachPath.FirstRouteBlocker(scene, geometry, 49, 48));
        Assert.False(AuthoritativeMonsterPresentationVisibility.IsVisible(blocker, 1, geometry, 67, 49, 10));
        var first = NativeObjectApproachPath.RouteWaypoint(scene, geometry, 49, 48);
        Assert.NotNull(first); Assert.Equal((61, 49), first.Value);
        blocker.PositionX = 50;
        Assert.Equal(first, NativeObjectApproachPath.RouteWaypoint(scene, geometry, 49, 48)); // An unseen row is not a navigation hint.
        blocker.PositionX = 49;
        Assert.Equal((64, 49), NativeObjectApproachPath.RouteWaypoint(scene, geometry, 49, 48, (x, _) => x >= 64));
        Assert.Null(NativeObjectApproachPath.RouteWaypoint(scene, geometry, 49, 48, (_, _) => false));
        geometry.StaticObjectBlockedCells.Add(49 * 112 + 63);
        Assert.Null(NativeObjectApproachPath.RouteWaypoint(scene, geometry, 49, 48)); // Static blockers are never erased to force progress.
        geometry.StaticObjectBlockedCells.Clear();
        Assert.NotEmpty(NativePath(first.Value.X, first.Value.Y)); // Same ordinary native walk the server admits.
        (player.PositionX, player.PositionY) = first.Value;
        var next = NativeObjectApproachPath.RouteWaypoint(scene, geometry, 49, 48);
        Assert.NotNull(next); Assert.NotEmpty(NativePath(next.Value.X, next.Value.Y));
        (player.PositionX, player.PositionY) = next.Value;
        Assert.Equal(blocker.EntityId, NativeObjectApproachPath.FirstRouteBlocker(scene, geometry, 49, 48)!.EntityId);
        blocker.Alive = false;
        Assert.NotEmpty(NativePath(49, 48)); // The final route still has to reach the actual stair trigger.
        (player.PositionX, player.PositionY) = (49, 49);
        Assert.Null(NativeObjectApproachPath.RouteWaypoint(scene, geometry, 49, 48)); // Arrival remains the real Travel command's proof.
    }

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
    public void SarcophagusRecoveryChoosesTheVisibleRouteBlockerOverANearbyArcher()
    {
        var scene = new Snapshot { Players = { new PlayerSnapshot { EntityId = 1, LevelId = 4,
            PositionX = 40, PositionY = 62, Life = 7808, LightRadius = 15 } } };
        var geometry = new LevelGeometrySnapshot { LevelId = 4, Width = 112, Height = 112 };
        var target = new ObjectSnapshot { EntityId = 151199857, LevelId = 4, PositionX = 33, PositionY = 62 };
        var archer = new MonsterSnapshot { EntityId = 151195703, LevelId = 4, Alive = true,
            NativeAi = "SkeletonBow", PositionX = 40, PositionY = 61 };
        var blocker = new MonsterSnapshot { EntityId = 151195705, LevelId = 4, Alive = true,
            PositionX = 37, PositionY = 63, Moving = true, FuturePositionX = 37, FuturePositionY = 62 };
        scene.Monsters.Add(archer);
        scene.Monsters.Add(blocker);
        var path = NativeObjectApproachPath.Find(scene, geometry, target, ignoreActors: true)!;

        Assert.Same(blocker, NativeObjectApproachPath.FirstRouteBlocker(scene, geometry, path));
        blocker.Alive = false;
        Assert.Null(NativeObjectApproachPath.FirstRouteBlocker(scene, geometry, path));
        Assert.True(archer.Alive);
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
        // Native IsPlayerAdjacentToObject also accepts this diagonal once terrain seals every cardinal side.
        Assert.Equal((2, 2), NativeObjectApproachPath.Find(snapshot, geometry, drop)![^1]);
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
    public void QuestPickupDoesNotStopAtADiagonallyAdjacentTileWithoutVision()
    {
        var player = new PlayerSnapshot { LevelId = 15, PositionX = 3, PositionY = 3, LightRadius = 10 };
        var scene = new Snapshot { Players = { player } };
        var geometry = new LevelGeometrySnapshot { LevelId = 15, Width = 9, Height = 9 };
        foreach (var cell in new[] { 3 * geometry.Width + 4, 4 * geometry.Width + 3 }) {
            geometry.BlockedCells.Add(cell);
            geometry.NativeVisionBlockedCells.Add(cell);
        }
        var elixir = new ObjectSnapshot { LevelId = 15, PositionX = 4, PositionY = 4 };

        Assert.Empty(NativeObjectApproachPath.Find(scene, geometry, elixir, pickup: true)!);
        Assert.False(NativeObjectApproachPath.CanInteractFrom(player, geometry, elixir, 3, 3, pickup: true, requireVisiblePickup: true));
        var visible = Assert.IsType<List<(int X, int Y)>>(NativeObjectApproachPath.Find(scene, geometry, elixir,
            pickup: true, requireVisiblePickup: true));
        Assert.NotEmpty(visible);
        var (x, y) = visible[^1];
        Assert.True(NativeObjectApproachPath.CanInteractFrom(player, geometry, elixir, x, y, pickup: true, requireVisiblePickup: true));
    }

    [Theory]
    [InlineData(2U)]
    [InlineData(0x8000_0003U)] // The Skeleton King's Lair is a native warp with a set-level destination.
    [InlineData(0x8000_0009U)] // The Poisoned Water Supply has the same route recovery.
    public void RejectedCathedralWarpApproachOpensOnlyTheDoorsOnThatRoute(uint destination)
    {
        var scene = new Snapshot { Players = { new PlayerSnapshot { LevelId = 1, PositionX = 1, PositionY = 2 } } };
        scene.Objects.Add([
            new ObjectSnapshot { EntityId = 10, LevelId = 1, PositionX = 1, PositionY = 1, CathedralDoor = new() },
            new ObjectSnapshot { EntityId = 11, LevelId = 1, PositionX = 3, PositionY = 2, CathedralDoor = new() },
            new ObjectSnapshot { EntityId = 12, LevelId = 1, PositionX = 5, PositionY = 2, CathedralDoor = new() },
        ]);
        var stair = new WarpTriggerSnapshot { TriggerX = 7, TriggerY = 2, TargetLevelId = destination, Available = true };
        var geometry = new LevelGeometrySnapshot { LevelId = 1, Width = 9, Height = 5, WarpTriggers = { stair } };
        for (var y = 0; y < geometry.Height; y++)
            for (var x = 0; x < geometry.Width; x++)
                if (y != 2 || x is 3 or 5) geometry.BlockedCells.Add(y * geometry.Width + x);
        scene.Monsters.Add(new MonsterSnapshot { EntityId = 20, LevelId = 1, PositionX = 4, PositionY = 2, Alive = true });

        Assert.Equal(11U, NativeObjectApproachPath.CathedralStairDoor(scene, geometry, stair)?.EntityId);
        scene.Objects[1].MissilePassable = true;
        geometry.BlockedCells.Remove(2 * geometry.Width + 3);
        Assert.Equal(12U, NativeObjectApproachPath.CathedralStairDoor(scene, geometry, stair)?.EntityId);
        scene.Objects[2].MissilePassable = true;
        geometry.BlockedCells.Remove(2 * geometry.Width + 5);
        Assert.Null(NativeObjectApproachPath.CathedralStairDoor(scene, geometry, stair));
        Assert.False(scene.Objects[0].MissilePassable);
    }

    [Fact]
    public void CathedralBossApproachOpensOnlyTheDoorsBetweenTheHeroAndTheEncounter()
    {
        var scene = new Snapshot { Players = { new PlayerSnapshot { LevelId = 2, PositionX = 1, PositionY = 2 } } };
        var geometry = new LevelGeometrySnapshot { LevelId = 2, Width = 10, Height = 5 };
        var boss = new MonsterSnapshot { EntityId = 31, LevelId = 2, Alive = true, PositionX = 8, PositionY = 2, NativeUniqueType = 9 };
        scene.Monsters.Add(boss);
        var goal = new ObjectSnapshot { LevelId = 2, PositionX = boss.PositionX, PositionY = boss.PositionY };
        var door = new ObjectSnapshot { EntityId = 11, LevelId = 2, PositionX = 3, PositionY = 2, CathedralDoor = new() };
        var innerDoor = new ObjectSnapshot { EntityId = 12, LevelId = 2, PositionX = 6, PositionY = 2, CathedralDoor = new() };
        var sideDoor = new ObjectSnapshot { EntityId = 13, LevelId = 2, PositionX = 1, PositionY = 1, CathedralDoor = new() };
        scene.Objects.Add([door, innerDoor, sideDoor]);
        for (var y = 0; y < geometry.Height; y++)
            for (var x = 0; x < geometry.Width; x++)
                if (y != 2 || x is 3 or 6) geometry.BlockedCells.Add(y * geometry.Width + x);
        scene.Monsters.Add(new MonsterSnapshot { EntityId = 32, LevelId = 2, Alive = true, PositionX = 5, PositionY = 2 });

        Assert.Same(door, NativeObjectApproachPath.CathedralApproachDoor(scene, geometry, goal, pickup: true));
        door.MissilePassable = true;
        geometry.BlockedCells.Remove(2 * geometry.Width + 3);
        Assert.Same(innerDoor, NativeObjectApproachPath.CathedralApproachDoor(scene, geometry, goal, pickup: true));
        innerDoor.MissilePassable = true;
        geometry.BlockedCells.Remove(2 * geometry.Width + 6);
        Assert.Null(NativeObjectApproachPath.CathedralApproachDoor(scene, geometry, goal, pickup: true));
        Assert.False(sideDoor.MissilePassable);
        Assert.True(boss.Alive); // Planning does not prove a successful fight.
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

    [Fact]
    public void AnAcceptedStepCancelledOnItsStartTileIsRetriedEvenWhenAPotionHidTheHit()
    {
        // qb6 Chamber of Bone: the step (43,30)->(43,29) was accepted, a hit returned the hero to (43,30)
        // and the step's wait drank a potion (6853->11077), so no life loss showed and the approach stopped.
        var before = new Snapshot { Players = { new PlayerSnapshot { EntityId = 1, LevelId = 2147483653,
            PositionX = 43, PositionY = 30, Life = 9000 } } };
        var after = before.Clone(); after.Players[0].Life = 11077;
        Assert.True(NativeObjectApproachPath.WasCombatInterruptedMove(before, after, 43, 29));
        Assert.True(NativeObjectApproachPath.NeverLeftStartTile(before, after));
        // Exhausted retries on such steps stop the run; callers skip only NativeObjectApproachUnavailableException.
        var exhausted = NativeObjectApproachPath.UnwalkedStepsExhausted(1359089789, 37, 30, 43, 30, 43, 29, 13333, 8);
        Assert.IsNotType<NativeObjectApproachUnavailableException>(exhausted);
        Assert.Contains("accepted step never left its start tile (43,30) toward (43,29)", exhausted.Message);
        Assert.Contains("tick 13333", exhausted.Message);
        Assert.Contains("1359089789@(37,30)", exhausted.Message);
        after.Players[0].Life = 8000; // A visible hit is ordinary combat, still retried and skippable when exhausted.
        Assert.True(NativeObjectApproachPath.WasCombatInterruptedMove(before, after, 43, 29));
        Assert.False(NativeObjectApproachPath.NeverLeftStartTile(before, after));
        after.Players[0].PositionY = 29;
        Assert.False(NativeObjectApproachPath.WasCombatInterruptedMove(before, after, 43, 29));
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

    [Fact]
    public void AQuestApproachOpensOnlyAClosedDoorOnItsActorFreeRoute()
    {
        // qm4 Caves: an interrupted Mushroom Patch step detoured to the nearest closed door (41,50),
        // which was not on the patch route, and then had no walk path to it.
        var scene = new Snapshot { Players = { new PlayerSnapshot { EntityId = 1, LevelId = 9, PositionX = 2, PositionY = 5, Life = 100, LifeMaximum = 100 } } };
        var floor = new LevelGeometrySnapshot { LevelId = 9, Width = 20, Height = 20 };
        scene.LevelGeometry.Add(floor);
        for (var y = 0; y < 20; y++)
            if (y != 5) floor.BlockedCells.Add(y * 20 + 10);
        var door = new ObjectSnapshot { EntityId = 30, LevelId = 9, NativeObjectId = 74, PositionX = 10, PositionY = 5 };
        var unrelated = new ObjectSnapshot { EntityId = 31, LevelId = 9, NativeObjectId = 75, PositionX = 14, PositionY = 9 };
        scene.Objects.Add(door);
        scene.Objects.Add(unrelated);
        var patch = new ObjectSnapshot { LevelId = 9, PositionX = 15, PositionY = 5 };

        Assert.Null(NativeObjectApproachPath.Find(scene, floor, patch));
        Assert.Equal(30U, NativeObjectApproachPath.ApproachDoor(scene, floor, patch)!.EntityId);
        door.MissilePassable = true;
        Assert.Null(NativeObjectApproachPath.ApproachDoor(scene, floor, patch));

        // A monster in an open gap does not make any closed door an approach door.
        door.MissilePassable = false;
        floor.BlockedCells.Remove(12 * 20 + 10);
        scene.Monsters.Add(new MonsterSnapshot { EntityId = 40, LevelId = 9, Alive = true, PositionX = 10, PositionY = 12 });
        Assert.Null(NativeObjectApproachPath.ApproachDoor(scene, floor, patch));
        Assert.Null(NativeObjectApproachPath.ApproachDoor(scene, new LevelGeometrySnapshot { LevelId = 0, Width = 20, Height = 20 }, patch));
    }

    [Theory]
    [InlineData(1U)]
    [InlineData(2U)]
    public void ALairL1DoorWithoutCathedralStateIsOpenedWhenItAloneSealsTheWalk(uint nativeObjectId)
    {
        // qb7 Diablo: the lair entry room's only exit is the closed L1 door at (34,26); a set-level door has no
        // Cathedral door state, so the walk to the first Book of Vileness circle found no route and no door to open.
        const uint lair = Devilution.Protocol.NativeSetLevelPresentation.BetrayerLevelId;
        var scene = new Snapshot { Players = { new PlayerSnapshot { EntityId = 1, LevelId = lair, PositionX = 2, PositionY = 5 } } };
        var floor = new LevelGeometrySnapshot { LevelId = lair, Width = 20, Height = 20 };
        for (var y = 0; y < 20; y++)
            floor.BlockedCells.Add(y * 20 + 10); // A closed door's piece is solid until it opens.
        var door = new ObjectSnapshot { EntityId = 30, LevelId = lair, NativeObjectId = nativeObjectId, PositionX = 10, PositionY = 5 };
        scene.Objects.Add(door);
        var circle = new ObjectSnapshot { LevelId = lair, PositionX = 15, PositionY = 5 };

        Assert.Null(NativeObjectApproachPath.Find(scene, floor, circle, pickup: true));
        Assert.Equal(30U, NativeObjectApproachPath.ApproachDoor(scene, floor, circle, pickup: true)!.EntityId);
        door.MissilePassable = true; // Opened: no longer a door to operate.
        Assert.Null(NativeObjectApproachPath.ApproachDoor(scene, floor, circle, pickup: true));
        door.MissilePassable = false;
        door.NativeObjectId = 3; // Not a native door type.
        Assert.Null(NativeObjectApproachPath.ApproachDoor(scene, floor, circle, pickup: true));
    }

    [Theory]
    [InlineData("sealed", 151851001U)]
    [InlineData("terrain", null)]
    [InlineData("gap", null)]
    [InlineData("talker", 151851002U)]
    [InlineData("other-level", null)]
    public void AFullLifeQuestApproachFightsThePackThatSealsAnOpenRoute(string scenario, uint? expected)
    {
        // qb7 Betrayer: after a potion refilled life, a pack around the hero near Lazarus's stand (45,60) sealed every
        // step; the hurt-only fight-back stopped and the approach threw "No ordinary walk path reaches native target".
        var player = new PlayerSnapshot { EntityId = 1, LevelId = 15, PositionX = 10, PositionY = 5, Life = 15488, LifeMaximum = 15488,
            LightRadius = 10 };
        var scene = new Snapshot { Players = { player } };
        var floor = new LevelGeometrySnapshot { LevelId = 15, Width = 20, Height = 20 };
        var hp = 50;
        foreach (var (x, y) in new[] { (9, 5), (11, 5), (10, 4), (10, 6) })
            scene.Monsters.Add(new MonsterSnapshot { EntityId = 151851000U + (uint)(hp / 50), LevelId = 15, Alive = true,
                PositionX = x, PositionY = y, HitPoints = hp += 50 });
        var stand = new ObjectSnapshot { LevelId = 15, PositionX = 16, PositionY = 5 };
        switch (scenario) {
        case "terrain":
            for (var y = 0; y < 20; y++) floor.BlockedCells.Add(y * 20 + 13);
            break;
        case "gap":
            scene.Monsters.RemoveAt(1); // (11,5) is free again: walk, don't fight.
            break;
        case "talker":
            scene.Monsters[0].DialogueMessageId = 35; // A quest talker is never struck; the next weakest is.
            break;
        case "other-level":
            stand.LevelId = 14;
            break;
        }

        Assert.Null(NativeQuestFightBack.Target(scene, player)); // Full life: the hurt-only fight-back is off.
        if (scenario is "sealed" or "terrain" or "talker")
            Assert.Null(NativeObjectApproachPath.FindPastUnseenActors(scene, floor, stand, pickup: true));
        Assert.Equal(expected, NativeQuestFightBack.SealedTarget(scene, floor, stand, pickup: true));
    }

    [Fact]
    public void CathedralApproachDoorKeepsItsCathedralOnlyScope()
    {
        var scene = new Snapshot { Players = { new PlayerSnapshot { EntityId = 1, LevelId = 9, PositionX = 2, PositionY = 5 } } };
        var floor = new LevelGeometrySnapshot { LevelId = 9, Width = 20, Height = 20 };
        for (var y = 0; y < 20; y++)
            if (y != 5) floor.BlockedCells.Add(y * 20 + 10);
        scene.Objects.Add(new ObjectSnapshot { EntityId = 30, LevelId = 9, NativeObjectId = 74, PositionX = 10, PositionY = 5 });
        var target = new ObjectSnapshot { LevelId = 9, PositionX = 15, PositionY = 5 };
        Assert.Null(NativeObjectApproachPath.CathedralApproachDoor(scene, floor, target));
        Assert.NotNull(NativeObjectApproachPath.ApproachDoor(scene, floor, target));
    }

    [Theory]
    [InlineData("hurt", true)]
    [InlineData("full", false)]
    [InlineData("town", false)]
    [InlineData("distant", false)]
    [InlineData("minion", false)]
    [InlineData("dead", false)]
    public void AHurtQuestApproachFightsBackOnlyAgainstASelectableNeighbour(string scenario, bool fight)
    {
        // qa5 Chamber of Bone: the L4 sign-chamber walk kept stepping while struck and died without a swing or a heal.
        var player = new PlayerSnapshot { EntityId = 1, LevelId = 4, PositionX = 46, PositionY = 79, Life = 6000, LifeMaximum = 11776 };
        var monster = new MonsterSnapshot { EntityId = 151199900, LevelId = 4, Alive = true, PositionX = 47, PositionY = 79, HitPoints = 10 };
        var scene = new Snapshot { Players = { player }, Monsters = { monster } };
        switch (scenario) {
        case "full": player.Life = player.LifeMaximum; break;
        case "town": player.LevelId = monster.LevelId = 0; break;
        case "distant": monster.PositionX = 49; break;
        case "minion": monster.IsPlayerMinion = true; break;
        case "dead": player.Life = 0; break;
        }
        Assert.Equal(fight, NativeQuestFightBack.BeforeStep(scene, player));
    }

    [Theory]
    [InlineData(PlayerCombatMode.GotHit, "near", true)]
    [InlineData(PlayerCombatMode.Block, "near", true)]
    [InlineData(PlayerCombatMode.GotHit, "distant", false)]
    [InlineData(PlayerCombatMode.GotHit, "talker", false)]
    [InlineData(PlayerCombatMode.Stand, "near", false)]
    [InlineData(PlayerCombatMode.Attack, "near", false)]
    [InlineData(PlayerCombatMode.Death, "near", false)]
    public void AStruckHeroStrikesBackInsteadOfWaitingToStand(PlayerCombatMode mode, string scenario, bool fight)
    {
        // lit3 Chamber of Bone: after the first lever the hero stood in hit recovery for 1,561 ticks and died.
        const uint chamber = 0x8000_0005;
        var player = new PlayerSnapshot { EntityId = 1, LevelId = chamber, PositionX = 38, PositionY = 30, CombatMode = mode,
            Life = mode == PlayerCombatMode.Death ? 0 : 11776, LifeMaximum = 11776 };
        var monster = new MonsterSnapshot { EntityId = 1359089784, LevelId = chamber, Alive = true, PositionX = 38, PositionY = 31, HitPoints = 10 };
        if (scenario == "distant") monster.PositionY = 33;
        if (scenario == "talker") monster.DialogueMessageId = 20;
        var scene = new Snapshot { Players = { player }, Monsters = { monster } };
        Assert.Equal(fight ? monster.EntityId : null, NativeQuestFightBack.InterruptingTarget(scene, player));
    }

    [Fact]
    public void AQuestFightBackNeverTargetsAnAdjacentTalker()
    {
        // Snotspill, Gharbad, Zhar, the Warlord and Lazarus speak on click; striking one would desync their speech waits.
        var player = new PlayerSnapshot { EntityId = 1, LevelId = 4, PositionX = 46, PositionY = 79, Life = 6000, LifeMaximum = 11776 };
        var talker = new MonsterSnapshot { EntityId = 151199800, LevelId = 4, Alive = true, PositionX = 45, PositionY = 79,
            HitPoints = 1, DialogueMessageId = 20 };
        var scene = new Snapshot { Players = { player }, Monsters = { talker } };
        Assert.Null(NativeQuestFightBack.Target(scene, player));
        Assert.False(NativeQuestFightBack.BeforeStep(scene, player));
        // zc5 Catacombs: a fight beside Zhar chose him as the weakest neighbour and opened his dialogue.
        Assert.False(NativeMeleePursuit.CanClickAttack(scene, player, talker));
        scene.Monsters.Add(new MonsterSnapshot { EntityId = 151199900, LevelId = 4, Alive = true, PositionX = 47, PositionY = 79, HitPoints = 10 });
        Assert.Equal(151199900U, NativeQuestFightBack.Target(scene, player));
        talker.DialogueMessageId = 0;
        Assert.True(NativeMeleePursuit.CanClickAttack(scene, player, talker));
        Assert.Equal(151199800U, NativeQuestFightBack.Target(scene, player)); // Hostile again: weakest first.
    }

    [Fact]
    public void AQuestStepEndsWhenItsWalkStopsEvenInHitRecovery()
    {
        var player = new PlayerSnapshot { CombatMode = PlayerCombatMode.WalkSideways,
            CurrentAction = new PlayerActionSnapshot { Kind = PlayerActionKind.Move } };
        Assert.False(NativeObjectApproachPath.QuestStepEnded(player));
        player.CurrentAction = null;
        player.NativeWalkPathPending = true;
        Assert.False(NativeObjectApproachPath.QuestStepEnded(player));
        player.NativeWalkPathPending = false;
        player.CombatMode = PlayerCombatMode.GotHit;
        Assert.True(NativeObjectApproachPath.QuestStepEnded(player));
        Assert.False(AuthoritativePlayerSettlement.IsSettled(player, 0)); // Stand would still be required.
    }

    [Theory]
    [InlineData(0, 5, true)]
    [InlineData(0, 1, false)]
    [InlineData(3, 5, false)]
    public void AUniqueIsApproachedOnlyAfterAnAttemptWithoutASwing(int attacks, int distance, bool approach)
    {
        // qa5 Cathedral seed 0 (Butcher) and Hell seed 0 (Warlord): five attempts ended without a swing.
        var player = new PlayerSnapshot { LevelId = 2, PositionX = 10, PositionY = 10 };
        var unique = new MonsterSnapshot { LevelId = 2, Alive = true, PositionX = 10 + distance, PositionY = 10 };
        Assert.Equal(approach, NativeObjectApproachPath.NeedsUniqueApproach(player, unique, attacks));
        Assert.False(NativeObjectApproachPath.NeedsUniqueApproach(player, null, 0));
        unique.Alive = false;
        Assert.False(NativeObjectApproachPath.NeedsUniqueApproach(player, unique, 0));
        unique.Alive = true; unique.LevelId = 3;
        Assert.False(NativeObjectApproachPath.NeedsUniqueApproach(player, unique, 0));
    }

    [Fact]
    public void AnObjectWalledOnEveryCardinalSideIsOperatedFromADiagonal()
    {
        // A synthetic 2x2 object anchored at (40,33) with walls on its open east and south sides.
        var player = new PlayerSnapshot { EntityId = 1, LevelId = 9, PositionX = 44, PositionY = 37 };
        var floor = new LevelGeometrySnapshot { LevelId = 9, Width = 112, Height = 112 };
        var scene = new Snapshot { Players = { player }, LevelGeometry = { floor } };
        var patch = new ObjectSnapshot { LevelId = 9, NativeObjectId = 94, PositionX = 40, PositionY = 33 };
        floor.BlockedCells.Add(new[] { (39, 32), (40, 32), (39, 33), (40, 33), (41, 33), (40, 34) }
            .Select(cell => cell.Item2 * floor.Width + cell.Item1));

        var path = NativeObjectApproachPath.Find(scene, floor, patch)!;
        var stop = path[^1];
        Assert.Equal(1, Math.Abs(stop.X - 40));
        Assert.Equal(1, Math.Abs(stop.Y - 33));
        Assert.True(NativeObjectApproachPath.CanInteractFrom(player, floor, patch, stop.X, stop.Y, pickup: false, requireVisiblePickup: false));
        Assert.True(NativeObjectApproachPath.CanInteractFrom(player, floor, patch, 41, 34, pickup: false, requireVisiblePickup: false));

        // One open cardinal side keeps the ordinary cardinal approach.
        floor.BlockedCells.Remove(33 * floor.Width + 41);
        Assert.Equal((41, 33), NativeObjectApproachPath.Find(scene, floor, patch)![^1]);
        Assert.False(NativeObjectApproachPath.CanInteractFrom(player, floor, patch, 41, 34, pickup: false, requireVisiblePickup: false));
        // Pickups were already Chebyshev-adjacent, their own tile included.
        Assert.True(NativeObjectApproachPath.CanInteractFrom(player, floor, patch, 40, 33, pickup: true, requireVisiblePickup: false));
    }

    [Theory]
    [InlineData(16, 10, true)]
    [InlineData(14, 15, true)] // lit, but beyond the ten-tile blocker range
    [InlineData(4, 10, false)]
    public void OnlyDistantActorsInACorridorAreWalkedTowards(int monsterX, int lightRadius, bool walks)
    {
        // qb2 Caves seed 0: one tile of corridor separates the Town arrival from the Mushroom Patch.
        var player = new PlayerSnapshot { EntityId = 1, LevelId = 9, PositionX = 1, PositionY = 1, LightRadius = lightRadius };
        var floor = new LevelGeometrySnapshot { LevelId = 9, Width = 24, Height = 3 };
        floor.BlockedCells.Add(Enumerable.Range(0, 24).Concat(Enumerable.Range(48, 24)));
        floor.NativeVisionBlockedCells.Add(floor.BlockedCells);
        var monster = new MonsterSnapshot { EntityId = 2, LevelId = 9, Alive = true, HitPoints = 10, PositionX = monsterX, PositionY = 1 };
        var scene = new Snapshot { Players = { player }, LevelGeometry = { floor }, Monsters = { monster } };
        var patch = new ObjectSnapshot { LevelId = 9, NativeObjectId = 94, PositionX = 22, PositionY = 1 };

        Assert.Null(NativeObjectApproachPath.Find(scene, floor, patch));
        var path = NativeObjectApproachPath.FindPastUnseenActors(scene, floor, patch);
        Assert.Equal(walks, path is not null);
        if (walks) Assert.Equal((2, 1), path![0]);
        // A blocker in view is cleared by the route resolver instead.
        Assert.Equal(!walks, NativeObjectApproachPath.FirstRouteBlocker(scene, floor, 22, 1) is not null);

        floor.BlockedCells.Add(24 + 20);
        Assert.Null(NativeObjectApproachPath.FindPastUnseenActors(scene, floor, patch));
    }

    [Fact]
    public void AWalkStopsAtTheHeroOnceItsPurposeIsMet()
    {
        var player = new PlayerSnapshot { LevelId = 4, PositionX = 7, PositionY = 3 };
        var scene = new Snapshot { Players = { player } };
        var floor = new LevelGeometrySnapshot { LevelId = 4, Width = 20, Height = 20 };
        var stair = new ObjectSnapshot { LevelId = 4, PositionX = 15, PositionY = 15 };
        Assert.Same(stair, NativeObjectApproachPath.UntilReached(scene, stair, false));
        var stop = NativeObjectApproachPath.UntilReached(scene, stair, true);
        Assert.Equal((4U, 7, 3), (stop.LevelId, stop.PositionX, stop.PositionY));
        Assert.True(NativeObjectApproachPath.CanInteractFrom(player, floor, stop, 7, 3, pickup: true, requireVisiblePickup: false));
    }

    /** Seed 1's L4: the Tavern Sign piece walls in the down stair, so leaving Gharbad must use the up stair. */
    [Fact]
    public void LeavingAQuestTalkerSkipsTheFarthestStairWhileItsRoomIsSealed()
    {
        var player = new PlayerSnapshot { EntityId = 1, LevelId = 4, PositionX = 2, PositionY = 5 };
        var scene = new Snapshot { Players = { player } };
        var floor = new LevelGeometrySnapshot { LevelId = 4, Width = 30, Height = 10 };
        foreach (var x in new[] { 8, 20 })
            for (var y = 0; y < 10; y++) floor.BlockedCells.Add(y * 30 + x);
        scene.Objects.Add(new ObjectSnapshot { EntityId = 30, LevelId = 4, PositionX = 8, PositionY = 5, CathedralDoor = new() });
        scene.Monsters.Add(new MonsterSnapshot { EntityId = 40, LevelId = 4, Alive = true, PositionX = 10, PositionY = 5 });
        floor.WarpTriggers.Add(new WarpTriggerSnapshot { WarpId = 1, Available = true, TargetLevelId = 5, TriggerX = 25, TriggerY = 5 });
        Assert.Null(NativeObjectApproachPath.FarthestReachableStair(scene, floor, 2, 4));
        var up = new WarpTriggerSnapshot { WarpId = 2, Available = true, TargetLevelId = 3, TriggerX = 15, TriggerY = 5 };
        floor.WarpTriggers.Add(up);

        // A door and a monster can be dealt with on the way; a wall cannot.
        Assert.Same(up, NativeObjectApproachPath.FarthestReachableStair(scene, floor, 2, 4));
        floor.BlockedCells.Remove(5 * 30 + 20);
        Assert.Equal(1U, NativeObjectApproachPath.FarthestReachableStair(scene, floor, 2, 4)!.WarpId);
        up.Available = floor.WarpTriggers[0].Available = false;
        Assert.Null(NativeObjectApproachPath.FarthestReachableStair(scene, floor, 2, 4));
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
