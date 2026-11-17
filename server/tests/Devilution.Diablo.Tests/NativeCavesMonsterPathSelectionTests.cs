using System.Reflection;
using Devilution.Engine;
using Xunit;
using static Devilution.Diablo.Tests.CatacombsAiNativeOracle;

namespace Devilution.Diablo.Tests;

public sealed class NativeCavesMonsterPathSelectionTests
{
    [Theory]
    [InlineData(0, 8, false, true)] [InlineData(0, 0, true, true)]
    [InlineData(0, 0, false, false)] [InlineData(1, 0, false, true)]
    public void ActorMarkersRetainDyingAndPetrifiedMonstersUntilConversion(int lifeQ6, int deathTicks, bool petrified, bool occupied)
    {
        var run = Create();
        var other = new AuthoritativeCombatTarget(502, 51, 49, 10, levelId: 9, deathAnimationTicks: 8, petrified: petrified);
        other.RestoreHitPointsQ6(lifeQ6, 640); other.RestoreDeathAnimation(deathTicks);
        run.World.CombatTargets.Add(other.EntityId, other);
        Assert.Equal(occupied, run.World.HasNativeActorMarker(9, 51, 49, []));
    }

    [Theory] [InlineData(false)] [InlineData(true)]
    public void DeadPlayersDoNotLeaveCurrentOrFutureTileMarkers(bool moving)
    {
        var run = Create(); var player = DiabloPlayerTemplate.CreateDefault(0, 6400, 0, 9).CreatePlayer();
        player.EntityId = 2; player.PositionX = 51; player.PositionY = 49;
        if (moving) player.CurrentAction = new(DiabloPlayerActionKind.Move, 0, 1, 1, 2) { DirectionX = 1 };
        Assert.True(run.World.HasNativeActorMarker(9, 51, 49, [player]));
        if (moving) Assert.True(run.World.HasNativeActorMarker(9, 52, 49, [player]));
        player.Life = 0;
        Assert.False(run.World.HasNativeActorMarker(9, 51, 49, [player]));
        Assert.False(run.World.HasNativeActorMarker(9, 52, 49, [player]));
    }

    [Fact]
    public void SearchingMinionChoosesASidewaysStepBeforeTheGroupPassInsteadOfCancellingAnOutwardStep()
    {
        var run = Create(); var target = run.World.CombatTargets[EntityId];
        var leader = new AuthoritativeCombatTarget(502, 47, 50, 10, levelId: 9, packSize: 1);
        run.World.CombatTargets.Add(leader.EntityId, leader);
        target.RestoreGroupUnity(leader.EntityId, AuthoritativeMonsterLeaderRelation.Leashed, 0);
        Assert.Null(Step(run, 7)); Assert.NotNull(Step(run, 5));
        var walk = typeof(DiabloCombatCommandProcessor).GetMethods(BindingFlags.Instance | BindingFlags.NonPublic)
            .Single(m => m.Name == "FindNativeRandomWalkStepFromRandom" && m.GetParameters()[1].ParameterType == typeof(int));
        var step = Assert.IsType<ValueTuple<int, int>>(walk.Invoke(run.Processor, [target, 7, new[] { run.Player }]));
        Assert.Equal(50, step.Item1); Assert.Equal(1, Math.Abs(step.Item2 - 50));
        var expected = new DeterministicLegacyRandom(2588); expected.FlipCoin(2); expected.FlipCoin(2);
        Assert.Equal(expected.State, run.Random.State);
    }

    [Fact]
    public void LeashMeasuresTheCandidateAgainstTheLeadersReservedFutureTile()
    {
        var run = Create(); var target = run.World.CombatTargets[EntityId];
        var leader = new AuthoritativeCombatTarget(502, 47, 50, 10, levelId: 9);
        run.World.CombatTargets.Add(leader.EntityId, leader);
        target.RestoreGroupUnity(leader.EntityId, AuthoritativeMonsterLeaderRelation.Leashed, 0);
        Assert.Null(Step(run, 7)); leader.BeginMovement(48, 50); Assert.NotNull(Step(run, 7));
    }

    [Fact]
    public void LeaderChecksEveryLeashedMembersMarkerBeforeChoosingAStep()
    {
        var run = Create(); var leader = run.World.CombatTargets[EntityId]; leader.RestoreGroupUnity(0, AuthoritativeMonsterLeaderRelation.None, 1);
        var member = new AuthoritativeCombatTarget(502, 47, 50, 10, levelId: 9,
            leaderEntityId: leader.EntityId, leaderRelation: AuthoritativeMonsterLeaderRelation.Leashed);
        run.World.CombatTargets.Add(member.EntityId, member);
        Assert.Null(Step(run, 7)); Assert.NotNull(Step(run, 5));
        member.ApplyKnockback(48, 50); Assert.NotNull(Step(run, 7));
    }

    [Fact]
    public void IgnoringDoorSolidityDoesNotIgnoreOtherSolidObjects()
    {
        var run = Create();
        var barrel = new AuthoritativeWorldObject(800, 1, 9, 52, 49, nativeObjectId: 57);
        run.World.Objects.Add(barrel.EntityId, barrel);
        Assert.False(run.World.IsNativeMonsterTileWalkable(9, 52, 49, ignoreDoors: true));
    }

    private static Arena Create()
    {
        var run = Arena.Create(NativeCavesMonsterDoorTests.Row(76, 74, 768));
        Assert.True(run.World.TryOperateNativeCatacombsDoor(700, [])); return run;
    }

    private static object? Step(Arena run, int direction) => typeof(DiabloCombatCommandProcessor)
        .GetMethod("FindStepInDirection", BindingFlags.Instance | BindingFlags.NonPublic)!
        .Invoke(run.Processor, [run.World.CombatTargets[EntityId], direction, new[] { run.Player }]);
}
