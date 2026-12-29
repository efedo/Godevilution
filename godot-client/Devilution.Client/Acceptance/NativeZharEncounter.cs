using Devilution.Protocol.V1;

namespace Devilution.Client.Acceptance;

/**
 * Zhar's fight after his second line. Native ZharAi runs CounselorAi: below half life Zhar fades out
 * (MFLAG_HIDDEN), walks up to four tiles away and fades back in, and at range he may fade out to move.
 * An attack round can therefore end with Zhar alive but hidden or out of reach, so the bot waits for the
 * fade-in and engages again. A failed fight names the condition that ended it.
 */
internal sealed class NativeZharEncounter(uint zharId, int attackBudget, uint tickRateHz)
{
    internal const uint QuestId = 3004;
    /** Fade-out, up to four retreat steps and fade-in take a few seconds; this bound is generous. */
    internal const int HiddenSeconds = 20;
    /** Death and quest completion share one host update; this allows only for publication lag. */
    internal const int QuestLagSeconds = 2;
    /** Rounds in a row that swing at nothing before Zhar counts as out of reach; a fade starts a fresh count. */
    internal const int MaximumIdleRounds = 3;
    /**
     * Rounds in a row without damage to Zhar or a kill. A round ends on any kill or refused swing, so a total
     * would end a fight that is being won; the swing budget bounds the whole fight. Wounded Zhar gives one short
     * chance to hit per retreat and takes two or three refused rounds with it.
     */
    internal const int MaximumStalledRounds = 40;

    internal enum Step { Completed, Engage, Wait, Failed }

    private ulong? waitingSince;
    private int idleRounds;
    private int stalledRounds;
    private long lowestLife = long.MaxValue;
    private HashSet<uint>? dead;

    internal int RemainingAttacks { get; private set; } = attackBudget;
    internal int Rounds { get; private set; }
    internal string? Failure { get; private set; }
    internal string State { get; private set; } = "";

    internal Step Next(Snapshot snapshot)
    {
        var player = snapshot.Players.Single();
        var quest = snapshot.Quests.SingleOrDefault(value => value.QuestId == QuestId);
        var zhar = snapshot.Monsters.SingleOrDefault(value => value.EntityId == zharId);
        State = $"tick {snapshot.Tick}; hero life {player.Life} at ({player.PositionX},{player.PositionY}) L{player.LevelId}; "
            + $"quest {QuestId} completed={quest?.Completed} var1={quest?.Variable1}; Zhar "
            + (zhar is null ? "absent" : $"alive={zhar.Alive} hidden={zhar.SneakHidden} hp {zhar.HitPoints}/{zhar.MaxHitPoints} "
                + $"at ({zhar.PositionX},{zhar.PositionY}) L{zhar.LevelId}")
            + $"; {RemainingAttacks} of {attackBudget} swings left after {Rounds} rounds";
        if (player.Life <= 0) return Fail("The Warrior died during the Zhar encounter");
        if (quest?.Completed == true) return Step.Completed;
        if (zhar is not null && player.LevelId != zhar.LevelId) return Fail("The Warrior left Zhar's floor during the encounter");
        if (zhar is not { Alive: true })
            return Waited(snapshot.Tick, QuestLagSeconds)
                ? Fail(zhar is null ? "Zhar left the snapshot without completing his quest" : "Zhar died but his quest did not complete")
                : Step.Wait;
        if (RemainingAttacks <= 0) return Fail("The Warrior spent the Zhar swing budget with Zhar alive");
        ObserveProgress(snapshot, zhar);
        if (stalledRounds >= MaximumStalledRounds)
            return Fail($"The Warrior neither hurt Zhar nor killed a monster in {MaximumStalledRounds} attack rounds in a row");
        if (zhar.SneakHidden) {
            idleRounds = 0;
            return Waited(snapshot.Tick, HiddenSeconds) ? Fail($"Zhar stayed faded out for {HiddenSeconds} s") : Step.Wait;
        }
        waitingSince = null;
        return idleRounds >= MaximumIdleRounds
            ? Fail($"The Warrior swung at nothing in {MaximumIdleRounds} rounds in a row while Zhar was visible (out of reach)")
            : Step.Engage;
    }

    /** One attack round's swings; a round without any counts toward the out-of-reach bound. */
    internal void Record(int attacks)
    {
        Rounds++;
        stalledRounds++;
        RemainingAttacks -= attacks;
        idleRounds = attacks > 0 ? 0 : idleRounds + 1;
    }

    /** A new low in Zhar's life or a new corpse on his floor restarts the stalled count; his healing does not. */
    private void ObserveProgress(Snapshot snapshot, MonsterSnapshot zhar)
    {
        var life = NativeCavesCombatBudget.Life(zhar);
        var progress = life < lowestLife;
        lowestLife = Math.Min(lowestLife, life);
        dead ??= [];
        foreach (var entity in NativeCavesCombatBudget.Dead(snapshot, zhar.LevelId)) progress |= dead.Add(entity);
        if (progress) stalledRounds = 0;
    }

    private bool Waited(ulong tick, int seconds)
    {
        waitingSince ??= tick;
        return tick - waitingSince.Value >= (ulong)seconds * Math.Max(1U, tickRateHz);
    }

    private Step Fail(string condition)
    {
        Failure = $"{condition}; {State}.";
        return Step.Failed;
    }
}
