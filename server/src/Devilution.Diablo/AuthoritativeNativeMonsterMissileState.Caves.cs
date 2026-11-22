namespace Devilution.Diablo;

public sealed partial record AuthoritativeNativeMonsterMissileState
{
    internal bool IsCavesMissile => Kind is >= AuthoritativeNativeMonsterMissileKind.ThinLightningControl and <= AuthoritativeNativeMonsterMissileKind.Rhino;

    /** A native monster controller/segment has a closed payload; player spell state cannot be attached to it. */
    private void ValidateCavesPayload(DiabloProjectileState p)
    {
        var canonical = new DiabloProjectileState(p.EntityId, p.SourceEntityId, p.TargetEntityId, p.SpellId,
            p.LevelId, p.PositionX, p.PositionY, p.TargetX, p.TargetY, p.Damage, p.DamageType, 0, p.RemainingTicks) {
            NativeAnimation = p.NativeAnimation, NativeDrawFlag = p.NativeDrawFlag,
            Behavior = p.Behavior, NativeMissileId = p.NativeMissileId, Phase = p.Phase,
            StartX = p.StartX, StartY = p.StartY, TraveledX = p.TraveledX, TraveledY = p.TraveledY,
            VelocityX = p.VelocityX, VelocityY = p.VelocityY, OriginalDirection = p.OriginalDirection,
            PathIndex = p.PathIndex, PathTicks = p.PathTicks, Speed = p.Speed, ImpactLifetime = 0,
            ApocalypseHit = Kind == AuthoritativeNativeMonsterMissileKind.DiabloApocalypseBoom && p.ApocalypseHit,
            NativeMonsterMissile = this,
        };
        if (p != canonical) throw new InvalidDataException("A native monster missile contains unrelated spell state.");
    }

    private void ValidateCavesShape(AuthoritativeProjectile p)
    {
        var (behavior, damageType, speed, maximumDuration, sourceValid) = Kind switch {
            AuthoritativeNativeMonsterMissileKind.ThinLightningControl => (AuthoritativeProjectileBehavior.Lightning, AuthoritativeDamageType.Lightning, 32, 256, SourceNativeTypeId is >= 76 and <= 79),
            AuthoritativeNativeMonsterMissileKind.ThinLightning => (AuthoritativeProjectileBehavior.LightningSegment, AuthoritativeDamageType.Lightning, 0, 10, SourceNativeTypeId is >= 76 and <= 79),
            AuthoritativeNativeMonsterMissileKind.InfernoControl => (AuthoritativeProjectileBehavior.InfernoController, AuthoritativeDamageType.Fire, 32, 256, SourceNativeTypeId is >= 85 and <= 88),
            AuthoritativeNativeMonsterMissileKind.Inferno => (AuthoritativeProjectileBehavior.InfernoSegment, AuthoritativeDamageType.Fire, 0, 30, SourceNativeTypeId is >= 85 and <= 88),
            AuthoritativeNativeMonsterMissileKind.BloodStar => (AuthoritativeProjectileBehavior.BloodStar, AuthoritativeDamageType.Magic, 16, 256, SourceNativeTypeId is 44 or >= 101 and <= 104),
            AuthoritativeNativeMonsterMissileKind.BloodStarExplosion => (AuthoritativeProjectileBehavior.BloodStar, AuthoritativeDamageType.Magic, 0, SourceNativeTypeId is 102 or 103 or 104 ? 6 : 7, SourceNativeTypeId is 44 or >= 101 and <= 104),
            AuthoritativeNativeMonsterMissileKind.Rhino => (AuthoritativeProjectileBehavior.SnakeCharge, AuthoritativeDamageType.Physical, 18, 256, SourceNativeTypeId is >= 64 and <= 67 or >= 89 and <= 92),
            _ => throw new InvalidDataException("A native Caves missile kind is invalid."),
        };
        var explosion = Kind == AuthoritativeNativeMonsterMissileKind.BloodStarExplosion;
        var maximumChargeTicks = SourceNativeTypeId is >= 64 and <= 67 ? 512 : 6;
        if (!sourceValid || p.SpellId == 0 || p.SourceEntityId == 0 || p.LevelId == 0
            || p.Behavior != behavior || p.DamageType != damageType || p.Speed != speed
            || p.Phase != (explosion ? AuthoritativeProjectilePhase.Impact : AuthoritativeProjectilePhase.Travel)
            || p.RemainingTicks == 0 || p.RemainingTicks > maximumDuration
            || (uint)p.PositionX >= 112 || (uint)p.PositionY >= 112
            || (uint)p.StartX >= 112 || (uint)p.StartY >= 112
            || (uint)p.TargetX >= 112 || (uint)p.TargetY >= 112
            || p.OriginalDirection is < 0 or > 7 || p.ImpactLifetime != 0 || p.AreaRadius != 0
            || p.Damage is < 0 or > 20000
            || p.PathIndex < 0 || p.PathIndex > (Kind == AuthoritativeNativeMonsterMissileKind.InfernoControl ? 2 : 0)
            || p.PathTicks < 0 || p.PathTicks > (Kind == AuthoritativeNativeMonsterMissileKind.Rhino ? maximumChargeTicks : 0)
            || Kind == AuthoritativeNativeMonsterMissileKind.Rhino && (MissileDistance != p.PathTicks || p.Damage != 0 || p.RemainingTicks != 256)
            || Kind is AuthoritativeNativeMonsterMissileKind.ThinLightningControl or AuthoritativeNativeMonsterMissileKind.InfernoControl && p.Damage != 0
            || explosion && p.Damage != 0
            || speed == 0 && (p.VelocityX != 0 || p.VelocityY != 0))
            throw new InvalidDataException("A native Caves monster missile is outside its native lifecycle.");
        var tile = DiabloCombatCommandProcessor.NativeTrapArrowTile(p.StartX, p.StartY, p.TraveledX, p.TraveledY);
        var drawX = 0; var drawY = 0;
        if (Kind == AuthoritativeNativeMonsterMissileKind.Rhino) {
            (drawX, drawY) = p.OriginalDirection switch { 6 => (1, 0), 2 => (0, 1), 0 or 1 or 7 => (1, 1), _ => (0, 0) };
            if (p.TraveledX != (long)p.VelocityX * p.PathTicks || p.TraveledY != (long)p.VelocityY * p.PathTicks)
                throw new InvalidDataException("A native Rhino missile changed its fixed-point clock.");
        }
        if ((p.PositionX != tile.X || p.PositionY != tile.Y)
            && (p.PositionX != tile.X + drawX || p.PositionY != tile.Y + drawY))
            throw new InvalidDataException("A native monster missile tile disagrees with its fixed-point offset.");
        if (Kind is AuthoritativeNativeMonsterMissileKind.ThinLightning or AuthoritativeNativeMonsterMissileKind.Inferno
            && (p.TargetX != p.StartX || p.TargetY != p.StartY)
            || explosion && (p.TargetX != p.PositionX || p.TargetY != p.PositionY))
            throw new InvalidDataException("A native child missile changed its inherited aim.");
        if (Kind is AuthoritativeNativeMonsterMissileKind.ThinLightningControl or AuthoritativeNativeMonsterMissileKind.InfernoControl
            or AuthoritativeNativeMonsterMissileKind.BloodStar) {
            var elapsed = 256 - (int)p.RemainingTicks;
            if (Kind == AuthoritativeNativeMonsterMissileKind.ThinLightningControl) {
                if (elapsed % 2 != 0) throw new InvalidDataException("A native Lightning controller lost its double decrement.");
                elapsed /= 2;
            }
            if (p.TraveledX != (long)p.VelocityX * elapsed || p.TraveledY != (long)p.VelocityY * elapsed)
                throw new InvalidDataException("A native monster missile changed its flight clock.");
        }
        if (speed > 0) {
            var velocity = Devilution.Engine.DeterministicGridVelocity.CalculateNative(p.StartX, p.StartY, p.TargetX, p.TargetY, speed);
            if (p.VelocityX != velocity.X || p.VelocityY != velocity.Y)
                throw new InvalidDataException("A native monster missile changed its native velocity.");
        }
    }
}
