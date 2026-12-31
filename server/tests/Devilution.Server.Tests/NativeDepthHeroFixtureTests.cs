using Devilution.Data;
using Devilution.Diablo;
using Devilution.Engine;
using Devilution.Server.Gameplay;
using Devilution.Tests;
using Xunit;

namespace Devilution.Server.Tests;

public sealed class NativeDepthHeroFixtureTests
{
    private static DiabloContentActivation Activation()
    {
        var root = HellMetadataTestFixture.RepositoryRoot();
        var pack = ContentPackLoader.LoadManifestDirectory(Path.Combine(root, "server/content/base"));
        var content = DiabloModule.Instance.ContentBootstrap.Activate(ComposedContent.Compose(new(pack.Id, pack.Version, [pack])));
        var fixture = new NativeShrineTestFixture(1, 0, productionItemBindings: true);
        return content with { TrustedOptions = new DiabloSimulationOptions(new StoreCatalog(), DiabloModule.Instance.Rules) {
            NativeCathedralItems = fixture.ItemProfile,
        } };
    }

    [Theory]
    [InlineData("warrior-l12.json", 26U, 50, 170, 89)]
    [InlineData("warrior-l16.json", 32U, 80, 242, 95)]
    public void DeepHeroesUseEarnedStatsAndOrdinaryNativeMagicEquipment(
        string file, uint level, int vitality, int life, int slayerChance)
    {
        var root = HellMetadataTestFixture.RepositoryRoot();
        var hero = NativeTestParticipant.Parse(File.ReadAllText(Path.Combine(root, "tools/native-test-heroes", file)));
        var activation = Activation();
        var player = activation.PlayerLoadouts.CreateTemplate("hero", 0, null, null, null, 0,
            testStart: hero.ToTestStart(activation.Simulation.Items!, activation)).CreatePlayer();
        Assert.Equal(level, player.CharacterLevel);
        var threshold = File.ReadLines(Path.Combine(root, "server/content/base/experience.tsv")).Skip(1)
            .Select(line => line.Split('\t')).Single(row => uint.Parse(row[0]) == level - 1);
        Assert.Equal(uint.Parse(threshold[1]), player.Experience);
        Assert.Equal(5 * ((int)level - 1), hero.Strength - 30 + hero.Magic - 10 + hero.Dexterity - 20 + hero.Vitality - 25);
        Assert.Equal((90, 60, vitality), (player.Attributes.Strength.Current, player.Attributes.Dexterity.Current, player.Attributes.Vitality.Current));
        Assert.Equal(life * 64, player.LifeMaximum);
        Assert.All(player.Equipment, item => Assert.True(item.State.StatFlag));
        var sword = player.Equipment.Single(item => item.Slot == 4);
        Assert.Equal((152583U, 94, 23), (sword.ItemSeed, sword.State.PlusDamage, sword.State.PlusToHit));
        Assert.StartsWith("Lord's", sword.State.IdentifiedName);
        var plate = player.Equipment.Single(item => item.Slot == 6);
        Assert.Equal(73, plate.State.PlusArmorClass);
        Assert.StartsWith("Glorious", plate.State.IdentifiedName);
        var rings = player.Equipment.Where(item => item.Slot is 1 or 2).ToArray();
        Assert.Equal(2, rings.Length);
        Assert.All(rings, ring => Assert.StartsWith("Obsidian", ring.State.IdentifiedName));
        Assert.Equal(79, rings.Sum(item => item.State.PlusFireResistance));
        Assert.Equal(79, rings.Sum(item => item.State.PlusLightningResistance));
        Assert.Equal(79, rings.Sum(item => item.State.PlusMagicResistance));
        Assert.All(player.Equipment.Where(item => item.Slot is 1 or 2 or 4 or 6), item => {
            Assert.Equal(1, item.State.Magical);
            Assert.True(item.State.Identified);
            Assert.Equal(-1, item.State.SuffixPower);
        });
        Assert.Equal(slayerChance, Math.Clamp((int)level + hero.Dexterity / 2 + 70 + sword.State.PlusToHit - 60, 5, 95));
    }

    /** The Betrayer/Diablo stage hero differs from the Hell hero only in its native gear rolls. */
    [Fact]
    public void LairHeroIsTheHellHeroWithLuckierNativeGear()
    {
        var root = HellMetadataTestFixture.RepositoryRoot();
        NativeTestParticipant Load(string file)
            => NativeTestParticipant.Parse(File.ReadAllText(Path.Combine(root, "tools/native-test-heroes", file)));
        var (hell, lair) = (Load("warrior-l16.json"), Load("warrior-lair.json"));
        Assert.Equal((hell.CharacterLevel, hell.Experience, hell.Strength, hell.Magic, hell.Dexterity, hell.Vitality, hell.Gold, hell.TownWarpUnlocks),
            (lair.CharacterLevel, lair.Experience, lair.Strength, lair.Magic, lair.Dexterity, lair.Vitality, lair.Gold, lair.TownWarpUnlocks));
        Assert.Equal(hell.Belt!, lair.Belt!);
        var activation = Activation();
        var player = activation.PlayerLoadouts.CreateTemplate("hero", 0, null, null, null, 0,
            testStart: lair.ToTestStart(activation.Simulation.Items!, activation)).CreatePlayer();
        Assert.Equal(7, player.Equipment.Count);
        Assert.All(player.Equipment, item => {
            Assert.True(item.State.StatFlag);
            Assert.Equal((1, true), (item.State.Magical, item.State.Identified));
        });
        var sword = player.Equipment.Single(item => item.Slot == 4).State;
        Assert.Equal(("King's Sword of haste", 162, 91), (sword.IdentifiedName, sword.PlusDamage, sword.PlusToHit));
        Assert.True(player.Equipment.Sum(item => item.State.PlusMagicResistance) >= 75);
        Assert.Equal(242 * 64 + player.Equipment.Sum(item => item.State.PlusHitPoints), player.LifeMaximum);
        Assert.Equal(575 * 64, player.LifeMaximum);
    }

    /** The other classes wear the lair hero's gear; only the ending movies depend on their class. */
    [Theory]
    [InlineData("rogue-lair.json", 1U, 500)]
    [InlineData("sorcerer-lair.json", 2U, 467)]
    public void EndingHeroesOfOtherClassesWearTheLairHerosGear(string file, uint classId, int life)
    {
        var root = HellMetadataTestFixture.RepositoryRoot();
        var activation = Activation();
        AuthoritativePlayerState Create(string name, uint id)
            => activation.PlayerLoadouts.CreateTemplate("hero", id, null, null, null, 0,
                testStart: NativeTestParticipant.Parse(File.ReadAllText(Path.Combine(root, "tools/native-test-heroes", name)))
                    .ToTestStart(activation.Simulation.Items!, activation)).CreatePlayer();
        var (lair, hero) = (Create("warrior-lair.json", 0), Create(file, classId));
        Assert.Equal(classId, hero.CharacterClassId);
        Assert.Equal(lair.Equipment.Select(item => (item.Slot, item.State.IdentifiedName)), hero.Equipment.Select(item => (item.Slot, item.State.IdentifiedName)));
        Assert.All(hero.Equipment, item => Assert.True(item.State.StatFlag));
        Assert.Equal(life, hero.LifeMaximum / 64);
    }

    [Theory]
    [InlineData("warrior-l12.json", 85, 88, true)] [InlineData("warrior-l12.json", 85, 89, false)]
    [InlineData("warrior-l16.json", 85, 94, true)] [InlineData("warrior-l16.json", 85, 95, false)]
    [InlineData("warrior-l12.json", 47, 94, true)] [InlineData("warrior-l12.json", 47, 95, false)]
    [InlineData("warrior-l16.json", 47, 94, true)] [InlineData("warrior-l16.json", 47, 95, false)]
    [InlineData("warrior-l16.json", 102, 89, true)] [InlineData("warrior-l16.json", 102, 90, false)]
    [InlineData("warrior-l16.json", 94, 79, true)] [InlineData("warrior-l16.json", 94, 80, false)]
    public void NativeMeleeCommandUsesTheExpectedMagicGearToHitBoundary(string file, int type, int roll, bool hits)
    {
        var f = HeroCombat(file, type);
        var seed = Enumerable.Range(0, 1000).Select(value => (uint)value)
            .First(value => new DeterministicLegacyRandom(value).GenerateRnd(100) == roll);
        var processor = new DiabloCombatCommandProcessor(f.Simulation.WorldState, f.NativeWorld.Spells,
            new AuthoritativeCombatRules(10, 1, 100), new DeterministicLegacyRandom(seed), playerClasses: f.NativeWorld.Classes);
        var life = f.Target.HitPointsQ6;
        Assert.True(processor.Execute(f.Player, new DiabloAttackIntent(f.Target.EntityId), 2, [f.Player]).Succeeded);
        Assert.Equal(hits, f.Target.HitPointsQ6 < life);
        Assert.Equal(type switch { 85 => (20, 100, 12, 20, 60), 94 => (26, 130, 18, 25, 75), 102 => (26, 110, 1, 24, 65), _ => (15, 45, 4, 16, 30) },
            (f.Target.MonsterLevel, f.Target.ToHit, f.Target.MinDamage, f.Target.MaxDamage, f.Target.ArmorClass));
    }

    [Theory]
    [InlineData("warrior-l12.json")] [InlineData("warrior-l16.json")]
    public void NativeInfernoCollisionUsesTheEquipmentResistanceCapAfterItsQ6Minimum(string file)
    {
        var f = HeroCombat(file, 85);
        f.Player.PositionX = 42; f.Player.PositionY = 40;
        var state = AuthoritativeNativeMonsterMissileState.Create(AuthoritativeNativeMonsterMissileKind.Inferno, f.Target);
        var projectile = new AuthoritativeProjectile(1000, f.Target.EntityId, 0, f.Missile!.SpellId, 10, 41, 40,
            41, 40, 12, AuthoritativeDamageType.Fire, 0, 20) {
            Behavior = AuthoritativeProjectileBehavior.InfernoSegment,
            NativeMissileId = state.MissileId, NativeMonsterMissile = state, ImpactLifetime = 0,
            TraveledX = 32 << 16, TraveledY = 16 << 16,
        };
        projectile.PositionX = 42; projectile.PositionY = 40;
        f.Simulation.WorldState.CombatTargets.Clear();
        f.Simulation.WorldState.Projectiles.Add(projectile.EntityId, projectile);
        var seed = Enumerable.Range(0, 1000).Select(value => (uint)value)
            .First(value => new DeterministicLegacyRandom(value).GenerateRnd(100) < 10);
        var processor = new DiabloCombatCommandProcessor(f.Simulation.WorldState, f.NativeWorld.Spells,
            new AuthoritativeCombatRules(10, 1, 100), new DeterministicLegacyRandom(seed), playerClasses: f.NativeWorld.Classes);
        var life = f.Player.Life;
        processor.AdvanceTick(1, [f.Player]);
        Assert.Equal(16, life - f.Player.Life); // Native 64 Q6 minimum, then 75% resistance, without shield blocking.
    }

    [Theory]
    [InlineData(1, 16)] [InlineData(10, 160)] [InlineData(24, 384)]
    public void SnowWitchBloodStarUsesNativeWholeHpDamageAndTheHeroesMagicResistance(int damage, int expectedQ6)
    {
        var f = HeroCombat("warrior-l16.json", 102);
        f.Player.PositionX = 42; f.Player.PositionY = 40;
        var state = AuthoritativeNativeMonsterMissileState.Create(AuthoritativeNativeMonsterMissileKind.BloodStar, f.Target);
        var velocity = DeterministicGridVelocity.CalculateNative(41, 40, 43, 40, 16);
        var projectile = new AuthoritativeProjectile(1000, f.Target.EntityId, 0, f.Missile!.SpellId, 13,
            41, 40, 43, 40, damage, AuthoritativeDamageType.Magic, 0, 253) {
            Behavior = AuthoritativeProjectileBehavior.BloodStar, NativeMissileId = state.MissileId,
            NativeMonsterMissile = state, Speed = 16, ImpactLifetime = 0,
            VelocityX = velocity.X, VelocityY = velocity.Y, TraveledX = 3 * velocity.X, TraveledY = 3 * velocity.Y,
        };
        projectile.PositionX = 42; projectile.PositionY = 40;
        f.Simulation.WorldState.CombatTargets.Clear();
        f.Simulation.WorldState.Projectiles.Add(projectile.EntityId, projectile);
        var seed = Enumerable.Range(0, 1000).Select(value => (uint)value)
            .First(value => new DeterministicLegacyRandom(value).GenerateRnd(100) < 10);
        var processor = new DiabloCombatCommandProcessor(f.Simulation.WorldState, f.NativeWorld.Spells,
            new AuthoritativeCombatRules(10, 1, 100), new DeterministicLegacyRandom(seed), playerClasses: f.NativeWorld.Classes);
        var life = f.Player.Life;
        processor.AdvanceTick(1, [f.Player]);
        Assert.Equal(expectedQ6, life - f.Player.Life);
    }

    private static NativeMonsterAnimationFixture HeroCombat(string file, int type)
    {
        var root = HellMetadataTestFixture.RepositoryRoot();
        var content = Activation();
        var hero = NativeTestParticipant.Parse(File.ReadAllText(Path.Combine(root, "tools/native-test-heroes", file)));
        var start = content.PlayerLoadouts.CreateTemplate("hero", 0, null, null, null, 10,
            testStart: hero.ToTestStart(content.Simulation.Items!, content)).CreatePlayer();
        var f = new NativeMonsterAnimationFixture(type >= 94 ? 13U : 10U, nativeType: type, combatStats: true, exactNativeStats: true);
        // The shared animation fixture deliberately leaves AC zero; restore the public monstdat value for combat.
        f.Target.ArmorClass = type switch { 85 => 60, 94 => 75, 102 => 65, _ => 30 };
        f.Player.Attributes = start.Attributes; f.Player.CharacterLevel = start.CharacterLevel;
        f.Player.Equipment.AddRange(start.Equipment);
        return f;
    }

    [Fact]
    public void HellHeroCarriesPlausibleSaleGoldWithinNativeInventoryCapacity()
    {
        var root = HellMetadataTestFixture.RepositoryRoot();
        var hero = NativeTestParticipant.Parse(File.ReadAllText(Path.Combine(root, "tools/native-test-heroes/warrior-l16.json")));
        var content = Activation();
        var player = content.PlayerLoadouts.CreateTemplate("hero", 0, null, null, null, 0,
            testStart: hero.ToTestStart(content.Simulation.Items!, content)).CreatePlayer();
        Assert.Equal(50000U, player.Gold);
        // GOLD_MAX_LIMIT is 5,000 in native items.hpp. Ten piles plus eight inventory
        // full heals (in addition to the belt) fit in the ordinary 10x4 inventory.
        Assert.True((player.Gold + 4999) / 5000 + 8 <= 40);
        Assert.Equal(8, player.Belt.Count);
    }

    [Fact]
    public void OlderPlainHeroFormatStillUsesItsOriginalEquipment()
    {
        var content = Activation();
        var hero = new NativeTestParticipant("warrior", 24, 3168651, 90, 10, 60, 40,
            new Dictionary<uint, string> { [4] = "bastard_sword" });
        var start = hero.ToTestStart(content.Simulation.Items!);
        Assert.Null(start.GeneratedEquipment);
        var player = content.PlayerLoadouts.CreateTemplate("legacy", 0, null, null, null, 0, testStart: start).CreatePlayer();
        Assert.All(player.Equipment, item => Assert.Equal(0, item.State.Magical));
        Assert.Equal(9344, player.LifeMaximum);
    }

    [Theory]
    [InlineData(4U, 0U, 26)]
    [InlineData(7U, 100004U, 26)]
    [InlineData(4U, 100004U, 27)]
    public void InvalidNativeEquipmentRollsCannotEnterTheLoadout(uint slot, uint seed, int itemLevel)
    {
        var content = Activation();
        var hero = new NativeTestParticipant("warrior", 26, 5459523, 90, 10, 60, 50,
            new Dictionary<uint, string> { [4] = "bastard_sword" }) {
            EquipmentRolls = new Dictionary<uint, NativeTestParticipant.EquipmentRoll> { [slot] = new(seed, itemLevel) },
        };
        Assert.Throws<InvalidDataException>(() => hero.ToTestStart(content.Simulation.Items!, content));
    }
}
