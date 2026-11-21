using Devilution.Client.Acceptance;
using Devilution.Diablo;
using Devilution.Protocol.V1;
using Xunit;

namespace Devilution.Server.Tests;

public sealed class NativeHistoricalApproachTests
{
    [Fact]
    public void HistoricalApproachesResolveTheirActualObstructions()
    {
        Assert.Multiple(
            () => Check(nameof(RequiredShrineRouteIncludesItsFourteenStepsAndIdentifiesBothObstructions),
                RequiredShrineRouteIncludesItsFourteenStepsAndIdentifiesBothObstructions),
            () => Check(nameof(ChestCanStillBeReachedAfterTheRhinoDisplacesAnAcceptedStep),
                ChestCanStillBeReachedAfterTheRhinoDisplacesAnAcceptedStep),
            () => Check("DoorApproachOccupiedCurrentCell(53,55)", () => DoorApproach(53, 55, reserved: false)),
            () => Check("DoorApproachOccupiedReservedCell(54,57)", () => DoorApproach(54, 57, reserved: true)));
    }

    private static void RequiredShrineRouteIncludesItsFourteenStepsAndIdentifiesBothObstructions()
    {
        const uint level = 5;
        var snapshot = Scene(level, 81, 76);
        var geometry = snapshot.LevelGeometry[0];
        var open = Enumerable.Range(66, 11).Select(y => (83, y))
            .Concat([(81, 76), (82, 76), (82, 66), (81, 66)])
            .ToHashSet();
        geometry.BlockedCells.AddRange(Enumerable.Range(0, 112 * 112)
            .Where(cell => !open.Contains((cell % 112, cell / 112))));
        var shrine = new ObjectSnapshot { EntityId = 2, LevelId = level, NativeObjectId = 60, PositionX = 81, PositionY = 65 };
        var door = new ObjectSnapshot { EntityId = 3, LevelId = level, NativeObjectId = 42, PositionX = 83, PositionY = 70 };
        snapshot.Objects.AddRange([shrine, door]);
        snapshot.Monsters.Add(new MonsterSnapshot {
            EntityId = 4, LevelId = level, PositionX = 83, PositionY = 73,
            Alive = true, HitPoints = 5, MaxHitPoints = 5,
        });
        Assert.Null(NativeObjectApproachPath.Find(snapshot, geometry, shrine));
        Assert.Null(NativeObjectApproachPath.Find(snapshot, geometry, shrine, ignoreActors: true));
        Assert.Null(NativeObjectApproachPath.Find(snapshot, geometry, shrine, allowClosedDoors: true));
        var planned = Assert.IsType<List<(int X, int Y)>>(NativeObjectApproachPath.FindForShrine(snapshot, geometry, shrine, required: true));
        Assert.Equal(14, planned.Count);
        Assert.Contains((83, 73), planned);
        Assert.Same(door, NativeObjectApproachPath.FirstClosedDoorOnRoute(snapshot, level, planned));
        snapshot.Monsters.Clear();
        door.MissilePassable = true;
        Assert.Equal(planned, NativeObjectApproachPath.FindForShrine(snapshot, geometry, shrine, required: false));
    }

    private static void ChestCanStillBeReachedAfterTheRhinoDisplacesAnAcceptedStep()
    {
        const uint level = 8;
        var before = Scene(level, 83, 72);
        var after = Scene(level, 85, 73);
        var chest = new ObjectSnapshot { EntityId = 2, LevelId = level, NativeObjectId = 69, PositionX = 89, PositionY = 73 };
        after.Objects.Add(chest);
        after.Monsters.Add(new MonsterSnapshot {
            EntityId = 3, LevelId = level, PositionX = 83, PositionY = 71,
            NativeAi = "Rhino", Alive = true, HitPoints = 5, MaxHitPoints = 5,
        });

        Assert.True(NativeObjectApproachPath.WasCombatInterruptedMove(before, after, 84, 72));
        Assert.False(chest.Activated);
        var route = Assert.IsType<List<(int X, int Y)>>(NativeObjectApproachPath.Find(after, after.LevelGeometry[0], chest));
        Assert.InRange(route.Count, 1, 24);
        Assert.True(NativeObjectApproachPath.IsInRange(route[^1].X, route[^1].Y, chest.PositionX, chest.PositionY, pickup: false));
    }

    private static void DoorApproach(int x, int y, bool reserved)
    {
        const uint depth = 6;
        var hero = DiabloPlayerTemplate.CreateDefault(0, 6400, 0, depth).CreatePlayer();
        hero.EntityId = 1;
        hero.PositionX = x - 1;
        hero.PositionY = y;
        var monster = new AuthoritativeCombatTarget(2, x, reserved ? y + 1 : y, 5, levelId: depth, nativeAi: "Bat");
        monster.BeginMovement(x, reserved ? y : y - 1);
        var door = new AuthoritativeWorldObject(3, 42, depth, x + 1, y,
            nativeObjectId: 42, missilePassable: false);
        var world = new DiabloWorldState(objects: [door], fallbackWidth: 112, fallbackHeight: 112);
        world.CombatTargets.Add(monster.EntityId, monster);
        var processor = new DiabloWorldCommandProcessor(world);
        Assert.True(world.IsWalkable(depth, x, y));
        Assert.DoesNotContain(world.Objects.Values, value => value.PositionX == x && value.PositionY == y);
        Assert.True(world.IsOccupied(depth, x, y, [hero], hero.EntityId));

        var move = new DiabloMoveIntent(1, 0);
        var rejected = processor.Execute(hero, move, 1, [hero]);
        Assert.Equal(DiabloRuleFailure.InvalidTarget, rejected.Failure);
        Assert.Equal((x - 1, y), (hero.PositionX, hero.PositionY));
        world.CombatTargets.Remove(monster.EntityId);
        Assert.True(processor.Execute(hero, move, 2, [hero]).Succeeded);
    }

    private static void Check(string name, Action run)
    {
        try {
            run();
        } catch (Exception error) {
            throw new InvalidOperationException($"Native approach case {name} failed.", error);
        }
    }

    private static Snapshot Scene(uint level, int x, int y) => new() {
        Players = { new PlayerSnapshot { EntityId = 1, LevelId = level, PositionX = x, PositionY = y, Life = 6400, LifeMaximum = 6400 } },
        LevelGeometry = { new LevelGeometrySnapshot { LevelId = level, Width = 112, Height = 112 } },
    };
}
