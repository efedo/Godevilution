using Devilution.Engine;
using Devilution.Tests;
using Xunit;

namespace Devilution.Diablo.Tests;

public sealed partial class NativeAiBoundaryCases
{
    [Fact]
    public void BatFacingCases()
        => NativeOracleCaseTable.Run([
            new(nameof(OngoingGloomChargeKeepsItsFacingUntilBatAiResumes), OngoingGloomChargeKeepsItsFacingUntilBatAiResumes),
            new(nameof(UnseenBlinkFacesTheLastObservedTileInsteadOfFollowingAHiddenPlayer), UnseenBlinkFacesTheLastObservedTileInsteadOfFollowingAHiddenPlayer),
            new(nameof(AuthoredPetrifiedActorsRetainTheirPreviousFrozenState), AuthoredPetrifiedActorsRetainTheirPreviousFrozenState),
            .. NativeOracleCaseTable.Rows(nameof(PetrifiedBatRemembersVisibleMovesAndKeepsTheLastTileAfterSightIsLost), new int[] {
                0,
                255,
            }, row => PetrifiedBatRemembersVisibleMovesAndKeepsTheLastTileAfterSightIsLost(row)),
            new(nameof(BatRemembersTheMostRecentlyVisibleEnemyDuringItsWalk), BatRemembersTheMostRecentlyVisibleEnemyDuringItsWalk),
            .. NativeOracleCaseTable.Rows(nameof(IdleBlinkFacesItsEnemyEveryUpdateWithoutExtraRandomDraws), new (int x, int y, int direction)[] {
                (44, 44, 0),
                (40, 44, 1),
                (36, 44, 2),
                (36, 40, 3),
                (36, 36, 4),
                (40, 36, 5),
                (44, 36, 6),
                (44, 40, 7),
            }, row => IdleBlinkFacesItsEnemyEveryUpdateWithoutExtraRandomDraws(row.x, row.y, row.direction)),
        ]);

    private static void OngoingGloomChargeKeepsItsFacingUntilBatAiResumes()
    {
        var f = new NativeMonsterAnimationFixture(nativeType: 40);
        f.Player.PositionX = 44; f.Player.PositionY = 40; f.Target.RestoreDirection(3);
        var missile = new AuthoritativeMonsterMissileDefinition("Bat", "Rhino", AuthoritativeProjectileBehavior.BatCharge, MonsterId: 999);
        var random = new DeterministicLegacyRandom(2588);
        var processor = new DiabloCombatCommandProcessor(f.Simulation.WorldState, f.NativeWorld.Spells, new(10, 1, 100), random,
            monsterMissiles: new AuthoritativeMonsterMissileCatalog([missile]));
        f.Simulation.WorldState.Projectiles.Add(1000, new(1000, f.Target.EntityId, f.Player.EntityId, 1, 5,
            40, 40, 44, 40, 0, AuthoritativeDamageType.Physical, 0, 20) { Behavior = AuthoritativeProjectileBehavior.BatCharge });
        var method = typeof(DiabloCombatCommandProcessor).GetMethod("TryAdvanceMappedChargeAi",
            System.Reflection.BindingFlags.Instance | System.Reflection.BindingFlags.NonPublic)!;
        Assert.Equal(true, method.Invoke(processor, [f.Target, f.Player, new[] { f.Player }, 1UL, 4]));
        Assert.Equal(3, f.Target.Direction); Assert.Equal(2588U, random.State);
    }

    private static void UnseenBlinkFacesTheLastObservedTileInsteadOfFollowingAHiddenPlayer()
    {
        var f = new NativeMonsterAnimationFixture(nativeType: 39, nativeVision: true);
        f.Player.PositionX = 44; f.Player.PositionY = 40; f.Target.RestoreBatMovementState(1, 0);
        f.Simulation.AdvanceTick(1, [f.Player]);
        Assert.Equal(new AuthoritativeCathedralPopulationPoint(44, 40), f.Target.NativeAiVars!.LastSeenEnemy);
        f.Player.PositionX = 80; f.Player.PositionY = 80;
        for (ulong tick = 2; tick <= 10; tick++) {
            f.Simulation.AdvanceTick(tick, [f.Player]);
            Assert.True(f.Target.ActiveForTicks < 255); Assert.Equal(7, f.Target.Direction);
            Assert.False(f.Target.IsMoving);
        }
    }

    private static void AuthoredPetrifiedActorsRetainTheirPreviousFrozenState()
    {
        var target = new AuthoritativeCombatTarget(501, 5, 5, 10, levelId: 5, nativeAi: "Bat", petrified: true, activeForTicks: 20);
        var geometry = new AuthoritativeWorld(); geometry.AddLevel(new AuthoritativeLevel(5, 112, 112));
        var world = new DiabloWorldState(world: geometry, combatTargets: [target]);
        var player = DiabloPlayerTemplate.CreateDefault(0, 6400, 0, 5).CreatePlayer();
        player.EntityId = 1; player.PositionX = 9; player.PositionY = 5;
        var before = target.CaptureCohortState(); var random = new DeterministicLegacyRandom(2588);
        new DiabloCombatCommandProcessor(world, new AuthoritativeSpellCatalog([new AuthoritativeSpellDefinition(1, 1, 1, 0, 0, 0)]), new(10, 1, 100), random).AdvanceTick(1, [player]);
        Assert.Equal(before, target.CaptureCohortState()); Assert.Equal(2588U, random.State);
    }

    private static void PetrifiedBatRemembersVisibleMovesAndKeepsTheLastTileAfterSightIsLost(int initialActivity)
    {
        var f = new NativeMonsterAnimationFixture(nativeType: 39, nativeVision: true);
        f.Target.RestoreBatMovementState(1, 0); f.Target.RestoreDirection(7);
        f.Target.RestoreNativeAiVars(new(0, 0, false, 1, 0, 0) { LastSeenEnemy = new(44, 40) });
        f.Target.RestoreActiveForTicks(initialActivity); f.Target.IsPetrified = true;
        var random = f.Capture(0).RandomState;
        foreach (var (tick, y) in new[] { (1UL, 44), (2UL, 45) }) {
            f.Player.PositionX = 40; f.Player.PositionY = y;
            f.Simulation.AdvanceTick(tick, [f.Player]);
            Assert.Equal(new AuthoritativeCathedralPopulationPoint(40, y), f.Target.NativeAiVars!.LastSeenEnemy);
            Assert.Equal(255, f.Target.ActiveForTicks);
            Assert.Equal((40, 40, 7), (f.Target.PositionX, f.Target.PositionY, f.Target.Direction));
            Assert.False(f.Target.IsMoving); Assert.Null(f.Target.NativeMeleeCursor);
            Assert.Equal(random, f.Capture(tick).RandomState);
        }
        f.Player.PositionX = 80; f.Player.PositionY = 80;
        f.Simulation.AdvanceTick(3, [f.Player]);
        Assert.Equal(new AuthoritativeCathedralPopulationPoint(40, 45), f.Target.NativeAiVars!.LastSeenEnemy);
        Assert.Equal(254, f.Target.ActiveForTicks); Assert.Equal(random, f.Capture(3).RandomState);
        f.Target.IsPetrified = false; f.Simulation.AdvanceTick(4, [f.Player]);
        Assert.Equal(1, f.Target.Direction); // SouthWest toward (40,45), not the old (44,40) or hidden (80,80).
        Assert.Equal(new AuthoritativeCathedralPopulationPoint(40, 45), f.Target.NativeAiVars!.LastSeenEnemy);
        Assert.Equal(253, f.Target.ActiveForTicks); Assert.False(f.Target.IsMoving);
    }

    private static void BatRemembersTheMostRecentlyVisibleEnemyDuringItsWalk()
    {
        var f = new NativeMonsterAnimationFixture(nativeType: 39, nativeVision: true);
        f.Player.PositionX = 44; f.Player.PositionY = 40; f.Target.RestoreBatMovementState(1, 0);
        f.Simulation.AdvanceTick(1, [f.Player]);
        f.Target.BeginMovement(41, 40); f.Target.RestoreNativeWalkCursor(new(-1, 0)); f.Player.PositionX = 44; f.Player.PositionY = 42;
        f.Simulation.AdvanceTick(2, [f.Player]); Assert.True(f.Target.IsMoving);
        Assert.Equal(new AuthoritativeCathedralPopulationPoint(44, 42), f.Target.NativeAiVars!.LastSeenEnemy);
        f.Player.PositionX = 80; f.Player.PositionY = 80;
        f.Simulation.AdvanceTick(3, [f.Player]);
        Assert.Equal(new AuthoritativeCathedralPopulationPoint(44, 42), f.Target.NativeAiVars!.LastSeenEnemy);
        Assert.Throws<InvalidDataException>(() => f.Target.RestoreNativeAiVars(f.Target.NativeAiVars with { LastSeenEnemy = new(-1, 40) }));
    }

    private static void IdleBlinkFacesItsEnemyEveryUpdateWithoutExtraRandomDraws(int x, int y, int direction)
    {
        var f = new NativeMonsterAnimationFixture(nativeType: 39, nativeVision: true);
        f.Player.PositionX = x; f.Player.PositionY = y;
        f.Target.RestoreDirection((direction + 4) % 8); f.Target.RestoreBatMovementState(1, 0);
        var random = new DeterministicLegacyRandom(2588); var expected = new DeterministicLegacyRandom(2588);
        var processor = new DiabloCombatCommandProcessor(f.Simulation.WorldState, f.NativeWorld.Spells,
            new(10, 1, 100), random);
        for (ulong tick = 1; tick <= 10; tick++) {
            expected.GenerateRnd(100);
            processor.AdvanceTick(tick, [f.Player]);
            Assert.Equal((40, 40), (f.Target.PositionX, f.Target.PositionY)); Assert.False(f.Target.IsMoving);
            Assert.Equal(direction, f.Target.Direction); Assert.Equal(expected.State, random.State);
        }
    }
}
