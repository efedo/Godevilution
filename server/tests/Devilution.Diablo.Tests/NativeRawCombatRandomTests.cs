using Devilution.Engine;
using Devilution.Tests;
using Xunit;

namespace Devilution.Diablo.Tests;

/** Production combat checks at the signed INT_MIN remainder; native raw rolls must not clamp. */
public sealed partial class NativeCombatBoundaryCases
{
    [Fact]
    public void RawCombatRandomCases()
        => NativeOracleCaseTable.Run([
            .. NativeOracleCaseTable.Rows(nameof(ThornsPreservesTheNegativeNativeRoll), new int[] {
                64,
                100,
                6400,
            }, row => ThornsPreservesTheNegativeNativeRoll(row)),
            new(nameof(BlockedReflectRollsRawDamageButKeepsTheNativeClampedPercentage), BlockedReflectRollsRawDamageButKeepsTheNativeClampedPercentage),
            new(nameof(UnblockedMonsterDamageStillUsesNativeRandomIntBetweenClamping), UnblockedMonsterDamageStillUsesNativeRandomIntBetweenClamping),
            .. NativeOracleCaseTable.Rows(nameof(ManaUsesRawInitialAndSpellRollsButAClampedCharacterRoll), new uint[] {
                1457187811U,
                988045466U,
                4203210069U,
            }, row => ManaUsesRawInitialAndSpellRollsButAClampedCharacterRoll(row)),
            new(nameof(JestersWeaponPreservesTheRawNegativeDamageMultiplier), JestersWeaponPreservesTheRawNegativeDamageMultiplier),
            .. NativeOracleCaseTable.Rows(nameof(LethalNativeMeleeWithoutLeechStillRollsDeathSoundAfterLoot), new (int nativeType, bool petrified)[] {
                (0, false),
                (0, true),
                (85, false),
                (85, true),
            }, row => LethalNativeMeleeWithoutLeechStillRollsDeathSoundAfterLoot(row.nativeType, row.petrified)),
            new(nameof(LethalThornsAlsoRollsDeathSoundAfterLootBeforePlayerHitAndMonsterAttackSounds), LethalThornsAlsoRollsDeathSoundAfterLootBeforePlayerHitAndMonsterAttackSounds),
            new(nameof(LethalBlockedReflectSharesTheNativeDeathSoundPathWithoutMeleeLeech), LethalBlockedReflectSharesTheNativeDeathSoundPathWithoutMeleeLeech),
            .. NativeOracleCaseTable.Rows(nameof(AuthoredJesterNegativeRollHealsWithinItsExistingMaximumInsteadOfThrowing), new int[] {
                50,
                100,
            }, row => AuthoredJesterNegativeRollHealsWithinItsExistingMaximumInsteadOfThrowing(row)),
        ]);

    private static void ThornsPreservesTheNegativeNativeRoll(int hitPointsQ6)
    {
        var f = new NativeMonsterAnimationFixture(11, nativeType: 85, combatStats: true);
        f.Target.RestoreHitPointsQ6(hitPointsQ6, 6400);
        f.Target.MinDamage = f.Target.MaxDamage = 1;
        f.Target.RestoreNativeMeleeCursor(new(f.Target.NativeInitialization!.AttackEffectFrame - 1, 0));
        f.Player.Equipment.Add(new(0, 1, AuthoritativeItemState.Empty with {
            StatFlag = true, Flags = AuthoritativeEquipmentIncomingDamageRules.ThornsFlag,
        }));
        var random = new DeterministicLegacyRandom(4203210069);
        var processor = CreateProcessor(f, random);
        var events = processor.AdvanceTick(1, [f.Player]);
        // MonsterAttackPlayer: hit, clamped damage, (GenerateRnd(3) + 1) << 6 == -64.
        Assert.Equal(hitPointsQ6 + 64, f.Target.HitPointsQ6);
        Assert.Equal(6400, f.Target.MaxHitPointsQ6);
        Assert.True(f.Player.Life < 6400);
        Assert.DoesNotContain(events, e => e.Event.TargetEntityId == f.Target.EntityId && e.Event.Kind == DiabloGameplayEventKind.Damage);
    }

    private static void BlockedReflectRollsRawDamageButKeepsTheNativeClampedPercentage()
    {
        var f = new NativeMonsterAnimationFixture(11, nativeType: 85, combatStats: true);
        f.Target.MinDamage = 10; f.Target.MaxDamage = 11;
        f.Target.RestoreNativeMeleeCursor(new(f.Target.NativeInitialization!.AttackEffectFrame - 1, 0));
        f.Player.Attributes = f.Player.Attributes with { Dexterity = new(100, 100) };
        f.Player.Equipment.Add(new(5, 1, AuthoritativeItemState.Empty with { ItemType = 5, StatFlag = true }));
        f.Player.ReflectCharges = 1;
        var random = new DeterministicLegacyRandom(4203210069);
        var processor = CreateProcessor(f, random);
        processor.AdvanceTick(1, [f.Player]);
        // Hit, block, raw GenerateRnd(65) + 640 == 632; RandomIntBetween(20,30,true) == 27.
        Assert.Equal(6400 - 170, f.Target.HitPointsQ6);
        Assert.Equal(6400, f.Player.Life);
        Assert.Equal(DiabloPlayerCombatMode.Block, f.Player.CombatMode);
        Assert.Equal(0U, f.Player.ReflectCharges);
    }

    private static void UnblockedMonsterDamageStillUsesNativeRandomIntBetweenClamping()
    {
        var f = new NativeMonsterAnimationFixture(11, nativeType: 85, combatStats: true);
        f.Target.MinDamage = 10; f.Target.MaxDamage = 11;
        f.Target.RestoreNativeMeleeCursor(new(f.Target.NativeInitialization!.AttackEffectFrame - 1, 0));
        var random = new DeterministicLegacyRandom(988045466);
        CreateProcessor(f, random).AdvanceTick(1, [f.Player]);
        Assert.Equal(6400 - 640, f.Player.Life);
        Assert.Equal(2170179126U, random.State);
    }

    private static void ManaUsesRawInitialAndSpellRollsButAClampedCharacterRoll(uint seed)
    {
        var spell = new AuthoritativeSpellDefinition(41, 255, 0, 0, 0, 0) {
            NativeSpellId = 37, DamageType = AuthoritativeDamageType.Magic, ProjectileBehavior = AuthoritativeProjectileBehavior.Mana,
            ProjectileLifetime = 1, ProjectileCount = 1,
            ManaAdjustmentDivisor = 1, ManaCostScale = 64, StaffLevel = -1,
        };
        var player = DiabloPlayerTemplate.CreateDefault(0, 6400, 10000, 11).CreatePlayer();
        player.EntityId = 7; player.Mana = 5000; player.AbilitySpellId = 41;
        player.MemorizedSpells.Add(new(41, 2));
        var expected = new DeterministicLegacyRandom(seed);
        var gain = (expected.GenerateRnd(10) + 1) * 64;
        gain += expected.RandomIntBetween(1, 4) * 64;
        for (var i = 0; i < 2; i++) gain += (expected.GenerateRnd(6) + 1) * 64;
        var random = new DeterministicLegacyRandom(seed);
        var processor = new DiabloCombatCommandProcessor(new DiabloWorldState(), new AuthoritativeSpellCatalog([spell]),
            new AuthoritativeCombatRules(10, 1, 100), random);
        var result = processor.Execute(player, new DiabloCastIntent(41, 0, 0, 0, DiabloCastSourceKind.Ability), 1, [player]);
        Assert.True(result.Succeeded);
        Assert.Equal(5000 + gain, player.Mana);
        Assert.Equal(expected.State, random.State);
    }

    private static void JestersWeaponPreservesTheRawNegativeDamageMultiplier()
    {
        var f = new NativeMonsterAnimationFixture(11, nativeType: 85);
        f.Target.ArmorClass = 0;
        f.Player.Attributes = new(new(30, 30), new(10, 10), new(20, 20), new(25, 25));
        f.Player.Equipment.Add(new(4, 1, AuthoritativeItemState.Empty with {
            ItemType = 1, ItemClass = 1, MinDamage = 10, MaxDamage = 10, StatFlag = true,
            HellfireDamageArmorFlags = AuthoritativeEquipmentIncomingDamageRules.JestersFlag,
        }));
        var random = new DeterministicLegacyRandom(2557708932);
        var processor = CreateProcessor(f, random, DiabloGameVariant.Hellfire);
        var result = processor.Execute(f.Player, new DiabloAttackIntent(f.Target.EntityId), 2, [f.Player]);
        Assert.True(result.Succeeded);
        Assert.Equal(6400 + 5 * 640 / 100, f.Target.HitPointsQ6); // GenerateRnd(201) == -5.
    }

    private static void LethalNativeMeleeWithoutLeechStillRollsDeathSoundAfterLoot(int nativeType, bool petrified)
    {
        var f = new NativeMonsterAnimationFixture(5, nativeType: nativeType);
        f.Target.RestoreHitPointsQ6(64, 6400); f.Target.ArmorClass = 0; f.Target.IsPetrified = petrified;
        f.Player.Equipment.Add(new(4, 1, AuthoritativeItemState.Empty with {
            ItemType = 1, ItemClass = 1, MinDamage = 10, MaxDamage = 10, StatFlag = true,
        }));
        var loot = f.Simulation.WorldState.PrepareCathedralDeathLoot(f.Target, f.Player, [f.Player]);
        Assert.NotNull(loot);
        var random = new DeterministicLegacyRandom(0);
        var result = CreateProcessor(f, random).Execute(f.Player, new DiabloAttackIntent(f.Target.EntityId), 2, [f.Player]);
        Assert.True(result.Succeeded);
        Assert.Equal(0, f.Target.HitPointsQ6);
        var expected = new DeterministicLegacyRandom(loot.Loot.FinalRandomState);
        _ = expected.GenerateRnd(2);
        Assert.Equal(expected.State, random.State);
        Assert.Equal(loot.Loot.Items, f.Simulation.WorldState.CaptureCathedralItems()!.Levels[0].Items);
        Assert.DoesNotContain(result.Events, e => e.Kind == DiabloGameplayEventKind.Healing);
    }

    private static void LethalThornsAlsoRollsDeathSoundAfterLootBeforePlayerHitAndMonsterAttackSounds()
    {
        var f = new NativeMonsterAnimationFixture(11, nativeType: 85, combatStats: true);
        f.Target.RestoreHitPointsQ6(64, 6400);
        f.Target.MinDamage = f.Target.MaxDamage = 1;
        f.Target.RestoreNativeMeleeCursor(new(f.Target.NativeInitialization!.AttackEffectFrame - 1, 0));
        f.Player.Equipment.Add(new(0, 1, AuthoritativeItemState.Empty with {
            StatFlag = true, Flags = AuthoritativeEquipmentIncomingDamageRules.ThornsFlag,
        }));
        var loot = f.Simulation.WorldState.PrepareCathedralDeathLoot(f.Target, f.Player, [f.Player]);
        Assert.NotNull(loot);
        var random = new DeterministicLegacyRandom(0);
        CreateProcessor(f, random).AdvanceTick(1, [f.Player]);
        Assert.Equal(0, f.Target.HitPointsQ6);
        var expected = new DeterministicLegacyRandom(loot.Loot.FinalRandomState);
        expected.Discard(3); // MonsterDeath, player startHit, then MonsterAttack resumes after Thorns.
        Assert.Equal(expected.State, random.State);
        Assert.Equal(loot.Loot.Items, f.Simulation.WorldState.CaptureCathedralItems()!.Levels[0].Items);
    }

    private static void LethalBlockedReflectSharesTheNativeDeathSoundPathWithoutMeleeLeech()
    {
        var f = new NativeMonsterAnimationFixture(11, nativeType: 85, combatStats: true);
        f.Target.RestoreHitPointsQ6(64, 6400);
        f.Target.MinDamage = f.Target.MaxDamage = 10;
        f.Target.RestoreNativeMeleeCursor(new(f.Target.NativeInitialization!.AttackEffectFrame - 1, 0));
        f.Player.Attributes = f.Player.Attributes with { Dexterity = new(100, 100) };
        f.Player.Equipment.Add(new(5, 1, AuthoritativeItemState.Empty with { ItemType = 5, StatFlag = true }));
        f.Player.ReflectCharges = 1;
        var loot = f.Simulation.WorldState.PrepareCathedralDeathLoot(f.Target, f.Player, [f.Player]);
        Assert.NotNull(loot);
        var random = new DeterministicLegacyRandom(0);
        CreateProcessor(f, random).AdvanceTick(1, [f.Player]);
        Assert.Equal(0, f.Target.HitPointsQ6);
        Assert.Equal(6400, f.Player.Life);
        var expected = new DeterministicLegacyRandom(loot.Loot.FinalRandomState);
        expected.Discard(2); // MonsterDeath's sound, then MonsterAttack's sound after the blocked hit.
        Assert.Equal(expected.State, random.State);
        Assert.Equal(loot.Loot.Items, f.Simulation.WorldState.CaptureCathedralItems()!.Levels[0].Items);
    }

    private static void AuthoredJesterNegativeRollHealsWithinItsExistingMaximumInsteadOfThrowing(int life)
    {
        var target = new AuthoritativeCombatTarget(9, 1, 0, life, maxHitPoints: 100);
        var player = DiabloPlayerTemplate.CreateDefault(0, 6400, 0, 0).CreatePlayer();
        player.EntityId = 7;
        player.Equipment.Add(new(0, 1, AuthoritativeItemState.Empty with {
            StatFlag = true, HellfireDamageArmorFlags = AuthoritativeEquipmentIncomingDamageRules.JestersFlag,
        }));
        var random = new DeterministicLegacyRandom(1457187811);
        var processor = new DiabloCombatCommandProcessor(new DiabloWorldState(combatTargets: [target]),
            new AuthoritativeSpellCatalog([new(1, 1, 0, 0, 0, 0)]), new AuthoritativeCombatRules(10, 1, 100, gameVariant: DiabloGameVariant.Hellfire), random);
        var result = processor.Execute(player, new DiabloAttackIntent(target.EntityId), 1, [player]);
        Assert.True(result.Succeeded);
        Assert.Equal(Math.Min(6400, life * 64 + 32), target.HitPointsQ6);
        Assert.Equal(0x80000000U, random.State);
    }

    private static DiabloCombatCommandProcessor CreateProcessor(NativeMonsterAnimationFixture f,
        DeterministicLegacyRandom random, DiabloGameVariant variant = DiabloGameVariant.Diablo)
        => new(f.Simulation.WorldState, f.NativeWorld.Spells,
            new AuthoritativeCombatRules(10, 1, 100, gameVariant: variant), random, playerClasses: f.NativeWorld.Classes);
}
