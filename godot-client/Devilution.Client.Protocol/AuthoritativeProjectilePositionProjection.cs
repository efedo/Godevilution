using Devilution.Protocol.V1;

namespace Devilution.Client.Protocol;

/** Native trajectory placement and reset boundaries for presented projectiles. */
public static class AuthoritativeProjectilePositionProjection
{
    /** world_renderer.cpp UpdateMissilePositionForRendering: 16.16 isometric pixels plus bounded presentation progress. */
    public static ClientPresentationPosition ResolvePresentation(ProjectileSnapshot projectile, ulong snapshotTick, double presentationTick)
    {
        ArgumentNullException.ThrowIfNull(projectile);
        if (projectile.Phase != 0 || projectile.ActivationDelayTicks != 0
            || projectile.VelocityX == 0 && projectile.VelocityY == 0 && projectile.TraveledX == 0 && projectile.TraveledY == 0)
            return new(projectile.PositionX, projectile.PositionY);
        var elapsed = double.IsFinite(presentationTick)
            ? Math.Clamp(presentationTick - snapshotTick, 0, Math.Max(0, (double)projectile.RemainingTicks - 1)) : 0;
        var x = (projectile.TraveledX + projectile.VelocityX * elapsed) / 65536d;
        var y = (projectile.TraveledY + projectile.VelocityY * elapsed) / 65536d;
        return new(projectile.StartX + (2 * y + x) / 64, projectile.StartY + (2 * y - x) / 64);
    }

    /** Returns true when a cached projectile position must snap to the next state. */
    public static bool RequiresPresentationReset(
        ProjectileSnapshot previous,
        ProjectileSnapshot next)
    {
        ArgumentNullException.ThrowIfNull(previous);
        ArgumentNullException.ThrowIfNull(next);

        return previous.EntityId != next.EntityId
            || AuthoritativeEntityPositionProjection.RequiresLevelReset(
                previous.LevelId,
                next.LevelId)
            || previous.Phase != next.Phase
            || previous.Behavior != next.Behavior
            || previous.PresentationKind != next.PresentationKind
            || previous.NativeVisual != next.NativeVisual
            || previous.NativeMissileId != next.NativeMissileId;
    }
}
