using Devilution.Protocol.V1;

namespace Devilution.Client.PresentationAssets;

/** Cosmetic ProcessObjects loops; discrete operation frames remain entirely server-owned. */
public sealed class NativeObjectAnimationClock
{
    private readonly Dictionary<uint, Phase> phases = [];
    private uint? level;
    private readonly record struct Phase(uint Type, uint Frame, int X, int Y, ulong Since);
    public void Reset() { phases.Clear(); level = null; }

    /** ProcessObjects increments the retained counter before testing the native delay, including partial frames. */
    internal static uint AdvanceFrame(uint frame, uint frameTick, uint ticksPerFrame, uint frameCount,
        ulong snapshotTick, double presentationTick)
    {
        var elapsed = double.IsFinite(presentationTick) ? Math.Max(0, presentationTick - snapshotTick) : 0;
        var steps = Math.Floor((frameTick + elapsed) / ticksPerFrame) % frameCount;
        return 1 + (uint)((frame + steps) % frameCount);
    }

    public uint Frame(NativeObjectDefinition definition, ObjectSnapshot state, ulong snapshotTick, double presentationTick)
    {
        if (!definition.Animated || definition.AnimLen <= 1 || state.AnimationFrame < 1 || state.AnimationFrame > definition.AnimLen)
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
