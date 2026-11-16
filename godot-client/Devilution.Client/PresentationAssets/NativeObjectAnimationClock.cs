using Devilution.Protocol.V1;

namespace Devilution.Client.PresentationAssets;

/** Cosmetic ProcessObjects loops; discrete operation frames remain entirely server-owned. */
public sealed class NativeObjectAnimationClock
{
    private readonly Dictionary<uint, Phase> phases = [];
    private uint? level;
    private readonly record struct Phase(uint Type, uint Frame, int X, int Y, ulong Since);
    public void Reset() { phases.Clear(); level = null; }

    /** Native frames are one-based. The retained counter makes fresh/late admissions share exactly one phase. */
    internal static uint AdvanceFrame(uint frame, uint counter, uint delay, uint length,
        ulong snapshotTick, double presentationTick, bool holdLast = false)
    {
        var elapsed = double.IsFinite(presentationTick) ? Math.Max(0, presentationTick - snapshotTick) : 0;
        var steps = Math.Floor((counter + elapsed) / Math.Max(1U, delay));
        if (holdLast) return (uint)Math.Min(length, frame + steps);
        return 1 + (uint)((frame - 1 + steps % length) % length);
    }

    public uint Frame(NativeObjectDefinition definition, ObjectSnapshot state, ulong snapshotTick, double presentationTick)
    {
        if (state.NativeAnimation is { } cursor && Devilution.Protocol.AuthoritativeObjectAnimationState.IsValid(cursor))
            return AdvanceFrame(cursor.Frame, cursor.Counter, cursor.Delay, cursor.Length, snapshotTick, presentationTick,
                state.Activated && state.NativeObjectId is 48 or 57 or 58 or 59 or 60);
        // Compatibility hosts lack the counter. Retain their existing ambient loop without changing their operation poses.
        if (state.Activated && state.NativeObjectId is 48 or 57 or 58 or 59 or 60 or 80
            || !definition.Animated || definition.AnimLen <= 1 || state.AnimationFrame < 1 || state.AnimationFrame > definition.AnimLen)
            return state.AnimationFrame;
        if (level != state.LevelId) { phases.Clear(); level = state.LevelId; }
        if (!phases.TryGetValue(state.EntityId, out var phase) || phase.Type != state.NativeObjectId
            || phase.Frame != state.AnimationFrame || phase.X != state.PositionX || phase.Y != state.PositionY || snapshotTick < phase.Since) {
            phase = new(state.NativeObjectId, state.AnimationFrame, state.PositionX, state.PositionY, snapshotTick);
            phases[state.EntityId] = phase;
        }
        // SetupObject seeds the first frame. Unchanged admissions must not restart its loop.
        var elapsed = double.IsFinite(presentationTick) ? Math.Max(0, Math.Floor(presentationTick - phase.Since)) : 0;
        var steps = Math.Floor(elapsed / Math.Max(1, definition.AnimDelay)); // Native delay zero advances every tick too.
        return 1 + (uint)((phase.Frame - 1 + steps % definition.AnimLen) % definition.AnimLen);
    }
}
