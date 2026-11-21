using Devilution.Engine;
using Devilution.Tests;
using Xunit;

namespace Devilution.Diablo.Tests;

public sealed partial class NativeCombatBoundaryCases
{
    [Fact]
    public void PlayerMeleeCases()
        => NativeOracleCaseTable.Run([
            .. NativeOracleCaseTable.Rows(nameof(RecordedShrineMeleeTestsTheReservedFamiliarTileAtAdmission), new (uint replayVersion, int x, int y, int futureX, int futureY, bool accepted)[] {
                (4U, 54, 57, 55, 56, false),
                (5U, 54, 57, 55, 56, true),
                (5U, 57, 57, 56, 57, false),
            }, row => RecordedShrineMeleeTestsTheReservedFamiliarTileAtAdmission(row.replayVersion, row.x, row.y, row.futureX, row.futureY, row.accepted)),
            .. NativeOracleCaseTable.Rows(nameof(ElementalMeleeExplosionUsesTheSwingCellThroughAMovingMonsterReservation), new (uint replayVersion, bool hitsOldTile)[] {
                (5U, true),
                (6U, false),
            }, row => ElementalMeleeExplosionUsesTheSwingCellThroughAMovingMonsterReservation(row.replayVersion, row.hitsOldTile)),
            new(nameof(NativeAttackCommandUsesAnRngMissEvenWhenTheLegacyTickHashWouldHit), NativeAttackCommandUsesAnRngMissEvenWhenTheLegacyTickHashWouldHit),
            new(nameof(NativeShortSwordAttackClampsTheIntMinDamageRollWithoutChangingItsStream), NativeShortSwordAttackClampsTheIntMinDamageRollWithoutChangingItsStream),
            .. NativeOracleCaseTable.Rows(nameof(IdentifiedUselessWeaponWithZeroClassDamageHitsWithoutRemovingLife), new (int nativeType, bool hardHit)[] {
                (85, false),
                (29, true),
            }, row => IdentifiedUselessWeaponWithZeroClassDamageHitsWithoutRemovingLife(row.nativeType, row.hardHit)),
            .. NativeOracleCaseTable.Rows(nameof(ZeroDamageNativeMeleeStillKnocksBackOnlyOnAHit), new (uint seed, bool hit)[] {
                (0U, true),
                (17U, false),
            }, row => ZeroDamageNativeMeleeStillKnocksBackOnlyOnAHit(row.seed, row.hit)),
            .. NativeOracleCaseTable.Rows(nameof(NativeUndeadCrownUsesTheAttackStreamBeforeDeathLoot), new (bool fatal, uint seed, int lifeStealQ6, uint fixedLifeFlags, int lifeBefore)[] {
                (false, 0U, 25, 0U, 6000),
                (true, 0U, 25, 0U, 6000),
                (false, 988045466U, 21, 0U, 6000),
                (true, 988045466U, 21, 0U, 6000),
                (false, 0U, 44, AuthoritativeEquipmentAttackEffectRules.StealLife3Flag, 6000),
                (true, 0U, 44, AuthoritativeEquipmentAttackEffectRules.StealLife3Flag, 6000),
                (false, 988045466U, 40, AuthoritativeEquipmentAttackEffectRules.StealLife3Flag, 6000),
                (true, 988045466U, 40, AuthoritativeEquipmentAttackEffectRules.StealLife3Flag, 6000),
                (false, 0U, 57, AuthoritativeEquipmentAttackEffectRules.StealLife5Flag, 6000),
                (true, 0U, 57, AuthoritativeEquipmentAttackEffectRules.StealLife5Flag, 6000),
                (false, 988045466U, 53, AuthoritativeEquipmentAttackEffectRules.StealLife5Flag, 6000),
                (true, 988045466U, 53, AuthoritativeEquipmentAttackEffectRules.StealLife5Flag, 6000),
                (false, 0U, 57, AuthoritativeEquipmentAttackEffectRules.StealLife3Flag | AuthoritativeEquipmentAttackEffectRules.StealLife5Flag, 6000),
                (true, 0U, 57, AuthoritativeEquipmentAttackEffectRules.StealLife3Flag | AuthoritativeEquipmentAttackEffectRules.StealLife5Flag, 6000),
                (false, 0U, 20, AuthoritativeEquipmentAttackEffectRules.StealLife5Flag, 6380),
                (true, 0U, 20, AuthoritativeEquipmentAttackEffectRules.StealLife5Flag, 6380),
                (false, 0U, 0, AuthoritativeEquipmentAttackEffectRules.StealLife5Flag, 6400),
                (true, 0U, 0, AuthoritativeEquipmentAttackEffectRules.StealLife5Flag, 6400),
            }, row => NativeUndeadCrownUsesTheAttackStreamBeforeDeathLoot(row.fatal, row.seed, row.lifeStealQ6, row.fixedLifeFlags, row.lifeBefore)),
            .. NativeOracleCaseTable.Rows(nameof(NativeMeleeCommandConsumesTheHitRollBeforeDamageOrGargoyleLift), new bool[] {
                false,
                true,
            }, row => NativeMeleeCommandConsumesTheHitRollBeforeDamageOrGargoyleLift(row)),
            .. NativeOracleCaseTable.Rows(nameof(NativeHeroMeleeUsesTheNativeHitThenDamageAndCriticalStream), new (uint level, int strength, int dexterity, int type, int armor, int chance)[] {
                (24U, 95, 30, 85, 60, 49),
                (30U, 110, 40, 85, 60, 60),
                (24U, 95, 30, 83, 50, 59),
                (30U, 110, 40, 83, 50, 70),
                (24U, 90, 60, 85, 60, 64),
                (30U, 90, 60, 85, 60, 70),
                (24U, 90, 60, 83, 50, 74),
                (30U, 90, 60, 83, 50, 80),
            }, row => NativeHeroMeleeUsesTheNativeHitThenDamageAndCriticalStream(row.level, row.strength, row.dexterity, row.type, row.armor, row.chance)),
        ]);

    private static void RecordedShrineMeleeTestsTheReservedFamiliarTileAtAdmission(
        uint replayVersion, int x, int y, int futureX, int futureY, bool accepted)
    {
        var f = new NativeMonsterAnimationFixture(7, nativeType: 41, combatStats: true, exactNativeStats: true, nativeMovement: true);
        var player = DiabloPlayerTemplate.CreateDefault(0, 11648, 0, 7).CreatePlayer();
        (player.EntityId, player.PositionX, player.PositionY, player.Life, player.CharacterLevel) =
            (7U, 55, 55, x == 54 ? 9261 : 1540, 18U);
        f.Target.ApplyKnockback(x, y);
        f.Target.BeginMovement(futureX, futureY);
        var processor = new DiabloCombatCommandProcessor(f.Simulation.WorldState, f.NativeWorld.Spells,
            new AuthoritativeCombatRules(10, 1, 100), new DeterministicLegacyRandom(0),
            playerClasses: f.NativeWorld.Classes, playerAnimations: f.Simulation.PlayerAnimations,
            useNativePlayerActionTiming: true) { SoundRandomReplayVersion = replayVersion };
        var result = processor.Execute(player, new DiabloAttackIntent(f.Target.EntityId) { QueueDuringMove = true },
            x == 54 ? 20319UL : 20604UL, [player]);

        Assert.Equal(accepted, result.Succeeded);
        if (accepted) {
            var action = Assert.IsType<AuthoritativePlayerActionState>(player.CurrentAction);
            Assert.Equal((futureX, futureY), (action.TargetX, action.TargetY));
            Assert.Equal(f.Target.EntityId, action.TargetEntityId);
            Assert.Same(f.Target, f.Simulation.WorldState.NativeActorOccupants(7, futureX, futureY, [player],
                includeMovingMonsters: true).Monster);
            // DoAttack checks its aimed tile. A different adjacent cell occupied later is not a hit.
            var life = f.Target.HitPointsQ6;
            f.Target.ApplyKnockback(54, 55);
            f.Target.RestoreNativeAiVars(new(13, 1, true, 1, 0, 0));
            processor.AdvanceTick(action.EffectTick, [player]);
            Assert.Equal(life, f.Target.HitPointsQ6);
        } else {
            Assert.Equal(DiabloRuleFailure.InvalidTarget, result.Failure);
            Assert.Null(player.CurrentAction);
        }
    }

    private static void ElementalMeleeExplosionUsesTheSwingCellThroughAMovingMonsterReservation(uint replayVersion, bool hitsOldTile)
    {
        var f = new NativeMonsterAnimationFixture(7, nativeType: 41, combatStats: true, nativeMovement: true);
        var player = f.Player;
        (player.PositionX, player.PositionY) = (55, 55);
        player.Attributes = new(new(30, 30), new(65, 65), new(20, 20), new(25, 25));
        player.Equipment.Add(new(4, 1, AuthoritativeItemState.Empty with {
            ItemType = 1, ItemClass = 1, StatFlag = true, MinDamage = 2, MaxDamage = 2,
            Flags = AuthoritativeEquipmentElementalDamageRules.FireDamageFlag, FireMinDamage = 3, FireMaxDamage = 3,
        }));
        f.Target.ArmorClass = 200;
        f.Target.ApplyKnockback(54, 57);
        f.Target.BeginMovement(55, 56);
        f.Target.RestoreNativeWalkCursor(new(-1, 0));
        var processor = new DiabloCombatCommandProcessor(f.Simulation.WorldState, f.NativeWorld.Spells,
            new(10, 1, 100), new DeterministicLegacyRandom(2588), playerClasses: f.NativeWorld.Classes,
            playerAnimations: f.Simulation.PlayerAnimations, useNativePlayerActionTiming: true) { SoundRandomReplayVersion = replayVersion };
        Assert.True(processor.Execute(player, new DiabloAttackIntent(f.Target.EntityId), 20319, [player]).Succeeded);
        var swing = player.CurrentAction!;
        Assert.Equal((55, 56), (swing.TargetX, swing.TargetY));

        // Physical roll 65 misses. WeaponExplosion may hit a positive dMonster
        // marker, which is on the old tile and not on the reserved swing cell.
        var life = f.Target.HitPointsQ6;
        processor.AdvanceTick(swing.EffectTick, [player]);
        Assert.Equal(hitsOldTile, f.Target.HitPointsQ6 < life);
    }

    private static void NativeAttackCommandUsesAnRngMissEvenWhenTheLegacyTickHashWouldHit()
    {
        var f = new NativeMonsterAnimationFixture(11, nativeType: 85);
        f.Target.ArmorClass = 60;
        var player = f.Player; player.CharacterLevel = 24;
        player.Attributes = new(new(95, 95), new(10, 10), new(30, 30), new(80, 80));
        player.Equipment.Add(new(4, 1, AuthoritativeItemState.Empty with {
            ItemType = 1, ItemClass = 1, MinDamage = 6, MaxDamage = 15, StatFlag = true,
        }));
        var rules = AuthoritativeCombatRules.LoadTsv("combat.tsv", CatacombsAiNativeOracle.ReadShipped("combat.tsv"), 0);
        Assert.True(rules.ResolveAttackHit(49, 2U ^ f.Target.EntityId ^ player.EntityId));
        var random = new DeterministicLegacyRandom(2588); var expected = new DeterministicLegacyRandom(2588);
        Assert.Equal(65, expected.GenerateRnd(100));
        var processor = new DiabloCombatCommandProcessor(f.Simulation.WorldState, f.NativeWorld.Spells, rules,
            random, playerClasses: f.NativeWorld.Classes);
        var before = f.Target.HitPointsQ6;
        Assert.True(processor.Execute(player, new DiabloAttackIntent(f.Target.EntityId), 2, [player]).Succeeded);
        Assert.Equal(before, f.Target.HitPointsQ6);
        Assert.Equal(expected.State, random.State);
    }

    private static void NativeShortSwordAttackClampsTheIntMinDamageRollWithoutChangingItsStream()
    {
        var f = new NativeMonsterAnimationFixture(11, nativeType: 85);
        f.Target.ArmorClass = 0;
        f.Player.Attributes = new(new(30, 30), new(10, 10), new(20, 20), new(25, 25));
        f.Player.Equipment.Add(new(4, 1, AuthoritativeItemState.Empty with {
            ItemType = 1, ItemClass = 1, MinDamage = 2, MaxDamage = 6, StatFlag = true,
        }));
        var rules = AuthoritativeCombatRules.LoadTsv("combat.tsv", CatacombsAiNativeOracle.ReadShipped("combat.tsv"), 0);
        var random = new DeterministicLegacyRandom(988045466);
        var processor = new DiabloCombatCommandProcessor(f.Simulation.WorldState, f.NativeWorld.Spells, rules,
            random, playerClasses: f.NativeWorld.Classes);
        var before = f.Target.HitPointsQ6;
        var result = processor.Execute(f.Player, new DiabloAttackIntent(f.Target.EntityId), 2, [f.Player]);
        Assert.True(result.Succeeded);
        // Native: hit 34, RandomIntBetween(2, 6) clamps GenerateRnd(5) == -3,
        // then Warrior critical 67. Level-one class damage is zero.
        Assert.Equal(128, before - f.Target.HitPointsQ6);
        Assert.Equal(128, Assert.Single(result.Events, e => e.Kind == DiabloGameplayEventKind.Damage).AmountQ6);
        Assert.Equal(2170179126U, random.State); // Then startHit chooses the Hit sound.
    }

    private static void IdentifiedUselessWeaponWithZeroClassDamageHitsWithoutRemovingLife(int nativeType, bool hardHit)
    {
        var f = new NativeMonsterAnimationFixture(11, nativeType: nativeType);
        f.Target.ArmorClass = 0;
        f.Player.Attributes = new(new(30, 30), new(10, 10), new(20, 20), new(25, 25));
        f.Player.Equipment.Add(new(4, 1, AuthoritativeItemState.Empty with {
            ItemType = 1, ItemClass = 1, MinDamage = 2, MaxDamage = 6, PlusDamage = -100,
            Magical = 1, Identified = true, StatFlag = true,
        }));
        var rules = AuthoritativeCombatRules.LoadTsv("combat.tsv", CatacombsAiNativeOracle.ReadShipped("combat.tsv"), 0);
        var random = new DeterministicLegacyRandom(0);
        var processor = new DiabloCombatCommandProcessor(f.Simulation.WorldState, f.NativeWorld.Spells, rules,
            random, playerClasses: f.NativeWorld.Classes);
        var before = f.Target.HitPointsQ6;
        var result = processor.Execute(f.Player, new DiabloAttackIntent(f.Target.EntityId), 2, [f.Player]);
        Assert.True(result.Succeeded);
        Assert.Equal(before, f.Target.HitPointsQ6);
        Assert.DoesNotContain(result.Events, e => e.Kind == DiabloGameplayEventKind.Damage);
        Assert.Equal(2867233980U, random.State); // Hit, damage, critical and Hit sound, even at zero damage.
        Assert.Equal(hardHit, f.Target.NativeMeleeCursor is { HitRecovery: true });
    }

    private static void ZeroDamageNativeMeleeStillKnocksBackOnlyOnAHit(uint seed, bool hit)
    {
        var f = new NativeMonsterAnimationFixture(11, nativeType: 85);
        f.Target.ArmorClass = 0;
        f.Player.Attributes = new(new(30, 30), new(10, 10), new(20, 20), new(25, 25));
        f.Player.Equipment.Add(new(4, 1, AuthoritativeItemState.Empty with {
            ItemType = 1, ItemClass = 1, MinDamage = 2, MaxDamage = 6, PlusDamage = -100,
            Magical = 1, Identified = true, StatFlag = true,
            Flags = AuthoritativeEquipmentAttackEffectRules.KnockbackFlag,
        }));
        var rules = AuthoritativeCombatRules.LoadTsv("combat.tsv", CatacombsAiNativeOracle.ReadShipped("combat.tsv"), 0);
        var processor = new DiabloCombatCommandProcessor(f.Simulation.WorldState, f.NativeWorld.Spells, rules,
            new DeterministicLegacyRandom(seed), playerClasses: f.NativeWorld.Classes);
        var before = f.Target.HitPointsQ6;
        Assert.True(processor.Execute(f.Player, new DiabloAttackIntent(f.Target.EntityId), 2, [f.Player]).Succeeded);
        Assert.Equal(before, f.Target.HitPointsQ6);
        Assert.Equal((40, hit ? 39 : 40), (f.Target.PositionX, f.Target.PositionY));
    }

    private static void NativeUndeadCrownUsesTheAttackStreamBeforeDeathLoot(bool fatal, uint seed, int lifeStealQ6, uint fixedLifeFlags, int lifeBefore)
    {
        var f = new NativeMonsterAnimationFixture(11, nativeType: 85);
        f.Target.ArmorClass = 0;
        var player = f.Player;
        player.Life = lifeBefore;
        player.Attributes = new(new(30, 30), new(10, 10), new(20, 20), new(25, 25));
        player.Equipment.Add(new(4, 1, AuthoritativeItemState.Empty with {
            ItemType = 1, ItemClass = 1, MinDamage = 10, MaxDamage = 10, StatFlag = true,
        }));
        player.Equipment.Add(new(0, 2, AuthoritativeItemState.Empty with {
            ItemType = 7, ItemClass = 2, Magical = 2, Identified = true, StatFlag = true,
            Flags = AuthoritativeEquipmentAttackEffectRules.RandomStealLifeFlag,
        }));
        if (fixedLifeFlags != 0)
            player.Equipment.Add(new(1, 3, AuthoritativeItemState.Empty with {
                ItemType = 12, Magical = 1, Identified = true, StatFlag = true, Flags = fixedLifeFlags,
            }));
        if (fatal) f.Target.ApplyDamageQ6(f.Target.HitPointsQ6 - 64);
        var preview = fatal ? f.Simulation.WorldState.PrepareCathedralDeathLoot(f.Target, player, [player]) : null;
        if (fatal) Assert.NotNull(preview);
        var rules = AuthoritativeCombatRules.LoadTsv("combat.tsv", CatacombsAiNativeOracle.ReadShipped("combat.tsv"), 0);
        var random = new DeterministicLegacyRandom(seed);
        var processor = new DiabloCombatCommandProcessor(f.Simulation.WorldState, f.NativeWorld.Spells, rules,
            random, playerClasses: f.NativeWorld.Classes);
        var result = processor.Execute(player, new DiabloAttackIntent(f.Target.EntityId), 2, [player]);
        Assert.True(result.Succeeded);
        Assert.Equal(lifeBefore + lifeStealQ6, player.Life);
        if (lifeStealQ6 > 0)
            Assert.Equal(lifeStealQ6, Assert.Single(result.Events, e => e.Kind == DiabloGameplayEventKind.Healing).AmountQ6);
        else
            Assert.DoesNotContain(result.Events, e => e.Kind == DiabloGameplayEventKind.Healing);
        var expected = new DeterministicLegacyRandom(seed);
        expected.Discard(4); // Hit, damage, critical, GenerateRnd(damageQ6 / 8) before startKill.
        if (fatal) {
            expected.Restore(preview!.Loot.FinalRandomState);
            _ = expected.GenerateRnd(2); // MonsterDeath -> playEffect(Death), after SpawnLoot even when muted.
        } else {
            _ = expected.GenerateRnd(2); // startHit, after random life steal.
        }
        Assert.Equal(expected.State, random.State);
        Assert.Equal(fatal, f.Target.HitPointsQ6 == 0);
        if (fatal) {
            Assert.Equal(preview!.Loot.Items, f.Simulation.WorldState.CaptureCathedralItems()!.Levels[0].Items);
            var order = result.Events.Select(e => e.Kind).ToList();
            if (lifeStealQ6 > 0) {
                Assert.True(order.IndexOf(DiabloGameplayEventKind.Damage) < order.IndexOf(DiabloGameplayEventKind.Healing));
                Assert.True(order.IndexOf(DiabloGameplayEventKind.Healing) < order.IndexOf(DiabloGameplayEventKind.Experience));
            }
        }
    }

    private static void NativeMeleeCommandConsumesTheHitRollBeforeDamageOrGargoyleLift(bool statue)
    {
        var f = new NativeMonsterAnimationFixture(11, nativeType: statue ? 83 : 85);
        f.Target.ArmorClass = 60;
        f.Player.CharacterLevel = 24;
        f.Player.Attributes = new(new(95, 95), new(10, 10), new(30, 30), new(80, 80));
        f.Player.Equipment.Add(new(4, 1, AuthoritativeItemState.Empty with {
            ItemType = 1, ItemClass = 1, MinDamage = 6, MaxDamage = 15, StatFlag = true,
            Flags = AuthoritativeEquipmentAttackEffectRules.KnockbackFlag,
        }));
        var rules = AuthoritativeCombatRules.LoadTsv("combat.tsv", CatacombsAiNativeOracle.ReadShipped("combat.tsv"), 0);
        var random = new DeterministicLegacyRandom(2588); var expected = new DeterministicLegacyRandom(2588);
        Assert.Equal(65, expected.GenerateRnd(100)); // Misses at 49%; a statue still consumes this roll before lifting.
        var processor = new DiabloCombatCommandProcessor(f.Simulation.WorldState, f.NativeWorld.Spells, rules,
            random, playerClasses: f.NativeWorld.Classes);
        var hp = f.Target.HitPointsQ6;
        Assert.True(processor.Execute(f.Player, new DiabloAttackIntent(f.Target.EntityId), 2).Succeeded);
        Assert.Equal(hp, f.Target.HitPointsQ6);
        Assert.Equal((40, 40), (f.Target.PositionX, f.Target.PositionY));
        Assert.Equal(expected.State, random.State);
    }

    private static void NativeHeroMeleeUsesTheNativeHitThenDamageAndCriticalStream(
        uint level, int strength, int dexterity, int type, int armor, int chance)
    {
        // players.cpp PlrHitMonst: GenerateRnd(100), damage on a hit, then Warrior critical.
        foreach (var seed in new uint[] { 0, 1, 17, 2588, 10000 }) {
            var f = new NativeMonsterAnimationFixture(11, nativeType: type);
            if (type == 83) {
                Assert.True(f.Simulation.WorldState.TryWakeNativeCatacombsGargoyle(f.Target));
                for (var step = 0; step < 128 && f.Simulation.WorldState.AdvanceNativeCatacombsGargoyle(f.Target); step++) { }
            }
            var target = f.Target; target.ArmorClass = armor;
            var player = f.Player; player.CharacterLevel = level;
            player.Attributes = new(new(strength, strength), new(10, 10), new(dexterity, dexterity), new(40, 40));
            player.Equipment.Add(new(4, 1, AuthoritativeItemState.Empty with {
                ItemType = 1, ItemClass = 1, MinDamage = 6, MaxDamage = 15, StatFlag = true,
            }));
            var rules = AuthoritativeCombatRules.LoadTsv("combat.tsv", CatacombsAiNativeOracle.ReadShipped("combat.tsv"), 0);
            Assert.Equal(chance, rules.ResolvePhysicalHitChance(f.NativeWorld.Classes.GetRequired(0).CalculatePhysicalToHit(level, dexterity, false), armor));
            var random = new DeterministicLegacyRandom(seed); var expected = new DeterministicLegacyRandom(seed);
            var hit = expected.GenerateRnd(100) < chance;
            var damage = hit ? expected.RandomIntBetween(6, 15) + strength * (int)level / 100 : 0;
            if (hit && expected.GenerateRnd(100) < level) damage *= 2;
            if (hit) _ = expected.GenerateRnd(2); // Surviving native startHit, after all damage rolls.
            var processor = new DiabloCombatCommandProcessor(f.Simulation.WorldState, f.NativeWorld.Spells, rules,
                random, playerClasses: f.NativeWorld.Classes);
            var before = target.HitPointsQ6;
            var result = processor.Execute(player, new DiabloAttackIntent(target.EntityId), 2, [player]);
            Assert.True(result.Succeeded);
            Assert.Equal(damage * 64, before - target.HitPointsQ6);
            Assert.Equal(hit && damage > 0, result.Events.Any(e => e.Kind == DiabloGameplayEventKind.Damage));
            Assert.Equal(expected.State, random.State);
        }
    }
}
