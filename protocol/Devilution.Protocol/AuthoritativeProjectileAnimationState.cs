using Devilution.Protocol.V1;

namespace Devilution.Protocol;

/** Structural admission for the additive, live-only native missile cursor. */
public static class AuthoritativeProjectileAnimationState
{
    public static bool IsValid(ProjectileAnimationSnapshot? a) => a is null || a.Graphic < 59 && a.Direction < 16
        && a.LightOffsetX is >= sbyte.MinValue and <= sbyte.MaxValue && a.LightOffsetY is >= sbyte.MinValue and <= sbyte.MaxValue
        && a.HasSpriteOffsetX == a.HasSpriteOffsetY
        && (!a.HasSpriteOffsetX || a.SpriteOffsetX is >= sbyte.MinValue and <= sbyte.MaxValue && a.SpriteOffsetY is >= sbyte.MinValue and <= sbyte.MaxValue)
        && a.LightRadius <= 15 && a.FrameCount is >= 1 and <= 64 && a.Frame < a.FrameCount && a.TicksPerFrame <= 255
        && (a.TicksPerFrame == 0 ? a.FrameTick == 0 : a.FrameTick < a.TicksPerFrame);
    public static bool HasValidSpriteOffset(ProjectileSnapshot p) => p.NativeAnimation is not { HasSpriteOffsetX: true } a
        || p.Phase == 1 && (p.NativeMissileId == "Fireball" && p.Behavior == (int)AuthoritativeProjectileBehavior.Fireball
            || p.NativeMissileId == "ChargedBolt" && p.Behavior == (int)AuthoritativeProjectileBehavior.MonsterChargedBolt
                && a.SpriteOffsetX == 0 && a.SpriteOffsetY == 0);

    public static void Validate(ProjectileAnimationSnapshot? a)
    {
        if (!IsValid(a)) throw new InvalidDataException("The authoritative snapshot contains an invalid native missile animation cursor.");
    }
}
