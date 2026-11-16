using Devilution.Engine;
using Devilution.Tests;
using Xunit;

namespace Devilution.Diablo.Tests;

/** missiles.cpp MonsterMHit: isPossibleToHit excludes Charge before any hit or damage RNG. */
public sealed class NativeCavesPlayerMissileBoundaryTests
{
    public static IEnumerable<object[]> MissilePaths => new[] {
        "Firebolt", "GuardianFirebolt", "BloodStar", "HolyBolt", "BoneSpirit", "ChargedBolt",
        "Lightning", "ChainLightning", "FlashBottom", "FlashTop", "FireWall", "LightningWall",
        "RingOfFire", "Inferno", "FlameWave", "Nova", "Apocalypse", "Elemental", "ElementalBurst",
        "Fireball", "FireballBurst", "ImmolationBurst", "NativeWeaponArrow", "CompatibilityWeaponArrow",
        "Targeted", "TargetedArea",
    }.Select(path => new object[] { path });

    [Theory]
    [MemberData(nameof(MissilePaths))]
    public void PlayerMissileCannotHitAChargingSnakeOrConsumeItsHitRoll(string path)
    {
        // The absent-target control isolates hit RNG from steering/animation RNG.
        var absent = Advance(path, charging: true, absent: true);
        var charging = Advance(path, charging: true);
        Assert.Equal(absent.RandomState, charging.RandomState);
        Assert.Equal(6400, charging.Life);
        Assert.DoesNotContain(charging.Events, value => value.Event.Kind == DiabloGameplayEventKind.Damage);
        Assert.True(charging.Target.NativeAiVars!.Charging);

        // Exercise the same collision against a real, hittable native Snake, not
        // merely an inert projectile. Petrified guarantees native hit admission.
        var hittable = Advance(path, charging: false);
        if (path == "HolyBolt") {
            // Snakes are animals: native Holy Bolt cannot damage them in any mode.
            Assert.Equal(6400, hittable.Life);
        } else {
            Assert.True(hittable.Life < 6400, $"{path} did not exercise its monster damage path.");
            Assert.Contains(hittable.Events, value => value.Event.Kind == DiabloGameplayEventKind.Damage);
        }
    }

    [Theory]
    [InlineData(29, "Lightning", true)]
    [InlineData(30, "Nova", true)]
    [InlineData(31, "ChargedBolt", true)]
    [InlineData(32, "Lightning", false)]
    [InlineData(32, "Nova", false)]
    public void OnlyARetreatingIllusionWeaverEscapesPlayerMissiles(int nativeType, string path, bool hittable)
    {
        AssertRetreatHit(nativeType, path, hittable, target => target.StartSneakRetreat(9));
        // Live native SneakAi records the Retreat goal without the compatibility countdown.
        AssertRetreatHit(nativeType, path, hittable,
            target => target.RestoreNativeSneakState(new AuthoritativeNativeSneakState(0, 0, true, 0)));
    }

    private static void AssertRetreatHit(int nativeType, string path, bool hittable, Action<AuthoritativeCombatTarget> retreat)
    {
        // isPossibleToHit excludes Retreat only for MT_ILLWEAV; Hidden, Stalker and Unseen stay hittable.
        var f = new NativeMonsterAnimationFixture(nativeType: nativeType);
        retreat(f.Target);
        f.Target.IsPetrified = true;
        f.Player.PositionX = 50; f.Player.PositionY = 50;
        var playerClass = f.NativeWorld.Classes.Definitions.Single(value => value.IsDefault);
        f.Player.CharacterClassId = playerClass.ClassId;
        f.Player.Attributes = new(new(playerClass.BaseStrength, playerClass.BaseStrength),
            new(playerClass.BaseMagic, playerClass.BaseMagic), new(playerClass.BaseDexterity, playerClass.BaseDexterity),
            new(playerClass.BaseVitality, playerClass.BaseVitality));
        var world = f.Simulation.WorldState;
        var projectile = Projectile(path, f);
        world.Projectiles.Add(projectile.EntityId, projectile);
        var processor = new DiabloCombatCommandProcessor(world, f.NativeWorld.Spells,
            new AuthoritativeCombatRules(10, 1, 100), new DeterministicLegacyRandom(1),
            playerClasses: f.NativeWorld.Classes, items: f.NativeWorld.Items);
        processor.AdvanceTick(1, [f.Player]);
        Assert.Equal(hittable, f.Target.HitPointsQ6 < 6400);
    }

    private static (int Life, uint RandomState, AuthoritativeCombatTarget Target,
        IReadOnlyList<DiabloDirectedGameplayEvent> Events) Advance(string path, bool charging, bool absent = false)
    {
        var f = new NativeMonsterAnimationFixture(nativeType: 89);
        f.Target.RestoreNativeAiVars(new(0, 0, false, 1, 0, 0) { Charging = charging });
        f.Target.IsPetrified = !charging;
        f.Player.PositionX = 50; f.Player.PositionY = 50;
        var playerClass = f.NativeWorld.Classes.Definitions.Single(value => value.IsDefault);
        f.Player.CharacterClassId = playerClass.ClassId;
        f.Player.Attributes = new(new(playerClass.BaseStrength, playerClass.BaseStrength),
            new(playerClass.BaseMagic, playerClass.BaseMagic), new(playerClass.BaseDexterity, playerClass.BaseDexterity),
            new(playerClass.BaseVitality, playerClass.BaseVitality));
        var world = f.Simulation.WorldState;
        if (absent) world.CombatTargets.Clear();
        var projectile = Projectile(path, f);
        world.Projectiles.Add(projectile.EntityId, projectile);
        var random = new DeterministicLegacyRandom(1);
        var processor = new DiabloCombatCommandProcessor(world, f.NativeWorld.Spells,
            new AuthoritativeCombatRules(10, 1, 100), random, playerClasses: f.NativeWorld.Classes, items: f.NativeWorld.Items);
        var events = processor.AdvanceTick(1, [f.Player]);
        return (f.Target.HitPointsQ6, random.State, f.Target, events);
    }

    private static AuthoritativeProjectile Projectile(string path, NativeMonsterAnimationFixture f)
    {
        var (spell, behavior) = path switch {
            "GuardianFirebolt" => (7U, AuthoritativeProjectileBehavior.Firebolt),
            "BloodStar" => (36U, AuthoritativeProjectileBehavior.BloodStar),
            "HolyBolt" => (5U, AuthoritativeProjectileBehavior.HolyBolt),
            "BoneSpirit" => (38U, AuthoritativeProjectileBehavior.BoneSpirit),
            "ChargedBolt" => (30U, AuthoritativeProjectileBehavior.ChargedBolt),
            "Lightning" => (3U, AuthoritativeProjectileBehavior.LightningSegment),
            "ChainLightning" => (16U, AuthoritativeProjectileBehavior.LightningSegment),
            "FlashBottom" => (4U, AuthoritativeProjectileBehavior.FlashBottom),
            "FlashTop" => (4U, AuthoritativeProjectileBehavior.FlashTop),
            "FireWall" => (6U, AuthoritativeProjectileBehavior.FireWallSegment),
            "LightningWall" => (50U, AuthoritativeProjectileBehavior.FireWallSegment),
            "RingOfFire" => (44U, AuthoritativeProjectileBehavior.FireWallSegment),
            "Inferno" => (21U, AuthoritativeProjectileBehavior.InfernoSegment),
            "FlameWave" => (15U, AuthoritativeProjectileBehavior.FlameWaveSegment),
            "Nova" => (18U, AuthoritativeProjectileBehavior.NovaBall),
            "Apocalypse" => (25U, AuthoritativeProjectileBehavior.ApocalypseBoom),
            "Elemental" or "ElementalBurst" => (31U, AuthoritativeProjectileBehavior.Elemental),
            "Fireball" or "FireballBurst" => (12U, AuthoritativeProjectileBehavior.Fireball),
            "ImmolationBurst" => (45U, AuthoritativeProjectileBehavior.Fireball),
            "NativeWeaponArrow" or "CompatibilityWeaponArrow" => (1U, AuthoritativeProjectileBehavior.WeaponArrow),
            "Targeted" or "TargetedArea" => (1U, AuthoritativeProjectileBehavior.Targeted),
            _ => (1U, AuthoritativeProjectileBehavior.Firebolt),
        };
        var damageType = f.NativeWorld.Spells.Definitions.Single(value => value.SpellId == spell).DamageType;
        var burst = path is "FireballBurst" or "ImmolationBurst" or "Targeted" or "TargetedArea";
        var projectile = new AuthoritativeProjectile(1000, f.Player.EntityId,
            path == "TargetedArea" ? 0 : f.Target.EntityId, spell, 5, 39, 40, 40, 40, 128,
            damageType, 1, burst ? 1U : 10U) {
            Behavior = behavior, ImpactLifetime = 4,
            DamageQ6 = 128, AttackHit = true, ElementalFireDamage = 1, ElementalLightningDamage = 1,
            TraveledX = 32 << 16, TraveledY = 16 << 16,
            PathTicks = 1, // Keep Charged Bolt on its existing segment for this collision.
            NativeWeaponArrow = path == "NativeWeaponArrow" ? new(0) : null,
            Phase = path == "ElementalBurst" ? AuthoritativeProjectilePhase.Impact : AuthoritativeProjectilePhase.Travel,
        };
        projectile.PositionX = 40;
        projectile.PositionY = path == "FlashTop" ? 41 : 40;
        return projectile;
    }
}
