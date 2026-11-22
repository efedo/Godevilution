using System.Reflection;
using Devilution.Engine;
using Devilution.Tests;
using Xunit;

namespace Devilution.Diablo.Tests;

public sealed partial class NativeCombatBoundaryCases
{
    [Fact]
    public void ShieldMissCases()
        => NativeOracleCaseTable.Run([
            .. NativeOracleCaseTable.Rows(nameof(MissConsumesTheNativeBlockRollOnlyWhenEligible),
                new (bool native, bool shield, DiabloPlayerCombatMode mode, DiabloGameMode gameMode, int expectedDraws, uint level, uint? replayVersion)[] {
                (true, true, DiabloPlayerCombatMode.Stand, DiabloGameMode.SinglePlayer, 2, 5U, null),
                (true, true, DiabloPlayerCombatMode.Attack, DiabloGameMode.SinglePlayer, 2, 5U, null),
                (true, true, DiabloPlayerCombatMode.GotHit, DiabloGameMode.SinglePlayer, 1, 5U, null),
                (true, false, DiabloPlayerCombatMode.Stand, DiabloGameMode.SinglePlayer, 1, 5U, null),
                (false, true, DiabloPlayerCombatMode.Stand, DiabloGameMode.SinglePlayer, 2, 5U, null),
                // Command-log v6 exits before the shield roll on an authored miss. V7 follows MonsterAttackPlayer.
                (false, true, DiabloPlayerCombatMode.Stand, DiabloGameMode.SinglePlayer, 1, 5U, 6U),
                (false, true, DiabloPlayerCombatMode.Stand, DiabloGameMode.SinglePlayer, 2, 5U, 7U),
                (false, true, DiabloPlayerCombatMode.Stand, DiabloGameMode.SinglePlayer, 2, 5U, 8U),
                (true, true, DiabloPlayerCombatMode.Stand, DiabloGameMode.Multiplayer, 2, 5U, null),
                (true, true, DiabloPlayerCombatMode.Attack, DiabloGameMode.Multiplayer, 2, 5U, null),
                (true, true, DiabloPlayerCombatMode.GotHit, DiabloGameMode.Multiplayer, 1, 5U, null),
                (true, true, DiabloPlayerCombatMode.Stand, DiabloGameMode.SinglePlayer, 2, 13U, null),
                (true, true, DiabloPlayerCombatMode.Stand, DiabloGameMode.SinglePlayer, 2, 14U, null),
                (true, true, DiabloPlayerCombatMode.Attack, DiabloGameMode.SinglePlayer, 2, 15U, null),
                (true, true, DiabloPlayerCombatMode.Attack, DiabloGameMode.SinglePlayer, 2, 16U, null),
                (true, true, DiabloPlayerCombatMode.Stand, DiabloGameMode.Multiplayer, 2, 16U, null),
            }, row => MissConsumesTheNativeBlockRollOnlyWhenEligible(row.native, row.shield, row.mode, row.gameMode,
                row.expectedDraws, row.level, row.replayVersion)),
        ]);

    private static void MissConsumesTheNativeBlockRollOnlyWhenEligible(
        bool native, bool shield, DiabloPlayerCombatMode mode, DiabloGameMode gameMode, int expectedDraws, uint level, uint? replayVersion)
    {
        var fixture = new NativeMonsterAnimationFixture(5, nativeType: 83, combatStats: true);
        var target = native ? fixture.Target : new AuthoritativeCombatTarget(
            100, 40, 40, 100, levelId: 5, toHit: 80, minDamage: 14, maxDamage: 22);
        var player = fixture.Player;
        if (level != 5) {
            var initialization = fixture.Target.NativeInitialization!;
            target = new AuthoritativeCombatTarget(initialization.Binding.EntityId, 40, 40, 100,
                levelId: level, monsterId: initialization.Binding.ContentMonsterId, nativeAi: "Gargoyle", toHit: 80);
            target.RestoreNativeInitialization(initialization with {
                CatacombsDepth = (int)level, Binding = initialization.Binding with { LevelId = level },
            }, 17, 29);
            player.LevelId = level;
        }
        player.CombatMode = mode;
        if (shield) player.Equipment.Add(new(4, 42, AuthoritativeItemState.Empty with {
            StatFlag = true, ItemType = 5,
        }));
        var random = new DeterministicLegacyRandom(2588);
        var expected = new DeterministicLegacyRandom(2588);
        Assert.Equal(65, expected.RandomIntLessThan(100)); // A miss at native's 15% minimum.
        for (var draw = 1; draw < expectedDraws; ++draw) expected.RandomIntLessThan(100);
        var processor = new DiabloCombatCommandProcessor(new DiabloWorldState(combatTargets: [target]),
            fixture.NativeWorld.Spells, new(10, 1, 100), random, gameMode: gameMode) { SoundRandomReplayVersion = replayVersion };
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
