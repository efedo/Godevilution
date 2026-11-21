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
    [ReplayCheck]
    private static void ClassPhysicalDamageUsesExplicitAttributesAtSharedCheckpoint(
        ReplayCheckInput input,
        int expectedClassId,
        int expectedHitPoints,
        int expectedMinimumDamage,
        int expectedMaximumDamage)
    {
        var fixture = input.Fixture;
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
        if (input.FileName == "gameplay-class-physical-damage-knockback.json") {
            var monster = Assert.Single(result.FinalSnapshot.Monsters);
            Assert.Equal(2, monster.PositionX);
            Assert.Equal(0, monster.PositionY);
        }
        Assert.Equal(
            fixture.Checkpoints.Select(checkpoint => checkpoint.StateSha256),
            result.Checkpoints.Select(checkpoint => checkpoint.ActualStateSha256));
    }

    [ReplayCheck]
    private static void ElementalEquipmentAttackMatchesNativeReplayCheckpoint(ReplayFixture fixture)
    {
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

    [ReplayCheck]
    private static void RangedElementalAttackSelectsArrowChannelsAtSharedCheckpoint(ReplayFixture fixture)
    {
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

    [ReplayCheck]
    private static void MonkPhysicalDamageTreatsUnknownHandItemAsUnarmed(ReplayFixture fixture)
    {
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

    [ReplayCheck]
    private static void MultipleArrowsPreservesVolleySpreadAndActivationDelay(ReplayFixture fixture)
    {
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

    [ReplayCheck]
    private static void ClassMultipleArrowsUsePerArrowHitSeeds(ReplayFixture fixture)
    {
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

    [ReplayCheck]
    private static void RangedElementalAttackAppliesChannelsAtProjectileImpact(ReplayFixture fixture)
    {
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

    [ReplayCheck]
    private static void RangedMissDoesNotCarryElementalChannels(ReplayFixture fixture)
    {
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

    [ReplayCheck]
    private static void HellfireRangedMissSkipsPostHitEffectRolls(ReplayFixture fixture)
    {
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

    [ReplayCheck]
    private static void RangedClassDamageUsesAuthoredRogueBowProfile(ReplayFixture fixture)
    {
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

    [ReplayCheck]
    private static void RangedClassDamageUsesEachNativeClassProfile(
        ReplayFixture fixture,
        int expectedClassId,
        int expectedDamage,
        uint expectedRandomState)
    {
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

    [ReplayCheck]
    private static void RangedClassDamageUsesLegacyFallbackWhenStrengthIsZero(ReplayFixture fixture)
    {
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

    [ReplayCheck]
    private static void RangedClassAttackPreservesNativeLifeStealOrdering(ReplayFixture fixture)
    {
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

    [ReplayCheck]
    private static void RangedClassDamageAppliesHellArmorBeforeProjectileCapture(ReplayFixture fixture)
    {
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

    [ReplayCheck]
    private static void RangedClassDamageAppliesTargetArmorAfterHitAdmission(ReplayFixture fixture)
    {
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

    [ReplayCheck]
    private static void HellfireRangedClassDamageUsesShiftedArmorForHitAdmission(ReplayFixture fixture)
    {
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

    [ReplayCheck]
    private static void RangedClassDamageAppliesCriticalAndDemonModifiers(ReplayFixture fixture)
    {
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

    [ReplayCheck]
    private static void HellfireRangedAttackAppliesDecayBeforeProjectileResolution(ReplayFixture fixture)
    {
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

    [ReplayCheck]
    private static void HellfireRangedAttackAppliesJestersBeforeElementalResolution(ReplayFixture fixture)
    {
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

    [ReplayCheck]
    private static void HellfireRangedAttackAppliesDevastationBeforeProjectileResolution(ReplayFixture fixture)
    {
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

    [ReplayCheck]
    private static void HellfireRangedAttackCarriesPerilSelfDamageAndMultiplier(ReplayFixture fixture)
    {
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

    [ReplayCheck]
    private static void HellfireRangedClassPerilUsesPreArmorDamagePayload(
        ReplayFixture fixture,
        int expectedPerilSelfDamageQ6)
    {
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

    [ReplayCheck]
    private static void HellfireRangedAttackCarriesDoppelgangerProcToProjectileImpact(ReplayFixture fixture)
    {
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

    [ReplayCheck]
    private static void HellfireRangedAttackSkipsDoppelgangerRollForExcludedTargets(ReplayFixture fixture)
    {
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

    [ReplayCheck]
    private static void HellfireRangedPerilAppliesSelfDamageAtProjectileImpact(ReplayFixture fixture)
    {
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

    [ReplayCheck]
    private static void BaseStorePurchaseAndSaleUseTheCheckedInCatalog(ReplayFixture fixture)
    {
        var contentRoot = Path.Combine(FindRepositoryRoot(), "server", "content", "base");
        var cursorCatalog = AuthoritativeItemCursorCatalog.LoadTsv(
            "item_cursor_graphics.tsv",
            File.ReadAllText(Path.Combine(contentRoot, "item_cursor_graphics.tsv")));
        var items = AuthoritativeItemCatalog.LoadTsv(
            "items.tsv",
            File.ReadAllText(Path.Combine(contentRoot, "items.tsv")),
            cursorCatalog: cursorCatalog)
            .WithRecordedSeededRolls(ReplayFixtureExecutor.RulesVersion(fixture) < DiabloSimulation.NativeSeededRollReplayVersion);
        var catalog = StoreCatalog.LoadTsv("stores.tsv", File.ReadAllText(Path.Combine(contentRoot, "stores.tsv")), items);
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
