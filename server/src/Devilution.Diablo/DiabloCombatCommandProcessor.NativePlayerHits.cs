using Devilution.Engine;

namespace Devilution.Diablo;

public sealed partial class DiabloCombatCommandProcessor
{
    /** players.cpp PlrHitPlr: hit and possible block precede damage, critical, steal and startHit's voice. */
    private bool ResolveNativePlayerMeleeHit(
        AuthoritativePlayerState attacker, AuthoritativePlayerClassDefinition attackerClass,
        AuthoritativePlayerState target, IReadOnlyList<AuthoritativePlayerState> players,
        ulong tick, List<DiabloGameplayEvent> events)
    {
        var targetClass = GetPlayerClass(target);
        var (percent, flat, hitBonus, _) = PhysicalEquipmentBonuses(attacker);
        var hitChance = Math.Clamp(checked(attackerClass.CalculatePhysicalToHit(
            attacker.CharacterLevel, attacker.Attributes.Dexterity.Current, ranged: false)
            + hitBonus - target.ArmorClass), 5, 95);
        var hitRoll = random.GenerateRnd(100);
        var blockRoll = CanRollPlayerBlock(target) ? random.GenerateRnd(100) : 100;
        if (hitRoll >= hitChance)
            return false;

        var blockChance = Math.Clamp(target.Attributes.Dexterity.Current + (targetClass?.BaseBlockChance ?? 0)
            + 2 * ((int)target.CharacterLevel - (int)attacker.CharacterLevel), 0, 100);
        if (blockRoll < blockChance) {
            UpdateFacingToward(target, attacker.PositionX, attacker.PositionY);
            StartBlock(target, targetClass, tick);
            return true;
        }

        var profile = NativePhysicalDamageProfile(attacker, attackerClass);
        var rolledDamage = random.RandomIntBetween(profile.MinimumDamage, profile.MaximumDamage);
        var damage = checked(rolledDamage + rolledDamage * percent / 100 + flat + profile.DamageModifier);
        if (attackerClass.Flags.HasFlag(DiabloPlayerClassFlags.CriticalStrike)
            && random.GenerateRnd(100) < (int)attacker.CharacterLevel)
            damage = checked(damage * 2);
        var damageQ6 = DeterministicFixedPointQ6.FromWhole(damage);
        if (damageQ6 > 0)
            ApplyPlayerAttackEffects(attacker, damageQ6, events);
        PlayNativePlayerHitSound(target);

        var result = playerDamage.Apply(target, Math.Max(0, damageQ6));
        if (result.IncomingDamageQ6 > 0)
            events.Add(new DiabloGameplayEvent(DiabloGameplayEventKind.Damage, attacker.EntityId, target.EntityId,
                DeterministicFixedPointQ6.ToWholeTruncated(result.IncomingDamageQ6)) { AmountQ6 = result.IncomingDamageQ6 });
        if (target.Life < DeterministicFixedPointQ6.Scale) {
            StartPlayerDeath(target, attacker.EntityId, tick, players, PlayerDeathReason.Player);
        } else if (ShouldStartHit(target, targetClass, damageQ6)) {
            StartHit(target, targetClass, tick, playSound: false);
        }

        return true;
    }

    /** missiles.cpp CheckMissileCol: TARGET_BOTH uses PlayerMHit without a monster source. */
    private void ResolveNativeWallPlayerHit(ulong tick, AuthoritativeProjectile wall, AuthoritativePlayerState target,
        IReadOnlyList<AuthoritativePlayerState> players, ICollection<DiabloDirectedGameplayEvent> events)
    {
        if (target.Life < DeterministicFixedPointQ6.Scale || IsPlayerProtectedByFlash(target))
            return;
        var hitRoll = random.GenerateRnd(100);
        // The native block roll precedes admission. Shifted damage ignores the result.
        if (CanRollPlayerBlock(target))
            _ = random.GenerateRnd(100);
        if (hitRoll >= 40)
            return;

        var damageQ6 = random.RandomIntBetween(wall.Damage, wall.Damage);
        if (HasUsableEquipmentFlag(target, AuthoritativeEquipmentIncomingDamageRules.HalfTrapDamageFlag))
            damageQ6 /= 2;
        damageQ6 = Math.Max(DeterministicFixedPointQ6.Scale,
            damageQ6 + AuthoritativeEquipmentIncomingDamageRules.ResolveGetHitBonus(target.Equipment));
        var targetClass = GetPlayerClass(target);
        var resistance = GetPlayerResistance(target, targetClass, wall.DamageType);
        if (resistance > 0)
            damageQ6 -= damageQ6 * resistance / 100;

        var result = playerDamage.Apply(target, damageQ6);
        if (result.IncomingDamageQ6 > 0)
            events.Add(new DiabloDirectedGameplayEvent(target,
                new DiabloGameplayEvent(DiabloGameplayEventKind.Damage, wall.SourceEntityId, target.EntityId,
                    DeterministicFixedPointQ6.ToWholeTruncated(result.IncomingDamageQ6)) { AmountQ6 = result.IncomingDamageQ6 }));
        if (target.Life < DeterministicFixedPointQ6.Scale) {
            StartPlayerDeath(target, wall.SourceEntityId, tick, players, PlayerDeathReason.Player);
            return;
        }

        // PlayerMHit uses Say when resisted and startHit otherwise, only for a survivor.
        PlayNativePlayerHitSound(target);
        if (resistance <= 0 && ShouldStartHit(target, targetClass, damageQ6))
            StartHit(target, targetClass, tick, playSound: false);
    }

    private bool CanRollPlayerBlock(AuthoritativePlayerState target)
        => target.CombatMode is DiabloPlayerCombatMode.Stand or DiabloPlayerCombatMode.Attack && CanBlock(target);
}
