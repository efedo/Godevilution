using Devilution.Data;
using Devilution.Diablo;
using Devilution.Protocol.V1;
using Devilution.Server.Commands;
using Devilution.Server.Gameplay;
using Devilution.Server.Replay;
using Devilution.Server.Stores;
using System.Text.Json.Nodes;
using Xunit;

namespace Devilution.Server.Tests;

public sealed partial class ReplayFixtureTests
{
    [Fact]
    public void InvalidInitialEquipmentIsRejected()
    {
        var path = Path.Combine(
            AppContext.BaseDirectory,
            "Fixtures",
            "gameplay-player-action-ranged-diablo.json");
        var json = File.ReadAllText(path)
            .Replace("\"item_seed\": 100", "\"item_seed\": 0", StringComparison.Ordinal);

        var exception = Assert.Throws<InvalidDataException>(
            () => ReplayFixtureLoader.Load(json));

        Assert.Equal(
            "Replay fixture equipment contains invalid or duplicate item state.",
            exception.Message);
    }

    private static StoreSimulationExecutor CreateCounselorExecutor(
        ReplayFixture fixture,
        bool useSeededState = false)
    {
        var initial = fixture.InitialState;
        var target = new AuthoritativeCombatTarget(
            initial.CombatTargetEntityId,
            initial.CombatTargetPositionX,
            initial.CombatTargetPositionY,
            initial.CombatTargetHitPoints,
            maxHitPoints: initial.CombatTargetMaxHitPoints,
            levelId: initial.CombatTargetLevelId,
            monsterId: initial.CombatTargetMonsterId,
            aggroRange: initial.CombatTargetAggroRange,
            attackDamage: initial.CombatTargetAttackDamage,
            monsterLevel: initial.CombatTargetMonsterLevel,
            nativeAi: initial.CombatTargetNativeAi,
            intelligence: initial.CombatTargetIntelligence,
            monsterItemSeed: useSeededState
                ? initial.CombatTargetMonsterItemSeed
                : 0,
            monsterAiSeed: useSeededState
                ? initial.CombatTargetMonsterAiSeed
                : 0,
            counselorDelayTicks: initial.CombatTargetCounselorDelayTicks,
            counselorRetreatTicks: initial.CombatTargetCounselorRetreatTicks);
        var monsterTypes = LoadReplayMonsterTypes(fixture, "counselor");
        var catalog = new StoreCatalog();
        catalog.AddStore(1, []);
        return new StoreSimulationExecutor(
            catalog,
            initial.Gold,
            initial.Experience,
            initial.Life,
            initial.Mana,
            startingLifeMaximum: initial.LifeMaximum,
            startingPositionX: initial.PositionX,
            startingPositionY: initial.PositionY,
            startingLevelId: initial.LevelId,
            startingCharacterLevel: initial.CharacterLevel,
            startingCombatTargets: [target],
            startingMonsterTypes: monsterTypes,
            startingRandomSeed: checked((uint)fixture.RngSeed),
            startingCombatRules: CreateReplayCombatRules(fixture),
            difficulty: fixture.Difficulty,
            gameMode: fixture.GameMode);
    }

    private static StoreSimulationExecutor CreateMonsterMagicExecutor(
        ReplayFixture fixture,
        string missilePackDirectory = "monster-magic")
    {
        var initial = fixture.InitialState;
        var target = new AuthoritativeCombatTarget(
            initial.CombatTargetEntityId,
            initial.CombatTargetPositionX,
            initial.CombatTargetPositionY,
            initial.CombatTargetHitPoints,
            maxHitPoints: initial.CombatTargetMaxHitPoints,
            levelId: initial.CombatTargetLevelId,
            monsterId: initial.CombatTargetMonsterId,
            aggroRange: initial.CombatTargetAggroRange,
            attackDamage: initial.CombatTargetAttackDamage,
            minDamage: initial.CombatTargetMinDamage,
            maxDamage: initial.CombatTargetMaxDamage,
            monsterLevel: initial.CombatTargetMonsterLevel,
            toHit: initial.CombatTargetToHit,
            nativeAi: initial.CombatTargetNativeAi,
            intelligence: initial.CombatTargetIntelligence,
            rangedDelayTicks: initial.CombatTargetRangedDelayTicks,
            skeletonRangedMovementIdleTicks: initial.CombatTargetSkeletonRangedMovementIdleTicks,
            skeletonRangedMovementMode: initial.CombatTargetSkeletonRangedMovementMode);
        var missiles = LoadReplayMonsterMissiles(fixture, missilePackDirectory);
        var classes = AuthoritativePlayerClassCatalog.LoadTsv(
            "classes.tsv",
            File.ReadAllText(Path.Combine(FindRepositoryRoot(), "server", "content", "base", "classes.tsv")));
        var spells = AuthoritativeSpellCatalog.LoadTsv(
            "spells.tsv",
            File.ReadAllText(Path.Combine(FindRepositoryRoot(), "server", "content", "base", "spells.tsv")));
        var catalog = new StoreCatalog();
        catalog.AddStore(1, []);
        return new StoreSimulationExecutor(
            catalog,
            initial.Gold,
            initial.Experience,
            initial.Life,
            initial.Mana,
            startingLifeMaximum: initial.LifeMaximum,
            startingAttributes: PlayerAttributesState.Zero with {
                Strength = new PlayerAttributeState(initial.Strength, initial.Strength),
                Magic = new PlayerAttributeState(initial.Magic, initial.Magic),
                Dexterity = new PlayerAttributeState(initial.Dexterity, initial.Dexterity),
                Vitality = new PlayerAttributeState(initial.Vitality, initial.Vitality),
            },
            startingPositionX: initial.PositionX,
            startingPositionY: initial.PositionY,
            startingLevelId: initial.LevelId,
            startingCharacterLevel: initial.CharacterLevel,
            startingManaMaximum: initial.ManaMaximum > 0 ? initial.ManaMaximum : initial.Mana,
            startingManaShieldActive: initial.ManaShieldActive,
            startingMemorizedSpells: initial.MemorizedSpells
                .Select(spell => new MemorizedSpellState(spell.SpellId, spell.Level))
                .ToArray(),
            startingSpells: spells,
            startingCharacterClassId: checked((uint)initial.CharacterClass),
            startingPlayerClasses: classes,
            startingEquipment: initial.Equipment
                .Select(item => item.ToEquippedStoreItem())
                .ToArray(),
            startingCombatTargets: [target],
            startingMonsterMissiles: missiles,
            startingRandomSeed: checked((uint)fixture.RngSeed),
            startingCombatRules: CreateReplayCombatRules(fixture),
            difficulty: fixture.Difficulty,
            gameMode: fixture.GameMode);
    }

    private static StoreSimulationExecutor CreateMonsterArrowExecutor(
        ReplayFixture fixture,
        string missilePackDirectory = "monster-arrow")
    {
        var initial = fixture.InitialState;
        var target = new AuthoritativeCombatTarget(
            initial.CombatTargetEntityId,
            initial.CombatTargetPositionX,
            initial.CombatTargetPositionY,
            initial.CombatTargetHitPoints,
            maxHitPoints: initial.CombatTargetMaxHitPoints,
            levelId: initial.CombatTargetLevelId,
            monsterId: initial.CombatTargetMonsterId,
            aggroRange: initial.CombatTargetAggroRange,
            attackDamage: initial.CombatTargetAttackDamage,
            minDamage: initial.CombatTargetMinDamage,
            maxDamage: initial.CombatTargetMaxDamage,
            monsterLevel: initial.CombatTargetMonsterLevel,
            toHit: initial.CombatTargetToHit,
            nativeAi: initial.CombatTargetNativeAi,
            intelligence: initial.CombatTargetIntelligence,
            monsterItemSeed: initial.CombatTargetMonsterItemSeed,
            monsterAiSeed: initial.CombatTargetMonsterAiSeed,
            rangedDelayTicks: initial.CombatTargetRangedDelayTicks,
            skeletonRangedMovementIdleTicks: initial.CombatTargetSkeletonRangedMovementIdleTicks,
            skeletonRangedMovementMode: initial.CombatTargetSkeletonRangedMovementMode);
        var missiles = LoadReplayMonsterMissiles(fixture, missilePackDirectory);
        var classes = AuthoritativePlayerClassCatalog.LoadTsv(
            "classes.tsv",
            File.ReadAllText(Path.Combine(FindRepositoryRoot(), "server", "content", "base", "classes.tsv")));
        var catalog = new StoreCatalog();
        catalog.AddStore(1, []);
        return new StoreSimulationExecutor(
            catalog,
            initial.Gold,
            initial.Experience,
            initial.Life,
            initial.Mana,
            startingLifeMaximum: initial.LifeMaximum,
            startingAttributes: PlayerAttributesState.Zero with {
                Strength = new PlayerAttributeState(initial.Strength, initial.Strength),
                Magic = new PlayerAttributeState(initial.Magic, initial.Magic),
                Dexterity = new PlayerAttributeState(initial.Dexterity, initial.Dexterity),
                Vitality = new PlayerAttributeState(initial.Vitality, initial.Vitality),
            },
            startingPositionX: initial.PositionX,
            startingPositionY: initial.PositionY,
            startingLevelId: initial.LevelId,
            startingCharacterLevel: initial.CharacterLevel,
            startingCharacterClassId: checked((uint)initial.CharacterClass),
            startingPlayerClasses: classes,
            startingEquipment: initial.Equipment
                .Select(item => item.ToEquippedStoreItem())
                .ToArray(),
            startingCombatTargets: [target],
            startingMonsterMissiles: missiles,
            startingRandomSeed: checked((uint)fixture.RngSeed),
            startingCombatRules: CreateReplayCombatRules(fixture),
            difficulty: fixture.Difficulty,
            gameMode: fixture.GameMode);
    }

    private static StoreSimulationExecutor CreateStormExecutor(ReplayFixture fixture)
    {
        var initial = fixture.InitialState;
        var target = new AuthoritativeCombatTarget(
            initial.CombatTargetEntityId,
            initial.CombatTargetPositionX,
            initial.CombatTargetPositionY,
            initial.CombatTargetHitPoints,
            maxHitPoints: initial.CombatTargetMaxHitPoints,
            levelId: initial.CombatTargetLevelId,
            monsterId: initial.CombatTargetMonsterId,
            aggroRange: initial.CombatTargetAggroRange,
            attackDamage: initial.CombatTargetAttackDamage,
            minDamage: initial.CombatTargetMinDamage,
            maxDamage: initial.CombatTargetMaxDamage,
            monsterLevel: initial.CombatTargetMonsterLevel,
            toHit: initial.CombatTargetToHit,
            nativeAi: initial.CombatTargetNativeAi,
            intelligence: initial.CombatTargetIntelligence);
        var missiles = LoadReplayMonsterMissiles(fixture, "monster-storm");
        var spells = LoadReplaySpells(fixture, "monster-storm");
        var classes = AuthoritativePlayerClassCatalog.LoadTsv(
            "classes.tsv",
            File.ReadAllText(Path.Combine(FindRepositoryRoot(), "server", "content", "base", "classes.tsv")));
        var catalog = new StoreCatalog();
        catalog.AddStore(1, []);
        return new StoreSimulationExecutor(
            catalog,
            initial.Gold,
            initial.Experience,
            initial.Life,
            initial.Mana,
            startingLifeMaximum: initial.LifeMaximum,
            startingAttributes: PlayerAttributesState.Zero with {
                Strength = new PlayerAttributeState(initial.Strength, initial.Strength),
                Magic = new PlayerAttributeState(initial.Magic, initial.Magic),
                Dexterity = new PlayerAttributeState(initial.Dexterity, initial.Dexterity),
                Vitality = new PlayerAttributeState(initial.Vitality, initial.Vitality),
            },
            startingPositionX: initial.PositionX,
            startingPositionY: initial.PositionY,
            startingLevelId: initial.LevelId,
            startingCharacterLevel: initial.CharacterLevel,
            startingCharacterClassId: checked((uint)initial.CharacterClass),
            startingPlayerClasses: classes,
            startingEquipment: initial.Equipment
                .Select(item => item.ToEquippedStoreItem())
                .ToArray(),
            startingCombatTargets: [target],
            startingMonsterMissiles: missiles,
            startingSpells: spells,
            startingRandomSeed: checked((uint)fixture.RngSeed),
            startingCombatRules: CreateReplayCombatRules(fixture),
            gameMode: fixture.GameMode);
    }

    private static StoreSimulationExecutor CreateBloodStarExecutor(
        ReplayFixture fixture,
        AuthoritativePlayerClassCatalog? startingPlayerClasses = null)
    {
        var initial = fixture.InitialState;
        var target = new AuthoritativeCombatTarget(
            initial.CombatTargetEntityId,
            initial.CombatTargetPositionX,
            initial.CombatTargetPositionY,
            initial.CombatTargetHitPoints,
            maxHitPoints: initial.CombatTargetMaxHitPoints,
            levelId: initial.CombatTargetLevelId,
            monsterId: initial.CombatTargetMonsterId,
            aggroRange: initial.CombatTargetAggroRange,
            attackDamage: initial.CombatTargetAttackDamage,
            minDamage: initial.CombatTargetMinDamage,
            maxDamage: initial.CombatTargetMaxDamage,
            monsterLevel: initial.CombatTargetMonsterLevel,
            toHit: initial.CombatTargetToHit,
            nativeAi: initial.CombatTargetNativeAi,
            intelligence: initial.CombatTargetIntelligence,
            monsterItemSeed: initial.CombatTargetMonsterItemSeed,
            monsterAiSeed: initial.CombatTargetMonsterAiSeed,
            rangedDelayTicks: initial.CombatTargetRangedDelayTicks);
        var missiles = LoadReplayMonsterMissiles(fixture, "blood-star");
        var catalog = new StoreCatalog();
        catalog.AddStore(1, []);
        return new StoreSimulationExecutor(
            catalog,
            initial.Gold,
            initial.Experience,
            initial.Life,
            initial.Mana,
            startingLifeMaximum: initial.LifeMaximum,
            startingPositionX: initial.PositionX,
            startingPositionY: initial.PositionY,
            startingLevelId: initial.LevelId,
            startingCharacterLevel: initial.CharacterLevel,
            startingCombatTargets: [target],
            startingMonsterMissiles: missiles,
            startingPlayerClasses: startingPlayerClasses,
            startingRandomSeed: checked((uint)fixture.RngSeed),
            startingCombatRules: CreateReplayCombatRules(fixture),
            difficulty: fixture.Difficulty,
            gameMode: fixture.GameMode);
    }

    private static StoreSimulationExecutor CreateMegaInfernoExecutor(ReplayFixture fixture)
    {
        var initial = fixture.InitialState;
        var target = new AuthoritativeCombatTarget(
            initial.CombatTargetEntityId,
            initial.CombatTargetPositionX,
            initial.CombatTargetPositionY,
            initial.CombatTargetHitPoints,
            maxHitPoints: initial.CombatTargetMaxHitPoints,
            levelId: initial.CombatTargetLevelId,
            monsterId: initial.CombatTargetMonsterId,
            aggroRange: initial.CombatTargetAggroRange,
            attackDamage: initial.CombatTargetAttackDamage,
            minDamage: initial.CombatTargetMinDamage,
            maxDamage: initial.CombatTargetMaxDamage,
            monsterLevel: initial.CombatTargetMonsterLevel,
            toHit: initial.CombatTargetToHit,
            nativeAi: initial.CombatTargetNativeAi,
            intelligence: initial.CombatTargetIntelligence,
            monsterItemSeed: initial.CombatTargetMonsterItemSeed,
            monsterAiSeed: initial.CombatTargetMonsterAiSeed,
            megaDelayTicks: initial.CombatTargetMegaDelayTicks);
        var contentRoot = Path.Combine(
            FindRepositoryRoot(),
            "test",
            "content",
            "replay",
            "mega-inferno");
        LoadReplayContentPack(fixture, "mega-inferno");
        var missiles = AuthoritativeMonsterMissileCatalog.LoadTsv(
            "monster_missiles.tsv",
            File.ReadAllText(Path.Combine(contentRoot, "monster_missiles.tsv")));
        var spells = AuthoritativeSpellCatalog.LoadTsv(
            "spells.tsv",
            File.ReadAllText(Path.Combine(contentRoot, "spells.tsv")));
        var catalog = new StoreCatalog();
        catalog.AddStore(1, []);
        return new StoreSimulationExecutor(
            catalog,
            initial.Gold,
            initial.Experience,
            initial.Life,
            initial.Mana,
            startingLifeMaximum: initial.LifeMaximum,
            startingPositionX: initial.PositionX,
            startingPositionY: initial.PositionY,
            startingLevelId: initial.LevelId,
            startingCharacterLevel: initial.CharacterLevel,
            startingCombatTargets: [target],
            startingMonsterMissiles: missiles,
            startingSpells: spells,
            startingRandomSeed: checked((uint)fixture.RngSeed),
            startingCombatRules: CreateReplayCombatRules(fixture),
            difficulty: fixture.Difficulty,
            gameMode: fixture.GameMode);
    }

    private static StoreSimulationExecutor CreateHorkSpawnExecutor(
        ReplayFixture fixture,
        bool enableSpawnPlanner = true)
    {
        var target = new AuthoritativeCombatTarget(
            fixture.InitialState.CombatTargetEntityId,
            fixture.InitialState.CombatTargetPositionX,
            fixture.InitialState.CombatTargetPositionY,
            fixture.InitialState.CombatTargetHitPoints,
            maxHitPoints: fixture.InitialState.CombatTargetMaxHitPoints,
            levelId: fixture.InitialState.CombatTargetLevelId,
            monsterId: fixture.InitialState.CombatTargetMonsterId,
            aggroRange: fixture.InitialState.CombatTargetAggroRange,
            attackDamage: fixture.InitialState.CombatTargetAttackDamage,
            monsterLevel: fixture.InitialState.CombatTargetMonsterLevel,
            nativeAi: fixture.InitialState.CombatTargetNativeAi,
            intelligence: fixture.InitialState.CombatTargetIntelligence,
            monsterItemSeed: fixture.InitialState.CombatTargetMonsterItemSeed,
            monsterAiSeed: fixture.InitialState.CombatTargetMonsterAiSeed,
            horkDemonDelayTicks: fixture.InitialState.CombatTargetHorkDemonDelayTicks);
        var missiles = LoadReplayMonsterMissiles(fixture, "monster-hork-spawn");
        var classes = AuthoritativePlayerClassCatalog.LoadTsv(
            "classes.tsv",
            File.ReadAllText(Path.Combine(FindRepositoryRoot(), "server", "content", "base", "classes.tsv")));
        var spawnWorld = new AuthoritativeWorld();
        spawnWorld.AddLevel(new AuthoritativeLevel(1, 40, 40));
        var spawnTypes = LoadReplayMonsterTypes(fixture, "monster-hork-spawn");
        var levelGeneration = LoadReplayLevelGeneration(fixture, "monster-hork-spawn");
        var spawnPlanner = new AuthoritativeMonsterSpawnPlanner(
            spawnWorld,
            spawnTypes,
            levelGeneration);
        var startingProjectiles = fixture.InitialProjectiles
            .Select(source => new AuthoritativeProjectile(
                source.EntityId,
                source.SourceEntityId,
                source.TargetEntityId,
                source.SpellId,
                source.LevelId,
                source.PositionX,
                source.PositionY,
                source.TargetX,
                source.TargetY,
                source.Damage,
                (AuthoritativeDamageType)source.DamageType,
                source.AreaRadius,
                source.RemainingTicks,
                allowZeroSpellId: source.SpellId == 0) {
                Behavior = (AuthoritativeProjectileBehavior)source.Behavior,
                Phase = (AuthoritativeProjectilePhase)source.Phase,
                Speed = source.Speed,
                ImpactLifetime = source.ImpactLifetime,
                DamageMinimum = source.DamageMinimum,
                DamageMaximum = source.DamageMaximum,
            })
            .ToArray();
        var startingEquipment = fixture.InitialState.Equipment
            .Select(source => new EquippedStoreItem(
                source.Slot,
                source.ItemSeed,
                AuthoritativeItemState.Empty with {
                    ItemType = source.ItemType,
                    ItemClass = source.ItemClass,
                    Flags = source.Flags,
                    StatFlag = source.StatFlag,
                }))
            .ToArray();
        IReadOnlyList<AuthoritativeWorldObject> startingObjects = fixture.InitialState.ObjectEntityId == 0
            ? Array.Empty<AuthoritativeWorldObject>()
            : [new AuthoritativeWorldObject(
                fixture.InitialState.ObjectEntityId,
                fixture.InitialState.ObjectId,
                fixture.InitialState.LevelId,
                fixture.InitialState.ObjectPositionX,
                fixture.InitialState.ObjectPositionY,
                questId: fixture.InitialState.ObjectQuestId,
                missilePassable: fixture.InitialState.ObjectMissilePassable,
                breakable: fixture.InitialState.ObjectBreakable,
                destroyed: fixture.InitialState.ObjectDestroyed,
                isShrine: fixture.InitialState.ObjectIsShrine)];
        var catalog = new StoreCatalog();
        catalog.AddStore(1, []);
        return new StoreSimulationExecutor(
            catalog,
            fixture.InitialState.Gold,
            fixture.InitialState.Experience,
            fixture.InitialState.Life,
            fixture.InitialState.Mana,
            startingLifeMaximum: fixture.InitialState.LifeMaximum,
            startingCharacterLevel: fixture.InitialState.CharacterLevel,
            startingCharacterClassId: checked((uint)fixture.InitialState.CharacterClass),
            startingPlayerClasses: classes,
            startingAttributes: PlayerAttributesState.Zero with {
                Dexterity = new PlayerAttributeState(
                    0,
                    fixture.InitialState.Dexterity),
            },
            startingEquipment: startingEquipment,
            startingObjects: startingObjects,
            startingPositionX: fixture.InitialState.PositionX,
            startingPositionY: fixture.InitialState.PositionY,
            startingLevelId: fixture.InitialState.LevelId,
            startingCombatTargets: [target],
            startingProjectiles: startingProjectiles,
            startingMonsterMissiles: missiles,
            startingMonsterSpawnPlanner: enableSpawnPlanner ? spawnPlanner : null,
            startingCombatRules: CreateReplayCombatRules(fixture),
            difficulty: fixture.Difficulty,
            startingRandomSeed: checked((uint)fixture.RngSeed),
            gameMode: fixture.GameMode);
    }

    private static StoreSimulationExecutor CreateAcidReplayExecutor(ReplayFixture fixture)
    {
        var initial = fixture.InitialState;
        var target = new AuthoritativeCombatTarget(
            initial.CombatTargetEntityId,
            initial.CombatTargetPositionX,
            initial.CombatTargetPositionY,
            initial.CombatTargetHitPoints,
            maxHitPoints: initial.CombatTargetMaxHitPoints,
            levelId: initial.CombatTargetLevelId,
            monsterId: initial.CombatTargetMonsterId,
            aggroRange: initial.CombatTargetAggroRange,
            attackDamage: initial.CombatTargetAttackDamage,
            acidResistance: initial.CombatTargetAcidResistance,
            monsterLevel: initial.CombatTargetMonsterLevel,
            nativeAi: initial.CombatTargetNativeAi,
            intelligence: initial.CombatTargetIntelligence);
        var missiles = LoadReplayMonsterMissiles(fixture, "acid");
        var spells = AuthoritativeSpellCatalog.LoadTsv(
            "spells.tsv",
            File.ReadAllText(Path.Combine(FindRepositoryRoot(), "server", "content", "base", "spells.tsv")));
        var projectiles = fixture.InitialProjectiles
            .Select(source => new AuthoritativeProjectile(
                source.EntityId,
                source.SourceEntityId,
                source.TargetEntityId,
                source.SpellId,
                source.LevelId,
                source.PositionX,
                source.PositionY,
                source.TargetX,
                source.TargetY,
                source.Damage,
                (AuthoritativeDamageType)source.DamageType,
                source.AreaRadius,
                source.RemainingTicks,
                allowZeroSpellId: source.SpellId == 0) {
                Behavior = (AuthoritativeProjectileBehavior)source.Behavior,
                Phase = (AuthoritativeProjectilePhase)source.Phase,
                Speed = source.Speed,
                ImpactLifetime = source.ImpactLifetime,
                DamageMinimum = source.DamageMinimum,
                DamageMaximum = source.DamageMaximum,
            })
            .ToArray();
        var catalog = new StoreCatalog();
        catalog.AddStore(1, []);
        return new StoreSimulationExecutor(
            catalog,
            initial.Gold,
            initial.Experience,
            initial.Life,
            initial.Mana,
            startingLifeMaximum: initial.LifeMaximum,
            startingManaMaximum: initial.ManaMaximum,
            startingManaShieldActive: initial.ManaShieldActive,
            startingMemorizedSpells: initial.MemorizedSpells
                .Select(spell => new MemorizedSpellState(spell.SpellId, spell.Level))
                .ToArray(),
            startingEquipment: initial.Equipment
                .Select(item => item.ToEquippedStoreItem())
                .ToArray(),
            startingObjects: initial.ObjectEntityId == 0
                ? Array.Empty<AuthoritativeWorldObject>()
                : [new AuthoritativeWorldObject(
                    initial.ObjectEntityId,
                    initial.ObjectId,
                    initial.LevelId,
                    initial.ObjectPositionX,
                    initial.ObjectPositionY,
                    questId: initial.ObjectQuestId,
                    missilePassable: initial.ObjectMissilePassable,
                    breakable: initial.ObjectBreakable,
                    destroyed: initial.ObjectDestroyed,
                    isShrine: initial.ObjectIsShrine)],
            startingSpells: spells,
            startingPositionX: initial.PositionX,
            startingPositionY: initial.PositionY,
            startingLevelId: initial.LevelId,
            startingCharacterLevel: initial.CharacterLevel,
            startingCombatTargets: [target],
            startingProjectiles: projectiles,
            startingMonsterMissiles: missiles,
            startingRandomSeed: checked((uint)fixture.RngSeed),
            gameMode: fixture.GameMode);
    }

    private static ReplayFixture LoadFixture()
    {
        var path = Path.Combine(AppContext.BaseDirectory, "Fixtures", "basic-buy.json");
        return ReplayFixtureLoader.Load(File.ReadAllText(path));
    }

    private static StoreSimulationExecutor CreateApocalypseSecondaryReplayExecutor(
        ReplayFixture fixture,
        IReadOnlyList<AuthoritativeProjectile>? startingProjectiles = null)
    {
        var initial = fixture.InitialState;
        var world = new AuthoritativeWorld();
        world.AddLevel(new AuthoritativeLevel(
            initial.LevelId,
            initial.LevelWidth,
            initial.LevelHeight,
            blockedCells: initial.BlockedCells,
            missileBlockedCells: initial.MissileBlockedCells));
        IReadOnlyList<AuthoritativeWorldObject> worldObjects = initial.ObjectEntityId == 0
            ? []
            : [new AuthoritativeWorldObject(
                initial.ObjectEntityId,
                initial.ObjectId,
                initial.LevelId,
                initial.ObjectPositionX,
                initial.ObjectPositionY,
                questId: initial.ObjectQuestId,
                missilePassable: initial.ObjectMissilePassable,
                breakable: initial.ObjectBreakable,
                destroyed: initial.ObjectDestroyed,
                isShrine: initial.ObjectIsShrine)];
        var fixtureProjectiles = fixture.InitialProjectiles
            .Select(projectile => new AuthoritativeProjectile(
                projectile.EntityId,
                projectile.SourceEntityId,
                projectile.TargetEntityId,
                projectile.SpellId,
                projectile.LevelId,
                projectile.PositionX,
                projectile.PositionY,
                projectile.TargetX,
                projectile.TargetY,
                projectile.Damage,
                (AuthoritativeDamageType)projectile.DamageType,
                projectile.AreaRadius,
                projectile.RemainingTicks) {
                Behavior = (AuthoritativeProjectileBehavior)projectile.Behavior,
                Phase = (AuthoritativeProjectilePhase)projectile.Phase,
                Speed = projectile.Speed,
                ImpactLifetime = projectile.ImpactLifetime,
                DamageMinimum = projectile.DamageMinimum,
                DamageMaximum = projectile.DamageMaximum,
                ApocalypseScanX = projectile.ApocalypseScanX,
                ApocalypseScanY = projectile.ApocalypseScanY,
                ApocalypseHit = projectile.ApocalypseHit,
            })
            .ToArray();
        var targets = initial.CombatTargetEntityId == 0
            ? Array.Empty<AuthoritativeCombatTarget>()
            : [new AuthoritativeCombatTarget(
                initial.CombatTargetEntityId,
                initial.CombatTargetPositionX,
                initial.CombatTargetPositionY,
                initial.CombatTargetHitPoints,
                maxHitPoints: initial.CombatTargetMaxHitPoints,
                levelId: initial.CombatTargetLevelId,
                moving: initial.CombatTargetMoving,
                futurePositionX: initial.CombatTargetFuturePositionX,
                futurePositionY: initial.CombatTargetFuturePositionY,
                monsterLevel: initial.CombatTargetMonsterLevel,
                petrified: initial.CombatTargetPetrified,
                playerMinion: initial.CombatTargetPlayerMinion,
                nativeAi: initial.CombatTargetNativeAi,
                gargoyleSpecialActive: initial.CombatTargetGargoyleSpecialActive,
                counselorDelayTicks: initial.CombatTargetCounselorDelayTicks,
                counselorRetreatTicks: initial.CombatTargetCounselorRetreatTicks,
                sneakRetreatTicks: initial.CombatTargetSneakRetreatTicks)];
        var classes = AuthoritativePlayerClassCatalog.LoadTsv(
            "classes.tsv",
            File.ReadAllText(Path.Combine(FindRepositoryRoot(), "server", "content", "base", "classes.tsv")));
        return new StoreSimulationExecutor(
            new StoreCatalog(),
            initial.Gold,
            initial.Experience,
            initial.Life,
            initial.Mana,
            startingLifeMaximum: initial.LifeMaximum,
            startingManaMaximum: initial.ManaMaximum,
            startingCharacterLevel: initial.CharacterLevel,
            startingCharacterClassId: checked((uint)initial.CharacterClass),
            startingPlayerClasses: classes,
            startingPositionX: initial.PositionX,
            startingPositionY: initial.PositionY,
            startingLevelId: initial.LevelId,
            startingAttributes: PlayerAttributesState.Zero with {
                Magic = new PlayerAttributeState(initial.Magic, initial.Magic),
            },
            startingWorld: world,
            startingCombatTargets: targets,
            startingObjects: worldObjects,
            startingSpells: LoadBaseSpells(fixture),
            startingAbilitySpellId: initial.AbilitySpellId,
            startingMemorizedSpells: initial.MemorizedSpells
                .Select(spell => new MemorizedSpellState(spell.SpellId, spell.Level))
                .ToArray(),
            startingProjectiles: startingProjectiles ?? fixtureProjectiles,
            startingCombatRules: CreateReplayCombatRules(fixture),
            startingRandomSeed: checked((uint)fixture.RngSeed),
            gameMode: fixture.GameMode);
    }

    private static ReplayFixture LoadReplayFixture(string fileName)
    {
        var path = Path.Combine(AppContext.BaseDirectory, "Fixtures", fileName);
        return ReplayFixtureLoader.Load(File.ReadAllText(path));
    }

    /** Builds the replay ruleset from fixture-owned variant metadata. */
    private static AuthoritativeCombatRules CreateReplayCombatRules(
        ReplayFixture fixture,
        bool friendlyFire = true)
    {
        ArgumentNullException.ThrowIfNull(fixture);
        return new AuthoritativeCombatRules(
            10,
            1,
            100,
            friendlyFire: friendlyFire,
            gameVariant: fixture.GameVariant);
    }

    private static StoreSimulationExecutor CreateImmolationReplayExecutor(
        ReplayFixture fixture,
        IReadOnlyList<AuthoritativeProjectile>? startingProjectiles = null)
    {
        var initial = fixture.InitialState;
        var classes = AuthoritativePlayerClassCatalog.LoadTsv(
            "classes.tsv",
            File.ReadAllText(Path.Combine(FindRepositoryRoot(), "server", "content", "base", "classes.tsv")));
        var world = new AuthoritativeWorld();
        world.AddLevel(new AuthoritativeLevel(initial.LevelId, 40, 40));
        return new StoreSimulationExecutor(
            new StoreCatalog(),
            initial.Gold,
            initial.Experience,
            initial.Life,
            initial.Mana,
            startingLifeMaximum: initial.LifeMaximum,
            startingManaMaximum: initial.ManaMaximum,
            startingCharacterLevel: initial.CharacterLevel,
            startingCharacterClassId: checked((uint)initial.CharacterClass),
            startingPlayerClasses: classes,
            startingPositionX: initial.PositionX,
            startingPositionY: initial.PositionY,
            startingLevelId: initial.LevelId,
            startingAttributes: PlayerAttributesState.Zero with {
                Magic = new PlayerAttributeState(initial.Magic, initial.Magic),
            },
            startingWorld: world,
            startingSpells: LoadBaseSpells(fixture),
            startingProjectiles: startingProjectiles ?? [],
            startingCombatRules: CreateReplayCombatRules(fixture),
            startingRandomSeed: checked((uint)fixture.RngSeed),
            gameMode: fixture.GameMode);
    }

    private static StoreSimulationExecutor CreateElementalReplayExecutor(
        ReplayFixture fixture,
        IReadOnlyList<AuthoritativeProjectile>? startingProjectiles = null,
        IReadOnlyList<AuthoritativeWorldObject>? startingObjects = null)
    {
        var initial = fixture.InitialState;
        var classes = AuthoritativePlayerClassCatalog.LoadTsv(
            "classes.tsv",
            File.ReadAllText(Path.Combine(FindRepositoryRoot(), "server", "content", "base", "classes.tsv")));
        var world = new AuthoritativeWorld();
        world.AddLevel(new AuthoritativeLevel(
            initial.LevelId,
            initial.LevelWidth,
            initial.LevelHeight,
            blockedCells: initial.BlockedCells,
            missileBlockedCells: initial.MissileBlockedCells));
        IReadOnlyList<AuthoritativeCombatTarget> startingCombatTargets =
            initial.CombatTargetEntityId == 0
                ? []
                : [new AuthoritativeCombatTarget(
                    initial.CombatTargetEntityId,
                    initial.CombatTargetPositionX,
                    initial.CombatTargetPositionY,
                    initial.CombatTargetHitPoints,
                    maxHitPoints: initial.CombatTargetMaxHitPoints,
                    levelId: initial.CombatTargetLevelId,
                    fireResistance: initial.CombatTargetFireResistance,
                    monsterLevel: initial.CombatTargetMonsterLevel,
                    moving: initial.CombatTargetMoving,
                    futurePositionX: initial.CombatTargetFuturePositionX,
                    futurePositionY: initial.CombatTargetFuturePositionY,
                    petrified: initial.CombatTargetPetrified,
                    sneakHidden: initial.CombatTargetSneakHidden)];
        if (startingProjectiles is not null) {
            foreach (var levelId in startingProjectiles.Select(projectile => projectile.LevelId).Distinct()) {
                if (levelId != initial.LevelId)
                    world.AddLevel(new AuthoritativeLevel(levelId, 40, 40));
            }
        }
        return new StoreSimulationExecutor(
            new StoreCatalog(),
            initial.Gold,
            initial.Experience,
            initial.Life,
            initial.Mana,
            startingLifeMaximum: initial.LifeMaximum,
            startingManaMaximum: initial.ManaMaximum,
            startingCharacterLevel: initial.CharacterLevel,
            startingCharacterClassId: checked((uint)initial.CharacterClass),
            startingPlayerClasses: classes,
            startingPositionX: initial.PositionX,
            startingPositionY: initial.PositionY,
            startingLevelId: initial.LevelId,
            startingAttributes: PlayerAttributesState.Zero with {
                Magic = new PlayerAttributeState(initial.Magic, initial.Magic),
                Dexterity = new PlayerAttributeState(initial.Dexterity, initial.Dexterity),
            },
            startingWorld: world,
            startingCombatTargets: startingCombatTargets,
            startingObjects: startingObjects,
            startingSpells: LoadBaseSpells(fixture),
            startingMemorizedSpells: initial.MemorizedSpells
                .Select(spell => new MemorizedSpellState(spell.SpellId, spell.Level))
                .ToArray(),
            startingAbilitySpellId: initial.AbilitySpellId,
            startingProjectiles: startingProjectiles ?? [],
            startingCombatRules: CreateReplayCombatRules(fixture),
            startingRandomSeed: checked((uint)fixture.RngSeed),
            gameMode: fixture.GameMode);
    }

    private static StoreSimulationExecutor CreateGuardianReplayExecutor(
        ReplayFixture fixture,
        IReadOnlyList<AuthoritativeProjectile>? startingProjectiles = null,
        IReadOnlyList<AuthoritativeWorldObject>? startingObjects = null)
    {
        var initial = fixture.InitialState;
        var classes = AuthoritativePlayerClassCatalog.LoadTsv(
            "classes.tsv",
            File.ReadAllText(Path.Combine(FindRepositoryRoot(), "server", "content", "base", "classes.tsv")));
        var world = new AuthoritativeWorld();
        world.AddLevel(new AuthoritativeLevel(
            initial.LevelId,
            initial.LevelWidth,
            initial.LevelHeight,
            blockedCells: initial.BlockedCells,
            missileBlockedCells: initial.MissileBlockedCells));
        var startingCombatTargets = initial.CombatTargetEntityId == 0
            ? Array.Empty<AuthoritativeCombatTarget>()
            : new[] { new AuthoritativeCombatTarget(
                initial.CombatTargetEntityId,
                initial.CombatTargetPositionX,
                initial.CombatTargetPositionY,
                initial.CombatTargetHitPoints,
                maxHitPoints: initial.CombatTargetMaxHitPoints,
                levelId: initial.CombatTargetLevelId,
                fireResistance: initial.CombatTargetFireResistance,
                monsterLevel: initial.CombatTargetMonsterLevel,
                petrified: initial.CombatTargetPetrified,
                sneakHidden: initial.CombatTargetSneakHidden) };
        if (startingProjectiles is not null) {
            foreach (var levelId in startingProjectiles.Select(projectile => projectile.LevelId).Distinct()) {
                if (levelId != initial.LevelId)
                    world.AddLevel(new AuthoritativeLevel(levelId, 40, 40));
            }
        }
        return new StoreSimulationExecutor(
            new StoreCatalog(),
            initial.Gold,
            initial.Experience,
            initial.Life,
            initial.Mana,
            startingLifeMaximum: initial.LifeMaximum,
            startingManaMaximum: initial.ManaMaximum,
            startingCharacterLevel: initial.CharacterLevel,
            startingCharacterClassId: checked((uint)initial.CharacterClass),
            startingPlayerClasses: classes,
            startingPositionX: initial.PositionX,
            startingPositionY: initial.PositionY,
            startingLevelId: initial.LevelId,
            startingAttributes: PlayerAttributesState.Zero with {
                Magic = new PlayerAttributeState(initial.Magic, initial.Magic),
                Dexterity = new PlayerAttributeState(initial.Dexterity, initial.Dexterity),
            },
            startingWorld: world,
            startingCombatTargets: startingCombatTargets,
            startingObjects: startingObjects,
            startingSpells: LoadBaseSpells(fixture),
            startingMemorizedSpells: initial.MemorizedSpells
                .Select(spell => new MemorizedSpellState(spell.SpellId, spell.Level))
                .ToArray(),
            startingAbilitySpellId: initial.AbilitySpellId,
            startingProjectiles: startingProjectiles ?? [],
            startingCombatRules: CreateReplayCombatRules(fixture),
            startingRandomSeed: checked((uint)fixture.RngSeed),
            gameMode: fixture.GameMode);
    }

    private static ReplayExecutionResult ExecuteGuardianFixtureThroughTick(
        ReplayFixture fixture,
        ulong tick,
        IReadOnlyList<AuthoritativeProjectile>? startingProjectiles = null)
    {
        var prefixFixture = fixture with {
            Checkpoints = fixture.Checkpoints
                .Where(checkpoint => checkpoint.Tick <= tick)
                .ToArray(),
        };
        var executor = CreateGuardianReplayExecutor(prefixFixture, startingProjectiles);
        return ReplayFixtureExecutor.Execute(
            prefixFixture,
            executor,
            new AuthoritativeCommandServer(executor));
    }

    private static ReplayExecutionResult ExecuteElementalFixtureThroughTick(
        ReplayFixture fixture,
        ulong tick)
    {
        var prefixFixture = fixture with {
            Checkpoints = fixture.Checkpoints
                .Where(checkpoint => checkpoint.Tick <= tick)
                .ToArray(),
        };
        var executor = CreateElementalReplayExecutor(prefixFixture);
        return ReplayFixtureExecutor.Execute(
            prefixFixture,
            executor,
            new AuthoritativeCommandServer(executor));
    }

    private static ReplayExecutionResult ExecuteElementalProjectiles(
        ReplayFixture fixture,
        IReadOnlyList<AuthoritativeProjectile> projectiles,
        IReadOnlyList<AuthoritativeWorldObject>? objects = null)
    {
        var executor = CreateElementalReplayExecutor(fixture, projectiles, objects);
        return ReplayFixtureExecutor.Execute(
            fixture,
            executor,
            new AuthoritativeCommandServer(executor));
    }

    private static ReplayExecutionResult ExecuteImmolationFixtureThroughTick(
        ReplayFixture fixture,
        ulong tick)
    {
        var prefixFixture = fixture with {
            Checkpoints = fixture.Checkpoints
                .Where(checkpoint => checkpoint.Tick <= tick)
                .ToArray(),
        };
        var executor = CreateImmolationReplayExecutor(prefixFixture);
        return ReplayFixtureExecutor.Execute(
            prefixFixture,
            executor,
            new AuthoritativeCommandServer(executor));
    }

    private static StoreSimulationExecutor CreateSnakeReplayExecutor(
        ReplayFixture fixture)
    {
        var initial = fixture.InitialState;
        var target = new AuthoritativeCombatTarget(
            initial.CombatTargetEntityId,
            initial.CombatTargetPositionX,
            initial.CombatTargetPositionY,
            initial.CombatTargetHitPoints,
            maxHitPoints: initial.CombatTargetMaxHitPoints,
            levelId: initial.CombatTargetLevelId,
            aggroRange: initial.CombatTargetAggroRange,
            nativeAi: initial.CombatTargetNativeAi,
            intelligence: initial.CombatTargetIntelligence,
            snakeDelayTicks: initial.CombatTargetSnakeDelayTicks);
        var missiles = LoadReplayMonsterMissiles(fixture, "monster-snake-delay");
        var catalog = new StoreCatalog();
        catalog.AddStore(1, []);
        return new StoreSimulationExecutor(
            catalog,
            initial.Gold,
            initial.Experience,
            initial.Life,
            initial.Mana,
            startingLifeMaximum: initial.LifeMaximum,
            startingPositionX: initial.PositionX,
            startingPositionY: initial.PositionY,
            startingLevelId: initial.LevelId,
            startingCombatTargets: [target],
            startingMonsterMissiles: missiles,
            startingRandomSeed: checked((uint)fixture.RngSeed),
            gameMode: fixture.GameMode);
    }

    private static StoreSimulationExecutor CreateStealthReplayExecutor(
        ReplayFixture fixture,
        string? monsterPack = null,
        bool useSeededState = false)
    {
        var initial = fixture.InitialState;
        var target = new AuthoritativeCombatTarget(
            initial.CombatTargetEntityId,
            initial.CombatTargetPositionX,
            initial.CombatTargetPositionY,
            initial.CombatTargetHitPoints,
            maxHitPoints: initial.CombatTargetMaxHitPoints,
            levelId: initial.CombatTargetLevelId,
            monsterId: initial.CombatTargetMonsterId,
            aggroRange: initial.CombatTargetAggroRange,
            nativeAi: initial.CombatTargetNativeAi,
            intelligence: initial.CombatTargetIntelligence,
            monsterItemSeed: useSeededState
                ? initial.CombatTargetMonsterItemSeed
                : 0,
            monsterAiSeed: useSeededState
                ? initial.CombatTargetMonsterAiSeed
                : 0,
            sneakHidden: initial.CombatTargetSneakHidden,
            sneakRetreatTicks: initial.CombatTargetSneakRetreatTicks,
            batRetreatTicks: initial.CombatTargetBatRetreatTicks,
            batRetreatDirection: initial.CombatTargetBatRetreatDirection);
        var catalog = new StoreCatalog();
        catalog.AddStore(1, []);
        return new StoreSimulationExecutor(
            catalog,
            initial.Gold,
            initial.Experience,
            initial.Life,
            initial.Mana,
            startingLifeMaximum: initial.LifeMaximum,
            startingPositionX: initial.PositionX,
            startingPositionY: initial.PositionY,
            startingLevelId: initial.LevelId,
            startingCombatTargets: [target],
            startingMonsterTypes: monsterPack is null ? null : LoadReplayMonsterTypes(fixture, monsterPack),
            startingRandomSeed: checked((uint)fixture.RngSeed),
            startingCombatRules: CreateReplayCombatRules(fixture),
            difficulty: fixture.Difficulty,
            gameMode: fixture.GameMode);
    }

    private static StoreSimulationExecutor CreateScavengerReplayExecutor(
        ReplayFixture fixture,
        bool useSeededState = false)
    {
        var initial = fixture.InitialState;
        var target = new AuthoritativeCombatTarget(
            initial.CombatTargetEntityId,
            initial.CombatTargetPositionX,
            initial.CombatTargetPositionY,
            initial.CombatTargetHitPoints,
            maxHitPoints: initial.CombatTargetMaxHitPoints,
            levelId: initial.CombatTargetLevelId,
            monsterId: initial.CombatTargetMonsterId,
            aggroRange: initial.CombatTargetAggroRange,
            nativeAi: initial.CombatTargetNativeAi,
            intelligence: initial.CombatTargetIntelligence,
            monsterItemSeed: useSeededState
                ? initial.CombatTargetMonsterItemSeed
                : 0,
            monsterAiSeed: useSeededState
                ? initial.CombatTargetMonsterAiSeed
                : 0,
            scavengerHealingTicks: initial.CombatTargetScavengerHealingTicks,
            scavengerCorpseEntityId: initial.CombatTargetScavengerCorpseEntityId,
            fatMovementIdleTicks: initial.CombatTargetFatMovementIdleTicks,
            fatMovementMode: initial.CombatTargetFatMovementMode);
        var catalog = new StoreCatalog();
        catalog.AddStore(1, []);
        return new StoreSimulationExecutor(
            catalog,
            initial.Gold,
            initial.Experience,
            initial.Life,
            initial.Mana,
            startingLifeMaximum: initial.LifeMaximum,
            startingPositionX: initial.PositionX,
            startingPositionY: initial.PositionY,
            startingLevelId: initial.LevelId,
            startingCombatTargets: [target],
            startingMonsterTypes: LoadReplayMonsterTypes(fixture, "scavenger-corpse"),
            startingCorpses: initial.Corpses
                .Select(corpse => new AuthoritativeCorpse(
                    corpse.EntityId,
                    corpse.LevelId,
                    corpse.PositionX,
                    corpse.PositionY))
                .ToArray(),
            startingCombatRules: CreateReplayCombatRules(fixture),
            difficulty: fixture.Difficulty,
            startingRandomSeed: checked((uint)fixture.RngSeed),
            gameMode: fixture.GameMode);
    }

    private static StoreSimulationExecutor CreateZombieReplayExecutor(
        ReplayFixture fixture)
    {
        var initial = fixture.InitialState;
        var target = new AuthoritativeCombatTarget(
            initial.CombatTargetEntityId,
            initial.CombatTargetPositionX,
            initial.CombatTargetPositionY,
            initial.CombatTargetHitPoints,
            maxHitPoints: initial.CombatTargetMaxHitPoints,
            levelId: initial.CombatTargetLevelId,
            monsterId: initial.CombatTargetMonsterId,
            aggroRange: initial.CombatTargetAggroRange,
            nativeAi: initial.CombatTargetNativeAi,
            intelligence: initial.CombatTargetIntelligence);
        var catalog = new StoreCatalog();
        catalog.AddStore(1, []);
        return new StoreSimulationExecutor(
            catalog,
            initial.Gold,
            initial.Experience,
            initial.Life,
            initial.Mana,
            startingLifeMaximum: initial.LifeMaximum,
            startingPositionX: initial.PositionX,
            startingPositionY: initial.PositionY,
            startingLevelId: initial.LevelId,
            startingCombatTargets: [target],
            startingMonsterTypes: LoadReplayMonsterTypes(fixture, "zombie-action"),
            startingRandomSeed: checked((uint)fixture.RngSeed),
            startingCombatRules: CreateReplayCombatRules(fixture),
            difficulty: fixture.Difficulty,
            gameMode: fixture.GameMode);
    }

    private static StoreSimulationExecutor CreateFatReplayExecutor(
        ReplayFixture fixture)
    {
        var initial = fixture.InitialState;
        var target = new AuthoritativeCombatTarget(
            initial.CombatTargetEntityId,
            initial.CombatTargetPositionX,
            initial.CombatTargetPositionY,
            initial.CombatTargetHitPoints,
            maxHitPoints: initial.CombatTargetMaxHitPoints,
            levelId: initial.CombatTargetLevelId,
            monsterId: initial.CombatTargetMonsterId,
            aggroRange: initial.CombatTargetAggroRange,
            nativeAi: initial.CombatTargetNativeAi,
            intelligence: initial.CombatTargetIntelligence,
            fatMovementIdleTicks: initial.CombatTargetFatMovementIdleTicks,
            fatMovementMode: initial.CombatTargetFatMovementMode);
        var catalog = new StoreCatalog();
        catalog.AddStore(1, []);
        return new StoreSimulationExecutor(
            catalog,
            initial.Gold,
            initial.Experience,
            initial.Life,
            initial.Mana,
            startingLifeMaximum: initial.LifeMaximum,
            startingPositionX: initial.PositionX,
            startingPositionY: initial.PositionY,
            startingLevelId: initial.LevelId,
            startingCombatTargets: [target],
            startingMonsterTypes: LoadReplayMonsterTypes(fixture, "fat-movement"),
            startingRandomSeed: checked((uint)fixture.RngSeed),
            startingCombatRules: CreateReplayCombatRules(fixture),
            difficulty: fixture.Difficulty,
            gameMode: fixture.GameMode);
    }

    private static StoreSimulationExecutor CreateGoatMeleeReplayExecutor(
        ReplayFixture fixture,
        bool useSeededState = false)
    {
        var initial = fixture.InitialState;
        var target = new AuthoritativeCombatTarget(
            initial.CombatTargetEntityId,
            initial.CombatTargetPositionX,
            initial.CombatTargetPositionY,
            initial.CombatTargetHitPoints,
            maxHitPoints: initial.CombatTargetMaxHitPoints,
            levelId: initial.CombatTargetLevelId,
            monsterId: initial.CombatTargetMonsterId,
            attackDamage: initial.CombatTargetAttackDamage,
            aggroRange: initial.CombatTargetAggroRange,
            minDamage: initial.CombatTargetMinDamage,
            maxDamage: initial.CombatTargetMaxDamage,
            nativeAi: initial.CombatTargetNativeAi,
            intelligence: initial.CombatTargetIntelligence,
            minDamageSpecial: initial.CombatTargetMinDamageSpecial,
            maxDamageSpecial: initial.CombatTargetMaxDamageSpecial,
            toHit: initial.CombatTargetToHit,
            toHitSpecial: initial.CombatTargetToHitSpecial,
            monsterItemSeed: useSeededState
                ? initial.CombatTargetMonsterItemSeed
                : 0,
            monsterAiSeed: useSeededState
                ? initial.CombatTargetMonsterAiSeed
                : 0);
        var catalog = new StoreCatalog();
        catalog.AddStore(1, []);
        return new StoreSimulationExecutor(
            catalog,
            initial.Gold,
            initial.Experience,
            initial.Life,
            initial.Mana,
            startingLifeMaximum: initial.LifeMaximum,
            startingPositionX: initial.PositionX,
            startingPositionY: initial.PositionY,
            startingLevelId: initial.LevelId,
            startingCombatTargets: [target],
            startingMonsterTypes: LoadReplayMonsterTypes(fixture, "goat-melee"),
            startingRandomSeed: checked((uint)fixture.RngSeed),
            startingCombatRules: CreateReplayCombatRules(fixture),
            difficulty: fixture.Difficulty,
            gameMode: fixture.GameMode);
    }

    private static StoreSimulationExecutor CreateSnakeChargeReplayExecutor(
        ReplayFixture fixture)
    {
        var initial = fixture.InitialState;
        var target = new AuthoritativeCombatTarget(
            initial.CombatTargetEntityId,
            initial.CombatTargetPositionX,
            initial.CombatTargetPositionY,
            initial.CombatTargetHitPoints,
            maxHitPoints: initial.CombatTargetMaxHitPoints,
            levelId: initial.CombatTargetLevelId,
            aggroRange: initial.CombatTargetAggroRange,
            monsterLevel: initial.CombatTargetMonsterLevel,
            nativeAi: initial.CombatTargetNativeAi,
            intelligence: initial.CombatTargetIntelligence,
            monsterItemSeed: initial.CombatTargetMonsterItemSeed,
            monsterAiSeed: initial.CombatTargetMonsterAiSeed);
        var missiles = LoadReplayMonsterMissiles(fixture, "monster-snake-charge");
        var catalog = new StoreCatalog();
        catalog.AddStore(1, []);
        return new StoreSimulationExecutor(
            catalog,
            initial.Gold,
            initial.Experience,
            initial.Life,
            initial.Mana,
            startingLifeMaximum: initial.LifeMaximum,
            startingPositionX: initial.PositionX,
            startingPositionY: initial.PositionY,
            startingLevelId: initial.LevelId,
            startingCombatTargets: [target],
            startingMonsterMissiles: missiles,
            startingRandomSeed: checked((uint)fixture.RngSeed),
            startingCombatRules: CreateReplayCombatRules(fixture),
            difficulty: fixture.Difficulty,
            gameMode: fixture.GameMode);
    }

    private static string CreateStructuredFixture(string checkpoints, string? finalStateSha256 = null)
    {
        var finalState = finalStateSha256 is null
            ? string.Empty
            : $",\n  \"final_state_sha256\": \"{finalStateSha256}\"";
        return $$"""
        {
          "format_version": 1,
          "fixture_id": "stores/structured-buy",
          "protocol_schema_version": "0.1.0",
          "content_manifest": {
            "id": "test-content",
            "version": "1",
            "sha256": "a4f2d11cb54e18c5df07eae670a7ab9ab739f5efbd83dc84d5fcefe956315e97"
          },
          "tick_rate_hz": 20,
          "rng_seed": 1,
          "initial_state": {
            "player": "A",
            "gold": 100,
            "experience": 200,
            "life": 640
          },
          "commands": [
            {
              "client_sequence": 1,
              "target_tick": 1,
              "server_receipt_sequence": 1,
              "kind": "OpenStore"
            },
            {
              "client_sequence": 2,
              "target_tick": 2,
              "server_receipt_sequence": 2,
              "kind": "BuyItem",
              "payload": { "store_id": 1, "store_slot": 0 }
            }
          ],
          "checkpoints": {{checkpoints}}{{finalState}}
        }
        """;
    }

    private static ContentPack LoadReplayContentPack(
        ReplayFixture fixture,
        string packDirectory)
    {
        var contentRoot = Path.Combine(
            FindRepositoryRoot(),
            "test",
            "content",
            "replay",
            packDirectory);
        var pack = ContentPackLoader.LoadManifestDirectory(contentRoot);
        var identity = Assert.IsType<ReplayContentManifest>(fixture.ContentManifest);
        Assert.Equal(pack.Id, identity.Id);
        Assert.Equal(pack.Version, identity.Version);
        var manifest = new ContentManifest(identity.Id, identity.Version, [pack]);
        Assert.Equal(manifest.Sha256, identity.Sha256);
        return pack;
    }

    private static AuthoritativeSpellCatalog LoadReplaySpells(
        ReplayFixture fixture,
        string packDirectory)
    {
        var contentRoot = Path.Combine(
            FindRepositoryRoot(),
            "test",
            "content",
            "replay",
            packDirectory);
        LoadReplayContentPack(fixture, packDirectory);
        return AuthoritativeSpellCatalog.LoadTsv(
            "spells.tsv",
            File.ReadAllText(Path.Combine(contentRoot, "spells.tsv")));
    }

    private static AuthoritativeMonsterMissileCatalog LoadReplayMonsterMissiles(
        ReplayFixture fixture,
        string packDirectory)
    {
        var contentRoot = Path.Combine(
            FindRepositoryRoot(),
            "test",
            "content",
            "replay",
            packDirectory);
        LoadReplayContentPack(fixture, packDirectory);
        return AuthoritativeMonsterMissileCatalog.LoadTsv(
            "monster_missiles.tsv",
            File.ReadAllText(Path.Combine(contentRoot, "monster_missiles.tsv")));
    }

    private static AuthoritativeMonsterTypeCatalog LoadReplayMonsterTypes(
        ReplayFixture fixture,
        string packDirectory)
    {
        var contentRoot = Path.Combine(
            FindRepositoryRoot(),
            "test",
            "content",
            "replay",
            packDirectory);
        LoadReplayContentPack(fixture, packDirectory);
        return AuthoritativeMonsterTypeCatalog.LoadTsv(
            "monster_types.tsv",
            File.ReadAllText(Path.Combine(contentRoot, "monster_types.tsv")));
    }

    private static AuthoritativeLevelGenerationCatalog LoadReplayLevelGeneration(
        ReplayFixture fixture,
        string packDirectory)
    {
        var contentRoot = Path.Combine(
            FindRepositoryRoot(),
            "test",
            "content",
            "replay",
            packDirectory);
        LoadReplayContentPack(fixture, packDirectory);
        return AuthoritativeLevelGenerationCatalog.LoadTsv(
            "level_generation.tsv",
            File.ReadAllText(Path.Combine(contentRoot, "level_generation.tsv")));
    }

    private static AuthoritativeSpellCatalog LoadBaseSpells(ReplayFixture fixture)
    {
        var contentRoot = Path.Combine(FindRepositoryRoot(), "server", "content", "base");
        AssertUsesBaseContentManifest(fixture, contentRoot);
        return AuthoritativeSpellCatalog.LoadTsv(
            "spells.tsv",
            File.ReadAllText(Path.Combine(contentRoot, "spells.tsv")));
    }

    private static void AssertUsesBaseContentManifest(
        ReplayFixture fixture,
        string contentRoot)
    {
        var identity = Assert.IsType<ReplayContentManifest>(fixture.ContentManifest);
        var manifest = new ContentManifest(
            identity.Id,
            identity.Version,
            [ContentPackLoader.LoadDirectory(
                identity.Id,
                identity.Version,
                contentRoot)]);
        Assert.Equal(manifest.Sha256, identity.Sha256);
    }

    private static string FindRepositoryRoot()
    {
        var directory = new DirectoryInfo(AppContext.BaseDirectory);
        while (directory is not null) {
            if (File.Exists(Path.Combine(directory.FullName, "server", "content", "base", "classes.tsv")))
                return directory.FullName;
            directory = directory.Parent;
        }
        throw new DirectoryNotFoundException("Could not locate the Godevilution repository root.");
    }
}
