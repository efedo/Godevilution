namespace Devilution.Diablo;

internal sealed partial class AuthoritativeNativeMissilePresentation
{
    private int lightRadius, wallLightCounter, explosionLightCounter, guardianLightCounter = 1;
    private bool lightStarted;
    // missiles.cpp ExpLight arrays in ProcessFireWall/FlameWave and ProcessMissileExplosion.
    private static ReadOnlySpan<int> WallLight => [2, 3, 4, 5, 5, 6, 7, 8, 9, 10, 11, 12];
    private static ReadOnlySpan<int> ExplosionLight => [9, 10, 11, 12, 11, 10, 8, 6, 4, 2, 1, 0, 0, 0, 0];
    private void InitializeLight(AuthoritativeProjectile p)
    {
        lightStarted = p.ActivationDelayTicks == 0;
        lightRadius = lightStarted ? InitialLight(p) : 0;
    }
    /** Native Add* AddLight calls. Shared graphics do not imply shared lights (Nova/LightningWall emit none). */
    private static int InitialLight(AuthoritativeProjectile p) => p.Behavior switch {
        AuthoritativeProjectileBehavior.WeaponArrow => IsElementalArrow(p) ? 5 : 0,
        AuthoritativeProjectileBehavior.ChargedBolt or AuthoritativeProjectileBehavior.MonsterChargedBolt => 5,
        AuthoritativeProjectileBehavior.Firebolt or AuthoritativeProjectileBehavior.BloodStar => p.Phase == AuthoritativeProjectilePhase.Impact ? 0 : 8,
        AuthoritativeProjectileBehavior.Fireball or AuthoritativeProjectileBehavior.Elemental or AuthoritativeProjectileBehavior.HolyBolt
            or AuthoritativeProjectileBehavior.BoneSpirit => 8,
        AuthoritativeProjectileBehavior.GuardianController or AuthoritativeProjectileBehavior.InfernoSegment => 1,
        AuthoritativeProjectileBehavior.LightningSegment => 4,
        AuthoritativeProjectileBehavior.MonsterMagic => p.NativeMissileId switch {
            "Lightning" => 4,
            "MagmaBallExplosion" or "BloodStarExplosion" or "BloodStarBlueExplosion" or "BloodStarRedExplosion" or "BloodStarYellowExplosion" => 0,
            _ => p.Phase == AuthoritativeProjectilePhase.Impact ? 0 : 8,
        },
        _ => 0,
    };
    private static bool IsElementalArrow(AuthoritativeProjectile p)
        => p.ElementalFireDamage > 0 || p.ElementalLightningDamage > 0 || p.NativeMissileId == "FireArrow";

    /** Native Process* light calls run before ProcessMissiles advances the animation frame. No gameplay/RNG state changes. */
    private void UpdateLight(AuthoritativeProjectile p, int previousGraphic, int previousFrame, int previousDirection)
    {
        if (!lightStarted) { lightRadius = InitialLight(p); lightStarted = true; }
        if (p.RemainingTicks == 0) { lightRadius = 0; return; } // AddUnLight; removed missiles are absent from publication.
        if (p.Behavior is AuthoritativeProjectileBehavior.Firebolt or AuthoritativeProjectileBehavior.BloodStar or AuthoritativeProjectileBehavior.MonsterMagic
            && graphic is (int)NativeMissileGraphic.MagmaBallExplosion or (int)NativeMissileGraphic.BloodStarExplosion
                or (int)NativeMissileGraphic.BloodStarBlueExplosion or (int)NativeMissileGraphic.BloodStarRedExplosion or (int)NativeMissileGraphic.BloodStarYellowExplosion) {
            if (previousGraphic != graphic) explosionLightCounter = 0;
            lightRadius = ExplosionLight[Math.Min(explosionLightCounter++, ExplosionLight.Length - 1)];
            return;
        }
        switch (p.Behavior) {
        case AuthoritativeProjectileBehavior.WeaponArrow:
            if (IsElementalArrow(p)) lightRadius = previousGraphic is (int)NativeMissileGraphic.ChargedBolt or (int)NativeMissileGraphic.MagmaBallExplosion ? previousFrame + 6 : 5;
            break;
        case AuthoritativeProjectileBehavior.ChargedBolt: case AuthoritativeProjectileBehavior.MonsterChargedBolt:
            lightRadius = p.Phase == AuthoritativeProjectilePhase.Impact ? 8 : 5;
            break;
        case AuthoritativeProjectileBehavior.Fireball:
            // ProcessFireball changes the light to its final flight frame on collision, then retains it throughout BigExplosion.
            if (previousGraphic != (int)NativeMissileGraphic.BigExplosion && graphic == (int)NativeMissileGraphic.BigExplosion)
                lightRadius = previousFrame + 1;
            break;
        case AuthoritativeProjectileBehavior.Elemental:
            if (previousGraphic == (int)NativeMissileGraphic.BigExplosion) lightRadius = previousFrame + 1;
            break;
        case AuthoritativeProjectileBehavior.BoneSpirit:
            if (previousDirection == 8) lightRadius = previousFrame + 1;
            break;
        case AuthoritativeProjectileBehavior.HolyBolt:
            if (previousGraphic == (int)NativeMissileGraphic.HolyBoltExplosion) lightRadius = previousFrame + 8;
            break;
        case AuthoritativeProjectileBehavior.FireWallSegment:
            if (p.DamageType == AuthoritativeDamageType.Lightning) { lightRadius = 0; break; }
            if (direction == 0 && wallLightCounter <= 22) {
                lightRadius = WallLight[11 - Math.Abs(wallLightCounter - 11)]; wallLightCounter++;
            }
            break;
        case AuthoritativeProjectileBehavior.FlameWaveSegment:
            lightRadius = WallLight[(int)Math.Min(age - 1, 11)];
            break;
        case AuthoritativeProjectileBehavior.GuardianController:
            guardianLightCounter += reverse ? -1 : 1;
            if (guardianLightCounter > 15) guardianLightCounter = 15;
            else if (guardianLightCounter > 0) lightRadius = guardianLightCounter;
            break;
        case AuthoritativeProjectileBehavior.InfernoSegment:
            if (age >= (initialDuration > 20 ? initialDuration - 20 : 0)) {
                var nativeFrame = frame + 1;
                lightRadius = nativeFrame > 11 ? 24 - nativeFrame : nativeFrame;
            }
            break;
        }
    }
}
