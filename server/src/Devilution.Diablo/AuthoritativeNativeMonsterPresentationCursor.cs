namespace Devilution.Diablo;

/** Cosmetic modes missing from the legacy AI controller's gameplay state. Never saved or hashed. */
internal enum NativeMonsterPresentationAction { Heal, Eat, Charge }

internal sealed record AuthoritativeNativeMonsterPresentationCursor(
    NativeMonsterPresentationAction Action, AuthoritativeMonsterGraphic Graphic, ulong StartedTick, ulong LastTick, ulong ElapsedTicks,
    ulong LastActiveTick, ulong LastActiveElapsedTicks, int FrameCount, int TicksPerFrame)
{
    internal AuthoritativeNativeMonsterPresentationCursor Advance(ulong tick, bool petrified)
    {
        if (tick <= LastTick) return this;
        var delta = tick - LastTick;
        return petrified ? this with { LastTick = tick, LastActiveTick = tick }
            : this with { LastTick = tick, ElapsedTicks = ulong.MaxValue - ElapsedTicks < delta ? ulong.MaxValue : ElapsedTicks + delta };
    }

    internal DiabloMonsterAnimationState? Capture()
    {
        var lastFrameTick = (ulong)((FrameCount - 1) * TicksPerFrame);
        ulong elapsed;
        int frame;
        switch (Action) {
        case NativeMonsterPresentationAction.Heal:
            // monsters.cpp StartHeal/MonsterHeal: reverse to zero, hold while healing, then unfold.
            if (ElapsedTicks <= lastFrameTick) {
                frame = FrameCount - 1 - (int)(ElapsedTicks / (ulong)TicksPerFrame);
                return new(Graphic, frame, (int)(ElapsedTicks % (ulong)TicksPerFrame), TicksPerFrame, FrameCount);
            }
            var forwardStart = Math.Max(lastFrameTick, LastActiveElapsedTicks);
            elapsed = ElapsedTicks - forwardStart;
            if (elapsed > lastFrameTick) return null;
            return new(Graphic, (int)(elapsed / (ulong)TicksPerFrame),
                (int)(elapsed % (ulong)TicksPerFrame), TicksPerFrame, FrameCount);
        case NativeMonsterPresentationAction.Eat:
            // StartEating uses SpecialMeleeAttack; its mode changes on the first tick of the last frame.
            var period = lastFrameTick + 1;
            if (ElapsedTicks / period > LastActiveElapsedTicks / period) return null;
            elapsed = ElapsedTicks % period;
            break;
        default:
            // missiles.cpp AddRhino: Horned Demon charges use Special, at that sheet's native rate.
            // The current controller charges instantly, so display one cosmetic cycle unless another mode interrupts it.
            if (ElapsedTicks > lastFrameTick) return null;
            elapsed = ElapsedTicks;
            break;
        }
        frame = (int)(elapsed / (ulong)TicksPerFrame);
        return new(Graphic, frame, (int)(elapsed % (ulong)TicksPerFrame), TicksPerFrame, FrameCount);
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
