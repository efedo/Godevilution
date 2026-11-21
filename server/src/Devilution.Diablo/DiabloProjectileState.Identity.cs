namespace Devilution.Diablo;

/** Gameplay record identity stays unchanged when a live-only cursor or visibility changes. Wire equality still includes both. */
public sealed partial record DiabloProjectileState
{
    public bool Equals(DiabloProjectileState? other)
        => ReferenceEquals(this, other) || other is not null
            && EntityId == other.EntityId
            && SourceEntityId == other.SourceEntityId
            && TargetEntityId == other.TargetEntityId
            && SpellId == other.SpellId
            && LevelId == other.LevelId
            && PositionX == other.PositionX
            && PositionY == other.PositionY
            && TargetX == other.TargetX
            && TargetY == other.TargetY
            && Damage == other.Damage
            && DamageType == other.DamageType
            && AreaRadius == other.AreaRadius
            && RemainingTicks == other.RemainingTicks
            && Behavior == other.Behavior
            && NativeMissileId == other.NativeMissileId
            && Phase == other.Phase
            && StartX == other.StartX
            && StartY == other.StartY
            && TraveledX == other.TraveledX
            && TraveledY == other.TraveledY
            && VelocityX == other.VelocityX
            && VelocityY == other.VelocityY
            && OriginalDirection == other.OriginalDirection
            && PathIndex == other.PathIndex
            && PathTicks == other.PathTicks
            && Speed == other.Speed
            && ImpactLifetime == other.ImpactLifetime
            && ResistantDamageDivisor == other.ResistantDamageDivisor
            && EffectiveSpellLevel == other.EffectiveSpellLevel
            && LastCollisionTargetEntityId == other.LastCollisionTargetEntityId
            && WallLeftX == other.WallLeftX
            && WallLeftY == other.WallLeftY
            && WallRightX == other.WallRightX
            && WallRightY == other.WallRightY
            && WallLeftDirection == other.WallLeftDirection
            && WallRightDirection == other.WallRightDirection
            && WallLeftStopped == other.WallLeftStopped
            && WallRightStopped == other.WallRightStopped
            && WallHitDirection == other.WallHitDirection
            && ApocalypseScanX == other.ApocalypseScanX
            && ApocalypseScanY == other.ApocalypseScanY
            && ApocalypseHit == other.ApocalypseHit
            && RingOfFireLimitReached == other.RingOfFireLimitReached
            && GuardianState == other.GuardianState
            && ElementalOriginX == other.ElementalOriginX
            && ElementalOriginY == other.ElementalOriginY
            && DamageQ6 == other.DamageQ6
            && ElementalFireDamage == other.ElementalFireDamage
            && ElementalLightningDamage == other.ElementalLightningDamage
            && AttackHit == other.AttackHit
            && NativeWeaponArrow == other.NativeWeaponArrow
            && AuthoredArrowDistance == other.AuthoredArrowDistance
            && NativeTrapArrow == other.NativeTrapArrow
            && NativeMonsterMissile == other.NativeMonsterMissile
            && PerilSelfDamageQ6 == other.PerilSelfDamageQ6
            && DoppelgangerProc == other.DoppelgangerProc
            && ActivationDelayTicks == other.ActivationDelayTicks
            && DamageMinimum == other.DamageMinimum
            && DamageMaximum == other.DamageMaximum;

    public override int GetHashCode()
    {
        var hash = new HashCode();
        hash.Add(EntityId);
        hash.Add(SourceEntityId);
        hash.Add(TargetEntityId);
        hash.Add(SpellId);
        hash.Add(LevelId);
        hash.Add(PositionX);
        hash.Add(PositionY);
        hash.Add(TargetX);
        hash.Add(TargetY);
        hash.Add(Damage);
        hash.Add(DamageType);
        hash.Add(AreaRadius);
        hash.Add(RemainingTicks);
        hash.Add(Behavior);
        hash.Add(NativeMissileId);
        hash.Add(Phase);
        hash.Add(StartX);
        hash.Add(StartY);
        hash.Add(TraveledX);
        hash.Add(TraveledY);
        hash.Add(VelocityX);
        hash.Add(VelocityY);
        hash.Add(OriginalDirection);
        hash.Add(PathIndex);
        hash.Add(PathTicks);
        hash.Add(Speed);
        hash.Add(ImpactLifetime);
        hash.Add(ResistantDamageDivisor);
        hash.Add(EffectiveSpellLevel);
        hash.Add(LastCollisionTargetEntityId);
        hash.Add(WallLeftX);
        hash.Add(WallLeftY);
        hash.Add(WallRightX);
        hash.Add(WallRightY);
        hash.Add(WallLeftDirection);
        hash.Add(WallRightDirection);
        hash.Add(WallLeftStopped);
        hash.Add(WallRightStopped);
        hash.Add(WallHitDirection);
        hash.Add(ApocalypseScanX);
        hash.Add(ApocalypseScanY);
        hash.Add(ApocalypseHit);
        hash.Add(RingOfFireLimitReached);
        hash.Add(GuardianState);
        hash.Add(ElementalOriginX);
        hash.Add(ElementalOriginY);
        hash.Add(DamageQ6);
        hash.Add(ElementalFireDamage);
        hash.Add(ElementalLightningDamage);
        hash.Add(AttackHit);
        hash.Add(NativeWeaponArrow);
        if (AuthoredArrowDistance.HasValue)
            hash.Add(AuthoredArrowDistance.Value);
        hash.Add(NativeTrapArrow);
        hash.Add(NativeMonsterMissile);
        hash.Add(PerilSelfDamageQ6);
        hash.Add(DoppelgangerProc);
        hash.Add(ActivationDelayTicks);
        hash.Add(DamageMinimum);
        hash.Add(DamageMaximum);
        return hash.ToHashCode();
    }
}
