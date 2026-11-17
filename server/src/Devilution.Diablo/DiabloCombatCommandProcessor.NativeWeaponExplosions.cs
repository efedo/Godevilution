using Devilution.Engine;

namespace Devilution.Diablo;

public sealed partial class DiabloCombatCommandProcessor
{
    /** One ProcessWeaponExplosion collision at the existing immediate melee boundary.
     * Native's later retry/light/visual lifetime still needs a retained missile owner. */
    private void ApplyNativeEquipmentElementalDamage(AuthoritativePlayerState player, int x, int y,
        ICollection<DiabloGameplayEvent> events)
    {
        var flags = GetUsableEquipmentFlags(player);
        if ((flags & (AuthoritativeEquipmentElementalDamageRules.FireDamageFlag
            | AuthoritativeEquipmentElementalDamageRules.LightningDamageFlag)) == 0) return;
        var ranges = AuthoritativeEquipmentElementalDamageRules.ResolveRanges(player.Equipment);
        if ((flags & AuthoritativeEquipmentElementalDamageRules.FireDamageFlag) != 0)
            ResolveNativeWeaponExplosionHit(player, x, y, AuthoritativeDamageType.Fire, ranges.FireMinimum, ranges.FireMaximum, events);
        if ((flags & AuthoritativeEquipmentElementalDamageRules.LightningDamageFlag) != 0)
            ResolveNativeWeaponExplosionHit(player, x, y, AuthoritativeDamageType.Lightning, ranges.LightningMinimum, ranges.LightningMaximum, events);
    }

    /** missiles.cpp ProcessWeaponExplosion -> MonsterMHit: possible/immune, hit, damage, resistance, reaction. */
    private void ResolveNativeWeaponExplosionHit(AuthoritativePlayerState player, int x, int y,
        AuthoritativeDamageType damageType, int minimum, int maximum, ICollection<DiabloGameplayEvent> events)
    {
        var target = FindProjectileTarget(player.LevelId, x, y);
        if (target is null || target.HitPointsQ6 < 64 || target.DialogueMessageId != 0
            || target.DialogueState == AuthoritativeMonsterDialogueState.Inquiring
            || IsQuestDialogueTarget(target) || IsNativeRetreatTarget(target))
            return;
        var resistance = GetMonsterResistance(target, damageType);
        if (resistance >= 100) return;
        var hit = random.RandomIntLessThan(100);
        if (TryWakeNativeMissileGargoyle(target)) return;
        var chance = Math.Clamp(player.Attributes.Magic.Current + (GetPlayerClass(player)?.BaseMagicToHit ?? 50)
            - 2 * GetEffectiveMonsterLevel(target), 5, 95);
        if (!target.IsPetrified && hit >= chance) return;
        var damageQ6 = checked(random.RandomIntBetween(minimum, maximum) * DeterministicFixedPointQ6.Scale);
        if (resistance > 0) damageQ6 >>= 2;
        ApplyResolvedDamageQ6(player, target, damageQ6, events, hitReaction: MissileHitReaction(resistance));
    }
}
