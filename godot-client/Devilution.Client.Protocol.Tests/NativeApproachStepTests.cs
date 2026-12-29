using Devilution.Client.Acceptance;
using Devilution.Protocol.V1;
using Xunit;

namespace Devilution.Client.Protocol.Tests;

public sealed class NativeApproachStepTests
{
    private static PlayerSnapshot Hero(int x, int y, int life = 9370, uint level = 8)
        => new() { EntityId = 1, LevelId = level, PositionX = x, PositionY = y, Life = life, LifeMaximum = 11776, LightRadius = 10 };

    [Fact]
    public void AStepThatSettlesBesideItsPlanReplansInsteadOfFailing()
    {
        // qb8 Chamber of Bone: a step west from (45,45) settled at (44,44) while a potion raised life 9370->10873.
        var before = Hero(45, 45);
        var after = Hero(44, 44, life: 10873);
        var beforeShot = new Snapshot { Tick = 12830, Players = { before } };
        var afterShot = new Snapshot { Tick = 12835, Players = { after } };
        // The old checks: no visible hit, no knockback source and not the start tile, so the exact-cell Require threw.
        Assert.False(NativeObjectApproachPath.WasCombatInterruptedMove(beforeShot, afterShot, 44, 45));
        Assert.Equal(NativeApproachStepOutcome.Displaced, NativeApproachStep.Classify(before, after, 44, 45));
        Assert.False(NativeApproachStep.EndedOnStartTile(before, after)); // Replanned without spending the unwalked-step count.
    }

    [Fact]
    public void AnAcceptedStepThatNeverLeftItsStartTileKeepsTheUnwalkedStepCount()
    {
        // q-zc: an accepted move that never walks, with no visible combat, stays fatal after 8 retries.
        var before = Hero(45, 45);
        var after = Hero(45, 45);
        Assert.Equal(NativeApproachStepOutcome.Displaced, NativeApproachStep.Classify(before, after, 44, 45));
        Assert.True(NativeApproachStep.EndedOnStartTile(before, after));
        Assert.False(NativeApproachStep.EndedOnStartTile(before, Hero(45, 45, level: 9)));
        var failure = NativeObjectApproachPath.UnwalkedStepsExhausted(7, 37, 46, 45, 45, 44, 45, 12835, 8);
        Assert.IsNotType<NativeObjectApproachUnavailableException>(failure);
        Assert.Contains("never left its start tile (45,45) toward (44,45) after 8 retries", failure.Message);
    }

    [Theory]
    [InlineData(44, 45, 8, 9370, "Reached")]
    [InlineData(45, 46, 8, 9370, "Displaced")] // Pushed back past the start tile.
    [InlineData(43, 46, 8, 9370, "Displaced")] // Knocked one tile past the planned cell.
    [InlineData(41, 45, 8, 9370, "Fault")] // No step or hit moves three tiles.
    [InlineData(44, 45, 9, 9370, "Fault")] // A level change is never a walk.
    [InlineData(44, 45, 8, 0, "Fault")]
    public void StepOutcomesFollowNativeMovementLimits(int x, int y, uint level, int life, string expected)
        => Assert.Equal(expected, NativeApproachStep.Classify(Hero(45, 45), Hero(x, y, life, level), 44, 45).ToString());

    [Fact]
    public void EachNearbyChargerAllowsOneMorePushedTile()
    {
        // zc6 Chamber of Bone: a step west from (44,31) ended at (46,31) among Horned Demons.
        var before = Hero(44, 31);
        var after = Hero(46, 31);
        var shot = new Snapshot { Players = { after }, Monsters = {
            new MonsterSnapshot { EntityId = 1, LevelId = 8, Alive = true, NativeAi = "Rhino", PositionX = 45, PositionY = 31 },
            new MonsterSnapshot { EntityId = 2, LevelId = 8, Alive = false, NativeAi = "Rhino", PositionX = 45, PositionY = 32 },
            new MonsterSnapshot { EntityId = 3, LevelId = 8, Alive = true, NativeAi = "Rhino", PositionX = 60, PositionY = 31 },
            new MonsterSnapshot { EntityId = 4, LevelId = 8, Alive = true, NativeAi = "SkeletonMelee", PositionX = 46, PositionY = 32 } } };
        Assert.Equal(1, NativeApproachStep.ChargersNear(shot, after));
        Assert.Equal(NativeApproachStepOutcome.Displaced, NativeApproachStep.Classify(before, after, 43, 31, 1));
        Assert.Equal(NativeApproachStepOutcome.Fault, NativeApproachStep.Classify(before, after, 43, 31));
        Assert.Equal(NativeApproachStepOutcome.Fault, NativeApproachStep.Classify(before, Hero(47, 31), 43, 31, 1));
        for (var id = 5u; id < 10; id++)
            shot.Monsters.Add(new MonsterSnapshot { EntityId = id, LevelId = 8, Alive = true, NativeAi = "Rhino", PositionX = 46, PositionY = 30 });
        Assert.Equal(NativeApproachStep.ChargerLimit, NativeApproachStep.ChargersNear(shot, after));
    }

    [Theory]
    [InlineData(45, 45, 9370, false)] // An unhurt hero on the same tile: the host's refusal is a real fault.
    [InlineData(45, 45, 9400, false)]
    [InlineData(45, 45, 9000, true)]
    [InlineData(46, 45, 9370, true)]
    public void ARefusedObjectClickIsOnlyExcusedByAHit(int x, int y, int life, bool excused)
        => Assert.Equal(excused, NativeApproachStep.HitSinceClick(Hero(45, 45, 9370), Hero(x, y, life)));

    [Theory]
    [InlineData(CommandStatus.Rejected, CommandRejectReason.InvalidTarget, true)]
    [InlineData(CommandStatus.Rejected, CommandRejectReason.NotAllowed, true)]
    [InlineData(CommandStatus.Rejected, CommandRejectReason.TooLate, true)]
    [InlineData(CommandStatus.Rejected, CommandRejectReason.Malformed, false)]
    [InlineData(CommandStatus.Rejected, CommandRejectReason.InsufficientResources, false)]
    [InlineData(CommandStatus.Accepted, CommandRejectReason.Unspecified, false)]
    public void OnlyFloorRefusalsOfALivingHeroAreReplanned(CommandStatus status, CommandRejectReason reason, bool replan)
    {
        var receipt = new CommandResult { Status = status, RejectReason = reason };
        Assert.Equal(replan, NativeApproachStep.ReplannableRefusal(receipt, Hero(45, 45), Hero(45, 45)));
        Assert.False(NativeApproachStep.ReplannableRefusal(receipt, Hero(45, 45), Hero(45, 45, life: 0)));
        Assert.False(NativeApproachStep.ReplannableRefusal(receipt, Hero(45, 45), Hero(45, 45, level: 9)));
    }

    [Fact]
    public void TheBudgetEndsOnlyAfterARunOfAttemptsWithoutProgressAndNamesWhatHeldIt()
    {
        // qb8 Catacombs L7: a door approach spent 256 inputs with no log line and no cause.
        var budget = new NativeApproachBudget(stalledLimit: 3, totalLimit: 100);
        var monster = new MonsterSnapshot { EntityId = 151396472, LevelId = 7, Alive = true, PositionX = 43, PositionY = 68, HitPoints = 40 };
        var shot = new Snapshot { Tick = 14022, Players = { Hero(42, 68, level: 7) }, Monsters = { monster } };
        Assert.True(budget.Next(shot, 10)); // The baseline.
        Assert.True(budget.Next(shot, 10));
        Assert.True(budget.Next(shot, 12));
        Assert.True(budget.Next(shot, 9)); // A shorter route renews it.
        Assert.Equal(0, budget.Stalled);
        Assert.True(budget.Next(shot, 9));
        Assert.True(budget.Next(shot, 9));
        monster.Alive = false; // A kill renews it.
        Assert.True(budget.Next(shot, 9));
        Assert.Equal(0, budget.Stalled);
        var door = new ObjectSnapshot { EntityId = 77, LevelId = 7, NativeObjectId = 42, PositionX = 40, PositionY = 68 };
        shot.Objects.Add(door);
        Assert.True(budget.Next(shot, 9));
        door.MissilePassable = true; // An opened door renews it.
        Assert.True(budget.Next(shot, 9));
        Assert.Equal(0, budget.Stalled);
        monster.Alive = true;
        budget.Refused(14030, "InvalidTarget toward (43,68)");
        budget.Note(14031, "resolver at (42,68) path=sealed");
        Assert.True(budget.Next(shot, 9));
        Assert.True(budget.Next(shot, null));
        Assert.True(budget.Next(shot, 9));
        Assert.False(budget.Next(shot, 9));
        var report = budget.Describe(shot, new ObjectSnapshot { EntityId = 77, LevelId = 7, PositionX = 40, PositionY = 68 });
        Assert.Contains("4 in a row", report);
        Assert.Contains("best route 9", report);
        Assert.Contains("refusals 1", report);
        Assert.Contains("14030:InvalidTarget toward (43,68)", report);
        Assert.Contains("151396472:hp40@(43,68)", report);
    }

    [Fact]
    public void AWayRoundCountsDownItsOwnLengthButPacingBetweenRoutesStillStalls()
    {
        // zc7 Catacombs L7: every step of a long way round was walked, while the direct route stayed 11 tiles.
        var shot = new Snapshot { Players = { Hero(46, 70, level: 7) } };
        var budget = new NativeApproachBudget();
        for (var walk = 200; walk > 0; walk--) {
            Assert.True(budget.Next(shot, 11));
            budget.Walk(walk);
        }
        // A closer door shuts near the target: the longer way round restarts the count.
        for (var walk = 90; walk > 0; walk--) {
            Assert.True(budget.Next(shot, 11));
            budget.Walk(walk);
        }

        var pacing = new NativeApproachBudget();
        var attempts = 0;
        while (pacing.Next(shot, 11) && ++attempts < NativeApproachBudget.TotalLimit) pacing.Walk(attempts % 2 == 0 ? 30 : 60);
        Assert.InRange(attempts, NativeApproachBudget.StalledLimit, NativeApproachBudget.StalledLimit * 2);
        Assert.Contains("detours", pacing.Describe(shot, new ObjectSnapshot { EntityId = 77, LevelId = 7 }));
    }

    [Fact]
    public void TheBudgetKeepsAHardTotalAndRestartsItsBaselineOnANewFloor()
    {
        var budget = new NativeApproachBudget(stalledLimit: 100, totalLimit: 5);
        var length = 50;
        var shot = new Snapshot { Players = { Hero(1, 1, level: 7) } };
        for (var attempt = 0; attempt < 5; attempt++)
            Assert.True(budget.Next(shot, length--)); // Progress on every attempt.
        Assert.False(budget.Next(shot, length));

        var floors = new NativeApproachBudget(stalledLimit: 1, totalLimit: 100);
        var first = new Snapshot { Players = { Hero(1, 1, level: 7) } };
        Assert.True(floors.Next(first, 5));
        var second = new Snapshot { Players = { Hero(1, 1, level: 8) },
            Monsters = { new MonsterSnapshot { EntityId = 9, LevelId = 8, Alive = false } } };
        Assert.True(floors.Next(second, 30)); // Earlier deaths and a longer route on a new floor are a baseline.
        Assert.Equal(1, floors.Stalled);
        Assert.False(floors.Next(second, 30));
    }
}
