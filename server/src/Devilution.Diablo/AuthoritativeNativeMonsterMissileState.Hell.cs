namespace Devilution.Diablo;

public sealed partial record AuthoritativeNativeMonsterMissileState
{
    internal bool IsHellMissile => Kind >= AuthoritativeNativeMonsterMissileKind.Firebolt;

    /** Native Counselor missile payloads; no player spell state or unrelated controller state is admitted. */
    private void ValidateHellShape(AuthoritativeProjectile p)
    {
        if (Kind == AuthoritativeNativeMonsterMissileKind.DiabloApocalypseBoom) {
            if (SourceNativeTypeId != AuthoritativeDiabloQuads.NativeType || p.LevelId != AuthoritativeDiabloQuads.Level
                || p.Behavior != AuthoritativeProjectileBehavior.ApocalypseBoom || p.SpellId == 0 || p.TargetEntityId == 0
                || p.Phase != AuthoritativeProjectilePhase.Travel || p.RemainingTicks is 0 or > AuthoritativeDiabloQuads.BoomLifetime
                || p.Damage != AuthoritativeDiabloQuads.BoomDamage || p.DamageType != AuthoritativeDamageType.Physical
                || p.Speed != 0 || p.AreaRadius != 0 || p.ImpactLifetime != 0 || p.OriginalDirection != 0
                || p.VelocityX != 0 || p.VelocityY != 0 || p.TraveledX != 0 || p.TraveledY != 0
                || p.PathIndex != 0 || p.PathTicks != 0 || LastCollisionTargetHash != 0
                || (uint)p.PositionX >= 112 || (uint)p.PositionY >= 112
                || (p.StartX, p.StartY) != (p.PositionX, p.PositionY) || (p.TargetX, p.TargetY) != (p.PositionX, p.PositionY))
                throw new InvalidDataException("Diablo's native Apocalypse Boom changed its caster, tile or duration.");
            return;
        }
        var impact = p.Phase == AuthoritativeProjectilePhase.Impact;
        var (behavior, element, speed, lifetime) = Kind switch {
            AuthoritativeNativeMonsterMissileKind.Firebolt => (AuthoritativeProjectileBehavior.Firebolt, AuthoritativeDamageType.Fire, 26, 256),
            AuthoritativeNativeMonsterMissileKind.FireboltExplosion => (AuthoritativeProjectileBehavior.Firebolt, AuthoritativeDamageType.Fire, 0, 10),
            AuthoritativeNativeMonsterMissileKind.ChargedBolt => (AuthoritativeProjectileBehavior.MonsterChargedBolt, AuthoritativeDamageType.Lightning, 8, impact ? 8 : 256),
            AuthoritativeNativeMonsterMissileKind.LightningControl => (AuthoritativeProjectileBehavior.Lightning, AuthoritativeDamageType.Lightning, 32, 256),
            AuthoritativeNativeMonsterMissileKind.CounselorLightning => (AuthoritativeProjectileBehavior.LightningSegment, AuthoritativeDamageType.Lightning, 0, 10),
            AuthoritativeNativeMonsterMissileKind.Fireball => (AuthoritativeProjectileBehavior.Fireball, AuthoritativeDamageType.Fire, 16, impact ? 14 : 256),
            AuthoritativeNativeMonsterMissileKind.FlashBottom => (AuthoritativeProjectileBehavior.FlashBottom, AuthoritativeDamageType.Magic, 0, 19),
            AuthoritativeNativeMonsterMissileKind.FlashTop => (AuthoritativeProjectileBehavior.FlashTop, AuthoritativeDamageType.Magic, 0, 19),
            _ => throw new InvalidDataException("A native Hell monster missile kind is invalid."),
        };
        var intelligence = Kind switch {
            AuthoritativeNativeMonsterMissileKind.Firebolt or AuthoritativeNativeMonsterMissileKind.FireboltExplosion => 0,
            AuthoritativeNativeMonsterMissileKind.ChargedBolt => 1,
            AuthoritativeNativeMonsterMissileKind.LightningControl or AuthoritativeNativeMonsterMissileKind.CounselorLightning => 2,
            AuthoritativeNativeMonsterMissileKind.Fireball => 3,
            _ => SourceIntelligence,
        };
        if (SourceNativeTypeId is < 105 or > 108 || SourceIntelligence != intelligence || SourceIntelligence is < 0 or > 3
            || p.SourceEntityId == 0 || p.LevelId == 0 || p.SpellId == 0
            || p.Behavior != behavior || p.DamageType != element || p.Speed != speed
            || p.Phase is not (AuthoritativeProjectilePhase.Travel or AuthoritativeProjectilePhase.Impact)
            || impact && Kind is not (AuthoritativeNativeMonsterMissileKind.FireboltExplosion or AuthoritativeNativeMonsterMissileKind.Fireball or AuthoritativeNativeMonsterMissileKind.ChargedBolt)
            || !impact && Kind == AuthoritativeNativeMonsterMissileKind.FireboltExplosion
            || p.RemainingTicks is 0 || p.RemainingTicks > lifetime
            || (uint)p.PositionX >= 112 || (uint)p.PositionY >= 112
            || (uint)p.StartX >= 112 || (uint)p.StartY >= 112 || (uint)p.TargetX >= 112 || (uint)p.TargetY >= 112
            || p.OriginalDirection is < 0 or > 7 || p.AreaRadius != 0 || p.ImpactLifetime != 0
            || p.Damage is < 0 or > 20000 || Kind == AuthoritativeNativeMonsterMissileKind.FireboltExplosion && p.Damage != 0
            || Kind == AuthoritativeNativeMonsterMissileKind.ChargedBolt && p.Damage != 15
            || (speed == 0 || impact) && (p.VelocityX != 0 || p.VelocityY != 0)
            || Kind != AuthoritativeNativeMonsterMissileKind.ChargedBolt && (p.PathIndex != 0 || p.PathTicks != 0)
            || Kind == AuthoritativeNativeMonsterMissileKind.ChargedBolt && (p.PathIndex is < 0 or > 15 || p.PathTicks is < 0 or > 16))
            throw new InvalidDataException("A native Hell monster missile changed its payload, source or native clock.");
        var tile = DiabloCombatCommandProcessor.NativeTrapArrowTile(p.StartX, p.StartY, p.TraveledX, p.TraveledY);
        // ProcessFireball can draw its explosion one South cell later, without changing traveled coordinates.
        var explosionSouth = impact && Kind == AuthoritativeNativeMonsterMissileKind.Fireball
            && p.PositionX == tile.X + 1 && p.PositionY == tile.Y + 1;
        if ((p.PositionX != tile.X || p.PositionY != tile.Y) && !explosionSouth)
            throw new InvalidDataException("A native Hell missile tile disagrees with its fixed-point displacement.");
        if (Kind is AuthoritativeNativeMonsterMissileKind.Firebolt or AuthoritativeNativeMonsterMissileKind.LightningControl
            || Kind == AuthoritativeNativeMonsterMissileKind.Fireball && !impact) {
            var velocity = Devilution.Engine.DeterministicGridVelocity.CalculateNative(p.StartX, p.StartY, p.TargetX, p.TargetY, speed);
            var elapsed = 256 - (int)p.RemainingTicks;
            if (Kind == AuthoritativeNativeMonsterMissileKind.LightningControl) {
                if (elapsed % 2 != 0) throw new InvalidDataException("A native Lightning controller lost its double decrement.");
                elapsed /= 2;
            }
            if ((p.VelocityX, p.VelocityY) != velocity
                || p.TraveledX != (long)p.VelocityX * elapsed || p.TraveledY != (long)p.VelocityY * elapsed)
                throw new InvalidDataException("A native Hell missile lost its native flight clock.");
        }
    }
}
