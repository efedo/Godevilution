using Devilution.Engine;
using Devilution.Tests;
using Xunit;

namespace Devilution.Diablo.Tests;

public sealed class NativeBatFacingTests
{
    [Fact]
    public void OngoingGloomChargeKeepsItsFacingUntilBatAiResumes()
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

    [Fact]
    public void UnseenBlinkFacesTheLastObservedTileInsteadOfFollowingAHiddenPlayer()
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

    [Fact]
    public void BatRemembersTheMostRecentlyVisibleEnemyDuringItsWalk()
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

    [Theory]
    [InlineData(44, 44, 0)] [InlineData(40, 44, 1)] [InlineData(36, 44, 2)] [InlineData(36, 40, 3)]
    [InlineData(36, 36, 4)] [InlineData(40, 36, 5)] [InlineData(44, 36, 6)] [InlineData(44, 40, 7)]
    public void IdleBlinkFacesItsEnemyEveryUpdateWithoutExtraRandomDraws(int x, int y, int direction)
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
