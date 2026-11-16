using Devilution.Protocol.V1;

namespace Devilution.Protocol;

/** Existing wire behaviors with their native monster-only controller/segment and Succubus colour names. */
public static class NativeMonsterMissileIdentity
{
    public static bool IsCavesIdentity(ProjectileSnapshot p)
    {
        if (p.SpellId == 0 || p.AreaRadius != 0 || p.Phase is < 0 or > 1) return false;
        return ((AuthoritativeProjectileBehavior)p.Behavior, p.NativeMissileId) switch {
            (AuthoritativeProjectileBehavior.Lightning, "ThinLightningControl") => p.Phase == 0 && p.DamageType == 2 && p.NativeVisual == NativeProjectileVisual.Lightning,
            (AuthoritativeProjectileBehavior.LightningSegment, "ThinLightning") => p.Phase == 0 && p.DamageType == 2 && p.NativeVisual == NativeProjectileVisual.ThinLightning,
            (AuthoritativeProjectileBehavior.InfernoController, "InfernoControl") => p.Phase == 0 && p.DamageType == 1 && p.NativeVisual == NativeProjectileVisual.Unspecified,
            (AuthoritativeProjectileBehavior.InfernoSegment, "Inferno") => p.Phase == 0 && p.DamageType == 1 && p.NativeVisual == NativeProjectileVisual.Inferno,
            (AuthoritativeProjectileBehavior.SnakeCharge, "Rhino") => p.Phase == 0 && p.DamageType == 0 && p.NativeVisual == NativeProjectileVisual.Unspecified,
            (AuthoritativeProjectileBehavior.BloodStar, "BloodStar" or "BloodStarBlue" or "BloodStarRed" or "BloodStarYellow")
                => p.Phase == 0 && p.DamageType == 3 && p.NativeVisual == NativeProjectileVisual.BloodStar,
            (AuthoritativeProjectileBehavior.BloodStar, "BloodStarExplosion" or "BloodStarBlueExplosion" or "BloodStarRedExplosion" or "BloodStarYellowExplosion")
                => p.Phase == 1 && p.DamageType == 3 && p.NativeVisual == NativeProjectileVisual.BloodStar,
            _ => false,
        };
    }
}
