using System.Text.Json;
using Devilution.Engine;
using Devilution.Tests;
using Xunit;
using static Devilution.Diablo.Tests.CatacombsAiNativeOracle;

namespace Devilution.Diablo.Tests;

public sealed partial class NativeAiBoundaryCases
{
    [Fact]
    public void CavesDoorsCases()
        => NativeOracleCaseTable.Run([
            .. NativeOracleCaseTable.Rows(nameof(SearchOpensCavesDoorsAndUpdatesNativeCollisionBeforeAi), new int[] {
                74,
                75,
            }, row => SearchOpensCavesDoorsAndUpdatesNativeCollisionBeforeAi(row)),
            .. NativeOracleCaseTable.Rows(nameof(UnseenAiCallersMatchNativeAndDoNotGrantDoorOpeningToEveryFamily), new (int monster, bool opens)[] {
                (76, true),
                (60, true),
                (85, false),
                (37, true),
                (64, true),
                (45, false),
                (101, false),
                (47, false),
                (89, false),
            }, row => UnseenAiCallersMatchNativeAndDoNotGrantDoorOpeningToEveryFamily(row.monster, row.opens)),
            .. NativeOracleCaseTable.Rows(nameof(RepeatedChecksNeverCloseAnOpenOrOccupiedDoor), new bool[] {
                false,
                true,
            }, row => RepeatedChecksNeverCloseAnOpenOrOccupiedDoor(row)),
            .. NativeOracleCaseTable.Rows(nameof(SleepingAndHitRecoveryActorsDoNotCheckDoors), new bool[] {
                false,
                true,
            }, row => SleepingAndHitRecoveryActorsDoNotCheckDoors(row)),
            new(nameof(AuthoredActorsOnACavesLevelDoNotGainNativeDoorOpening), AuthoredActorsOnACavesLevelDoNotGainNativeDoorOpening),
            new(nameof(NativeSearchWaitsFourStandingUpdatesBeforeItsPathWalkAndRetainsTheCounter), NativeSearchWaitsFourStandingUpdatesBeforeItsPathWalkAndRetainsTheCounter),
            new(nameof(NativeSearchCounterWrapsAsAnEightBitCounterBeforeChoosingAPath), NativeSearchCounterWrapsAsAnEightBitCounterBeforeChoosingAPath),
            .. NativeOracleCaseTable.Rows(nameof(NativeCavesMovementCannotCutAcrossAClosedDoorCorner), new int[] {
                74,
                75,
            }, row => NativeCavesMovementCannotCutAcrossAClosedDoorCorner(row)),
        ]);

    private static void SearchOpensCavesDoorsAndUpdatesNativeCollisionBeforeAi(int type)
    {
        var run = Arena.Create(Row(76, type, 768));
        Assert.False(run.World.IsWalkable(9, 51, 50)); Assert.True(run.World.IsMissileBlocked(9, 51, 50));
        run.Processor.AdvanceTick(1, [run.Player]);
        var door = Assert.Single(Assert.Single(run.World.CaptureNativeCatacombsDoorStates()).Doors);
        Assert.Equal(AuthoritativeCatacombsDoorStatus.Open, door.Status); Assert.Equal(type == 74 ? 3 : 4, door.AnimationFrame);
        Assert.True(run.World.IsWalkable(9, 51, 50)); Assert.False(run.World.IsMissileBlocked(9, 51, 50));
        Assert.Equal(type == 74 ? 537 : 540, run.World.FindLevelGeometry(9)!.NativePieceLayer[50 * 112 + 51]);
    }

    private static void UnseenAiCallersMatchNativeAndDoNotGrantDoorOpeningToEveryFamily(int monster, bool opens)
    {
        var run = Arena.Create(Row(monster, 74, 512));
        run.Player.PositionX = run.Player.PositionY = 80;
        run.Processor.AdvanceTick(1, [run.Player]);
        Assert.Equal(opens ? AuthoritativeCatacombsDoorStatus.Open : AuthoritativeCatacombsDoorStatus.Closed,
            Assert.Single(Assert.Single(run.World.CaptureNativeCatacombsDoorStates()).Doors).Status);
    }

    private static void RepeatedChecksNeverCloseAnOpenOrOccupiedDoor(bool occupied)
    {
        var run = Arena.Create(Row(76, 75, 768));
        Assert.True(run.World.TryOperateNativeCatacombsDoor(700, []));
        var players = new List<AuthoritativePlayerState> { run.Player };
        if (occupied) {
            var blocker = DiabloPlayerTemplate.CreateDefault(0, 6400, 0, 9).CreatePlayer();
            blocker.EntityId = 2; blocker.PositionX = 51; blocker.PositionY = 50; players.Add(blocker);
            run.World.UpdateNativeCatacombsDoorOccupancy(players);
        }
        var before = Assert.Single(Assert.Single(run.World.CaptureNativeCatacombsDoorStates()).Doors);
        run.World.CombatTargets[EntityId].RestoreNativeAiVars(new(0, 0, false, 1, 0, 0) { PathCount = 5 });
        run.Processor.AdvanceTick(1, players);
        Assert.Equal(before, Assert.Single(Assert.Single(run.World.CaptureNativeCatacombsDoorStates()).Doors));
    }

    private static void SleepingAndHitRecoveryActorsDoNotCheckDoors(bool hitRecovery)
    {
        var run = Arena.Create(Row(76, 74, 768, active: hitRecovery ? 255 : 0));
        if (hitRecovery) run.World.CombatTargets[EntityId].RestoreNativeMeleeCursor(new(0, 0) { HitRecovery = true });
        run.Processor.AdvanceTick(1, [run.Player]);
        Assert.Equal(AuthoritativeCatacombsDoorStatus.Closed,
            Assert.Single(Assert.Single(run.World.CaptureNativeCatacombsDoorStates()).Doors).Status);
    }

    private static void AuthoredActorsOnACavesLevelDoNotGainNativeDoorOpening()
    {
        var run = Arena.Create(Row(76, 74, 768));
        var authored = new AuthoritativeCombatTarget(EntityId, 50, 50, 100, levelId: 9, nativeAi: "Storm");
        var plan = typeof(DiabloCombatCommandProcessor).GetMethod("NativeCavesAiPlanPath",
            System.Reflection.BindingFlags.Instance | System.Reflection.BindingFlags.NonPublic)!;
        Assert.Equal(false, plan.Invoke(run.Processor, [authored, run.Player, new[] { run.Player }]));
        Assert.Null(authored.NativeAiVars);
        Assert.Equal(AuthoritativeCatacombsDoorStatus.Closed,
            Assert.Single(Assert.Single(run.World.CaptureNativeCatacombsDoorStates()).Doors).Status);
    }

    private static void NativeSearchWaitsFourStandingUpdatesBeforeItsPathWalkAndRetainsTheCounter()
    {
        var row = System.Text.Json.Nodes.JsonNode.Parse(Row(76, 74, 768).GetRawText())!;
        row["wallX"] = 52;
        var run = Arena.Create(JsonSerializer.SerializeToElement(row));
        var monster = run.World.CombatTargets[EntityId];
        var plan = typeof(DiabloCombatCommandProcessor).GetMethod("NativeCavesAiPlanPath",
            System.Reflection.BindingFlags.Instance | System.Reflection.BindingFlags.NonPublic)!;
        for (var count = 1; count <= 4; count++) {
            Assert.Equal(false, plan.Invoke(run.Processor, [monster, run.Player, new[] { run.Player }]));
            Assert.Equal(count, monster.NativeAiVars!.PathCount); Assert.Equal(2588U, run.Random.State);
        }
        Assert.Equal(true, plan.Invoke(run.Processor, [monster, run.Player, new[] { run.Player }]));
        Assert.Equal(5, monster.NativeAiVars!.PathCount); Assert.True(monster.IsMoving);
    }

    private static void NativeSearchCounterWrapsAsAnEightBitCounterBeforeChoosingAPath()
    {
        var row = System.Text.Json.Nodes.JsonNode.Parse(Row(76, 74, 768).GetRawText())!;
        row["wallX"] = 52;
        var run = Arena.Create(JsonSerializer.SerializeToElement(row));
        var monster = run.World.CombatTargets[EntityId];
        var vars = new AuthoritativeNativeAiVars(0, 0, false, 1, 0, 0);
        Assert.Throws<InvalidDataException>(() => monster.RestoreNativeAiVars(vars with { PathCount = -1 }));
        Assert.Throws<InvalidDataException>(() => monster.RestoreNativeAiVars(vars with { PathCount = 256 }));
        monster.RestoreNativeAiVars(vars with { PathCount = 255 });
        var plan = typeof(DiabloCombatCommandProcessor).GetMethod("NativeCavesAiPlanPath",
            System.Reflection.BindingFlags.Instance | System.Reflection.BindingFlags.NonPublic)!;
        Assert.Equal(false, plan.Invoke(run.Processor, [monster, run.Player, new[] { run.Player }]));
        Assert.Equal(0, monster.NativeAiVars!.PathCount);
        Assert.False(monster.IsMoving); Assert.Equal(2588U, run.Random.State);
    }

    private static void NativeCavesMovementCannotCutAcrossAClosedDoorCorner(int type)
    {
        var run = Arena.Create(Row(76, type, 768));
        var step = typeof(DiabloCombatCommandProcessor).GetMethod("FindStepInDirection",
            System.Reflection.BindingFlags.Instance | System.Reflection.BindingFlags.NonPublic)!;
        var monster = run.World.CombatTargets[EntityId];
        Assert.Null(step.Invoke(run.Processor, [monster, 6, new[] { run.Player }]));
        Assert.True(run.World.TryOperateNativeCatacombsDoor(700, []));
        Assert.NotNull(step.Invoke(run.Processor, [monster, 6, new[] { run.Player }]));
    }

    /** Public animation dimensions and deliberately simple combat values; the native corpus supplies the full native stats. */
    internal static JsonElement Row(int type, int door, uint flags, int active = 255)
    {
        var lines = File.ReadAllLines(Path.Combine(CavesMetadataTestFixture.RepositoryRoot(), "assets/txtdata/monsters/monstdat.tsv"));
        var columns = lines[0].Split('\t'); var fields = lines[type + 1].Split('\t');
        string Field(string name) => fields[Array.IndexOf(columns, name)];
        var ai = Enumerable.Range(0, 40).First(id => AuthoritativeCathedralMonsterRuntimeAdapter.GetNativeAi(id) == Field("ai"));
        var frames = Field("frames[6]").Split(',').Select(int.Parse).ToArray();
        var rates = Field("rate[6]").Split(',').Select(int.Parse).ToArray();
        return JsonSerializer.SerializeToElement(new {
            depth = 9, nativeType = type, initialRandom = 2588U, initialPlayerLife = 128000, playerArmor = 0,
            initialPlayer = new { tile = new { x = 60, y = 50 } },
            initialActor = new AuthoritativeCathedralPopulationMonsterState {
                Type = type, Ai = ai, Goal = 1, UniqueType = 255, Leader = 255,
                Tile = new(50, 50), Future = new(50, 50), Old = new(50, 50), Last = new(60, 50),
                HitPoints = 6400, MaxHitPoints = 6400, Direction = 7, Flags = flags, ActiveForTicks = active,
                AnimNumberOfFrames = frames[0], AnimTicksPerFrame = rates[0],
            },
            initialDoors = new[] { new AuthoritativeCathedralPopulationObjectState {
                Type = door, Position = new(51, 50), DoorFlag = true, AnimFrame = door == 74 ? 1U : 2U, SelectionRegion = 3,
                AnimDelay = 1000, AnimWidth = 64,
            } },
            monsterData = new { name = Field("name"), level = 10, toHit = 30, animFrameNum = 2, toHitSpecial = 30,
                animFrameNumSpecial = 2, monsterClass = 1, selectionRegion = 3, treasure = 0, exp = 1, resistanceHell = 0,
                ai, intelligence = 0, abilityFlags = flags, minDamage = 2, maxDamage = 2, minDamageSpecial = 2,
                maxDamageSpecial = 2, armorClass = 0, resistance = 0, hasSpecial = Field("hasSpecial") == "true", width = int.Parse(Field("width")), frames, rates },
        });
    }
}
