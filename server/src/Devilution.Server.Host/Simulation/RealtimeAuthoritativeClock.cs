using Devilution.Engine;

namespace Devilution.Server.Simulation;

/**
 * Tick source for the standalone server host, paced at a target rate by wall time. Reads
 * happen under the authority lock, so time spent executing ticks counts against the next
 * read: one read grants at most `MaximumStepSeconds` of game time and drops any excess.
 * A host that falls behind therefore runs slower instead of jumping to catch up.
 * A game-speed multiplier scales the paced rate only; the tick sequence is unchanged.
 */
public sealed class RealtimeAuthoritativeClock : IAuthoritativeClock, IResumableAuthoritativeClock, IGameSpeedClock, IPausableAuthoritativeClock
{
    /** One tick at the 20 Hz reference rate; timer jitter below this loses no game time. */
    public const double MaximumStepSeconds = 0.05;

    private readonly object synchronization = new();
    private readonly TimeProvider time;
    private readonly uint tickRateHz;
    private ulong maximumStepTicks;
    private uint speedMultiplier = 1;
    private long anchor;
    private ulong tick;
    private bool paused;
    private long pausedAt;

    public RealtimeAuthoritativeClock(uint tickRateHz)
        : this(tickRateHz, TimeProvider.System)
    {
    }

    public RealtimeAuthoritativeClock(uint tickRateHz, TimeProvider? timeProvider)
        : this(tickRateHz, timeProvider, startPaused: false)
    {
    }

    public RealtimeAuthoritativeClock(uint tickRateHz, TimeProvider? timeProvider, bool startPaused)
    {
        if (tickRateHz == 0)
            throw new ArgumentOutOfRangeException(nameof(tickRateHz));
        this.tickRateHz = tickRateHz;
        maximumStepTicks = MaximumStepTicks(tickRateHz);
        time = timeProvider ?? TimeProvider.System;
        paused = startPaused;
        anchor = pausedAt = time.GetTimestamp();
    }

    public ulong CurrentTick
    {
        get
        {
            lock (synchronization)
                return CurrentTickCore();
        }
    }

    /** The negotiated base rate; the paced rate is this times `SpeedMultiplier`. */
    public uint BaseTickRateHz => tickRateHz;

    public uint SpeedMultiplier
    {
        get {
            lock (synchronization)
                return speedMultiplier;
        }
    }

    /**
     * Settles elapsed time at the old rate, then paces later ticks at the new one, keeping
     * the fractional tick in progress. Returns the first tick paced at the new rate.
     */
    public ulong SetSpeedMultiplier(uint multiplier)
    {
        if (multiplier == 0 || (ulong)tickRateHz * multiplier > uint.MaxValue)
            throw new ArgumentOutOfRangeException(nameof(multiplier));
        lock (synchronization) {
            var now = paused ? pausedAt : time.GetTimestamp();
            var current = CurrentTickCore(now);
            if (multiplier == speedMultiplier)
                return current;
            var oldRate = PacedRate;
            speedMultiplier = multiplier;
            var fraction = Math.Clamp(time.GetElapsedTime(anchor, now).TotalSeconds * oldRate, 0, 1);
            anchor = now - (long)(fraction / PacedRate * time.TimestampFrequency);
            maximumStepTicks = MaximumStepTicks(PacedRate);
            return current;
        }
    }

    private double PacedRate => (double)tickRateHz * speedMultiplier;

    private static ulong MaximumStepTicks(double pacedRate)
        => Math.Max(1UL, (ulong)(pacedRate * MaximumStepSeconds));

    /** Resumes immediately at a saved boundary without replaying offline time. */
    public void RestoreAtTick(ulong tick)
    {
        lock (synchronization) {
            if (tick <= CurrentTickCore())
                return;
            this.tick = tick;
            anchor = paused ? pausedAt : time.GetTimestamp();
        }
    }

    public ulong SetPaused(bool value)
    {
        lock (synchronization) {
            if (paused == value) return CurrentTickCore();
            var now = time.GetTimestamp();
            if (value) {
                CurrentTickCore(now);
                pausedAt = now;
            } else {
                // Shift the anchor by the time spent paused, retaining the partial tick.
                anchor += now - pausedAt;
            }
            paused = value;
            return tick;
        }
    }

    private ulong CurrentTickCore() => CurrentTickCore(time.GetTimestamp());

    private ulong CurrentTickCore(long now)
    {
        if (paused) return tick;
        var rate = PacedRate;
        var due = (ulong)(time.GetElapsedTime(anchor, now).TotalSeconds * rate);
        if (due == 0)
            return tick;
        if (due > maximumStepTicks) {
            tick = checked(tick + maximumStepTicks);
            anchor = now;
        } else {
            tick = checked(tick + due);
            // Keep the fractional tick so a steady reader runs at exactly the target rate.
            anchor += (long)(due * (double)time.TimestampFrequency / rate);
        }
        return tick;
    }
}
