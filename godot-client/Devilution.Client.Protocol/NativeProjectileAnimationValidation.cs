using Devilution.Protocol.V1;

namespace Devilution.Client.Protocol;

public static class NativeProjectileAnimationValidation
{
    /** Optional for older peers; a present cursor must remain inside its native group/cycle. */
    public static bool IsValid(ProjectileAnimationSnapshot? state)
    {
        if (!Devilution.Protocol.AuthoritativeProjectileAnimationState.IsValid(state)) return false;
        if (state is null) return true;
        return state.Graphic <= int.MaxValue && NativeMissileGraphics.TryGet((int)state.Graphic, out var definition)
            && state.Direction < definition.Groups && state.FrameCount == definition.Lengths[(int)state.Direction]
            && state.Frame < state.FrameCount && state.TicksPerFrame <= 255
            && (state.TicksPerFrame == 0 ? state.FrameTick == 0 : state.FrameTick < state.TicksPerFrame);
    }
}
