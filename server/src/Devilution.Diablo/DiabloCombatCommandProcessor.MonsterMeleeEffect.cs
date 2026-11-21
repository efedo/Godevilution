using Devilution.Engine;
using Devilution.Shared;

namespace Devilution.Diablo;

public sealed partial class DiabloCombatCommandProcessor
{
    /** Shared damage/event path, called only after AI or native animation admits its effect. */
    private void ResolveMonsterMeleeEffect(
        AuthoritativeCombatTarget target,
        AuthoritativePlayerState victim,
        IReadOnlyList<AuthoritativePlayerState> players,
        ulong tick,
        ICollection<DiabloDirectedGameplayEvent> events,
        int armorClass,
        uint attackSeed,
        bool usesSpecialAttack, int? attackToHitOverride = null, int damageAdjustment = 0, bool nativeChargeDamage = false)
    {
        // Native MonsterAttackPlayer's hasNoLife gate also leaves signed-steal deaths to ProcessPlayers.
        var usesLegacyWholeLife = victim.LifeMaximum % DeterministicFixedPointQ6.Scale != 0;
        var nativeMonster = OwnsNativeMonsterTiming(target);
        if (nativeMonster && !usesLegacyWholeLife && victim.LevelId != 0 && victim.Life < 64)
            return;

        var usesNativeCombatStream = gameMode == DiabloGameMode.SinglePlayer
            || gameMode == DiabloGameMode.Multiplayer
                && target.UsesNativeRandomSeeds;
        var attackToHit = attackToHitOverride ?? GetEffectiveMonsterToHit(target, usesSpecialAttack);
        if (usesNativeCombatStream && attackToHit > 0) {
            var hitChance = rules.ResolveMonsterAttackHitChance(
                attackToHit,
                GetEffectiveMonsterLevel(target),
                victim.CharacterLevel,
                target.LevelId,
                armorClass);
            var hitRoll = random.RandomIntLessThan(100);
            // Native MonsterAttackPlayer draws an eligible shield roll even on a
            // miss. Keep the authored compatibility stream's historical early exit.
            if (hitRoll >= hitChance && !OwnsNativeMonsterTiming(target))
                return;

            var victimClass = GetPlayerClass(victim);
            var canBlock = (victim.CombatMode is DiabloPlayerCombatMode.Stand
                    or DiabloPlayerCombatMode.Attack)
                && CanBlock(victim);
            var blockRoll = canBlock
                ? random.RandomIntLessThan(100)
                : 100;
            if (hitRoll >= hitChance)
                return;
            var blockChance = Math.Clamp(
                victim.Attributes.Dexterity.Current
                    + (victimClass?.BaseBlockChance ?? 0)
                    + checked((int)victim.CharacterLevel
                        * rules.MonsterPlayerBlockLevelScale)
                    - (rules.MonsterPlayerBlockLevelScale
                        * GetEffectiveMonsterLevel(target)),
                0,
                100);
            if (blockRoll < blockChance) {
                StartBlock(victim, victimClass, tick);
                // Native MonsterAttackPlayer still resolves Reflect on
                // a blocked hit. The blocked player takes no damage,
                // but the monster receives a percentage of the rolled
                // Q6 damage and one charge is consumed.
                if (victim.ReflectCharges > 0) {
                    victim.ReflectCharges--;
                    var reflectedBaseQ6 = RollMonsterMeleeDamageQ6(target, victim, usesSpecialAttack, damageAdjustment, nativeChargeDamage, blocked: true);
                    var reflectMinimum = reflectSpell?.ReflectDamagePercentMinimum > 0
                        ? reflectSpell.ReflectDamagePercentMinimum
                        : NativeReflectDamagePercentMinimum;
                    var reflectMaximum = reflectSpell?.ReflectDamagePercentMaximum > 0
                        ? reflectSpell.ReflectDamagePercentMaximum
                        : NativeReflectDamagePercentMaximum;
                    var reflectedDamageQ6 = checked(
                        reflectedBaseQ6
                        * random.RandomIntBetween(reflectMinimum, reflectMaximum,
                            halfOpen: OwnsNativeMonsterTiming(target) && reflectMaximum > reflectMinimum)
                        / 100);
                    if (reflectedDamageQ6 > 0) {
                        var reflectedEvents = new List<DiabloGameplayEvent>();
                        ApplyResolvedDamageQ6(
                            victim,
                            target,
                            reflectedDamageQ6,
                            reflectedEvents, hitReaction: NativeMonsterHitReaction.StartHit);
                        foreach (var reflectedEvent in reflectedEvents)
                            events.Add(new DiabloDirectedGameplayEvent(
                                victim,
                                reflectedEvent));
                    }
                }
                return;
            }
        }

        var usesNativeFixedPointDamage = usesNativeCombatStream
            && attackToHit > 0;
        int damageQ6;
        if (usesNativeFixedPointDamage) {
            damageQ6 = RollMonsterMeleeDamageQ6(target, victim, usesSpecialAttack, damageAdjustment, nativeChargeDamage);
        } else {
            // MonsterAttackPlayer rolls admission before damage. The old
            // authored fallback instead used a tick-derived hit seed.
            if (UsesNativeSeededRolls) {
                var hitChance = attackToHit == 0 ? rules.HitChancePercent
                    : rules.ResolveMonsterAttackHitChance(attackToHit, GetEffectiveMonsterLevel(target),
                        victim.CharacterLevel, target.LevelId, armorClass);
                if (!rules.ResolveAttackHit(hitChance, attackSeed, random))
                    return;
            }
            var attackDamage = usesSpecialAttack
                ? usesNativeCombatStream
                    ? RollEffectiveMonsterDamage(target, special: true)
                    : SelectNativeSpecialDamage(target, attackSeed)
                : usesNativeCombatStream
                    ? RollEffectiveMonsterDamage(target, special: false)
                    : difficulty == DiabloDifficulty.Normal
                        ? target.AttackDamage
                        : SelectEffectiveMonsterDamage(
                            target,
                            special: false,
                            seed: attackSeed);
            var resolvedDamage = UsesNativeSeededRolls
                ? attackToHit == 0
                    ? rules.ResolveAttackDamageAfterHit(attackDamage, armorClass, attackSeed, random)
                    : rules.ResolveMonsterAttackDamageAfterHit(attackDamage)
                : attackToHit == 0
                    ? rules.ResolveAttackDamage(attackDamage, armorClass, attackSeed)
                    : rules.ResolveMonsterAttackDamage(attackDamage, attackToHit, GetEffectiveMonsterLevel(target),
                        victim.CharacterLevel, target.LevelId, armorClass, attackSeed);
            damageQ6 = DeterministicFixedPointQ6.FromWhole(
                AuthoritativeEquipmentIncomingDamageRules.ApplyGetHit(
                    resolvedDamage,
                    rules.MinimumDamage,
                    victim.Equipment));
        }
        var damage = DeterministicFixedPointQ6.ToWholeTruncated(damageQ6);
        var nativeReflect = OwnsNativeMonsterTiming(target);
        var unblockedReflectedQ6 = 0;
        if ((nativeReflect ? damageQ6 > 0 : damage > 0) && victim.ReflectCharges > 0) {
            victim.ReflectCharges--;
            var reflectMinimum = reflectSpell?.ReflectDamagePercentMinimum > 0
                ? reflectSpell.ReflectDamagePercentMinimum
                : NativeReflectDamagePercentMinimum;
            var reflectMaximum = reflectSpell?.ReflectDamagePercentMaximum > 0
                ? reflectSpell.ReflectDamagePercentMaximum
                : NativeReflectDamagePercentMaximum;
            var percent = random.RandomIntBetween(reflectMinimum, reflectMaximum,
                halfOpen: nativeReflect && reflectMaximum > reflectMinimum);
            // monsters.cpp CheckReflect multiplies Q6 damage before dividing by 100.
            unblockedReflectedQ6 = nativeReflect ? checked(damageQ6 * percent / 100)
                : DeterministicFixedPointQ6.FromWhole(checked(damage * percent / 100));
            if (nativeReflect || unblockedReflectedQ6 > 0) {
                var reflectedEvents = new List<DiabloGameplayEvent>();
                ApplyResolvedDamageQ6(victim, target, unblockedReflectedQ6, reflectedEvents,
                    hitReaction: NativeMonsterHitReaction.StartHit);
                foreach (var reflectedEvent in reflectedEvents)
                    events.Add(new DiabloDirectedGameplayEvent(victim, reflectedEvent));
            }
        }
        var incomingDamageQ6 = Math.Max(0, damageQ6 - unblockedReflectedQ6);
        // Direct compatibility fixtures historically store whole life
        // points, while authoritative class-backed players store Q6.
        var appliedDamageQ6 = usesLegacyWholeLife
            ? DeterministicFixedPointQ6.ToWholeTruncated(incomingDamageQ6)
            : incomingDamageQ6;
        var damageResult = playerDamage.Apply(victim, appliedDamageQ6);
        if (damageResult.IncomingDamageQ6 > 0) {
            var eventDamageQ6 = usesLegacyWholeLife
                ? incomingDamageQ6
                : damageResult.IncomingDamageQ6;
            events.Add(new DiabloDirectedGameplayEvent(
                victim,
                new DiabloGameplayEvent(
                    DiabloGameplayEventKind.Damage,
                    target.EntityId,
                    victim.EntityId,
                    DeterministicFixedPointQ6.ToWholeTruncated(
                        eventDamageQ6)) {
                    AmountQ6 = eventDamageQ6,
                }));
        }
        // Native applyDamage calls syncKill(MonsterOrTrap) immediately below one HP, before Thorns / startHit.
        var nativePlayerDied = nativeMonster && !usesLegacyWholeLife && victim.LevelId != 0 && victim.Life < 64;
        if (nativePlayerDied)
            StartPlayerDeath(victim, target.EntityId, tick, players, PlayerDeathReason.MonsterOrTrap);

        // Native thorns checks the surviving equipment flags after applyDamage's death/drop handling.
        if (damage > 0
            && target.HitPointsQ6 > 0
            && HasUsableEquipmentFlag(
                victim,
                AuthoritativeEquipmentIncomingDamageRules.ThornsFlag)) {
            var thornsEvents = new List<DiabloGameplayEvent>();
            ApplyResolvedDamageQ6(
                victim,
                target,
                DeterministicFixedPointQ6.FromWhole(checked(rules.ThornsDamageMinimum
                    + random.GenerateRnd(checked(rules.ThornsDamageMaximum - rules.ThornsDamageMinimum + 1)))),
                thornsEvents, hitReaction: NativeMonsterHitReaction.StartHit);
            foreach (var thornsEvent in thornsEvents)
                events.Add(new DiabloDirectedGameplayEvent(victim, thornsEvent));
        }
        if (victim.Life == 0) {
            if (!nativePlayerDied)
                StartPlayerDeath(victim, target.EntityId, tick, players, PlayerDeathReason.MonsterOrTrap);
        } else {
            if (IsNativeCatacombsActor(target)) {
                // Native startHit: Say(ArghClang) picks a voice variant, then hit recovery.
                PlayNativePlayerHitSound(victim);
                var victimClass = GetPlayerClass(victim);
                if (ShouldStartHit(victim, victimClass, damageResult.IncomingDamageQ6))
                    StartHit(victim, victimClass, tick, playSound: false);
            }
            if (damage > 0 && target.HitPointsQ6 > 0)
                ApplyMonsterKnockback(target, victim, players);
        }
        var batTuning = GetBatAttackTuning(target);
        if (target.HitPointsQ6 > 0 && batTuning.HasValue && !IsNativeRangedFamily(target) && !OwnsNativeMonsterTiming(target))
            target.StartBatRetreat(
                GetDirection(
                    target.PositionX,
                    target.PositionY,
                    victim.PositionX,
                    victim.PositionY),
                batTuning.Value.RetreatDurationTicks);
        // Native L5-L8 Familiars cast Lightning and retreat from their BatAi.
        if (target.HitPointsQ6 > 0 && !IsNativeRangedFamily(target)
            && TryGetMonsterMissile(target, out var postMeleeMissile)
            && IsFamiliarLightningMissile(postMeleeMissile))
            CreateFamiliarLightningProjectile(target, victim, postMeleeMissile);
    }
    /** MonsterAttackPlayer clamps a successful charge hit after _pIGetHit, even when a Snake's special damage is zero. */
    private int RollMonsterMeleeDamageQ6(AuthoritativeCombatTarget target, AuthoritativePlayerState victim,
        bool special, int adjustment, bool nativeCharge, bool blocked = false)
    {
        // MonsterAttackPlayer's blocked Reflect branch uses GenerateRnd; its
        // ordinary hit uses RandomIntBetween, which clamps the signed remainder.
        var range = GetEffectiveMonsterDamageRange(target, special);
        var rolled = blocked
            ? checked((range.Minimum << 6) + random.GenerateRnd(checked(((range.Maximum - range.Minimum) << 6) + 1)))
            : RollEffectiveMonsterDamageQ6(target, special);
        var damage = checked(rolled + adjustment * DeterministicFixedPointQ6.Scale);
        // Native clamps after the roll and _pIGetHit adjustment, including negative blocked rolls.
        // ApplyGetHitQ6 intentionally rejects signed inputs for its other callers.
        if (nativeCharge || blocked || OwnsNativeMonsterTiming(target))
            return Math.Max(DeterministicFixedPointQ6.Scale, checked(damage
                + AuthoritativeEquipmentIncomingDamageRules.ResolveGetHitBonus(victim.Equipment) * DeterministicFixedPointQ6.Scale));
        return AuthoritativeEquipmentIncomingDamageRules.ApplyGetHitQ6(damage, DeterministicFixedPointQ6.Scale, victim.Equipment);
    }

}
