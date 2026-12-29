using Devilution.Client.Acceptance;
using Devilution.Protocol.V1;
using Xunit;

namespace Devilution.Client.Protocol.Tests;

public sealed class NativeZharEncounterTests
{
    private const uint Zhar = 151457900;

    private static Snapshot Scene(ulong tick, bool alive = true, bool hidden = false, bool completed = false, int life = 9000, int zharLife = 90)
        => new() {
            Tick = tick,
            Players = { new PlayerSnapshot { EntityId = 1, LevelId = 8, PositionX = 42, PositionY = 31, Life = life } },
            Monsters = { new MonsterSnapshot { EntityId = Zhar, LevelId = 8, PositionX = 44, PositionY = 31,
                Alive = alive, SneakHidden = hidden, HitPoints = alive ? zharLife : 0,
                HitPointsQ6 = alive ? zharLife * 64 : 0, MaxHitPoints = 300 } },
            Quests = { new QuestSnapshot { QuestId = NativeZharEncounter.QuestId, Variable1 = 3, Completed = completed } },
        };

    [Fact]
    public void ARoundThatEndsWithZharFadedOutWaitsForHimAndEngagesAgain()
    {
        // qb6 Catacombs: a round ended with Zhar alive and the old loop gave up; CounselorAi
        // fades Zhar out below half life and back in a few tiles away.
        var fight = new NativeZharEncounter(Zhar, 160, 50);
        Assert.Equal(NativeZharEncounter.Step.Engage, fight.Next(Scene(1000)));
        fight.Record(0);
        Assert.Equal(NativeZharEncounter.Step.Wait, fight.Next(Scene(1010, hidden: true)));
        Assert.Equal(NativeZharEncounter.Step.Wait, fight.Next(Scene(1010 + 50UL * 19, hidden: true)));
        Assert.Equal(NativeZharEncounter.Step.Engage, fight.Next(Scene(1010 + 50UL * 19 + 1)));
        fight.Record(6);
        Assert.Equal(154, fight.RemainingAttacks);
        Assert.Equal(NativeZharEncounter.Step.Completed, fight.Next(Scene(2000, alive: false, completed: true)));
        Assert.Null(fight.Failure);
    }

    [Fact]
    public void AFadeThatNeverEndsNamesTheHiddenZhar()
    {
        var fight = new NativeZharEncounter(Zhar, 160, 50);
        Assert.Equal(NativeZharEncounter.Step.Wait, fight.Next(Scene(1000, hidden: true)));
        Assert.Equal(NativeZharEncounter.Step.Failed, fight.Next(Scene(1000 + 50UL * NativeZharEncounter.HiddenSeconds, hidden: true)));
        Assert.Contains("Zhar stayed faded out", fight.Failure);
        Assert.Contains("hidden=True", fight.Failure);
    }

    [Fact]
    public void EachFailedConditionIsNamed()
    {
        var dead = new NativeZharEncounter(Zhar, 160, 50);
        Assert.Equal(NativeZharEncounter.Step.Failed, dead.Next(Scene(1000, life: 0)));
        Assert.StartsWith("The Warrior died", dead.Failure);

        var killed = new NativeZharEncounter(Zhar, 160, 50);
        Assert.Equal(NativeZharEncounter.Step.Wait, killed.Next(Scene(1000, alive: false)));
        Assert.Equal(NativeZharEncounter.Step.Failed, killed.Next(Scene(1000 + 50UL * NativeZharEncounter.QuestLagSeconds, alive: false)));
        Assert.StartsWith("Zhar died but his quest did not complete", killed.Failure);

        var spent = new NativeZharEncounter(Zhar, 10, 50);
        spent.Record(10);
        Assert.Equal(NativeZharEncounter.Step.Failed, spent.Next(Scene(1000)));
        Assert.StartsWith("The Warrior spent the Zhar swing budget", spent.Failure);

        var unreachable = new NativeZharEncounter(Zhar, 160, 50);
        for (var round = 0; round < NativeZharEncounter.MaximumIdleRounds; round++) {
            Assert.Equal(NativeZharEncounter.Step.Engage, unreachable.Next(Scene(1000)));
            unreachable.Record(0);
        }
        Assert.Equal(NativeZharEncounter.Step.Failed, unreachable.Next(Scene(1000)));
        Assert.Contains("out of reach", unreachable.Failure);

        var stray = new NativeZharEncounter(Zhar, 160, 50);
        var away = Scene(1000);
        away.Players[0].LevelId = 7;
        Assert.Equal(NativeZharEncounter.Step.Failed, stray.Next(away));
        Assert.StartsWith("The Warrior left Zhar's floor", stray.Failure);
    }

    [Fact]
    public void AFadeResetsTheOutOfReachCountButStalledRoundsStayBounded()
    {
        var fight = new NativeZharEncounter(Zhar, 160, 50);
        for (var round = 0; round < NativeZharEncounter.MaximumStalledRounds; round++) {
            Assert.Equal(NativeZharEncounter.Step.Engage, fight.Next(Scene(1000)));
            fight.Record(0);
            if (round % 2 == 1 && round < NativeZharEncounter.MaximumStalledRounds - 1) Assert.Equal(NativeZharEncounter.Step.Wait, fight.Next(Scene(1000, hidden: true)));
        }
        Assert.Equal(NativeZharEncounter.Step.Failed, fight.Next(Scene(1000)));
        Assert.Contains($"in {NativeZharEncounter.MaximumStalledRounds} attack rounds", fight.Failure);
    }

    [Fact]
    public void ProgressRestartsTheStalledCountButHealingDoesNot()
    {
        // qb9 Catacombs: 40 short rounds, each ended by a kill or a refused swing, stopped a fight Zhar was losing.
        var fight = new NativeZharEncounter(Zhar, 160, 50);
        for (var round = 0; round < 60; round++) {
            var scene = Scene(1000, zharLife: 170 - round / 10 * 10);
            if (round >= 30) scene.Corpses.Add(new CorpseSnapshot { EntityId = 7, LevelId = 8 });
            Assert.Equal(NativeZharEncounter.Step.Engage, fight.Next(scene));
            fight.Record(1);
        }
        var stalled = new NativeZharEncounter(Zhar, 160, 50);
        for (var round = 0; round < NativeZharEncounter.MaximumStalledRounds; round++) {
            Assert.Equal(NativeZharEncounter.Step.Engage, stalled.Next(Scene(1000, zharLife: round % 2 == 0 ? 90 : 120)));
            stalled.Record(1);
        }
        Assert.Equal(NativeZharEncounter.Step.Failed, stalled.Next(Scene(1000)));
    }
}
