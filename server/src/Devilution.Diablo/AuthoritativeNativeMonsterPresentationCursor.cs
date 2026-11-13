namespace Devilution.Diablo;

/** Cosmetic modes missing from the legacy AI controller's gameplay state. Never saved or hashed. */
internal enum NativeMonsterPresentationAction { Heal, Eat, Charge, Rally }

/** Transient, actor-owned timing; immutable snapshot records are created only when actually captured. */
internal sealed class AuthoritativeNativeMonsterPresentationCursor(
    NativeMonsterPresentationAction action, AuthoritativeMonsterGraphic graphic, ulong startedTick, ulong lastTick, ulong elapsedTicks,
    ulong lastActiveTick, ulong lastActiveElapsedTicks, int frameCount, int ticksPerFrame)
{
    internal NativeMonsterPresentationAction Action { get; } = action;
    internal AuthoritativeMonsterGraphic Graphic { get; } = graphic;
    internal ulong StartedTick { get; } = startedTick;
    internal ulong LastTick { get; private set; } = lastTick;
    internal ulong ElapsedTicks { get; private set; } = elapsedTicks;
    internal ulong LastActiveTick { get; private set; } = lastActiveTick;
    internal ulong LastActiveElapsedTicks { get; private set; } = lastActiveElapsedTicks;
    internal int FrameCount { get; } = frameCount;
    internal int TicksPerFrame { get; } = ticksPerFrame;

    internal void Advance(ulong tick, bool petrified)
    {
        if (tick <= LastTick) return;
        var delta = tick - LastTick;
        LastTick = tick;
        if (petrified) LastActiveTick = tick;
        else ElapsedTicks = ulong.MaxValue - ElapsedTicks < delta ? ulong.MaxValue : ElapsedTicks + delta;
    }

    internal void MarkActive(ulong tick)
    {
        LastActiveTick = tick;
        LastActiveElapsedTicks = ElapsedTicks;
    }

    internal bool IsExpired => !TryGetPlayback(out _);

    internal DiabloMonsterAnimationState? Capture()
        => TryGetPlayback(out var playback)
            ? new(Graphic, playback.Frame, playback.FrameTick, playback.TicksPerFrame, FrameCount) { Reverse = playback.Reverse } : null;

    private readonly record struct Playback(int Frame, int FrameTick, int TicksPerFrame, bool Reverse = false);

    private bool TryGetPlayback(out Playback playback)
    {
        var lastFrameTick = (ulong)((FrameCount - 1) * TicksPerFrame);
        ulong elapsed;
        switch (Action) {
        case NativeMonsterPresentationAction.Heal:
            // monsters.cpp StartHeal/MonsterHeal: reverse to zero, hold while healing, then unfold.
            if (ElapsedTicks <= lastFrameTick) {
                playback = new(FrameCount - 1 - (int)(ElapsedTicks / (ulong)TicksPerFrame),
                    (int)(ElapsedTicks % (ulong)TicksPerFrame), TicksPerFrame, Reverse: true);
                return true;
            }
            // MonsterHeal clears LOCK_ANIMATION and sets ALLOW_SPECIAL at zero; ProcessMonsters skips animation until healing ends.
            if (ElapsedTicks == LastActiveElapsedTicks) {
                playback = new(0, 0, 0);
                return true;
            }
            elapsed = ElapsedTicks - Math.Max(lastFrameTick, LastActiveElapsedTicks);
            break;
        case NativeMonsterPresentationAction.Eat:
            // StartEating uses SpecialMeleeAttack; its mode changes on the first tick of the last frame.
            var period = lastFrameTick + 1;
            if (ElapsedTicks / period > LastActiveElapsedTicks / period) {
                playback = default;
                return false;
            }
            elapsed = ElapsedTicks % period;
            break;
        default:
            // FallenAi's StartSpecialStand and AddRhino's native sheet each play one cosmetic cycle unless another mode interrupts it.
            elapsed = ElapsedTicks;
            break;
        }
        if (elapsed > lastFrameTick) {
            playback = default;
            return false;
        }
        playback = new((int)(elapsed / (ulong)TicksPerFrame), (int)(elapsed % (ulong)TicksPerFrame), TicksPerFrame);
        return true;
    }
}

/** Native NewMonsterAnim/MonsterDeath interval retained only while this live host is running. */
internal sealed record AuthoritativeNativeMonsterDeathPresentation(ulong StartedTick, int FrameCount, int TicksPerFrame, bool ProcessAnimationPending)
{
    internal DiabloMonsterAnimationState? Capture(ulong tick)
    {
        if (tick < StartedTick) return null;
        var elapsed = tick - StartedTick;
        var lastFrameTick = (ulong)((FrameCount - 1) * TicksPerFrame);
        if (elapsed >= lastFrameTick) return null;
        if (ProcessAnimationPending) elapsed++;
        if (elapsed >= lastFrameTick) return null;
        return new(AuthoritativeMonsterGraphic.Death, (int)(elapsed / (ulong)TicksPerFrame),
            (int)(elapsed % (ulong)TicksPerFrame), TicksPerFrame, FrameCount);
    }
}
