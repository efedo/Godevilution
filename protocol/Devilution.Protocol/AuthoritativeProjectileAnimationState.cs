using Devilution.Protocol.V1;

namespace Devilution.Protocol;

/** Structural admission for the additive, live-only native missile cursor. */
public static class AuthoritativeProjectileAnimationState
{
    public static bool IsValid(ProjectileAnimationSnapshot? a) => a is null || a.Graphic < 59 && a.Direction < 16
        && a.LightOffsetX is >= sbyte.MinValue and <= sbyte.MaxValue && a.LightOffsetY is >= sbyte.MinValue and <= sbyte.MaxValue
        && a.LightRadius <= 15 && a.FrameCount is >= 1 and <= 64 && a.Frame < a.FrameCount && a.TicksPerFrame <= 255
        && (a.TicksPerFrame == 0 ? a.FrameTick == 0 : a.FrameTick < a.TicksPerFrame);
    public static void Validate(ProjectileAnimationSnapshot? a)
    {
        if (!IsValid(a)) throw new InvalidDataException("The authoritative snapshot contains an invalid native missile animation cursor.");
    }
}
