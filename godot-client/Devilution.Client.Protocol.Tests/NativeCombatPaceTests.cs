using Devilution.Client.Acceptance;
using Devilution.Protocol.V1;
using Xunit;

namespace Devilution.Client.Protocol.Tests;

public sealed class NativeCombatPaceTests
{
    private static Snapshot Scene(ulong tick, bool acting = false, int distance = 1, uint level = 4) => new() {
        Tick = tick,
        Players = { new PlayerSnapshot {
            EntityId = 1, LevelId = level, Life = 100, LifeMaximum = 100, PositionX = 10, PositionY = 10,
            CombatMode = acting ? PlayerCombatMode.GotHit : PlayerCombatMode.Stand,
        } },
        Monsters = { new MonsterSnapshot { EntityId = 7, Alive = true, LevelId = level, PositionX = 10 + distance, PositionY = 10 } },
    };

    private static CommandResult Receipt(ulong sequence, ulong applied, bool accepted = true) => new() {
        ClientSequence = sequence, AppliedTick = applied,
        Status = accepted ? CommandStatus.Accepted : CommandStatus.Rejected,
    };

    /** Applied at `start`, covered at +20, free at +32, clicked at +34 and applied at +60. */
    private static ulong Swing(NativeCombatPace pace, ulong start, ulong sequence, int distance = 1, uint level = 4)
    {
        pace.Observe(Scene(start + 20, acting: true, distance, level), sequence, Receipt(sequence, start), true, start + 20);
        pace.Observe(Scene(start + 32, false, distance, level), sequence, Receipt(sequence, start), true, start + 32);
        pace.Observe(Scene(start + 34, false, distance, level), sequence, Receipt(sequence, start), true, start + 34);
        pace.Observe(Scene(start + 34, false, distance, level), sequence + 1, Receipt(sequence, start), true, start + 34);
        return start + 60;
    }

    [Fact]
    public void AGapSplitsExactlyIntoItsFourLegs()
    {
        var pace = new NativeCombatPace();
        var next = Swing(pace, 1000, 5);
        for (var frame = 0; frame < 6; frame++) pace.CountFrame();
        pace.Observe(Scene(next + 4), 6, Receipt(6, next), true, next + 4);
        var text = pace.Describe(200)!;
        Assert.Contains("at 200 Hz", text);
        Assert.Contains("L4: gaps=1, gap 60/60/60, return 20/20/20, action 12/12/12, bot 2/2/2, send 26/26/26", text);
        Assert.Contains("L4@1060:60=20r+12a+2b+26s", text);
        Assert.Contains("mean 44 ms, 6.0 frames (7.3 ms each), 3.0 snapshots per gap; refused=0", text);
    }

    [Fact]
    public void ARefusedCommandIsCountedInsideTheGapItDelayed()
    {
        var pace = new NativeCombatPace();
        Swing(pace, 1000, 5);
        pace.Observe(Scene(1060), 6, Receipt(6, 1060, accepted: false), false, 1060);
        pace.Observe(Scene(1062), 7, Receipt(6, 1060, accepted: false), false, 1062);
        pace.Observe(Scene(1090), 7, Receipt(7, 1090), true, 1090);
        var text = pace.Describe(50)!;
        Assert.Contains("gaps=1, gap 90/90/90", text);
        Assert.Contains("refused=1", text);
    }

    [Fact]
    public void WalkingTownAndLevelChangesAreNotCombat()
    {
        var pace = new NativeCombatPace();
        Swing(pace, 1000, 5, distance: 9);
        Swing(pace, 1060, 6, level: 0);
        Swing(pace, 1120, 7, level: 4);
        pace.Observe(Scene(1185, level: 5), 8, Receipt(8, 1180), true, 1185);
        Assert.Null(pace.Describe(200));
    }

    [Fact]
    public void TheGapOpenAtADeathIsReported()
    {
        var pace = new NativeCombatPace();
        var next = Swing(pace, Swing(pace, 1000, 5), 6);
        pace.Observe(Scene(next + 20, acting: true), 7, Receipt(7, next), true, next + 20);
        var dead = Scene(next + 45, acting: true);
        dead.Players[0].Life = 0;
        pace.Observe(dead, 7, Receipt(7, next), true, next + 45);
        Assert.Contains("; open 45 ticks in action.", pace.Describe(200));
    }

    [Fact]
    public void AReadySwingEndsTheActionLegAsItsRepeatBoundaryDoes()
    {
        var pace = new NativeCombatPace();
        var swing = Scene(1010, acting: true);
        swing.Players[0].CombatMode = PlayerCombatMode.Attack;
        swing.Players[0].CurrentAction = new() { Kind = PlayerActionKind.Attack, EffectApplied = true, ReadyTick = 1009, EndTick = 1015 };
        pace.Observe(swing, 5, Receipt(5, 1000), true, 0);
        var later = swing.Clone();
        later.Tick = 1012;
        pace.Observe(later, 6, Receipt(5, 1000), true, 0);
        pace.Observe(Scene(1022), 6, Receipt(6, 1022), true, 0);
        Assert.Contains("L4@1022:22=10r+0a+2b+10s", pace.Describe(200));
    }

    [Fact]
    public void TheRecordStaysBoundedAndKeepsItsMaximum()
    {
        var pace = new NativeCombatPace();
        ulong tick = 1000, sequence = 1;
        for (var index = 0; index < 20_000; index++) tick = Swing(pace, tick, sequence++, level: (uint)(1 + index / 100 % 60));
        // One stalled command, far beyond the histogram.
        pace.Observe(Scene(tick + 5000, level: 1), sequence, Receipt(sequence, tick + 5000), true, 0);
        var text = pace.Describe(200)!;
        Assert.True(text.Length < 16_000, $"{text.Length} characters");
        Assert.Equal(NativeCombatPace.MaximumLevels + 3, text.Split('\n').Length);
        Assert.Contains("  other: gaps=", text);
        Assert.Equal(NativeCombatPace.RecentGaps, text.Split("r+").Length - 1);
    }

    [Fact]
    public void PercentilesUseTheWholeLevel()
    {
        var pace = new NativeCombatPace();
        ulong tick = 1000;
        for (ulong sequence = 1; sequence <= 101; sequence++) {
            pace.Observe(Scene(tick), sequence, Receipt(sequence, tick), true, 0);
            tick += sequence <= 80 ? 40UL : sequence <= 99 ? 90UL : 2000UL;
        }
        Assert.Contains("gaps=100, gap 40/90/2000", pace.Describe(200));
    }
}
