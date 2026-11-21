using Devilution.Engine;
using Devilution.Tests;
using Xunit;

namespace Devilution.Diablo.Tests;

public sealed partial class NativeAiBoundaryCases
{
    [Fact]
    public void PackEnemyMemoryCases()
        => NativeOracleCaseTable.Run([
            .. NativeOracleCaseTable.Rows(nameof(UnseenFallenUsesMemoryNormallyAndTheLiveEnemyOnlyWhileRallied), new (bool rallied, int expectedY)[] {
                (false, 40),
                (true, 41),
            }, row => UnseenFallenUsesMemoryNormallyAndTheLiveEnemyOnlyWhileRallied(row.rallied, row.expectedY)),
            .. NativeOracleCaseTable.Rows(nameof(PackActivationCopiesTheActivatingCurrentTileOnlyWhenActivityIsTransferred), new bool[] {
                true,
                false,
            }, row => PackActivationCopiesTheActivatingCurrentTileOnlyWhenActivityIsTransferred(row)),
        ]);

    private static void UnseenFallenUsesMemoryNormallyAndTheLiveEnemyOnlyWhileRallied(bool rallied, int expectedY)
    {
        var f = new NativeMonsterAnimationFixture(5, nativeType: 7, nativeVision: true);
        f.Player.PositionX = 60; f.Player.PositionY = 60;
        f.Target.RestoreActiveForTicks(255);
        var remembered = new AuthoritativeCathedralPopulationPoint(41, 40);
        f.Target.RestoreNativeAiVars(new(0, 0, false, 1, 0, 0) { LastSeenEnemy = remembered });
        if (rallied) f.Target.StartFallenRally(105);
        var rules = AuthoritativeCombatRules.LoadTsv("combat.tsv", CatacombsAiNativeOracle.ReadShipped("combat.tsv"), 0);
        var processor = new DiabloCombatCommandProcessor(f.Simulation.WorldState, f.NativeWorld.Spells, rules,
            new DeterministicLegacyRandom(2588));
        processor.AdvanceTick(1, [f.Player]);
        Assert.True(f.Target.IsMoving);
        Assert.Equal((41, expectedY), (f.Target.FuturePositionX, f.Target.FuturePositionY));
        Assert.Equal(remembered, f.Target.NativeAiVars!.LastSeenEnemy);
        Assert.Equal(254, f.Target.ActiveForTicks);
    }

    private static void PackActivationCopiesTheActivatingCurrentTileOnlyWhenActivityIsTransferred(bool follower)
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
