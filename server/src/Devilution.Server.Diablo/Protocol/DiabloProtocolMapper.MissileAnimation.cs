using Devilution.Protocol.V1;

namespace Devilution.Server.Protocol;

internal static partial class DiabloProtocolMapper
{
    internal static void ClearLiveMissilePresentation(Snapshot snapshot)
    {
        foreach (var projectile in snapshot.Projectiles) {
            projectile.NativeAnimation = null;
            projectile.PresentationKind = ResolveProjectilePresentationKind((Devilution.Diablo.AuthoritativeProjectileBehavior)projectile.Behavior,
                (Devilution.Diablo.AuthoritativeProjectilePhase)projectile.Phase, (Devilution.Diablo.AuthoritativeDamageType)projectile.DamageType);
        }
    }
    private static DiabloProjectileAnimationState? RestoreMissileAnimation(ProjectileAnimationSnapshot? state)
    {
        Devilution.Protocol.AuthoritativeProjectileAnimationState.Validate(state);
        if (state is null) return null;
        if (!Devilution.Diablo.NativeMissileGraphics.TryGet((int)state.Graphic, out var d)
            || state.Direction >= d.Groups || state.FrameCount != d.Lengths[(int)state.Direction])
            throw new InvalidDataException("Native missile animation does not match its graphic's frame group.");
        return new((int)state.Graphic, (int)state.Direction, (int)state.Frame, (int)state.FrameTick,
            (int)state.TicksPerFrame, (int)state.FrameCount, state.Reverse, state.Loop, (int)state.LightRadius, state.LightOffsetX, state.LightOffsetY,
            state.HasSpriteOffsetX ? state.SpriteOffsetX : null, state.HasSpriteOffsetY ? state.SpriteOffsetY : null);
    }
    private static ProjectileAnimationSnapshot? ProjectMissileAnimation(DiabloProjectileAnimationState? state)
    {
        if (state is null) return null;
        var result = new ProjectileAnimationSnapshot {
            Graphic = checked((uint)state.Graphic), Direction = checked((uint)state.Direction), Frame = checked((uint)state.Frame),
            FrameTick = checked((uint)state.FrameTick), TicksPerFrame = checked((uint)state.TicksPerFrame),
            FrameCount = checked((uint)state.FrameCount), Reverse = state.Reverse, Loop = state.Loop, LightRadius = checked((uint)state.LightRadius),
            LightOffsetX = state.LightOffsetX, LightOffsetY = state.LightOffsetY,
        };
        if (state.SpriteOffsetX is { } x) result.SpriteOffsetX = x;
        if (state.SpriteOffsetY is { } y) result.SpriteOffsetY = y;
        Devilution.Protocol.AuthoritativeProjectileAnimationState.Validate(result);
        return result;
    }
}
