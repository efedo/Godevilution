using System.Reflection;
using Devilution.Engine;
using Devilution.Tests;
using Xunit;

namespace Devilution.Diablo.Tests;

public sealed class NativeMonsterShieldMissTests
{
    [Theory]
    [InlineData(true, true, DiabloPlayerCombatMode.Stand, DiabloGameMode.SinglePlayer, 2)]
    [InlineData(true, true, DiabloPlayerCombatMode.Attack, DiabloGameMode.SinglePlayer, 2)]
    [InlineData(true, true, DiabloPlayerCombatMode.GotHit, DiabloGameMode.SinglePlayer, 1)]
    [InlineData(true, false, DiabloPlayerCombatMode.Stand, DiabloGameMode.SinglePlayer, 1)]
    [InlineData(false, true, DiabloPlayerCombatMode.Stand, DiabloGameMode.SinglePlayer, 1)]
    [InlineData(true, true, DiabloPlayerCombatMode.Stand, DiabloGameMode.Multiplayer, 2)]
    [InlineData(true, true, DiabloPlayerCombatMode.Attack, DiabloGameMode.Multiplayer, 2)]
    [InlineData(true, true, DiabloPlayerCombatMode.GotHit, DiabloGameMode.Multiplayer, 1)]
    public void MissConsumesTheNativeBlockRollOnlyWhenEligible(
        bool native, bool shield, DiabloPlayerCombatMode mode, DiabloGameMode gameMode, int expectedDraws)
    {
        var fixture = new NativeMonsterAnimationFixture(5, nativeType: 83, combatStats: true);
        var target = native ? fixture.Target : new AuthoritativeCombatTarget(
            100, 40, 40, 100, levelId: 5, toHit: 80, minDamage: 14, maxDamage: 22);
        var player = fixture.Player;
        player.CombatMode = mode;
        if (shield) player.Equipment.Add(new(4, 42, AuthoritativeItemState.Empty with {
            StatFlag = true, ItemType = 5,
        }));
        var random = new DeterministicLegacyRandom(2588);
        var expected = new DeterministicLegacyRandom(2588);
        Assert.Equal(65, expected.RandomIntLessThan(100)); // A miss at native's 15% minimum.
        for (var draw = 1; draw < expectedDraws; ++draw) expected.RandomIntLessThan(100);
        var processor = new DiabloCombatCommandProcessor(new DiabloWorldState(combatTargets: [target]),
            fixture.NativeWorld.Spells, new(10, 1, 100), random, gameMode: gameMode);
        var events = new List<DiabloDirectedGameplayEvent>();
        var life = player.Life;

        typeof(DiabloCombatCommandProcessor).GetMethod("ResolveMonsterMeleeEffect",
            BindingFlags.NonPublic | BindingFlags.Instance)!.Invoke(processor,
                [target, player, new[] { player }, 1UL, events, 1000, 0U, false, null, 0, false]);

        Assert.Equal(expected.State, random.State);
        Assert.Equal(life, player.Life);
        Assert.Equal(mode, player.CombatMode);
        Assert.Empty(events);
    }
}
