using Devilution.Server.Commands;
using Devilution.Server.Replay;
using Devilution.Server.Stores;
using Devilution.Data;
using Devilution.Protocol.V1;
using Xunit;

namespace Devilution.Server.Tests;

/** Executes a replay against the checked-in base store catalog. */
public sealed partial class BaseContentReplayTests
{
    [Theory]
    [InlineData("gameplay-class-physical-damage.json", 1, 94)]
    [InlineData("gameplay-class-physical-damage-knockback.json", 1, 94)]
    [InlineData("gameplay-class-physical-damage-monk.json", 3, 93)]
    [InlineData("gameplay-class-physical-damage-bard.json", 4, 93)]
    [InlineData("gameplay-class-physical-damage-barbarian.json", 5, 89)]
    [InlineData("gameplay-class-physical-damage-barbarian-armor-piercing.json", 5, 89)]
    [InlineData("gameplay-class-physical-damage-warrior.json", 0, 93)]
    [InlineData("gameplay-class-physical-damage-sorcerer.json", 2, 95)]
    [InlineData("gameplay-class-physical-damage-armor.json", 0, 93)]
    [InlineData("gameplay-class-physical-damage-miss.json", 2, 100)]
    [InlineData("gameplay-class-physical-damage-miss-elemental.json", 2, 88)]
    [InlineData("gameplay-class-physical-damage-armor-piercing.json", 0, 93)]
    [InlineData("gameplay-class-physical-damage-hell.json", 0, 600)]
    [InlineData("gameplay-class-physical-damage-modifiers.json", 0, 90)]
    [InlineData("gameplay-class-physical-damage-to-hit.json", 0, 93)]
    [InlineData("gameplay-class-physical-damage-undead-sword.json", 0, 96)]
    [InlineData("gameplay-class-physical-damage-undead-mace.json", 0, 90)]
    [InlineData("gameplay-class-physical-damage-animal-sword.json", 0, 90)]
    [InlineData("gameplay-class-physical-damage-animal-mace.json", 0, 96)]
    [InlineData("gameplay-class-physical-damage-demon-triple.json", 0, 79)]
    [InlineData("gameplay-class-physical-damage-hellfire-devastation.json", 0, 58)]
    [InlineData("gameplay-class-physical-damage-hellfire-armor-piercing.json", 0, 93)]
    [InlineData("gameplay-class-physical-damage-hellfire-decay.json", 0, 93)]
    [InlineData("gameplay-class-physical-damage-hellfire-jesters.json", 0, 95)]
    [InlineData("gameplay-class-physical-damage-hellfire-peril.json", 0, 86)]
    [InlineData("gameplay-class-physical-damage-hellfire-peril-get-hit.json", 0, 86)]
    public void ClassPhysicalDamageUsesExplicitAttributesAtSharedCheckpoint(
        string fixtureName,
        int expectedClassId,
        int expectedHitPoints,
        int expectedMinimumDamage = 4,
        int expectedMaximumDamage = 4)
    {
        var fixture = ReplayFixtureLoader.Load(File.ReadAllText(Path.Combine(
            AppContext.BaseDirectory,
            "Fixtures",
            fixtureName)));
        var contentRoot = Path.Combine(FindRepositoryRoot(), "server", "content", "base");
        AssertUsesBaseContentManifest(fixture, contentRoot);
        var initial = fixture.InitialState;
        var classes = AuthoritativePlayerClassCatalog.LoadTsv(
            "classes.tsv",
            File.ReadAllText(Path.Combine(contentRoot, "classes.tsv")));
        var classDefinition = classes.GetRequired(checked((uint)initial.CharacterClass));
        var attributes = classDefinition.CreateStartingAttributes() with {
            Strength = new PlayerAttributeState(initial.Strength, initial.Strength),
            Magic = new PlayerAttributeState(initial.Magic, initial.Magic),
            Dexterity = new PlayerAttributeState(initial.Dexterity, initial.Dexterity),
            Vitality = new PlayerAttributeState(initial.Vitality, initial.Vitality),
        };
        var executor = new StoreSimulationExecutor(
            new StoreCatalog(),
            initial.Gold,
            initial.Experience,
            initial.Life,
            initial.Mana,
            startingEquipment: initial.Equipment
                .Select(item => item.ToEquippedStoreItem())
                .ToArray(),
            startingAttributes: attributes,
            startingManaMaximum: initial.ManaMaximum,
            startingPositionX: initial.PositionX,
            startingPositionY: initial.PositionY,
            startingLifeMaximum: initial.Life,
            startingCharacterLevel: initial.CharacterLevel,
            startingCharacterClassId: checked((uint)initial.CharacterClass),
            startingCombatTargets: [new AuthoritativeCombatTarget(
                initial.CombatTargetEntityId,
                initial.CombatTargetPositionX,
                initial.CombatTargetPositionY,
                initial.CombatTargetHitPoints,
                armorClass: initial.CombatTargetArmorClass,
                maxHitPoints: initial.CombatTargetMaxHitPoints,
                undead: initial.CombatTargetUndead,
                demon: initial.CombatTargetDemon,
                animal: initial.CombatTargetAnimal)],
            startingPlayerClasses: classes,
            startingPlayerClass: classDefinition,
            difficulty: fixture.Difficulty,
            startingCombatRules: new AuthoritativeCombatRules(
                10,
                1,
                100,
                gameVariant: fixture.GameVariant),
            startingRandomSeed: checked((uint)fixture.RngSeed));

        var beforeAttack = Assert.Single(
            executor.CreateSnapshot(initial.Player, 1, 0).Players);
        Assert.Equal((uint)expectedClassId, beforeAttack.CharacterClassId);
        Assert.Equal(initial.Dexterity, beforeAttack.Attributes.Dexterity.Current);
        Assert.Equal(expectedMinimumDamage, Assert.Single(beforeAttack.Equipment).State.MinDamage);
        Assert.Equal(expectedMaximumDamage, Assert.Single(beforeAttack.Equipment).State.MaxDamage);

        var result = ReplayFixtureExecutor.Execute(
            fixture,
            executor,
            new AuthoritativeCommandServer(executor));

        Assert.Equal(CommandStatus.Accepted, Assert.Single(result.Results).Status);
        Assert.Equal(expectedHitPoints, Assert.Single(result.FinalSnapshot.Monsters).HitPoints);
        if (fixtureName == "gameplay-class-physical-damage-knockback.json") {
            var monster = Assert.Single(result.FinalSnapshot.Monsters);
            Assert.Equal(2, monster.PositionX);
            Assert.Equal(0, monster.PositionY);
        }
        Assert.Equal(
            fixture.Checkpoints.Select(checkpoint => checkpoint.StateSha256),
            result.Checkpoints.Select(checkpoint => checkpoint.ActualStateSha256));
    }

    [Fact]
    public void ElementalEquipmentAttackMatchesNativeReplayCheckpoint()
    {
        var fixture = ReplayFixtureLoader.Load(File.ReadAllText(Path.Combine(
            AppContext.BaseDirectory,
            "Fixtures",
            "gameplay-elemental-equipment.json")));
        var contentRoot = Path.Combine(FindRepositoryRoot(), "server", "content", "base");
        AssertUsesBaseContentManifest(fixture, contentRoot);
        var initial = fixture.InitialState;
        var executor = new StoreSimulationExecutor(
            new StoreCatalog(),
            initial.Gold,
            initial.Experience,
            initial.Life,
            initial.Mana,
            startingEquipment: initial.Equipment
                .Select(item => item.ToEquippedStoreItem())
                .ToArray(),
            startingManaMaximum: initial.ManaMaximum,
            startingPositionX: initial.PositionX,
            startingPositionY: initial.PositionY,
            startingLifeMaximum: initial.Life,
            startingCombatTargets: [new AuthoritativeCombatTarget(
                initial.CombatTargetEntityId,
                initial.CombatTargetPositionX,
                initial.CombatTargetPositionY,
                initial.CombatTargetHitPoints,
                armorClass: initial.CombatTargetArmorClass,
                maxHitPoints: initial.CombatTargetMaxHitPoints,
                fireResistance: initial.CombatTargetFireResistance,
                lightningResistance: initial.CombatTargetLightningResistance)],
            startingCombatRules: new AuthoritativeCombatRules(10, 1, 100),
            startingRandomSeed: checked((uint)fixture.RngSeed));

        var result = ReplayFixtureExecutor.Execute(
            fixture,
            executor,
            new AuthoritativeCommandServer(executor));

        Assert.Equal(CommandStatus.Accepted, Assert.Single(result.Results).Status);
        Assert.Equal(82, Assert.Single(result.FinalSnapshot.Monsters).HitPoints);
        Assert.Equal(
            fixture.Checkpoints.Select(checkpoint => checkpoint.StateSha256),
            result.Checkpoints.Select(checkpoint => checkpoint.ActualStateSha256));
    }

    [Fact]
    public void RangedElementalAttackSelectsArrowChannelsAtSharedCheckpoint()
    {
        var fixture = ReplayFixtureLoader.Load(File.ReadAllText(Path.Combine(
            AppContext.BaseDirectory,
            "Fixtures",
            "gameplay-elemental-arrows.json")));
        var contentRoot = Path.Combine(FindRepositoryRoot(), "server", "content", "base");
        AssertUsesBaseContentManifest(fixture, contentRoot);
        var initial = fixture.InitialState;
        var executor = new StoreSimulationExecutor(
            new StoreCatalog(),
            initial.Gold,
            initial.Experience,
            initial.Life,
            initial.Mana,
            startingEquipment: initial.Equipment
                .Select(item => item.ToEquippedStoreItem())
                .ToArray(),
            startingManaMaximum: initial.ManaMaximum,
            startingPositionX: initial.PositionX,
            startingPositionY: initial.PositionY,
            startingLifeMaximum: initial.Life,
            startingCombatTargets: [new AuthoritativeCombatTarget(
                initial.CombatTargetEntityId,
                initial.CombatTargetPositionX,
                initial.CombatTargetPositionY,
                initial.CombatTargetHitPoints,
                maxHitPoints: initial.CombatTargetMaxHitPoints)],
            startingCombatRules: new AuthoritativeCombatRules(1, 1, 100),
            startingRandomSeed: checked((uint)fixture.RngSeed));

        var result = ReplayFixtureExecutor.Execute(
            fixture,
            executor,
            new AuthoritativeCommandServer(executor));

        Assert.Equal(CommandStatus.Accepted, Assert.Single(result.Results).Status);
        var arrowTarget = Assert.Single(result.FinalSnapshot.Monsters);
        Assert.Equal(100, arrowTarget.HitPoints);
        var arrow = Assert.Single(result.FinalSnapshot.Projectiles);
        Assert.Equal(58, arrow.Behavior);
        Assert.Equal(64, arrow.DamageQ6);
        Assert.Equal(4, arrow.ElementalFireDamage);
        Assert.Equal(22695478U, result.FinalSnapshot.RandomState);
        Assert.Equal(
            fixture.Checkpoints.Select(checkpoint => checkpoint.StateSha256),
            result.Checkpoints.Select(checkpoint => checkpoint.ActualStateSha256));
    }

    [Fact]
    public void MonkPhysicalDamageTreatsUnknownHandItemAsUnarmed()
    {
        var fixture = ReplayFixtureLoader.Load(File.ReadAllText(Path.Combine(
            AppContext.BaseDirectory,
            "Fixtures",
            "gameplay-class-physical-damage-monk-unknown-hand.json")));
        var contentRoot = Path.Combine(FindRepositoryRoot(), "server", "content", "base");
        AssertUsesBaseContentManifest(fixture, contentRoot);
        var initial = fixture.InitialState;
        var classes = AuthoritativePlayerClassCatalog.LoadTsv(
            "classes.tsv",
            File.ReadAllText(Path.Combine(contentRoot, "classes.tsv")));
        var classDefinition = classes.GetRequired(checked((uint)initial.CharacterClass));
        var attributes = classDefinition.CreateStartingAttributes() with {
            Strength = new PlayerAttributeState(initial.Strength, initial.Strength),
            Magic = new PlayerAttributeState(initial.Magic, initial.Magic),
            Dexterity = new PlayerAttributeState(initial.Dexterity, initial.Dexterity),
            Vitality = new PlayerAttributeState(initial.Vitality, initial.Vitality),
        };
        var executor = new StoreSimulationExecutor(
            new StoreCatalog(),
            initial.Gold,
            initial.Experience,
            initial.Life,
            initial.Mana,
            startingEquipment: initial.Equipment
                .Select(item => item.ToEquippedStoreItem())
                .ToArray(),
            startingAttributes: attributes,
            startingManaMaximum: initial.ManaMaximum,
            startingPositionX: initial.PositionX,
            startingPositionY: initial.PositionY,
            startingLifeMaximum: initial.Life,
            startingCharacterLevel: initial.CharacterLevel,
            startingCharacterClassId: checked((uint)initial.CharacterClass),
            startingCombatTargets: [new AuthoritativeCombatTarget(
                initial.CombatTargetEntityId,
                initial.CombatTargetPositionX,
                initial.CombatTargetPositionY,
                initial.CombatTargetHitPoints,
                armorClass: initial.CombatTargetArmorClass,
                maxHitPoints: initial.CombatTargetMaxHitPoints)],
            startingPlayerClasses: classes,
            startingPlayerClass: classDefinition,
            startingCombatRules: new AuthoritativeCombatRules(10, 1, 100),
            startingRandomSeed: checked((uint)fixture.RngSeed));

        var result = ReplayFixtureExecutor.Execute(
            fixture,
            executor,
            new AuthoritativeCommandServer(executor));

        Assert.Equal(CommandStatus.Accepted, Assert.Single(result.Results).Status);
        Assert.Equal(88, Assert.Single(result.FinalSnapshot.Monsters).HitPoints);
        Assert.Equal(
            fixture.Checkpoints.Select(checkpoint => checkpoint.StateSha256),
            result.Checkpoints.Select(checkpoint => checkpoint.ActualStateSha256));
    }

    [Fact]
    public void MultipleArrowsPreservesVolleySpreadAndActivationDelay()
    {
        var fixture = ReplayFixtureLoader.Load(File.ReadAllText(Path.Combine(
            AppContext.BaseDirectory,
            "Fixtures",
            "gameplay-ranged-multiple-arrows.json")));
        var contentRoot = Path.Combine(FindRepositoryRoot(), "server", "content", "base");
        AssertUsesBaseContentManifest(fixture, contentRoot);
        var initial = fixture.InitialState;
        var executor = new StoreSimulationExecutor(
            new StoreCatalog(),
            initial.Gold,
            initial.Experience,
            initial.Life,
            initial.Mana,
            startingEquipment: initial.Equipment
                .Select(item => item.ToEquippedStoreItem())
                .ToArray(),
            startingManaMaximum: initial.ManaMaximum,
            startingPositionX: initial.PositionX,
            startingPositionY: initial.PositionY,
            startingLifeMaximum: initial.Life,
            startingCombatTargets: [new AuthoritativeCombatTarget(
                initial.CombatTargetEntityId,
                initial.CombatTargetPositionX,
                initial.CombatTargetPositionY,
                initial.CombatTargetHitPoints,
                maxHitPoints: initial.CombatTargetMaxHitPoints)],
            startingCombatRules: new AuthoritativeCombatRules(1, 1, 100),
            startingRandomSeed: checked((uint)fixture.RngSeed));

        var result = ReplayFixtureExecutor.Execute(
            fixture,
            executor,
            new AuthoritativeCommandServer(executor));

        Assert.Equal(CommandStatus.Accepted, Assert.Single(result.Results).Status);
        var arrows = result.FinalSnapshot.Projectiles.OrderBy(projectile => projectile.EntityId).ToArray();
        Assert.Equal(3, arrows.Length);
        Assert.All(arrows, arrow => {
            Assert.Equal(58, arrow.Behavior);
            Assert.Equal(1, arrow.Damage);
            Assert.Equal(64, arrow.DamageQ6);
            Assert.Equal(9U, arrow.TargetEntityId);
        });
        Assert.Equal((0, 0), (arrows[0].PositionX, arrows[0].PositionY));
        Assert.Equal((0, 0), (arrows[1].PositionX, arrows[1].PositionY));
        Assert.Equal((0, 1), (arrows[2].PositionX, arrows[2].PositionY));
        Assert.Equal(0U, arrows[0].ActivationDelayTicks);
        Assert.Equal(2U, arrows[1].ActivationDelayTicks);
        Assert.Equal(2U, arrows[2].ActivationDelayTicks);
        Assert.Equal(
            fixture.Checkpoints.Select(checkpoint => checkpoint.StateSha256),
            result.Checkpoints.Select(checkpoint => checkpoint.ActualStateSha256));
    }

    [Fact]
    public void ClassMultipleArrowsUsePerArrowHitSeeds()
    {
        var fixture = ReplayFixtureLoader.Load(File.ReadAllText(Path.Combine(
            AppContext.BaseDirectory,
            "Fixtures",
            "gameplay-ranged-class-multiple-arrows-hit-seeds.json")));
        var contentRoot = Path.Combine(FindRepositoryRoot(), "server", "content", "base");
        AssertUsesBaseContentManifest(fixture, contentRoot);
        var initial = fixture.InitialState;
        var classes = AuthoritativePlayerClassCatalog.LoadTsv(
            "classes.tsv",
            File.ReadAllText(Path.Combine(contentRoot, "classes.tsv")));
        var classDefinition = classes.GetRequired(checked((uint)initial.CharacterClass));
        var attributes = classDefinition.CreateStartingAttributes() with {
            Strength = new PlayerAttributeState(initial.Strength, initial.Strength),
            Magic = new PlayerAttributeState(initial.Magic, initial.Magic),
            Dexterity = new PlayerAttributeState(initial.Dexterity, initial.Dexterity),
            Vitality = new PlayerAttributeState(initial.Vitality, initial.Vitality),
        };
        var executor = new StoreSimulationExecutor(
            new StoreCatalog(),
            initial.Gold,
            initial.Experience,
            initial.Life,
            initial.Mana,
            startingAttributes: attributes,
            startingEquipment: initial.Equipment
                .Select(item => item.ToEquippedStoreItem())
                .ToArray(),
            startingManaMaximum: initial.ManaMaximum,
            startingPositionX: initial.PositionX,
            startingPositionY: initial.PositionY,
            startingLifeMaximum: initial.Life,
            startingCharacterLevel: initial.CharacterLevel,
            startingCharacterClassId: checked((uint)initial.CharacterClass),
            startingPlayerClasses: classes,
            startingPlayerClass: classDefinition,
            startingCombatTargets: [new AuthoritativeCombatTarget(
                initial.CombatTargetEntityId,
                initial.CombatTargetPositionX,
                initial.CombatTargetPositionY,
                initial.CombatTargetHitPoints,
                armorClass: initial.CombatTargetArmorClass,
                maxHitPoints: initial.CombatTargetMaxHitPoints)],
            startingCombatRules: new AuthoritativeCombatRules(1, 1, 100),
            startingRandomSeed: checked((uint)fixture.RngSeed));

        var result = ReplayFixtureExecutor.Execute(
            fixture,
            executor,
            new AuthoritativeCommandServer(executor));

        Assert.Equal(CommandStatus.Accepted, Assert.Single(result.Results).Status);
        var arrows = result.FinalSnapshot.Projectiles
            .OrderBy(projectile => projectile.EntityId)
            .ToArray();
        Assert.Equal(3, arrows.Length);
        Assert.False(arrows[0].AttackHit);
        Assert.Equal(0, arrows[0].DamageQ6);
        Assert.True(arrows[1].AttackHit);
        Assert.Equal(6, arrows[1].Damage);
        Assert.Equal(384, arrows[1].DamageQ6);
        Assert.False(arrows[2].AttackHit);
        Assert.Equal(0, arrows[2].DamageQ6);
        Assert.Equal(2867233980U, result.FinalSnapshot.RandomState);
        Assert.Equal(
            fixture.Checkpoints.Select(checkpoint => checkpoint.StateSha256),
            result.Checkpoints.Select(checkpoint => checkpoint.ActualStateSha256));
    }

    [Fact]
    public void RangedElementalAttackAppliesChannelsAtProjectileImpact()
    {
        var fixture = ReplayFixtureLoader.Load(File.ReadAllText(Path.Combine(
            AppContext.BaseDirectory,
            "Fixtures",
            "gameplay-ranged-elemental-impact.json")));
        var contentRoot = Path.Combine(FindRepositoryRoot(), "server", "content", "base");
        AssertUsesBaseContentManifest(fixture, contentRoot);
        var initial = fixture.InitialState;
        var executor = new StoreSimulationExecutor(
            new StoreCatalog(),
            initial.Gold,
            initial.Experience,
            initial.Life,
            initial.Mana,
            startingEquipment: initial.Equipment
                .Select(item => item.ToEquippedStoreItem())
                .ToArray(),
            startingManaMaximum: initial.ManaMaximum,
            startingPositionX: initial.PositionX,
            startingPositionY: initial.PositionY,
            startingLifeMaximum: initial.Life,
            startingCombatTargets: [new AuthoritativeCombatTarget(
                initial.CombatTargetEntityId,
                initial.CombatTargetPositionX,
                initial.CombatTargetPositionY,
                initial.CombatTargetHitPoints,
                maxHitPoints: initial.CombatTargetMaxHitPoints,
                fireResistance: initial.CombatTargetFireResistance)],
            startingCombatRules: new AuthoritativeCombatRules(1, 1, 100),
            startingRandomSeed: checked((uint)fixture.RngSeed));

        var result = ReplayFixtureExecutor.Execute(
            fixture,
            executor,
            new AuthoritativeCommandServer(executor));

        Assert.Equal(CommandStatus.Accepted, Assert.Single(result.Results).Status);
        var target = Assert.Single(result.FinalSnapshot.Monsters);
        Assert.Equal(97, target.HitPoints);
        Assert.Empty(result.FinalSnapshot.Projectiles);
        Assert.Equal(
            fixture.Checkpoints.Select(checkpoint => checkpoint.StateSha256),
            result.Checkpoints.Select(checkpoint => checkpoint.ActualStateSha256));
    }

    [Fact]
    public void RangedMissDoesNotCarryElementalChannels()
    {
        var fixture = ReplayFixtureLoader.Load(File.ReadAllText(Path.Combine(
            AppContext.BaseDirectory,
            "Fixtures",
            "gameplay-ranged-miss-elemental.json")));
        var contentRoot = Path.Combine(FindRepositoryRoot(), "server", "content", "base");
        AssertUsesBaseContentManifest(fixture, contentRoot);
        var initial = fixture.InitialState;
        var classes = AuthoritativePlayerClassCatalog.LoadTsv(
            "classes.tsv",
            File.ReadAllText(Path.Combine(contentRoot, "classes.tsv")));
        var classDefinition = classes.GetRequired(checked((uint)initial.CharacterClass));
        var attributes = classDefinition.CreateStartingAttributes() with {
            Strength = new PlayerAttributeState(initial.Strength, initial.Strength),
            Magic = new PlayerAttributeState(initial.Magic, initial.Magic),
            Dexterity = new PlayerAttributeState(initial.Dexterity, initial.Dexterity),
            Vitality = new PlayerAttributeState(initial.Vitality, initial.Vitality),
        };
        var executor = new StoreSimulationExecutor(
            new StoreCatalog(),
            initial.Gold,
            initial.Experience,
            initial.Life,
            initial.Mana,
            startingAttributes: attributes,
            startingEquipment: initial.Equipment
                .Select(item => item.ToEquippedStoreItem())
                .ToArray(),
            startingManaMaximum: initial.ManaMaximum,
            startingPositionX: initial.PositionX,
            startingPositionY: initial.PositionY,
            startingLifeMaximum: initial.Life,
            startingCharacterLevel: initial.CharacterLevel,
            startingCharacterClassId: checked((uint)initial.CharacterClass),
            startingPlayerClasses: classes,
            startingPlayerClass: classDefinition,
            startingCombatTargets: [new AuthoritativeCombatTarget(
                initial.CombatTargetEntityId,
                initial.CombatTargetPositionX,
                initial.CombatTargetPositionY,
                initial.CombatTargetHitPoints,
                armorClass: initial.CombatTargetArmorClass,
                maxHitPoints: initial.CombatTargetMaxHitPoints)],
            startingCombatRules: new AuthoritativeCombatRules(1, 1, 100),
            startingRandomSeed: checked((uint)fixture.RngSeed));

        var result = ReplayFixtureExecutor.Execute(
            fixture,
            executor,
            new AuthoritativeCommandServer(executor));

        Assert.Equal(CommandStatus.Accepted, Assert.Single(result.Results).Status);
        var target = Assert.Single(result.FinalSnapshot.Monsters);
        Assert.Equal(100, target.HitPoints);
        var arrow = Assert.Single(result.FinalSnapshot.Projectiles);
        Assert.False(arrow.AttackHit);
        Assert.Equal(0, arrow.Damage);
        Assert.Equal(0, arrow.DamageQ6);
        Assert.Equal(0, arrow.ElementalFireDamage);
        Assert.Equal(0, arrow.ElementalLightningDamage);
        Assert.Equal(22695478U, result.FinalSnapshot.RandomState);
        Assert.Equal(
            fixture.Checkpoints.Select(checkpoint => checkpoint.StateSha256),
            result.Checkpoints.Select(checkpoint => checkpoint.ActualStateSha256));
    }

    [Fact]
    public void HellfireRangedMissSkipsPostHitEffectRolls()
    {
        var fixture = ReplayFixtureLoader.Load(File.ReadAllText(Path.Combine(
            AppContext.BaseDirectory,
            "Fixtures",
            "gameplay-ranged-hellfire-miss-effects.json")));
        var repositoryRoot = FindRepositoryRoot();
        var basePack = ContentPackLoader.LoadManifestDirectory(
            Path.Combine(repositoryRoot, "server", "content", "base"));
        var hellfirePack = ContentPackLoader.LoadManifestDirectory(
            Path.Combine(repositoryRoot, "server", "content", "hellfire"));
        AssertUsesContentManifest(
            fixture,
            new ContentManifest("hellfire", "1", [basePack, hellfirePack]));
        var initial = fixture.InitialState;
        var classes = AuthoritativePlayerClassCatalog.LoadTsv(
            "classes.tsv",
            File.ReadAllText(Path.Combine(repositoryRoot, "server", "content", "base", "classes.tsv")));
        var classDefinition = classes.GetRequired(checked((uint)initial.CharacterClass));
        var attributes = classDefinition.CreateStartingAttributes() with {
            Strength = new PlayerAttributeState(initial.Strength, initial.Strength),
            Magic = new PlayerAttributeState(initial.Magic, initial.Magic),
            Dexterity = new PlayerAttributeState(initial.Dexterity, initial.Dexterity),
            Vitality = new PlayerAttributeState(initial.Vitality, initial.Vitality),
        };
        var executor = new StoreSimulationExecutor(
            new StoreCatalog(),
            initial.Gold,
            initial.Experience,
            initial.Life,
            initial.Mana,
            startingAttributes: attributes,
            startingEquipment: initial.Equipment
                .Select(item => item.ToEquippedStoreItem())
                .ToArray(),
            startingManaMaximum: initial.ManaMaximum,
            startingPositionX: initial.PositionX,
            startingPositionY: initial.PositionY,
            startingLifeMaximum: initial.Life,
            startingCharacterLevel: initial.CharacterLevel,
            startingCharacterClassId: checked((uint)initial.CharacterClass),
            startingPlayerClasses: classes,
            startingPlayerClass: classDefinition,
            startingCombatTargets: [new AuthoritativeCombatTarget(
                initial.CombatTargetEntityId,
                initial.CombatTargetPositionX,
                initial.CombatTargetPositionY,
                initial.CombatTargetHitPoints,
                armorClass: initial.CombatTargetArmorClass,
                maxHitPoints: initial.CombatTargetMaxHitPoints)],
            startingCombatRules: new AuthoritativeCombatRules(
                1,
                1,
                100,
                gameVariant: fixture.GameVariant),
            startingRandomSeed: checked((uint)fixture.RngSeed));

        var result = ReplayFixtureExecutor.Execute(
            fixture,
            executor,
            new AuthoritativeCommandServer(executor));

        Assert.Equal(CommandStatus.Accepted, Assert.Single(result.Results).Status);
        var arrow = Assert.Single(result.FinalSnapshot.Projectiles);
        Assert.False(arrow.AttackHit);
        Assert.Equal(0, arrow.DamageQ6);
        Assert.False(arrow.DoppelgangerProc);
        Assert.Equal(22695478U, result.FinalSnapshot.RandomState);
        Assert.Equal(
            fixture.Checkpoints.Select(checkpoint => checkpoint.StateSha256),
            result.Checkpoints.Select(checkpoint => checkpoint.ActualStateSha256));
    }

    [Fact]
    public void RangedClassDamageUsesAuthoredRogueBowProfile()
    {
        var fixture = ReplayFixtureLoader.Load(File.ReadAllText(Path.Combine(
            AppContext.BaseDirectory,
            "Fixtures",
            "gameplay-ranged-class-damage.json")));
        var contentRoot = Path.Combine(FindRepositoryRoot(), "server", "content", "base");
        AssertUsesBaseContentManifest(fixture, contentRoot);
        var initial = fixture.InitialState;
        var classes = AuthoritativePlayerClassCatalog.LoadTsv(
            "classes.tsv",
            File.ReadAllText(Path.Combine(contentRoot, "classes.tsv")));
        var classDefinition = classes.GetRequired(checked((uint)initial.CharacterClass));
        var attributes = classDefinition.CreateStartingAttributes() with {
            Strength = new PlayerAttributeState(initial.Strength, initial.Strength),
            Magic = new PlayerAttributeState(initial.Magic, initial.Magic),
            Dexterity = new PlayerAttributeState(initial.Dexterity, initial.Dexterity),
            Vitality = new PlayerAttributeState(initial.Vitality, initial.Vitality),
        };
        var executor = new StoreSimulationExecutor(
            new StoreCatalog(),
            initial.Gold,
            initial.Experience,
            initial.Life,
            initial.Mana,
            startingAttributes: attributes,
            startingEquipment: initial.Equipment
                .Select(item => item.ToEquippedStoreItem())
                .ToArray(),
            startingManaMaximum: initial.ManaMaximum,
            startingPositionX: initial.PositionX,
            startingPositionY: initial.PositionY,
            startingLifeMaximum: initial.Life,
            startingCharacterLevel: initial.CharacterLevel,
            startingCharacterClassId: checked((uint)initial.CharacterClass),
            startingPlayerClasses: classes,
            startingPlayerClass: classDefinition,
            startingCombatTargets: [new AuthoritativeCombatTarget(
                initial.CombatTargetEntityId,
                initial.CombatTargetPositionX,
                initial.CombatTargetPositionY,
                initial.CombatTargetHitPoints,
                armorClass: initial.CombatTargetArmorClass,
                maxHitPoints: initial.CombatTargetMaxHitPoints)],
            startingCombatRules: new AuthoritativeCombatRules(1, 1, 100),
            startingRandomSeed: checked((uint)fixture.RngSeed));

        var result = ReplayFixtureExecutor.Execute(
            fixture,
            executor,
            new AuthoritativeCommandServer(executor));

        Assert.Equal(CommandStatus.Accepted, Assert.Single(result.Results).Status);
        var arrow = Assert.Single(result.FinalSnapshot.Projectiles);
        Assert.Equal(6, arrow.Damage);
        Assert.Equal(384, arrow.DamageQ6);
        Assert.Equal(22695478U, result.FinalSnapshot.RandomState);
        Assert.Equal(
            fixture.Checkpoints.Select(checkpoint => checkpoint.StateSha256),
            result.Checkpoints.Select(checkpoint => checkpoint.ActualStateSha256));
    }

    [Theory]
    [InlineData("gameplay-ranged-class-monk.json", 3, 5, 22695478U)]
    [InlineData("gameplay-ranged-class-bard.json", 4, 6, 22695478U)]
    [InlineData("gameplay-ranged-class-sorcerer.json", 2, 6, 22695478U)]
    [InlineData("gameplay-ranged-class-barbarian.json", 5, 4, 2156045615U)]
    public void RangedClassDamageUsesEachNativeClassProfile(
        string fixtureName,
        int expectedClassId,
        int expectedDamage,
        uint expectedRandomState)
    {
        var fixture = ReplayFixtureLoader.Load(File.ReadAllText(Path.Combine(
            AppContext.BaseDirectory,
            "Fixtures",
            fixtureName)));
        var contentRoot = Path.Combine(FindRepositoryRoot(), "server", "content", "base");
        AssertUsesBaseContentManifest(fixture, contentRoot);
        Assert.Equal(expectedClassId, fixture.InitialState.CharacterClass);

        var result = ExecuteRangedClassFixture(fixture, contentRoot);

        Assert.Equal(CommandStatus.Accepted, Assert.Single(result.Results).Status);
        var arrow = Assert.Single(result.FinalSnapshot.Projectiles);
        Assert.True(arrow.AttackHit);
        Assert.Equal(expectedDamage, arrow.Damage);
        Assert.Equal(expectedDamage * 64, arrow.DamageQ6);
        Assert.Equal(expectedRandomState, result.FinalSnapshot.RandomState);
        Assert.Equal(
            fixture.Checkpoints.Select(checkpoint => checkpoint.StateSha256),
            result.Checkpoints.Select(checkpoint => checkpoint.ActualStateSha256));
    }

    [Fact]
    public void RangedClassDamageUsesLegacyFallbackWhenStrengthIsZero()
    {
        var fixture = ReplayFixtureLoader.Load(File.ReadAllText(Path.Combine(
            AppContext.BaseDirectory,
            "Fixtures",
            "gameplay-ranged-class-zero-strength.json")));
        var contentRoot = Path.Combine(FindRepositoryRoot(), "server", "content", "base");
        AssertUsesBaseContentManifest(fixture, contentRoot);

        var result = ExecuteRangedClassFixture(fixture, contentRoot);

        Assert.Equal(CommandStatus.Accepted, Assert.Single(result.Results).Status);
        var arrow = Assert.Single(result.FinalSnapshot.Projectiles);
        Assert.True(arrow.AttackHit);
        Assert.Equal(1, arrow.Damage);
        Assert.Equal(64, arrow.DamageQ6);
        Assert.Equal(1U, result.FinalSnapshot.RandomState);
        Assert.Equal(
            fixture.Checkpoints.Select(checkpoint => checkpoint.StateSha256),
            result.Checkpoints.Select(checkpoint => checkpoint.ActualStateSha256));
    }

    [Fact]
    public void RangedClassAttackPreservesNativeLifeStealOrdering()
    {
        var fixture = ReplayFixtureLoader.Load(File.ReadAllText(Path.Combine(
            AppContext.BaseDirectory,
            "Fixtures",
            "gameplay-ranged-resource-restoration.json")));
        var contentRoot = Path.Combine(FindRepositoryRoot(), "server", "content", "base");
        AssertUsesBaseContentManifest(fixture, contentRoot);

        var result = ExecuteRangedClassFixture(fixture, contentRoot);
        var player = Assert.Single(result.FinalSnapshot.Players);

        Assert.Equal(CommandStatus.Accepted, Assert.Single(result.Results).Status);
        Assert.Equal(519, player.Life);
        Assert.Equal(24, player.Mana);
        Assert.Empty(result.FinalSnapshot.Projectiles);
        Assert.Equal(2, result.Checkpoints.Count);
        Assert.Equal(
            ["497ccd5f8b204e98aaaacfece4a2292b18f9223e14c7ef68419c6bc64deaef32", "d25cb863285ea16e9013c1cc440d60bb38de662468db3f4fe8a5f7ed5b92f20a"],
            result.Checkpoints.Select(checkpoint => checkpoint.ActualStateSha256));
    }

    [Fact]
    public void RangedClassDamageAppliesHellArmorBeforeProjectileCapture()
    {
        var fixture = ReplayFixtureLoader.Load(File.ReadAllText(Path.Combine(
            AppContext.BaseDirectory,
            "Fixtures",
            "gameplay-ranged-class-hell.json")));
        var contentRoot = Path.Combine(FindRepositoryRoot(), "server", "content", "base");
        AssertUsesBaseContentManifest(fixture, contentRoot);
        var initial = fixture.InitialState;
        var classes = AuthoritativePlayerClassCatalog.LoadTsv(
            "classes.tsv",
            File.ReadAllText(Path.Combine(contentRoot, "classes.tsv")));
        var classDefinition = classes.GetRequired(checked((uint)initial.CharacterClass));
        var attributes = classDefinition.CreateStartingAttributes() with {
            Strength = new PlayerAttributeState(initial.Strength, initial.Strength),
            Magic = new PlayerAttributeState(initial.Magic, initial.Magic),
            Dexterity = new PlayerAttributeState(initial.Dexterity, initial.Dexterity),
            Vitality = new PlayerAttributeState(initial.Vitality, initial.Vitality),
        };
        var executor = new StoreSimulationExecutor(
            new StoreCatalog(),
            initial.Gold,
            initial.Experience,
            initial.Life,
            initial.Mana,
            startingAttributes: attributes,
            startingEquipment: initial.Equipment
                .Select(item => item.ToEquippedStoreItem())
                .ToArray(),
            startingManaMaximum: initial.ManaMaximum,
            startingPositionX: initial.PositionX,
            startingPositionY: initial.PositionY,
            startingLifeMaximum: initial.Life,
            startingCharacterLevel: initial.CharacterLevel,
            startingCharacterClassId: checked((uint)initial.CharacterClass),
            startingPlayerClasses: classes,
            startingPlayerClass: classDefinition,
            difficulty: fixture.Difficulty,
            startingCombatTargets: [new AuthoritativeCombatTarget(
                initial.CombatTargetEntityId,
                initial.CombatTargetPositionX,
                initial.CombatTargetPositionY,
                initial.CombatTargetHitPoints,
                armorClass: initial.CombatTargetArmorClass,
                maxHitPoints: initial.CombatTargetMaxHitPoints)],
            startingCombatRules: new AuthoritativeCombatRules(1, 1, 100),
            startingRandomSeed: checked((uint)fixture.RngSeed));

        var result = ReplayFixtureExecutor.Execute(
            fixture,
            executor,
            new AuthoritativeCommandServer(executor));

        Assert.Equal(CommandStatus.Accepted, Assert.Single(result.Results).Status);
        var arrow = Assert.Single(result.FinalSnapshot.Projectiles);
        Assert.True(arrow.AttackHit);
        Assert.Equal(9, arrow.Damage);
        Assert.Equal(576, arrow.DamageQ6);
        Assert.Equal(600, Assert.Single(result.FinalSnapshot.Monsters).MaxHitPoints);
        Assert.Equal(22695478U, result.FinalSnapshot.RandomState);
        Assert.Equal(
            fixture.Checkpoints.Select(checkpoint => checkpoint.StateSha256),
            result.Checkpoints.Select(checkpoint => checkpoint.ActualStateSha256));
    }

    [Fact]
    public void RangedClassDamageAppliesTargetArmorAfterHitAdmission()
    {
        var fixture = ReplayFixtureLoader.Load(File.ReadAllText(Path.Combine(
            AppContext.BaseDirectory,
            "Fixtures",
            "gameplay-ranged-class-armor.json")));
        var contentRoot = Path.Combine(FindRepositoryRoot(), "server", "content", "base");
        AssertUsesBaseContentManifest(fixture, contentRoot);
        var initial = fixture.InitialState;
        var classes = AuthoritativePlayerClassCatalog.LoadTsv(
            "classes.tsv",
            File.ReadAllText(Path.Combine(contentRoot, "classes.tsv")));
        var classDefinition = classes.GetRequired(checked((uint)initial.CharacterClass));
        var attributes = classDefinition.CreateStartingAttributes() with {
            Strength = new PlayerAttributeState(initial.Strength, initial.Strength),
            Magic = new PlayerAttributeState(initial.Magic, initial.Magic),
            Dexterity = new PlayerAttributeState(initial.Dexterity, initial.Dexterity),
            Vitality = new PlayerAttributeState(initial.Vitality, initial.Vitality),
        };
        var executor = new StoreSimulationExecutor(
            new StoreCatalog(),
            initial.Gold,
            initial.Experience,
            initial.Life,
            initial.Mana,
            startingAttributes: attributes,
            startingEquipment: initial.Equipment
                .Select(item => item.ToEquippedStoreItem())
                .ToArray(),
            startingManaMaximum: initial.ManaMaximum,
            startingPositionX: initial.PositionX,
            startingPositionY: initial.PositionY,
            startingLifeMaximum: initial.Life,
            startingCharacterLevel: initial.CharacterLevel,
            startingCharacterClassId: checked((uint)initial.CharacterClass),
            startingPlayerClasses: classes,
            startingPlayerClass: classDefinition,
            startingCombatTargets: [new AuthoritativeCombatTarget(
                initial.CombatTargetEntityId,
                initial.CombatTargetPositionX,
                initial.CombatTargetPositionY,
                initial.CombatTargetHitPoints,
                armorClass: initial.CombatTargetArmorClass,
                maxHitPoints: initial.CombatTargetMaxHitPoints)],
            startingCombatRules: new AuthoritativeCombatRules(1, 1, 100),
            startingRandomSeed: checked((uint)fixture.RngSeed));

        var result = ReplayFixtureExecutor.Execute(
            fixture,
            executor,
            new AuthoritativeCommandServer(executor));

        Assert.Equal(CommandStatus.Accepted, Assert.Single(result.Results).Status);
        var arrow = Assert.Single(result.FinalSnapshot.Projectiles);
        Assert.Equal(6, arrow.Damage);
        Assert.Equal(384, arrow.DamageQ6);
        Assert.Equal(22695478U, result.FinalSnapshot.RandomState);
        Assert.Equal(
            fixture.Checkpoints.Select(checkpoint => checkpoint.StateSha256),
            result.Checkpoints.Select(checkpoint => checkpoint.ActualStateSha256));
    }

    [Fact]
    public void HellfireRangedClassDamageUsesShiftedArmorForHitAdmission()
    {
        var fixture = ReplayFixtureLoader.Load(File.ReadAllText(Path.Combine(
            AppContext.BaseDirectory,
            "Fixtures",
            "gameplay-ranged-class-hellfire-armor-piercing.json")));
        var repositoryRoot = FindRepositoryRoot();
        var basePack = ContentPackLoader.LoadManifestDirectory(
            Path.Combine(repositoryRoot, "server", "content", "base"));
        var hellfirePack = ContentPackLoader.LoadManifestDirectory(
            Path.Combine(repositoryRoot, "server", "content", "hellfire"));
        AssertUsesContentManifest(
            fixture,
            new ContentManifest("hellfire", "1", [basePack, hellfirePack]));
        var initial = fixture.InitialState;
        var classes = AuthoritativePlayerClassCatalog.LoadTsv(
            "classes.tsv",
            File.ReadAllText(Path.Combine(repositoryRoot, "server", "content", "base", "classes.tsv")));
        var classDefinition = classes.GetRequired(checked((uint)initial.CharacterClass));
        var attributes = classDefinition.CreateStartingAttributes() with {
            Strength = new PlayerAttributeState(initial.Strength, initial.Strength),
            Magic = new PlayerAttributeState(initial.Magic, initial.Magic),
            Dexterity = new PlayerAttributeState(initial.Dexterity, initial.Dexterity),
            Vitality = new PlayerAttributeState(initial.Vitality, initial.Vitality),
        };
        var executor = new StoreSimulationExecutor(
            new StoreCatalog(),
            initial.Gold,
            initial.Experience,
            initial.Life,
            initial.Mana,
            startingAttributes: attributes,
            startingEquipment: initial.Equipment
                .Select(item => item.ToEquippedStoreItem())
                .ToArray(),
            startingManaMaximum: initial.ManaMaximum,
            startingPositionX: initial.PositionX,
            startingPositionY: initial.PositionY,
            startingLifeMaximum: initial.Life,
            startingCharacterLevel: initial.CharacterLevel,
            startingCharacterClassId: checked((uint)initial.CharacterClass),
            startingPlayerClasses: classes,
            startingPlayerClass: classDefinition,
            startingCombatTargets: [new AuthoritativeCombatTarget(
                initial.CombatTargetEntityId,
                initial.CombatTargetPositionX,
                initial.CombatTargetPositionY,
                initial.CombatTargetHitPoints,
                armorClass: initial.CombatTargetArmorClass,
                maxHitPoints: initial.CombatTargetMaxHitPoints)],
            startingCombatRules: new AuthoritativeCombatRules(
                1,
                1,
                100,
                gameVariant: fixture.GameVariant),
            startingRandomSeed: checked((uint)fixture.RngSeed));

        var result = ReplayFixtureExecutor.Execute(
            fixture,
            executor,
            new AuthoritativeCommandServer(executor));

        Assert.Equal(CommandStatus.Accepted, Assert.Single(result.Results).Status);
        var arrow = Assert.Single(result.FinalSnapshot.Projectiles);
        Assert.Equal(6, arrow.Damage);
        Assert.Equal(384, arrow.DamageQ6);
        Assert.Equal(22695478U, result.FinalSnapshot.RandomState);
        Assert.Equal(
            fixture.Checkpoints.Select(checkpoint => checkpoint.StateSha256),
            result.Checkpoints.Select(checkpoint => checkpoint.ActualStateSha256));
    }

    [Fact]
    public void RangedClassDamageAppliesCriticalAndDemonModifiers()
    {
        var fixture = ReplayFixtureLoader.Load(File.ReadAllText(Path.Combine(
            AppContext.BaseDirectory,
            "Fixtures",
            "gameplay-ranged-class-critical-demon.json")));
        var contentRoot = Path.Combine(FindRepositoryRoot(), "server", "content", "base");
        AssertUsesBaseContentManifest(fixture, contentRoot);
        var initial = fixture.InitialState;
        var classes = AuthoritativePlayerClassCatalog.LoadTsv(
            "classes.tsv",
            File.ReadAllText(Path.Combine(contentRoot, "classes.tsv")));
        var classDefinition = classes.GetRequired(checked((uint)initial.CharacterClass));
        var attributes = classDefinition.CreateStartingAttributes() with {
            Strength = new PlayerAttributeState(initial.Strength, initial.Strength),
            Magic = new PlayerAttributeState(initial.Magic, initial.Magic),
            Dexterity = new PlayerAttributeState(initial.Dexterity, initial.Dexterity),
            Vitality = new PlayerAttributeState(initial.Vitality, initial.Vitality),
        };
        var executor = new StoreSimulationExecutor(
            new StoreCatalog(),
            initial.Gold,
            initial.Experience,
            initial.Life,
            initial.Mana,
            startingAttributes: attributes,
            startingEquipment: initial.Equipment
                .Select(item => item.ToEquippedStoreItem())
                .ToArray(),
            startingManaMaximum: initial.ManaMaximum,
            startingPositionX: initial.PositionX,
            startingPositionY: initial.PositionY,
            startingLifeMaximum: initial.Life,
            startingCharacterLevel: initial.CharacterLevel,
            startingCharacterClassId: checked((uint)initial.CharacterClass),
            startingPlayerClasses: classes,
            startingPlayerClass: classDefinition,
            startingCombatTargets: [new AuthoritativeCombatTarget(
                initial.CombatTargetEntityId,
                initial.CombatTargetPositionX,
                initial.CombatTargetPositionY,
                initial.CombatTargetHitPoints,
                armorClass: initial.CombatTargetArmorClass,
                maxHitPoints: initial.CombatTargetMaxHitPoints,
                demon: initial.CombatTargetDemon)],
            startingCombatRules: new AuthoritativeCombatRules(1, 1, 100),
            startingRandomSeed: checked((uint)fixture.RngSeed));

        var result = ReplayFixtureExecutor.Execute(
            fixture,
            executor,
            new AuthoritativeCommandServer(executor));

        Assert.Equal(CommandStatus.Accepted, Assert.Single(result.Results).Status);
        var arrow = Assert.Single(result.FinalSnapshot.Projectiles);
        Assert.Equal(42, arrow.Damage);
        Assert.Equal(2688, arrow.DamageQ6);
        Assert.Equal(2071244549U, result.FinalSnapshot.RandomState);
        Assert.Equal(
            fixture.Checkpoints.Select(checkpoint => checkpoint.StateSha256),
            result.Checkpoints.Select(checkpoint => checkpoint.ActualStateSha256));
    }

    [Fact]
    public void HellfireRangedAttackAppliesDecayBeforeProjectileResolution()
    {
        var fixture = ReplayFixtureLoader.Load(File.ReadAllText(Path.Combine(
            AppContext.BaseDirectory,
            "Fixtures",
            "gameplay-ranged-hellfire-decay.json")));
        var repositoryRoot = FindRepositoryRoot();
        var basePack = ContentPackLoader.LoadManifestDirectory(
            Path.Combine(repositoryRoot, "server", "content", "base"));
        var hellfirePack = ContentPackLoader.LoadManifestDirectory(
            Path.Combine(repositoryRoot, "server", "content", "hellfire"));
        AssertUsesContentManifest(
            fixture,
            new ContentManifest("hellfire", "1", [basePack, hellfirePack]));
        var initial = fixture.InitialState;
        var executor = new StoreSimulationExecutor(
            new StoreCatalog(),
            initial.Gold,
            initial.Experience,
            initial.Life,
            initial.Mana,
            startingEquipment: initial.Equipment
                .Select(item => item.ToEquippedStoreItem())
                .ToArray(),
            startingManaMaximum: initial.ManaMaximum,
            startingPositionX: initial.PositionX,
            startingPositionY: initial.PositionY,
            startingLifeMaximum: initial.Life,
            startingCombatTargets: [new AuthoritativeCombatTarget(
                initial.CombatTargetEntityId,
                initial.CombatTargetPositionX,
                initial.CombatTargetPositionY,
                initial.CombatTargetHitPoints,
                maxHitPoints: initial.CombatTargetMaxHitPoints)],
            startingCombatRules: new AuthoritativeCombatRules(
                1,
                1,
                100,
                gameVariant: fixture.GameVariant),
            startingRandomSeed: checked((uint)fixture.RngSeed));

        var result = ReplayFixtureExecutor.Execute(
            fixture,
            executor,
            new AuthoritativeCommandServer(executor));

        Assert.Equal(CommandStatus.Accepted, Assert.Single(result.Results).Status);
        Assert.Equal(-5, Assert.Single(result.FinalSnapshot.Players).Equipment.Single().State.PlusDamage);
        Assert.Single(result.FinalSnapshot.Projectiles);
        Assert.Equal(
            fixture.Checkpoints.Select(checkpoint => checkpoint.StateSha256),
            result.Checkpoints.Select(checkpoint => checkpoint.ActualStateSha256));
    }

    [Fact]
    public void HellfireRangedAttackAppliesJestersBeforeElementalResolution()
    {
        var fixture = ReplayFixtureLoader.Load(File.ReadAllText(Path.Combine(
            AppContext.BaseDirectory,
            "Fixtures",
            "gameplay-ranged-hellfire-jesters.json")));
        var repositoryRoot = FindRepositoryRoot();
        var basePack = ContentPackLoader.LoadManifestDirectory(
            Path.Combine(repositoryRoot, "server", "content", "base"));
        var hellfirePack = ContentPackLoader.LoadManifestDirectory(
            Path.Combine(repositoryRoot, "server", "content", "hellfire"));
        AssertUsesContentManifest(
            fixture,
            new ContentManifest("hellfire", "1", [basePack, hellfirePack]));
        var initial = fixture.InitialState;
        var executor = new StoreSimulationExecutor(
            new StoreCatalog(),
            initial.Gold,
            initial.Experience,
            initial.Life,
            initial.Mana,
            startingEquipment: initial.Equipment
                .Select(item => item.ToEquippedStoreItem())
                .ToArray(),
            startingManaMaximum: initial.ManaMaximum,
            startingPositionX: initial.PositionX,
            startingPositionY: initial.PositionY,
            startingLifeMaximum: initial.Life,
            startingCombatTargets: [new AuthoritativeCombatTarget(
                initial.CombatTargetEntityId,
                initial.CombatTargetPositionX,
                initial.CombatTargetPositionY,
                initial.CombatTargetHitPoints,
                maxHitPoints: initial.CombatTargetMaxHitPoints)],
            startingCombatRules: new AuthoritativeCombatRules(
                1,
                1,
                100,
                gameVariant: fixture.GameVariant),
            startingRandomSeed: checked((uint)fixture.RngSeed));

        var result = ReplayFixtureExecutor.Execute(
            fixture,
            executor,
            new AuthoritativeCommandServer(executor));

        Assert.Equal(CommandStatus.Accepted, Assert.Single(result.Results).Status);
        var arrow = Assert.Single(result.FinalSnapshot.Projectiles);
        Assert.Equal(3, arrow.Damage);
        Assert.Equal(208, arrow.DamageQ6);
        Assert.Equal(
            fixture.Checkpoints.Select(checkpoint => checkpoint.StateSha256),
            result.Checkpoints.Select(checkpoint => checkpoint.ActualStateSha256));
    }

    [Fact]
    public void HellfireRangedAttackAppliesDevastationBeforeProjectileResolution()
    {
        var fixture = ReplayFixtureLoader.Load(File.ReadAllText(Path.Combine(
            AppContext.BaseDirectory,
            "Fixtures",
            "gameplay-ranged-hellfire-devastation.json")));
        var repositoryRoot = FindRepositoryRoot();
        var basePack = ContentPackLoader.LoadManifestDirectory(
            Path.Combine(repositoryRoot, "server", "content", "base"));
        var hellfirePack = ContentPackLoader.LoadManifestDirectory(
            Path.Combine(repositoryRoot, "server", "content", "hellfire"));
        AssertUsesContentManifest(
            fixture,
            new ContentManifest("hellfire", "1", [basePack, hellfirePack]));
        var initial = fixture.InitialState;
        var executor = new StoreSimulationExecutor(
            new StoreCatalog(),
            initial.Gold,
            initial.Experience,
            initial.Life,
            initial.Mana,
            startingEquipment: initial.Equipment
                .Select(item => item.ToEquippedStoreItem())
                .ToArray(),
            startingManaMaximum: initial.ManaMaximum,
            startingPositionX: initial.PositionX,
            startingPositionY: initial.PositionY,
            startingLifeMaximum: initial.Life,
            startingCombatTargets: [new AuthoritativeCombatTarget(
                initial.CombatTargetEntityId,
                initial.CombatTargetPositionX,
                initial.CombatTargetPositionY,
                initial.CombatTargetHitPoints,
                maxHitPoints: initial.CombatTargetMaxHitPoints)],
            startingCombatRules: new AuthoritativeCombatRules(
                1,
                1,
                100,
                gameVariant: fixture.GameVariant),
            startingRandomSeed: checked((uint)fixture.RngSeed));

        var result = ReplayFixtureExecutor.Execute(
            fixture,
            executor,
            new AuthoritativeCommandServer(executor));

        Assert.Equal(CommandStatus.Accepted, Assert.Single(result.Results).Status);
        var arrow = Assert.Single(result.FinalSnapshot.Projectiles);
        Assert.Equal(3, arrow.Damage);
        Assert.Equal(192, arrow.DamageQ6);
        Assert.Equal(
            fixture.Checkpoints.Select(checkpoint => checkpoint.StateSha256),
            result.Checkpoints.Select(checkpoint => checkpoint.ActualStateSha256));
    }

    [Fact]
    public void HellfireRangedAttackCarriesPerilSelfDamageAndMultiplier()
    {
        var fixture = ReplayFixtureLoader.Load(File.ReadAllText(Path.Combine(
            AppContext.BaseDirectory,
            "Fixtures",
            "gameplay-ranged-hellfire-peril.json")));
        var repositoryRoot = FindRepositoryRoot();
        var basePack = ContentPackLoader.LoadManifestDirectory(
            Path.Combine(repositoryRoot, "server", "content", "base"));
        var hellfirePack = ContentPackLoader.LoadManifestDirectory(
            Path.Combine(repositoryRoot, "server", "content", "hellfire"));
        AssertUsesContentManifest(
            fixture,
            new ContentManifest("hellfire", "1", [basePack, hellfirePack]));
        var initial = fixture.InitialState;
        var executor = new StoreSimulationExecutor(
            new StoreCatalog(),
            initial.Gold,
            initial.Experience,
            initial.Life,
            initial.Mana,
            startingEquipment: initial.Equipment
                .Select(item => item.ToEquippedStoreItem())
                .ToArray(),
            startingManaMaximum: initial.ManaMaximum,
            startingPositionX: initial.PositionX,
            startingPositionY: initial.PositionY,
            startingLifeMaximum: initial.Life,
            startingCombatTargets: [new AuthoritativeCombatTarget(
                initial.CombatTargetEntityId,
                initial.CombatTargetPositionX,
                initial.CombatTargetPositionY,
                initial.CombatTargetHitPoints,
                maxHitPoints: initial.CombatTargetMaxHitPoints)],
            startingCombatRules: new AuthoritativeCombatRules(
                1,
                1,
                100,
                gameVariant: fixture.GameVariant),
            startingRandomSeed: checked((uint)fixture.RngSeed));

        var result = ReplayFixtureExecutor.Execute(
            fixture,
            executor,
            new AuthoritativeCommandServer(executor));

        Assert.Equal(CommandStatus.Accepted, Assert.Single(result.Results).Status);
        var arrow = Assert.Single(result.FinalSnapshot.Projectiles);
        Assert.Equal(2, arrow.Damage);
        Assert.Equal(128, arrow.DamageQ6);
        Assert.Equal(64, arrow.PerilSelfDamageQ6);
        Assert.Equal(
            fixture.Checkpoints.Select(checkpoint => checkpoint.StateSha256),
            result.Checkpoints.Select(checkpoint => checkpoint.ActualStateSha256));
    }

    [Theory]
    [InlineData("gameplay-ranged-class-hellfire-peril-profile.json", 256)]
    [InlineData("gameplay-ranged-class-hellfire-peril-get-hit.json", 448)]
    public void HellfireRangedClassPerilUsesPreArmorDamagePayload(
        string fixtureName,
        int expectedPerilSelfDamageQ6)
    {
        var fixture = ReplayFixtureLoader.Load(File.ReadAllText(Path.Combine(
            AppContext.BaseDirectory,
            "Fixtures",
            fixtureName)));
        var repositoryRoot = FindRepositoryRoot();
        var basePack = ContentPackLoader.LoadManifestDirectory(
            Path.Combine(repositoryRoot, "server", "content", "base"));
        var hellfirePack = ContentPackLoader.LoadManifestDirectory(
            Path.Combine(repositoryRoot, "server", "content", "hellfire"));
        AssertUsesContentManifest(
            fixture,
            new ContentManifest("hellfire", "1", [basePack, hellfirePack]));
        var initial = fixture.InitialState;
        var classes = AuthoritativePlayerClassCatalog.LoadTsv(
            "classes.tsv",
            File.ReadAllText(Path.Combine(repositoryRoot, "server", "content", "base", "classes.tsv")));
        var classDefinition = classes.GetRequired(checked((uint)initial.CharacterClass));
        var attributes = classDefinition.CreateStartingAttributes() with {
            Strength = new PlayerAttributeState(initial.Strength, initial.Strength),
            Magic = new PlayerAttributeState(initial.Magic, initial.Magic),
            Dexterity = new PlayerAttributeState(initial.Dexterity, initial.Dexterity),
            Vitality = new PlayerAttributeState(initial.Vitality, initial.Vitality),
        };
        var executor = new StoreSimulationExecutor(
            new StoreCatalog(),
            initial.Gold,
            initial.Experience,
            initial.Life,
            initial.Mana,
            startingAttributes: attributes,
            startingEquipment: initial.Equipment
                .Select(item => item.ToEquippedStoreItem())
                .ToArray(),
            startingManaMaximum: initial.ManaMaximum,
            startingPositionX: initial.PositionX,
            startingPositionY: initial.PositionY,
            startingLifeMaximum: initial.Life,
            startingCharacterLevel: initial.CharacterLevel,
            startingCharacterClassId: checked((uint)initial.CharacterClass),
            startingPlayerClasses: classes,
            startingPlayerClass: classDefinition,
            startingCombatTargets: [new AuthoritativeCombatTarget(
                initial.CombatTargetEntityId,
                initial.CombatTargetPositionX,
                initial.CombatTargetPositionY,
                initial.CombatTargetHitPoints,
                armorClass: initial.CombatTargetArmorClass,
                maxHitPoints: initial.CombatTargetMaxHitPoints)],
            startingCombatRules: new AuthoritativeCombatRules(
                1,
                1,
                100,
                gameVariant: fixture.GameVariant),
            startingRandomSeed: checked((uint)fixture.RngSeed));

        var result = ReplayFixtureExecutor.Execute(
            fixture,
            executor,
            new AuthoritativeCommandServer(executor));

        Assert.Equal(CommandStatus.Accepted, Assert.Single(result.Results).Status);
        var arrow = Assert.Single(result.FinalSnapshot.Projectiles);
        Assert.Equal(12, arrow.Damage);
        Assert.Equal(768, arrow.DamageQ6);
        Assert.Equal(expectedPerilSelfDamageQ6, arrow.PerilSelfDamageQ6);
        Assert.Equal(22695478U, result.FinalSnapshot.RandomState);
        Assert.Equal(
            fixture.Checkpoints.Select(checkpoint => checkpoint.StateSha256),
            result.Checkpoints.Select(checkpoint => checkpoint.ActualStateSha256));
    }

    [Fact]
    public void HellfireRangedAttackCarriesDoppelgangerProcToProjectileImpact()
    {
        var fixture = ReplayFixtureLoader.Load(File.ReadAllText(Path.Combine(
            AppContext.BaseDirectory,
            "Fixtures",
            "gameplay-ranged-hellfire-doppelganger.json")));
        var repositoryRoot = FindRepositoryRoot();
        var basePack = ContentPackLoader.LoadManifestDirectory(
            Path.Combine(repositoryRoot, "server", "content", "base"));
        var hellfirePack = ContentPackLoader.LoadManifestDirectory(
            Path.Combine(repositoryRoot, "server", "content", "hellfire"));
        AssertUsesContentManifest(
            fixture,
            new ContentManifest("hellfire", "1", [basePack, hellfirePack]));
        var initial = fixture.InitialState;
        var executor = new StoreSimulationExecutor(
            new StoreCatalog(),
            initial.Gold,
            initial.Experience,
            initial.Life,
            initial.Mana,
            startingEquipment: initial.Equipment
                .Select(item => item.ToEquippedStoreItem())
                .ToArray(),
            startingManaMaximum: initial.ManaMaximum,
            startingPositionX: initial.PositionX,
            startingPositionY: initial.PositionY,
            startingLifeMaximum: initial.Life,
            startingCombatTargets: [new AuthoritativeCombatTarget(
                initial.CombatTargetEntityId,
                initial.CombatTargetPositionX,
                initial.CombatTargetPositionY,
                initial.CombatTargetHitPoints,
                maxHitPoints: initial.CombatTargetMaxHitPoints)],
            startingCombatRules: new AuthoritativeCombatRules(
                1,
                1,
                100,
                gameVariant: fixture.GameVariant),
            startingRandomSeed: checked((uint)fixture.RngSeed));

        var result = ReplayFixtureExecutor.Execute(
            fixture,
            executor,
            new AuthoritativeCommandServer(executor));

        Assert.Equal(CommandStatus.Accepted, Assert.Single(result.Results).Status);
        var arrow = Assert.Single(result.FinalSnapshot.Projectiles);
        Assert.True(arrow.DoppelgangerProc);
        Assert.Equal(
            fixture.Checkpoints.Select(checkpoint => checkpoint.StateSha256),
            result.Checkpoints.Select(checkpoint => checkpoint.ActualStateSha256));
    }

    [Theory]
    [InlineData("gameplay-ranged-hellfire-doppelganger-unique.json")]
    [InlineData("gameplay-ranged-hellfire-doppelganger-diablo.json")]
    public void HellfireRangedAttackSkipsDoppelgangerRollForExcludedTargets(string fixtureName)
    {
        var fixture = ReplayFixtureLoader.Load(File.ReadAllText(Path.Combine(
            AppContext.BaseDirectory,
            "Fixtures",
            fixtureName)));
        var repositoryRoot = FindRepositoryRoot();
        var basePack = ContentPackLoader.LoadManifestDirectory(
            Path.Combine(repositoryRoot, "server", "content", "base"));
        var hellfirePack = ContentPackLoader.LoadManifestDirectory(
            Path.Combine(repositoryRoot, "server", "content", "hellfire"));
        AssertUsesContentManifest(
            fixture,
            new ContentManifest("hellfire", "1", [basePack, hellfirePack]));
        var initial = fixture.InitialState;
        var executor = new StoreSimulationExecutor(
            new StoreCatalog(),
            initial.Gold,
            initial.Experience,
            initial.Life,
            initial.Mana,
            startingEquipment: initial.Equipment
                .Select(item => item.ToEquippedStoreItem())
                .ToArray(),
            startingManaMaximum: initial.ManaMaximum,
            startingPositionX: initial.PositionX,
            startingPositionY: initial.PositionY,
            startingLifeMaximum: initial.Life,
            startingCombatTargets: [new AuthoritativeCombatTarget(
                initial.CombatTargetEntityId,
                initial.CombatTargetPositionX,
                initial.CombatTargetPositionY,
                initial.CombatTargetHitPoints,
                maxHitPoints: initial.CombatTargetMaxHitPoints,
                unique: initial.CombatTargetUnique,
                diablo: initial.CombatTargetDiablo)],
            startingCombatRules: new AuthoritativeCombatRules(
                1,
                1,
                100,
                gameVariant: fixture.GameVariant),
            startingRandomSeed: checked((uint)fixture.RngSeed));

        var result = ReplayFixtureExecutor.Execute(
            fixture,
            executor,
            new AuthoritativeCommandServer(executor));

        Assert.Equal(CommandStatus.Accepted, Assert.Single(result.Results).Status);
        var arrow = Assert.Single(result.FinalSnapshot.Projectiles);
        Assert.False(arrow.DoppelgangerProc);
        Assert.Equal(0U, result.FinalSnapshot.RandomState);
        Assert.Equal(
            fixture.Checkpoints.Select(checkpoint => checkpoint.StateSha256),
            result.Checkpoints.Select(checkpoint => checkpoint.ActualStateSha256));
    }

    [Fact]
    public void HellfireRangedPerilAppliesSelfDamageAtProjectileImpact()
    {
        var fixture = ReplayFixtureLoader.Load(File.ReadAllText(Path.Combine(
            AppContext.BaseDirectory,
            "Fixtures",
            "gameplay-ranged-hellfire-peril-impact.json")));
        var repositoryRoot = FindRepositoryRoot();
        var basePack = ContentPackLoader.LoadManifestDirectory(
            Path.Combine(repositoryRoot, "server", "content", "base"));
        var hellfirePack = ContentPackLoader.LoadManifestDirectory(
            Path.Combine(repositoryRoot, "server", "content", "hellfire"));
        AssertUsesContentManifest(
            fixture,
            new ContentManifest("hellfire", "1", [basePack, hellfirePack]));
        var initial = fixture.InitialState;
        var executor = new StoreSimulationExecutor(
            new StoreCatalog(),
            initial.Gold,
            initial.Experience,
            initial.Life,
            initial.Mana,
            startingEquipment: initial.Equipment
                .Select(item => item.ToEquippedStoreItem())
                .ToArray(),
            startingManaMaximum: initial.ManaMaximum,
            startingPositionX: initial.PositionX,
            startingPositionY: initial.PositionY,
            startingLifeMaximum: initial.Life,
            startingCombatTargets: [new AuthoritativeCombatTarget(
                initial.CombatTargetEntityId,
                initial.CombatTargetPositionX,
                initial.CombatTargetPositionY,
                initial.CombatTargetHitPoints,
                maxHitPoints: initial.CombatTargetMaxHitPoints)],
            startingCombatRules: new AuthoritativeCombatRules(
                1,
                1,
                100,
                gameVariant: fixture.GameVariant),
            startingRandomSeed: checked((uint)fixture.RngSeed));

        var result = ReplayFixtureExecutor.Execute(
            fixture,
            executor,
            new AuthoritativeCommandServer(executor));

        Assert.Equal(CommandStatus.Accepted, Assert.Single(result.Results).Status);
        Assert.Empty(result.FinalSnapshot.Projectiles);
        Assert.Equal(936, Assert.Single(result.FinalSnapshot.Players).Life);
        Assert.Equal(98, Assert.Single(result.FinalSnapshot.Monsters).HitPoints);
        Assert.Equal(
            fixture.Checkpoints.Select(checkpoint => checkpoint.StateSha256),
            result.Checkpoints.Select(checkpoint => checkpoint.ActualStateSha256));
    }

    [Fact]
    public void BaseStorePurchaseAndSaleUseTheCheckedInCatalog()
    {
        var fixturePath = Path.Combine(AppContext.BaseDirectory, "Fixtures", "base-content-purchase.json");
        var fixture = ReplayFixtureLoader.Load(File.ReadAllText(fixturePath));
        var contentRoot = Path.Combine(FindRepositoryRoot(), "server", "content", "base");
        var cursorCatalog = AuthoritativeItemCursorCatalog.LoadTsv(
            "item_cursor_graphics.tsv",
            File.ReadAllText(Path.Combine(contentRoot, "item_cursor_graphics.tsv")));
        var items = AuthoritativeItemCatalog.LoadTsv(
            "items.tsv",
            File.ReadAllText(Path.Combine(contentRoot, "items.tsv")),
            cursorCatalog: cursorCatalog);
        var catalog = StoreCatalog.LoadTsv("stores.tsv", File.ReadAllText(Path.Combine(contentRoot, "stores.tsv")), items);
        fixture = StoreOfferTestCommands.BindFixture(fixture, catalog);
        var executor = new StoreSimulationExecutor(
            catalog,
            fixture.InitialState.Gold,
            fixture.InitialState.Experience,
            fixture.InitialState.Life,
            fixture.InitialState.Mana,
            startingManaMaximum: fixture.InitialState.ManaMaximum,
            startingRandomSeed: checked((uint)fixture.RngSeed));

        var result = ReplayFixtureExecutor.Execute(fixture, executor, new AuthoritativeCommandServer(executor));

        Assert.All(result.Results, command => Assert.Equal(CommandStatus.Accepted, command.Status));
        Assert.Equal(43U, Assert.Single(result.FinalSnapshot.Players).Gold);
        Assert.Equal(
            fixture.Checkpoints.Select(checkpoint => checkpoint.StateSha256),
            result.Checkpoints.Select(checkpoint => checkpoint.ActualStateSha256));
    }

}
