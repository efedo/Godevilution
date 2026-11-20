using Devilution.Client.Acceptance;
using Devilution.Client.Protocol;
using Devilution.Protocol.V1;
using Xunit;

namespace Devilution.Client.Protocol.Tests;

/** Synthetic native-sized maps exercise the recorded arrival/oscillation without committing archive geometry. */
public sealed class NativeDirectedExplorationTests
{
    [Theory]
    [InlineData(9U)] [InlineData(13U)]
    public void KnownDownStairsDirectTheSearchAndAnAdmittedRouteFindsAnEligibleMonster(uint level)
    {
        var scene = Scene(level); var player = scene.Players[0]; var geometry = scene.LevelGeometry[0];
        geometry.WarpTriggers.Add(new WarpTriggerSnapshot { Available = true, TargetLevelId = level + 1, TriggerX = 60, TriggerY = 40 });
        scene.Monsters.Add(new MonsterSnapshot { EntityId = 10, LevelId = level, Alive = true, PositionX = 60, PositionY = 36 });
        var pursuit = new NativeMeleePursuit(200);
        Assert.Null(Choose(pursuit, scene));
        var first = pursuit.Explore(scene, player, geometry);
        Assert.NotNull(first);
        Assert.True(first.Value.X > player.PositionX);
        NativeMeleePursuit.Decision? target = null;
        for (var command = 0; command < 30; command++) {
            Walk(scene, pursuit);
            if ((target = Choose(pursuit, scene)) is not null) break;
        }
        Assert.Equal(10U, target?.Target.EntityId);
        Assert.InRange(pursuit.ExplorationSteps, 1, 29);
    }

    [Theory]
    [InlineData(false)]
    [InlineData(true)]
    public void RecordedSarcophagusSearchLeavesTheQuietL2RoomEvenIfAcidCoversItsOnlyFrontier(bool acid)
    {
        // Tick 5060 ended at (79,71) with full life and no monster within ten tiles.
        var scene = Scene(2);
        scene.Tick = 5060;
        var player = scene.Players[0];
        (player.PositionX, player.PositionY, player.Life, player.LifeMaximum) = (79, 71, 7808, 7808);
        var geometry = scene.LevelGeometry[0];
        geometry.Width = geometry.Height = 112;
        geometry.WarpTriggers.Add(new WarpTriggerSnapshot { Available = true, TargetLevelId = 3, TriggerX = 71, TriggerY = 68 });
        scene.Monsters.Add(new MonsterSnapshot { EntityId = 151064620, LevelId = 2, Alive = true,
            PositionX = 64, PositionY = 82, HitPointsQ6 = 256 });
        // Reproduce the selected first tile and frontier on a synthetic walkable patch.
        for (var y = 0; y < 112; y++)
            for (var x = 0; x < 112; x++)
                if (!(x is >= 72 and <= 78 && y is >= 69 and <= 71 || (x, y) is (79, 71) or (71, 68)))
                    geometry.BlockedCells.Add(y * 112 + x);
        if (acid)
            scene.Projectiles.Add(new ProjectileSnapshot { LevelId = 2, PositionX = 78, PositionY = 71,
                Behavior = (int)Devilution.Protocol.AuthoritativeProjectileBehavior.AcidPuddle });

        // The original deep-only planner reports commands=0 and revealed=0 on this same scene.
        Assert.Null(new NativeMeleePursuit(200).Explore(scene, player, geometry));
        var pursuit = new NativeMeleePursuit(200, exploreShallow: true);
        Assert.Null(Choose(pursuit, scene));
        Assert.Equal((78, 71), pursuit.ExploreAfterSearch(scene, player, geometry));
        Assert.Equal((72, 69), pursuit.ExplorationGoal);
        Assert.True(pursuit.RevealedTiles > 0);

        // Optional hazard avoidance may fall back, but a real occupant still seals the opening.
        scene.Monsters.Add(new MonsterSnapshot { EntityId = 1_000, LevelId = 2, Alive = true, PositionX = 78, PositionY = 71 });
        Assert.Null(pursuit.Explore(scene, player, geometry));
    }

    [Theory]
    [InlineData(43324UL, 48, 8866, 4, 49, 49)]
    [InlineData(43360UL, 47, 6498, 7, 50, 47)]
    public void StandingInTheRecordedThemeAcidStackLeavesForDryGroundInsteadOfContinuingTheSearch(
        ulong tick, int y, int life, int pools, int exitX, int exitY)
    {
        var scene = Scene(6); scene.Tick = tick;
        var player = scene.Players[0];
        (player.PositionX, player.PositionY, player.Life, player.LifeMaximum) = (49, y, life, 11776);
        var geometry = scene.LevelGeometry[0]; geometry.Width = geometry.Height = 112;
        for (var dy = 46; dy <= 49; dy++)
            for (var dx = 48; dx <= 50; dx++)
                if ((dx, dy) is (48, 48) or (48, 49)) geometry.BlockedCells.Add(dy * 112 + dx);
        foreach (var (x, poolY, count) in new[] { (49, y, pools), (49, y + (y == 48 ? -1 : 1), 2), (49, 46, 2), (48, 47, 4) })
            scene.Projectiles.Add(Enumerable.Range(0, count).Select(_ => new ProjectileSnapshot {
                LevelId = 6, PositionX = x, PositionY = poolY, Behavior = (int)Devilution.Protocol.AuthoritativeProjectileBehavior.AcidPuddle,
            }));
        var pursuit = new NativeMeleePursuit(200, exploreShallow: true);
        Assert.Equal((exitX, exitY), pursuit.TryLeaveShallowAcid(scene, player, geometry));
        Assert.Null(pursuit.ExplorationGoal);
    }

    [Fact]
    public void RecordedSarcophagusRoomApproachesItsClosedDoorWithoutRestartingTheUnreachableTargetSurvey()
    {
        var scene = Scene(2); scene.Tick = 36933;
        var player = scene.Players[0];
        (player.PositionX, player.PositionY, player.Life, player.LifeMaximum) = (83, 71, 7808, 7808);
        var geometry = scene.LevelGeometry[0]; geometry.Width = geometry.Height = 112;
        var door = new ObjectSnapshot { EntityId = 1778418127, LevelId = 2, PositionX = 79, PositionY = 72, NativeObjectId = 2,
            CathedralDoor = new() { DoorState = 0 } };
        scene.Objects.Add(door);
        scene.Monsters.Add(new MonsterSnapshot { EntityId = 151064723, LevelId = 2, PositionX = 81, PositionY = 75, Alive = true });
        for (var y = 0; y < 112; y++)
            for (var x = 0; x < 112; x++)
                if (!(y == 71 && x is >= 79 and <= 83 || (x, y) == (81, 75)))
                    geometry.BlockedCells.Add(y * 112 + x);
        var pursuit = new NativeMeleePursuit(200, 151064723, exploreShallow: true);
        Assert.Null(Choose(pursuit, scene));
        Assert.Null(pursuit.ExploreAfterSearch(scene, player, geometry, requiredTarget: 151064723));
        var approach = Assert.IsType<List<(int X, int Y)>>(NativeObjectApproachPath.Find(scene, geometry, door));
        Assert.Equal((82, 71), approach[0]);
        Assert.Equal((79, 71), approach[^1]);
        Assert.Equal(0, pursuit.ExplorationSteps);
    }

    [Fact]
    public void ARevealedGoalPersistsWhileCasterExposureChangesInsteadOfRepeatingTheRecordedTwoCellOscillation()
    {
        var scene = Scene(13); var player = scene.Players[0]; var geometry = scene.LevelGeometry[0];
        player.PositionX = 37; player.PositionY = 42;
        geometry.WarpTriggers.Add(new WarpTriggerSnapshot { Available = true, TargetLevelId = 14, TriggerX = 64, TriggerY = 41 });
        var witch = new MonsterSnapshot { EntityId = 10, LevelId = 13, Alive = true, NativeMonsterType = 102, PositionX = 34, PositionY = 34 };
        scene.Monsters.Add(witch);
        var pursuit = new NativeMeleePursuit(200);
        Assert.NotNull(pursuit.Explore(scene, player, geometry));
        var goal = pursuit.ExplorationGoal;
        for (var step = 0; step < 5; step++) {
            witch.PositionX = step % 2 == 0 ? 34 : 42;
            var origin = (player.PositionX, player.PositionY);
            Walk(scene, pursuit, point => Math.Max(Math.Abs(point.X - origin.PositionX), Math.Abs(point.Y - origin.PositionY)) <= 1);
            Assert.Equal(goal, pursuit.ExplorationGoal);
        }
        Assert.True(player.PositionX > 38);
    }

    [Theory]
    [InlineData(9U)] [InlineData(13U)]
    [Trait("Category", "Slow")]
    public void ALongMappedWalkCanMakeProgressPastSixtyFourCommandsWithoutAVisibleTarget(uint level)
    {
        var scene = Maze(level, 10); var pursuit = new NativeMeleePursuit(200);
        scene.Monsters.Add(new MonsterSnapshot { EntityId = 10, LevelId = level, Alive = true, PositionX = 20, PositionY = 40 });
        NativeMeleePursuit.Decision? choice = null;
        for (var command = 0; command < NativeMeleePursuit.MaximumExplorationSteps; command++) {
            Assert.Null(Choose(pursuit, scene));
            Walk(scene, pursuit);
            if ((choice = Choose(pursuit, scene)) is not null) break;
        }
        Assert.Equal(10U, choice?.Target.EntityId);
        Assert.InRange(pursuit.ExplorationSteps, 65, NativeMeleePursuit.MaximumExplorationSteps - 1);
    }

    [Fact]
    [Trait("Category", "Slow")]
    public void ContinuousRouteProgressStillHasAHardNamedPerFloorLimit()
    {
        var scene = Maze(13, 20); var pursuit = new NativeMeleePursuit(200);
        for (var command = 0; command < NativeMeleePursuit.MaximumExplorationSteps; command++) {
            var player = scene.Players[0]; var origin = (player.PositionX, player.PositionY);
            Walk(scene, pursuit, point => Math.Max(Math.Abs(point.X - origin.PositionX), Math.Abs(point.Y - origin.PositionY)) <= 1);
        }
        var error = Assert.Throws<NativeMeleeChaseBudgetException>(() => pursuit.Explore(scene, scene.Players[0], scene.LevelGeometry[0]));
        Assert.Contains("hard command limit", error.Message);
        Assert.Contains("commands=512/512", error.Message);
    }

    [Fact]
    public void ATownWarpReturnRebasesItsRouteWithoutRefundingExplorationCommandsOrMapKnowledge()
    {
        var scene = Scene(13); var player = scene.Players[0]; var pursuit = new NativeMeleePursuit();
        scene.LevelGeometry[0].WarpTriggers.Add(new WarpTriggerSnapshot { Available = true, TargetLevelId = 14, TriggerX = 60, TriggerY = 40 });
        Walk(scene, pursuit);
        var commands = pursuit.ExplorationSteps; var revealed = pursuit.RevealedTiles;
        player.PositionX = 30; player.PositionY = 65;
        pursuit.ObserveMap(scene, player, scene.LevelGeometry[0]);
        Assert.Null(pursuit.ExplorationGoal);
        Assert.Equal(commands, pursuit.ExplorationSteps);
        Assert.True(pursuit.RevealedTiles >= revealed);
        Assert.NotNull(pursuit.Explore(scene, player, scene.LevelGeometry[0]));
        Assert.Equal(commands, pursuit.ExplorationSteps);
    }

    [Fact]
    public void HiddenTerrainAndActorsDoNotChooseTheExplorationRoute()
    {
        var first = Scene(13); var second = first.Clone();
        first.LevelGeometry[0].WarpTriggers.Add(new WarpTriggerSnapshot { Available = true, TargetLevelId = 14, TriggerX = 60, TriggerY = 40 });
        second.LevelGeometry[0].WarpTriggers.Add(first.LevelGeometry[0].WarpTriggers[0].Clone());
        first.Monsters.Add(new MonsterSnapshot { EntityId = 10, LevelId = 13, Alive = true, SneakHidden = true, PositionX = 41, PositionY = 40 });
        second.Monsters.Add(new MonsterSnapshot { EntityId = 10, LevelId = 13, Alive = true, SneakHidden = true, PositionX = 37, PositionY = 40 });
        for (var y = 60; y < 75; y++) for (var x = 60; x < 75; x++) second.LevelGeometry[0].BlockedCells.Add(y * 80 + x);
        Assert.Equal(new NativeMeleePursuit().Explore(first, first.Players[0], first.LevelGeometry[0]),
            new NativeMeleePursuit().Explore(second, second.Players[0], second.LevelGeometry[0]));
    }

    [Fact]
    public void ARevealedAutomapStillSearchesUninspectedRoomsWhenThereAreNoDownStairs()
    {
        var scene = Scene(16); var player = scene.Players[0]; var geometry = scene.LevelGeometry[0];
        player.FullyExploredLevelIds.Add(16);
        for (var y = 0; y < 80; y++) for (var x = 0; x < 80; x++)
            if (y != 40 || x < 10 || x > 50) { geometry.BlockedCells.Add(y * 80 + x); geometry.NativeVisionBlockedCells.Add(y * 80 + x); }
        scene.Monsters.Add(new MonsterSnapshot { EntityId = 10, LevelId = 16, Alive = true, PositionX = 15, PositionY = 40 });
        var pursuit = new NativeMeleePursuit();
        Assert.Null(Choose(pursuit, scene));
        NativeMeleePursuit.Decision? target = null;
        for (var command = 0; command < 16; command++) {
            Walk(scene, pursuit);
            if ((target = Choose(pursuit, scene)) is not null) break;
        }
        Assert.Equal(10U, target?.Target.EntityId);
    }

    [Fact]
    public void IdleVisibilityObservationDoesNotAllocateOrScanTheTerrainAgain()
    {
        var scene = Scene(13); var player = scene.Players[0]; var geometry = scene.LevelGeometry[0];
        var pursuit = new NativeMeleePursuit();
        pursuit.ObserveMap(scene, player, geometry);
        for (var index = 0; index < 20; index++) pursuit.ObserveMap(scene, player, geometry);
        var count = pursuit.RevealedTiles;
        var before = GC.GetAllocatedBytesForCurrentThread();
        for (var index = 0; index < 100; index++) pursuit.ObserveMap(scene, player, geometry);
        Assert.InRange(GC.GetAllocatedBytesForCurrentThread() - before, 0, 128);
        Assert.Equal(count, pursuit.RevealedTiles);
    }

    [Fact]
    public void AChangedVisionBlockerInvalidatesObservationEvenAtTheSamePositionAndCount()
    {
        var scene = Scene(13); var player = scene.Players[0]; var geometry = scene.LevelGeometry[0];
        for (var y = 30; y <= 50; y++) geometry.NativeVisionBlockedCells.Add(y * 80 + 42);
        var pursuit = new NativeMeleePursuit();
        pursuit.ObserveMap(scene, player, geometry);
        var count = pursuit.RevealedTiles;
        geometry.NativeVisionBlockedCells[geometry.NativeVisionBlockedCells.IndexOf(40 * 80 + 42)] = 1;
        pursuit.ObserveMap(scene, player, geometry);
        Assert.True(pursuit.RevealedTiles > count);
    }

    [Fact]
    public void CatacombsDetourBackToTheRetainedGoalCreditsEachNewApproachTileOnce()
    {
        var scene = Scene(6); var player = scene.Players[0]; var geometry = scene.LevelGeometry[0];
        geometry.Width = geometry.Height = 80;
        geometry.NativeVisionBlockedCells.Clear(); // The corridor is already surveyed.
        for (var y = 0; y < geometry.Height; y++)
            for (var x = 0; x < geometry.Width; x++)
                if (!(x == 69 && y is >= 23 and <= 39) && (x, y) != (70, 23))
                    geometry.BlockedCells.Add(y * geometry.Width + x);
        geometry.WarpTriggers.Add(new WarpTriggerSnapshot { Available = true, TargetLevelId = 7, TriggerX = 72, TriggerY = 23 });
        (player.PositionX, player.PositionY) = (69, 25);
        var pursuit = new NativeMeleePursuit(200, exploreShallow: true);
        Walk(scene, pursuit);
        Walk(scene, pursuit);
        Assert.Equal((70, 23), pursuit.ExplorationGoal);
        var revealed = pursuit.RevealedTiles;

        // A pursuit outside the exploration route moved the hero away a tile at a time.
        for (var y = 24; y <= 38; y++) {
            player.PositionY = y;
            pursuit.ObserveMap(scene, player, geometry);
        }
        for (var step = 0; step < 12; step++) Walk(scene, pursuit);
        Assert.Equal((69, 26), (player.PositionX, player.PositionY));
        Assert.Equal((70, 23), pursuit.ExplorationGoal);
        Assert.Equal(revealed, pursuit.RevealedTiles);

        // Walking an already credited leg repeatedly still trips the idle bound.
        for (var step = 0; step < 11; step++) {
            player.PositionY = 27;
            Walk(scene, pursuit);
        }
        player.PositionY = 27;
        var error = Assert.Throws<NativeMeleeChaseBudgetException>(() => Walk(scene, pursuit));
        Assert.Contains("no new terrain or shorter goal route", error.Message);
    }

    [Fact]
    public void ShortNativeWaypointsNearStairsCannotShortcutAcrossTheTrigger()
    {
        var scene = Scene(13); var player = scene.Players[0];
        scene.LevelGeometry[0].WarpTriggers.Add(new WarpTriggerSnapshot { Available = true, TargetLevelId = 14, TriggerX = 44, TriggerY = 40 });
        var pursuit = new NativeMeleePursuit();
        var step = pursuit.Explore(scene, player, scene.LevelGeometry[0]);
        Assert.NotNull(step);
        Assert.Equal(1, Math.Max(Math.Abs(step.Value.X - player.PositionX), Math.Abs(step.Value.Y - player.PositionY)));
        Walk(scene, pursuit);
    }

    [Fact]
    public void CtrlWalkExplorationCanCrossFloorLootWithoutTreatingItAsASolidCell()
    {
        var scene = Scene(13); var player = scene.Players[0];
        scene.LevelGeometry[0].WarpTriggers.Add(new WarpTriggerSnapshot { Available = true, TargetLevelId = 14, TriggerX = 44, TriggerY = 40 });
        scene.WorldItems.Add(new WorldItemSnapshot { EntityId = 10, LevelId = 13, PositionX = 41, PositionY = 40 });
        Assert.Equal((41, 40), new NativeMeleePursuit().Explore(scene, player, scene.LevelGeometry[0]));
    }

    [Fact(Explicit = true)]
    [Trait("Category", "Slow")]
    public void PrivateSavedL13ArrivalFindsAVisibleEligibleTargetWithoutRetailDataInTheFixture()
    {
        var path = Environment.GetEnvironmentVariable("GODEVILUTION_NATIVE_MELEE_ARRIVAL_SNAPSHOT");
        if (string.IsNullOrWhiteSpace(path)) Assert.Skip("Select a local captured L13 arrival Snapshot protobuf.");
        var scene = Snapshot.Parser.ParseFrom(File.ReadAllBytes(path!));
        Assert.Equal(13U, scene.Players.Single().LevelId);
        var pursuit = new NativeMeleePursuit(200); NativeMeleePursuit.Decision? choice = null;
        for (var command = 0; command < NativeMeleePursuit.MaximumExplorationSteps; command++) {
            if ((choice = Choose(pursuit, scene)) is not null) break;
            Walk(scene, pursuit);
        }
        Assert.NotNull(choice);
        Assert.False(NativeMeleePursuit.IsOpenGroundCaster(choice.Target, scene.Players[0], scene.LevelGeometry[0]));
    }

    private static Snapshot Scene(uint level)
    {
        var scene = new Snapshot { Tick = 15000 };
        scene.Players.Add(new PlayerSnapshot { EntityId = 1, LevelId = level, PositionX = 40, PositionY = 40,
            Life = 15488, LifeMaximum = 15488, LightRadius = 10 });
        scene.LevelGeometry.Add(new LevelGeometrySnapshot { LevelId = level, Width = 80, Height = 80 });
        scene.LevelGeometry[0].NativeVisionBlockedCells.Add(0);
        return scene;
    }

    private static Snapshot Maze(uint level, int rows)
    {
        var scene = Scene(level); var player = scene.Players[0]; var geometry = scene.LevelGeometry[0];
        geometry.Width = geometry.Height = 112; geometry.NativeVisionBlockedCells.Clear();
        player.PositionX = player.PositionY = 4; player.FullyExploredLevelIds.Add(level);
        var open = new HashSet<(int X, int Y)>();
        for (var row = 0; row < rows; row++) {
            for (var x = 4; x <= 104; x++) open.Add((x, 4 + row * 4));
            if (row + 1 < rows) for (var y = 4 + row * 4; y <= 8 + row * 4; y++) open.Add((row % 2 == 0 ? 104 : 4, y));
        }
        for (var y = 0; y < geometry.Height; y++) for (var x = 0; x < geometry.Width; x++)
            if (!open.Contains((x, y))) { geometry.BlockedCells.Add(y * geometry.Width + x); geometry.NativeVisionBlockedCells.Add(y * geometry.Width + x); }
        geometry.WarpTriggers.Add(new WarpTriggerSnapshot { Available = true, TargetLevelId = level + 1, TriggerX = rows % 2 == 0 ? 4 : 104, TriggerY = rows * 4 });
        return scene;
    }

    private static NativeMeleePursuit.Decision? Choose(NativeMeleePursuit pursuit, Snapshot scene)
    {
        var player = scene.Players.Single(); var geometry = scene.LevelGeometry.Single(row => row.LevelId == player.LevelId);
        var blocked = NativeMeleePursuit.BlockedCells(scene, player, geometry, visibleActorsOnly: true, includeItems: false);
        bool Open(int x, int y) => (uint)x < geometry.Width && (uint)y < geometry.Height && !blocked.Contains(y * geometry.Width + x);
        return pursuit.Choose(scene, player, geometry, Open, monster => Math.Max(Math.Abs(player.PositionX - monster.PositionX), Math.Abs(player.PositionY - monster.PositionY)) <= 1);
    }

    private static void Walk(Snapshot scene, NativeMeleePursuit pursuit, Func<(int X, int Y), bool>? visible = null)
    {
        var player = scene.Players.Single(); var geometry = scene.LevelGeometry.Single(row => row.LevelId == player.LevelId);
        var next = pursuit.Explore(scene, player, geometry, visible);
        Assert.NotNull(next);
        var blocked = NativeMeleePursuit.BlockedCells(scene, player, geometry, includeItems: false);
        foreach (var trigger in geometry.WarpTriggers) blocked.Remove(trigger.TriggerY * geometry.Width + trigger.TriggerX);
        bool Open(int x, int y) => (uint)x < geometry.Width && (uint)y < geometry.Height && !blocked.Contains(y * geometry.Width + x);
        // Production native A* chooses the real walk, independently of the explorer's known-map route.
        var path = NativeWalkPredictionPathfinder.FindPath(player.PositionX, player.PositionY, next.Value.X, next.Value.Y, 100, Open,
            (x, y, nx, ny) => x == nx || y == ny || Open(x, ny) && Open(nx, y));
        Assert.NotEmpty(path);
        foreach (var direction in path) {
            var delta = NativeWalkPredictionPathfinder.GetDisplacement(direction);
            player.PositionX += delta.X; player.PositionY += delta.Y; scene.Tick++;
            Assert.True(Open(player.PositionX, player.PositionY), $"Native walk cannot occupy ({player.PositionX},{player.PositionY}).");
            Assert.DoesNotContain(geometry.WarpTriggers, trigger => trigger.TriggerX == player.PositionX && trigger.TriggerY == player.PositionY);
            pursuit.ObserveMap(scene, player, geometry);
        }
        pursuit.ExploredStep(player);
    }
}
