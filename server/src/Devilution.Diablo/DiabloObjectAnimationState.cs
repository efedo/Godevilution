namespace Devilution.Diablo;

/** A live native ProcessObjects cursor; never gameplay state, RNG state or persisted object state. */
public readonly record struct DiabloObjectAnimationState(int Frame, int Counter, int Delay, int Length)
{
    /** SetupObject's initial frame/count plus authoritative ticks exactly reproduce the generic native loop. */
    internal static DiabloObjectAnimationState? FromInitial(AuthoritativeCathedralPopulationObjectState initial, ulong tick)
    {
        if (initial.AnimFlag == 0 || initial.AnimLength == 0) return null;
        var delay = Math.Max(1, initial.AnimDelay); // ProcessObjects advances every tick when native delay is zero.
        if (initial.AnimDelay < 0 || delay > 1000 || initial.AnimLength > 64
            || initial.AnimFrame < 1 || initial.AnimFrame > initial.AnimLength
            || initial.AnimCount < 0 || initial.AnimCount >= delay)
            throw new InvalidDataException("Native object animation initialization is outside its frame/counter bounds.");
        // Split quotient/remainder so even ulong.MaxValue cannot overflow the native phase calculation.
        var remainder = tick % (uint)delay + (uint)initial.AnimCount;
        var steps = tick / (uint)delay % initial.AnimLength + remainder / (uint)delay;
        return new(1 + (int)((initial.AnimFrame - 1 + steps) % initial.AnimLength),
            (int)(remainder % (uint)delay), initial.AnimDelay, (int)initial.AnimLength);
    }
}

public sealed partial record DiabloObjectState
{
    /** Derived live cursor: immutable pool fields and snapshot tick reconstruct it after any host resume. */
    [System.Text.Json.Serialization.JsonIgnore]
    public DiabloObjectAnimationState? NativeAnimation { get; init; }
}
