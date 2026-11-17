using Devilution.Tests;
using Xunit;

namespace Devilution.Diablo.Tests;

public sealed class NativeMonsterPackEnemyMemoryTests
{
    [Theory] [InlineData(true)] [InlineData(false)]
    public void PackActivationCopiesTheActivatingCurrentTileOnlyWhenActivityIsTransferred(bool follower)
    {
        var initialization = new NativeMonsterAnimationFixture(nativeType: 0).Target.NativeInitialization!;
        AuthoritativeCombatTarget Actor(uint id, int x, int y, int active, uint leader = 0)
        {
            var actor = new AuthoritativeCombatTarget(id, x, y, 100, levelId: 5, monsterId: 999, nativeAi: "Zombie",
                activeForTicks: active, packSize: leader == 0 ? 1 : 0, leaderEntityId: leader,
                leaderRelation: leader == 0 ? AuthoritativeMonsterLeaderRelation.None : AuthoritativeMonsterLeaderRelation.Leashed);
            actor.RestoreNativeInitialization(initialization with { Binding = initialization.Binding with { EntityId = id } }, 17, 29);
            actor.RestoreNativeAiVars(new(0, 0, false, 1, 0, 0) { LastSeenEnemy = new(90, 90) });
            return actor;
        }
        var leader = Actor(100, 40, 40, follower ? 20 : 5);
        var member = Actor(101, 40, 42, follower ? 5 : 20, leader.EntityId);
        var source = follower ? leader : member; var recipient = follower ? member : leader;
        source.BeginMovement(source.PositionX + 1, source.PositionY);
        var world = new DiabloWorldState(combatTargets: [leader, member]);
        void Apply()
        {
            if (follower) Assert.True(AuthoritativeMonsterGroupUnity.ApplyFollowTheLeader(member, world.CombatTargets));
            else Assert.True(AuthoritativeMonsterGroupUnity.Apply(member, world.CombatTargets, (_, _, _, _, _) => true));
        }
        Apply();
        Assert.Equal(19, recipient.ActiveForTicks);
        Assert.Equal(new AuthoritativeCathedralPopulationPoint(source.PositionX, source.PositionY), recipient.NativeAiVars!.LastSeenEnemy);
        recipient.RestoreNativeAiVars(recipient.NativeAiVars with { LastSeenEnemy = new(89, 89) });
        source.RestoreActiveForTicks(19);
        Apply();
        Assert.Equal(new AuthoritativeCathedralPopulationPoint(89, 89), recipient.NativeAiVars!.LastSeenEnemy);
    }
}
