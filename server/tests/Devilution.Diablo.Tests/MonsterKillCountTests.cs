using Devilution.Engine;
using Devilution.Tests;
using Xunit;

namespace Devilution.Diablo.Tests;

/** monsters.cpp MonsterDeath increments MonsterKillCounts on each client that has the monster's level loaded. */
public sealed class MonsterKillCountTests
{
    private const int NativeType = 85;

    private static AuthoritativePlayerState[] Kill(uint? replayVersion = null)
    {
        var f = new NativeMonsterAnimationFixture(11, nativeType: NativeType);
        f.Target.ArmorClass = 0;
        var killer = f.Player;
        killer.Attributes = new(new(30, 30), new(10, 10), new(20, 20), new(25, 25));
        killer.Equipment.Add(new(4, 1, AuthoritativeItemState.Empty with {
            ItemType = 1, ItemClass = 1, MinDamage = 10, MaxDamage = 10, StatFlag = true,
        }));
        AuthoritativePlayerState Other(uint id, uint level, int life)
        {
            var player = DiabloPlayerTemplate.CreateDefault(0, 6400, 0, level).CreatePlayer();
            (player.EntityId, player.PositionX, player.PositionY, player.Life) = (id, 50, 50 + (int)id, life);
            return player;
        }
        AuthoritativePlayerState[] players = [killer, Other(8, 11, 6400), Other(9, 5, 6400), Other(10, 11, 0)];
        f.Target.ApplyDamageQ6(f.Target.HitPointsQ6 - 64);
        var processor = new DiabloCombatCommandProcessor(f.Simulation.WorldState, f.NativeWorld.Spells,
            AuthoritativeCombatRules.LoadTsv("combat.tsv", CatacombsAiNativeOracle.ReadShipped("combat.tsv"), 0),
            new DeterministicLegacyRandom(0), playerClasses: f.NativeWorld.Classes) { SoundRandomReplayVersion = replayVersion };
        Assert.True(processor.Execute(killer, new DiabloAttackIntent(f.Target.EntityId), 2, players).Succeeded);
        Assert.Equal(0, f.Target.HitPointsQ6);
        return players;
    }

    [Fact]
    public void EveryPlayerOnTheLevelCountsTheDeathAndNobodyElse()
    {
        var players = Kill();
        var one = new[] { new MonsterKillCountState(NativeType, 1) };
        Assert.Equal(one, players[0].CaptureMonsterKillCounts());
        Assert.Equal(one, players[1].CaptureMonsterKillCounts());
        Assert.Null(players[2].CaptureMonsterKillCounts());
        Assert.Equal(one, players[3].CaptureMonsterKillCounts());
    }

    [Fact]
    public void OlderCommandLogsRecordNoCounts()
        => Assert.All(Kill(replayVersion: 12), player => Assert.Null(player.CaptureMonsterKillCounts()));

    [Fact]
    public void CountsRestoreInTypeOrderAndRejectMalformedRows()
    {
        var player = Kill()[0];
        player.RecordMonsterDeath(3);
        player.RecordMonsterDeath(3);
        MonsterKillCountState[] expected = [new(3, 2), new(NativeType, 1)];
        Assert.Equal(expected, player.CaptureMonsterKillCounts());
        var restored = DiabloPlayerTemplate.CreateDefault(0, 6400, 0, 11).CreatePlayer();
        restored.RestoreMonsterKillCounts(expected);
        Assert.Equal(expected, restored.CaptureMonsterKillCounts());
        restored.RestoreMonsterKillCounts([new(4, int.MaxValue)]);
        restored.RecordMonsterDeath(4);
        Assert.Equal([new(4, int.MaxValue)], restored.CaptureMonsterKillCounts());

        Assert.True(AuthoritativePlayerState.AreMonsterKillCountsValid(null));
        Assert.True(AuthoritativePlayerState.AreMonsterKillCountsValid(expected));
        Assert.False(AuthoritativePlayerState.AreMonsterKillCountsValid([]));
        Assert.False(AuthoritativePlayerState.AreMonsterKillCountsValid(expected.Reverse().ToArray()));
        Assert.False(AuthoritativePlayerState.AreMonsterKillCountsValid([new(3, 1), new(3, 1)]));
        Assert.False(AuthoritativePlayerState.AreMonsterKillCountsValid([new(3, 0)]));
        Assert.False(AuthoritativePlayerState.AreMonsterKillCountsValid([new(3, 0x80000000)]));
        Assert.False(AuthoritativePlayerState.AreMonsterKillCountsValid([new(138, 1)]));
    }
}
