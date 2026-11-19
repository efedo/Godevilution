namespace Devilution.Diablo;

internal sealed partial class AuthoritativeNativeMissilePresentation
{
    private int lightRadius, wallLightCounter, explosionLightCounter, guardianLightCounter = 1;
    private bool lightStarted, hasLight, processingTravel, moved, preservedLightOffset, heldLightTile;
    private int lightOffsetX, lightOffsetY, lightTileX, lightTileY, processingTileX, processingTileY;
    // missiles.cpp ExpLight arrays in ProcessFireWall/FlameWave and ProcessMissileExplosion.
    private static ReadOnlySpan<int> WallLight => [2, 3, 4, 5, 5, 6, 7, 8, 9, 10, 11, 12];
    private static ReadOnlySpan<int> ExplosionLight => [9, 10, 11, 12, 11, 10, 8, 6, 4, 2, 1, 0, 0, 0, 0];
    private void InitializeLight(AuthoritativeProjectile p)
    {
        lightStarted = p.ActivationDelayTicks == 0;
        lightRadius = lightStarted ? InitialLight(p) : 0;
        hasLight = lightRadius != 0; lightOffsetX = lightOffsetY = 0;
        // AddInferno starts its delayed light at the parent's start; ProcessInferno moves it only after var2 expires.
        var delayedInferno = p.NativeMonsterMissile?.Kind == AuthoritativeNativeMonsterMissileKind.Inferno && p.RemainingTicks > 20;
        lightTileX = delayedInferno ? p.StartX : p.PositionX; lightTileY = delayedInferno ? p.StartY : p.PositionY;
    }
    /** ProcessFireball changes the light at the collision tile before changing the sprite's tile/offset. */
    internal void HoldImpactLightTile(AuthoritativeProjectile p)
    {
        UpdateLightOffset(p);
        lightTileX = p.PositionX; lightTileY = p.PositionY; heldLightTile = true;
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
        => p.NativePresentationArrowGraphic is { } selected
            ? selected is NativeMissileGraphic.FireArrow or NativeMissileGraphic.LightningArrow
            : p.ElementalFireDamage > 0 || p.ElementalLightningDamage > 0 || p.NativeMissileId == "FireArrow";

    /** players.cpp DoRangeAttack selects the missile before its damage roll. SpectralArrow is a Hellfire controller with no sprite of its own. */
    internal static NativeMissileGraphic? ArrowGraphic(uint equipmentFlags)
        => (equipmentFlags & (AuthoritativeEquipmentElementalDamageRules.FireArrowsFlag | AuthoritativeEquipmentElementalDamageRules.LightningArrowsFlag)) switch {
            0 => NativeMissileGraphic.Arrow,
            AuthoritativeEquipmentElementalDamageRules.FireArrowsFlag => NativeMissileGraphic.FireArrow,
            AuthoritativeEquipmentElementalDamageRules.LightningArrowsFlag => NativeMissileGraphic.LightningArrow,
            _ => null,
        };

    internal void ObserveMovement() => moved = true;
    internal void PreserveLightOffset(AuthoritativeProjectile p)
    {
        UpdateLightOffset(p); preservedLightOffset = true;
    }

    /** missiles.cpp UpdateMissilePos, displacement.hpp screenToMissile/screenToLight. AddLight initializes zero; ChangeLight preserves it. */
    private void UpdateLightOffset(AuthoritativeProjectile p)
    {
        if (!hasLight || !processingTravel || !moved || preservedLightOffset) return;
        var moves = p.Behavior is AuthoritativeProjectileBehavior.WeaponArrow or AuthoritativeProjectileBehavior.ChargedBolt
            or AuthoritativeProjectileBehavior.MonsterChargedBolt or AuthoritativeProjectileBehavior.Firebolt
            or AuthoritativeProjectileBehavior.Fireball or AuthoritativeProjectileBehavior.HolyBolt or AuthoritativeProjectileBehavior.BloodStar
            or AuthoritativeProjectileBehavior.BoneSpirit or AuthoritativeProjectileBehavior.Elemental or AuthoritativeProjectileBehavior.FlameWaveSegment
            || p.Behavior == AuthoritativeProjectileBehavior.MonsterMagic && p.NativeMissileId is not ("Lightning" or "MagmaBallExplosion"
                or "BloodStarExplosion" or "BloodStarBlueExplosion" or "BloodStarRedExplosion" or "BloodStarYellowExplosion");
        if (!moves) return; // Stationary Lightning/Inferno keep AddLight's zero even when their sprite inherits traveled/offset from a parent.
        var pixelsX = p.TraveledX >> 16; var pixelsY = p.TraveledY >> 16;
        var x = 2 * pixelsY + pixelsX; var y = 2 * pixelsY - pixelsX;
        var tileX = (x + (x >= 0 ? 32 : -32)) / 64; var tileY = (y + (y >= 0 ? 32 : -32)) / 64;
        lightOffsetX = x / 8 - tileX * 8; lightOffsetY = y / 8 - tileY * 8;
    }

    /** ChangeLight moves the native light independently of UpdateMissilePos / the published sprite tile. */
    private void UpdateLightTile(AuthoritativeProjectile p)
    {
        if (heldLightTile) return;
        if (p.NativeMonsterMissile?.Kind == AuthoritativeNativeMonsterMissileKind.Inferno && p.RemainingTicks > 20) return;
        // ProcessElemental caches missilePosition before movement and passes that position to ChangeLight.
        if (p.Behavior == AuthoritativeProjectileBehavior.Elemental && processingTravel) {
            lightTileX = processingTileX; lightTileY = processingTileY;
        } else if (!(processingTravel && p.Phase == AuthoritativeProjectilePhase.Impact
            && p.Behavior is AuthoritativeProjectileBehavior.WeaponArrow or AuthoritativeProjectileBehavior.HolyBolt)) {
            // ProcessElementalArrow / ProcessHolyBolt defer ChangeLight until the next impact tick.
            lightTileX = p.PositionX; lightTileY = p.PositionY;
        }
    }

    /** Existing signed-byte wire offsets are relative to the published tile, not the native light's private tile. */
    private (int X, int Y) PublishedLightOffset(AuthoritativeProjectile p)
        => lightRadius == 0 ? (0, 0) : (lightOffsetX + (lightTileX - p.PositionX) * 8, lightOffsetY + (lightTileY - p.PositionY) * 8);

    /** Native Process* light calls run before ProcessMissiles advances the animation frame. No gameplay/RNG state changes. */
    private void UpdateLight(AuthoritativeProjectile p, int previousGraphic, int previousFrame, int previousDirection)
    {
        if (!lightStarted) { lightRadius = InitialLight(p); lightStarted = true; }
        if (p.RemainingTicks == 0) { lightRadius = 0; hasLight = false; lightOffsetX = lightOffsetY = 0; return; } // AddUnLight; removed missiles are absent from publication.
        if (p.Behavior is AuthoritativeProjectileBehavior.Firebolt or AuthoritativeProjectileBehavior.BloodStar or AuthoritativeProjectileBehavior.MonsterMagic
            && graphic is (int)NativeMissileGraphic.MagmaBallExplosion or (int)NativeMissileGraphic.BloodStarExplosion
                or (int)NativeMissileGraphic.BloodStarBlueExplosion or (int)NativeMissileGraphic.BloodStarRedExplosion or (int)NativeMissileGraphic.BloodStarYellowExplosion) {
            if (previousGraphic != graphic) explosionLightCounter = 0;
            if (explosionLightCounter == 0) { hasLight = true; lightOffsetX = lightOffsetY = 0; lightTileX = p.PositionX; lightTileY = p.PositionY; } // New AddLight after the parent's light expired.
            lightRadius = ExplosionLight[Math.Min(explosionLightCounter++, ExplosionLight.Length - 1)];
            return;
        }
        UpdateLightTile(p);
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
                if (wallLightCounter == 0) { hasLight = true; lightOffsetX = lightOffsetY = 0; }
                lightRadius = WallLight[11 - Math.Abs(wallLightCounter - 11)]; wallLightCounter++;
            }
            break;
        case AuthoritativeProjectileBehavior.FlameWaveSegment:
            if (age == 1) { hasLight = true; lightOffsetX = lightOffsetY = 0; } // First AddLight follows MoveMissile.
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
