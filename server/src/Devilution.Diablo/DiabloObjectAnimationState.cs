namespace Devilution.Diablo;

/** A live native ProcessObjects cursor; never gameplay state, RNG state or persisted object state. */
public readonly record struct DiabloObjectAnimationState(int Frame, int Counter, int Delay, int Length)
{
    /** SetupObject's initial frame/count plus authoritative ticks exactly reproduce the generic native loop. */
    internal static DiabloObjectAnimationState? FromInitial(AuthoritativeCathedralPopulationObjectState initial, ulong tick)
    {
        return FromLive(initial.AnimFlag, initial.AnimFrame, initial.AnimCount, initial.AnimDelay, initial.AnimLength)?.Advance(tick);
    }

    internal static DiabloObjectAnimationState? FromLive(uint flag, uint frame, int count, int delay, uint length)
    {
        if (flag == 0 || length == 0) return null;
        if (delay < 0 || delay > 1000 || length > 64 || frame < 1 || frame > length
            || count < 0 || count >= Math.Max(1, delay))
            throw new InvalidDataException("Native object animation is outside its frame/counter bounds.");
        return new((int)frame, count, delay, (int)length);
    }

    internal DiabloObjectAnimationState Advance(ulong tick)
    {
        var delay = (uint)Math.Max(1, Delay);
        // Split quotient/remainder so even ulong.MaxValue cannot overflow the native phase calculation.
        var remainder = tick % delay + (uint)Counter;
        var steps = tick / delay % (uint)Length + remainder / delay;
        return new(1 + (int)(((uint)(Frame - 1) + steps) % (uint)Length), (int)(remainder % delay), Delay, Length);
    }
}

public sealed partial record DiabloObjectState
{
    /** Derived live cursor: immutable pool fields and snapshot tick reconstruct it after any host resume. */
    [System.Text.Json.Serialization.JsonIgnore]
    public DiabloObjectAnimationState? NativeAnimation { get; init; }
}

/** Presentation-only operation phase. Gameplay keeps its existing consumed pose and persistence. */
internal readonly record struct NativeObjectOperationAnimation(DiabloObjectAnimationState Initial, ulong StartedTick, bool HoldLast)
{
    internal DiabloObjectAnimationState? At(ulong tick)
    {
        if (tick < StartedTick) return null;
        var elapsed = tick - StartedTick;
        var lastFrameTick = (ulong)((Initial.Length - Initial.Frame) * Math.Max(1, Initial.Delay) - Initial.Counter);
        // Native ObjectStopAnim resets the counter each tick at the last frame, then ProcessObjects advances it to one.
        if (HoldLast && elapsed > lastFrameTick) return new(Initial.Length, 1, 1000, Initial.Length);
        return Initial.Advance(elapsed);
    }
}

public sealed partial class AuthoritativeWorldObject
{
    internal NativeObjectOperationAnimation? NativeOperationAnimation { get; set; }
}
