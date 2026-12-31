using Devilution.Engine;
using Devilution.Tests;
using Xunit;

namespace Devilution.Diablo.Tests;

/** monsters.cpp Monster::updateRelations runs at the moment of death, before any follower's next turn. */
public sealed class MonsterPackDeathTests
{
    private const AuthoritativeMonsterLeaderRelation Leashed = AuthoritativeMonsterLeaderRelation.Leashed;
    private const AuthoritativeMonsterLeaderRelation Separated = AuthoritativeMonsterLeaderRelation.Separated;
    private const AuthoritativeMonsterLeaderRelation None = AuthoritativeMonsterLeaderRelation.None;

    /** Kills the fixture monster after the test has wired its pack. */
    private static void Kill(Action<AuthoritativeCombatTarget, AuthoritativeCombatTarget, AuthoritativeCombatTarget> wire,
        uint? replayVersion = null)
    {
        var f = new NativeMonsterAnimationFixture(11, nativeType: 85);
        var victim = f.Target;
        victim.ArmorClass = 0;
        f.Player.Attributes = new(new(30, 30), new(10, 10), new(20, 20), new(25, 25));
        f.Player.Equipment.Add(new(4, 1, AuthoritativeItemState.Empty with {
            ItemType = 1, ItemClass = 1, MinDamage = 10, MaxDamage = 10, StatFlag = true,
        }));
        AuthoritativeCombatTarget Other(uint id)
        {
            var other = new AuthoritativeCombatTarget(id, victim.PositionX + 5, victim.PositionY + (int)(id - victim.EntityId), 10,
                levelId: victim.LevelId, monsterId: victim.NativeInitialization!.Binding.ContentMonsterId);
            var native = victim.NativeInitialization!;
            other.RestoreNativeInitialization(native with { Binding = native.Binding with { EntityId = id } }, 17, 29);
            f.Simulation.WorldState.CombatTargets.Add(id, other);
            return other;
        }
        var first = Other(victim.EntityId + 1);
        var second = Other(victim.EntityId + 2);
        wire(victim, first, second);
        victim.ApplyDamageQ6(victim.HitPointsQ6 - 64);
        var processor = new DiabloCombatCommandProcessor(f.Simulation.WorldState, f.NativeWorld.Spells,
            AuthoritativeCombatRules.LoadTsv("combat.tsv", CatacombsAiNativeOracle.ReadShipped("combat.tsv"), 0),
            new DeterministicLegacyRandom(0), playerClasses: f.NativeWorld.Classes) { SoundRandomReplayVersion = replayVersion };
        Assert.True(processor.Execute(f.Player, new DiabloAttackIntent(victim.EntityId), 2, [f.Player]).Succeeded);
        Assert.Equal(0, victim.HitPointsQ6);
    }

    [Fact]
    public void ADeadLeaderReleasesEveryFollowerAtOnce()
    {
        AuthoritativeCombatTarget[] followers = [];
        Kill((leader, first, second) => {
            leader.RestoreGroupUnity(0, None, 1);
            first.RestoreGroupUnity(leader.EntityId, Leashed, 0);
            second.RestoreGroupUnity(leader.EntityId, Separated, 0);
            followers = [first, second];
        });
        Assert.All(followers, follower => Assert.Equal((0u, None), (follower.LeaderEntityId, follower.LeaderRelation)));
    }

    [Theory]
    [InlineData(Leashed, 1)]
    [InlineData(Separated, 2)]
    public void ADeadFollowerLeavesItsLeadersCountSoTheLeaderCanStillWalk(AuthoritativeMonsterLeaderRelation relation, int expected)
    {
        AuthoritativeCombatTarget? leader = null, survivor = null;
        Kill((victim, first, second) => {
            first.RestoreGroupUnity(0, None, 2);
            victim.RestoreGroupUnity(first.EntityId, relation, 0);
            second.RestoreGroupUnity(first.EntityId, Leashed, 0);
            (leader, survivor) = (first, second);
        });
        Assert.Equal(expected, leader!.PackSize);
        Assert.Equal((leader.EntityId, Leashed), (survivor!.LeaderEntityId, survivor.LeaderRelation));
        Assert.Equal(expected == 1, AuthoritativeMonsterGroupUnity.CanLeaderMove(leader,
            new Dictionary<uint, AuthoritativeCombatTarget> { [leader.EntityId] = leader, [survivor.EntityId] = survivor }));
    }

    [Fact]
    public void OlderCommandLogsKeepTheirRecordedPacks()
    {
        AuthoritativeCombatTarget? follower = null;
        Kill((leader, first, _) => {
            leader.RestoreGroupUnity(0, None, 1);
            first.RestoreGroupUnity(leader.EntityId, Leashed, 0);
            follower = first;
        }, replayVersion: 12);
        Assert.Equal(Leashed, follower!.LeaderRelation);
    }
}
