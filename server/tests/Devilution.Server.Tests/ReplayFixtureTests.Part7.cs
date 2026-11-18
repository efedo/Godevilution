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
    public void GameplayGargoyleAvoidanceMoveMatchesNativeAdmission()
    {
        var path = Path.Combine(
            AppContext.BaseDirectory,
            "Fixtures",
            "gameplay-gargoyle-avoidance-move.json");
        var fixture = ReplayFixtureLoader.Load(File.ReadAllText(path));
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
            monsterItemSeed: initial.CombatTargetMonsterItemSeed,
            monsterAiSeed: initial.CombatTargetMonsterAiSeed,
            gargoyleSpecialActive: initial.CombatTargetGargoyleSpecialActive);
        var catalog = new StoreCatalog();
        catalog.AddStore(1, []);
        var executor = new StoreSimulationExecutor(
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
            startingMonsterTypes: LoadReplayMonsterTypes(fixture, "gargoyle"),
            startingRandomSeed: checked((uint)fixture.RngSeed),
            gameMode: fixture.GameMode);

        var result = ReplayFixtureExecutor.Execute(
            fixture,
            executor,
            new AuthoritativeCommandServer(executor));
        var monster = Assert.Single(result.FinalSnapshot.Monsters);

        Assert.Equal(CommandStatus.Accepted, Assert.Single(result.Results).Status);
        Assert.True(monster.Moving);
        Assert.Equal(0, monster.PositionX);
        Assert.Equal(1, monster.PositionY);
        Assert.Equal(0, monster.FuturePositionX);
        Assert.Equal(2, monster.FuturePositionY);
        Assert.Equal(1, monster.Direction);
        Assert.Equal(2, monster.AvoidanceMovementTicks);
        Assert.Equal(0, monster.AvoidanceMovementTurn);
        Assert.Equal(1, monster.AvoidanceMovementIdleTicks);
        Assert.Equal(0, monster.AvoidanceMovementMode);
        Assert.Equal(203440698U, monster.MonsterAiSeed);
        // The per-monster stream is restored before each multiplayer AI pass;
        // the global stream therefore remains at the fourth tick-2 draw.
        Assert.Equal(1084909516U, result.FinalSnapshot.RandomState);
        Assert.Equal(2, result.Checkpoints.Count);
        Assert.Equal(
            fixture.Checkpoints.Select(checkpoint => checkpoint.StateSha256),
            result.Checkpoints.Select(checkpoint => checkpoint.ActualStateSha256));
    }

    [Fact]
    public void GameplaySkeletonMeleeDelayMatchesNativeLifecycle()
    {
        var path = Path.Combine(
            AppContext.BaseDirectory,
            "Fixtures",
            "gameplay-skeleton-melee-delay.json");
        var fixture = ReplayFixtureLoader.Load(File.ReadAllText(path));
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
            skeletonMeleeDelayTicks: initial.CombatTargetSkeletonMeleeDelayTicks);
        var catalog = new StoreCatalog();
        catalog.AddStore(1, []);
        var executor = new StoreSimulationExecutor(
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
            startingMonsterTypes: LoadReplayMonsterTypes(fixture, "skeleton-melee"),
            startingRandomSeed: checked((uint)fixture.RngSeed),
            gameMode: fixture.GameMode);

        var result = ReplayFixtureExecutor.Execute(
            fixture,
            executor,
            new AuthoritativeCommandServer(executor));
        var monster = Assert.Single(result.FinalSnapshot.Monsters);

        Assert.Equal(CommandStatus.Accepted, Assert.Single(result.Results).Status);
        Assert.False(monster.Moving);
        Assert.Equal((4, 0), (monster.PositionX, monster.PositionY));
        Assert.Equal(14, monster.SkeletonMeleeDelayTicks);
        Assert.Equal(9U, result.FinalSnapshot.RandomState);
        Assert.Equal(2UL, result.FinalSnapshot.Tick);
        Assert.Equal(2, result.Checkpoints.Count);
        Assert.Equal(
            fixture.Checkpoints.Select(checkpoint => checkpoint.StateSha256),
            result.Checkpoints.Select(checkpoint => checkpoint.ActualStateSha256));
    }

    [Fact]
    public void GameplaySecondaryMonsterNativeAiSeedMatchesNativeImpactLifecycle()
    {
        var path = Path.Combine(
            AppContext.BaseDirectory,
            "Fixtures",
            "gameplay-multiplayer-secondary-monster-native-ai-seed-impact.json");
        var fixture = ReplayFixtureLoader.Load(File.ReadAllText(path));
        var initial = fixture.InitialState;
        var target = new AuthoritativeCombatTarget(
            initial.CombatTargetEntityId,
            initial.CombatTargetPositionX,
            initial.CombatTargetPositionY,
            initial.CombatTargetHitPoints,
            maxHitPoints: initial.CombatTargetMaxHitPoints,
            levelId: initial.CombatTargetLevelId,
            attackDamage: initial.CombatTargetAttackDamage,
            aggroRange: initial.CombatTargetAggroRange,
            monsterLevel: initial.CombatTargetMonsterLevel,
            toHit: initial.CombatTargetToHit,
            minDamage: initial.CombatTargetMinDamage,
            maxDamage: initial.CombatTargetMaxDamage,
            monsterItemSeed: initial.CombatTargetMonsterItemSeed,
            monsterAiSeed: initial.CombatTargetMonsterAiSeed);
        var catalog = new StoreCatalog();
        catalog.AddStore(1, []);
        var executor = new StoreSimulationExecutor(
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
            startingRandomSeed: checked((uint)fixture.RngSeed),
            gameMode: fixture.GameMode);

        var result = ReplayFixtureExecutor.Execute(
            fixture,
            executor,
            new AuthoritativeCommandServer(executor));
        var secondary = Assert.Single(result.FinalSnapshot.Players, player => player.EntityId == 8);
        var monster = Assert.Single(result.FinalSnapshot.Monsters);

        Assert.Equal(97, secondary.Life);
        Assert.Equal(PlayerCombatMode.Stand, secondary.CombatMode);
        Assert.Equal(1788971303U, monster.MonsterAiSeed);
        Assert.Equal(
            fixture.Checkpoints.Select(checkpoint => checkpoint.StateSha256),
            result.Checkpoints.Select(checkpoint => checkpoint.ActualStateSha256));
    }

    [Fact]
    public void GameplaySkeletonMeleeAttackDelayMatchesNativeLifecycle()
    {
        var path = Path.Combine(
            AppContext.BaseDirectory,
            "Fixtures",
            "gameplay-skeleton-melee-attack-delay.json");
        var fixture = ReplayFixtureLoader.Load(File.ReadAllText(path));
        var initial = fixture.InitialState;
        var target = new AuthoritativeCombatTarget(
            initial.CombatTargetEntityId,
            initial.CombatTargetPositionX,
            initial.CombatTargetPositionY,
            initial.CombatTargetHitPoints,
            maxHitPoints: initial.CombatTargetMaxHitPoints,
            attackDamage: initial.CombatTargetAttackDamage,
            levelId: initial.CombatTargetLevelId,
            monsterId: initial.CombatTargetMonsterId,
            aggroRange: initial.CombatTargetAggroRange,
            nativeAi: initial.CombatTargetNativeAi,
            intelligence: initial.CombatTargetIntelligence,
            skeletonMeleeDelayTicks: initial.CombatTargetSkeletonMeleeDelayTicks);
        var catalog = new StoreCatalog();
        catalog.AddStore(1, []);
        var executor = new StoreSimulationExecutor(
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
            startingMonsterTypes: LoadReplayMonsterTypes(fixture, "skeleton-melee"),
            startingRandomSeed: checked((uint)fixture.RngSeed),
            gameMode: fixture.GameMode);

        var result = ReplayFixtureExecutor.Execute(
            fixture,
            executor,
            new AuthoritativeCommandServer(executor));
        var monster = Assert.Single(result.FinalSnapshot.Monsters);

        Assert.Equal(CommandStatus.Accepted, Assert.Single(result.Results).Status);
        Assert.Equal(100, Assert.Single(result.FinalSnapshot.Players).Life);
        Assert.Equal(0, monster.SkeletonMeleeDelayTicks);
        Assert.Equal((1, 0), (monster.PositionX, monster.PositionY));
        Assert.Equal(9U, result.FinalSnapshot.RandomState);
        Assert.Equal(12UL, result.FinalSnapshot.Tick);
        Assert.Equal(3, result.Checkpoints.Count);
        Assert.Equal(
            fixture.Checkpoints.Select(checkpoint => checkpoint.StateSha256),
            result.Checkpoints.Select(checkpoint => checkpoint.ActualStateSha256));
    }

    [Fact]
    public void GameplaySkeletonMeleeTargetsNearestMultiplayerParticipant()
    {
        var fixture = LoadReplayFixture("gameplay-skeleton-melee-multiplayer-target.json");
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
            nativeAi: initial.CombatTargetNativeAi,
            intelligence: initial.CombatTargetIntelligence);
        var catalog = new StoreCatalog();
        catalog.AddStore(1, []);
        var executor = new StoreSimulationExecutor(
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
            startingMonsterTypes: LoadReplayMonsterTypes(fixture, "skeleton-melee"),
            startingRandomSeed: checked((uint)fixture.RngSeed),
            gameMode: fixture.GameMode);

        var result = ReplayFixtureExecutor.Execute(
            fixture,
            executor,
            new AuthoritativeCommandServer(executor));
        var monster = Assert.Single(result.FinalSnapshot.Monsters);
        var primary = Assert.Single(result.FinalSnapshot.Players, player => player.EntityId == 1);
        var secondary = Assert.Single(result.FinalSnapshot.Players, player => player.EntityId == 8);

        Assert.Equal(CommandStatus.Accepted, Assert.Single(result.Results).Status);
        Assert.Equal(100, primary.Life);
        Assert.Equal((8, 0), (primary.PositionX, primary.PositionY));
        Assert.Equal(97, secondary.Life);
        Assert.Equal((1, 0), (secondary.PositionX, secondary.PositionY));
        Assert.Equal((0, 0), (monster.PositionX, monster.PositionY));
        Assert.False(monster.Moving);
        Assert.Equal(9U, result.FinalSnapshot.RandomState);
        Assert.Equal(1UL, result.FinalSnapshot.Tick);
        Assert.Equal(
            fixture.Checkpoints.Select(checkpoint => checkpoint.StateSha256),
            result.Checkpoints.Select(checkpoint => checkpoint.ActualStateSha256));
    }

    [Fact]
    public void GameplaySkeletonMeleeAutonomousMultiplayerAttackMatchesNative()
    {
        var fixture = LoadReplayFixture("gameplay-skeleton-melee-autonomous-multiplayer.json");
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
            nativeAi: initial.CombatTargetNativeAi,
            intelligence: initial.CombatTargetIntelligence,
            monsterItemSeed: initial.CombatTargetMonsterItemSeed,
            monsterAiSeed: initial.CombatTargetMonsterAiSeed);
        var catalog = new StoreCatalog();
        catalog.AddStore(1, []);
        var executor = new StoreSimulationExecutor(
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
            startingMonsterTypes: LoadReplayMonsterTypes(fixture, "skeleton-melee"),
            startingRandomSeed: checked((uint)fixture.RngSeed),
            gameMode: fixture.GameMode);

        var result = ReplayFixtureExecutor.Execute(
            fixture,
            executor,
            new AuthoritativeCommandServer(executor));
        var monster = Assert.Single(result.FinalSnapshot.Monsters);
        var primary = Assert.Single(result.FinalSnapshot.Players, player => player.EntityId == 1);
        var secondary = Assert.Single(result.FinalSnapshot.Players, player => player.EntityId == 8);

        Assert.Equal(CommandStatus.Accepted, Assert.Single(result.Results).Status);
        Assert.Equal(100, primary.Life);
        Assert.Equal(97, secondary.Life);
        Assert.Equal((8, 0), (primary.PositionX, primary.PositionY));
        Assert.Equal((1, 0), (secondary.PositionX, secondary.PositionY));
        Assert.Equal((0, 0), (monster.PositionX, monster.PositionY));
        Assert.Equal(PlayerCombatMode.Stand, secondary.CombatMode);
        Assert.Equal(90781909U, monster.MonsterAiSeed);
        Assert.Equal(
            fixture.Checkpoints.Select(checkpoint => checkpoint.StateSha256),
            result.Checkpoints.Select(checkpoint => checkpoint.ActualStateSha256));
    }

    [Fact]
    public void GameplaySkeletonMeleeSpecialAttackAppliesEquipmentEffects()
    {
        var fixture = LoadReplayFixture("gameplay-skeleton-melee-equipment-effects.json");
        var initial = fixture.InitialState;
        var target = new AuthoritativeCombatTarget(
            initial.CombatTargetEntityId,
            initial.CombatTargetPositionX,
            initial.CombatTargetPositionY,
            initial.CombatTargetHitPoints,
            maxHitPoints: initial.CombatTargetMaxHitPoints,
            attackDamage: initial.CombatTargetAttackDamage,
            levelId: initial.CombatTargetLevelId,
            monsterId: initial.CombatTargetMonsterId,
            aggroRange: initial.CombatTargetAggroRange,
            nativeAi: initial.CombatTargetNativeAi,
            intelligence: initial.CombatTargetIntelligence);
        var catalog = new StoreCatalog();
        catalog.AddStore(1, []);
        var executor = new StoreSimulationExecutor(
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
            startingMonsterTypes: LoadReplayMonsterTypes(fixture, "skeleton-melee"),
            startingRandomSeed: checked((uint)fixture.RngSeed),
            gameMode: fixture.GameMode);

        var result = ReplayFixtureExecutor.Execute(
            fixture,
            executor,
            new AuthoritativeCommandServer(executor));
        var secondary = Assert.Single(result.FinalSnapshot.Players, player => player.EntityId == 8);
        var monster = Assert.Single(result.FinalSnapshot.Monsters);

        Assert.Equal(CommandStatus.Accepted, Assert.Single(result.Results).Status);
        Assert.Equal(95, secondary.Life);
        Assert.Equal(17, monster.HitPoints);
        Assert.Equal(
            fixture.Checkpoints.Select(checkpoint => checkpoint.StateSha256),
            result.Checkpoints.Select(checkpoint => checkpoint.ActualStateSha256));
    }

    [Fact]
    public void GameplaySkeletonMeleePrimaryAppliesReflectAndManaShield()
    {
        var fixture = LoadReplayFixture("gameplay-skeleton-melee-primary-shields.json");
        var initial = fixture.InitialState;
        var target = new AuthoritativeCombatTarget(
            initial.CombatTargetEntityId,
            initial.CombatTargetPositionX,
            initial.CombatTargetPositionY,
            initial.CombatTargetHitPoints,
            maxHitPoints: initial.CombatTargetMaxHitPoints,
            attackDamage: initial.CombatTargetAttackDamage,
            levelId: initial.CombatTargetLevelId,
            monsterId: initial.CombatTargetMonsterId,
            aggroRange: initial.CombatTargetAggroRange,
            nativeAi: initial.CombatTargetNativeAi,
            intelligence: initial.CombatTargetIntelligence);
        var catalog = new StoreCatalog();
        catalog.AddStore(1, []);
        var spells = AuthoritativeSpellCatalog.LoadTsv(
            "spells.tsv",
            File.ReadAllText(Path.Combine(FindRepositoryRoot(), "server", "content", "base", "spells.tsv")));
        var executor = new StoreSimulationExecutor(
            catalog,
            initial.Gold,
            initial.Experience,
            initial.Life,
            initial.Mana,
            startingLifeMaximum: initial.LifeMaximum,
            startingPositionX: initial.PositionX,
            startingPositionY: initial.PositionY,
            startingLevelId: initial.LevelId,
            startingEquipment: initial.Equipment
                .Select(item => item.ToEquippedStoreItem())
                .ToArray(),
            startingMemorizedSpells: initial.MemorizedSpells
                .Select(spell => new MemorizedSpellState(spell.SpellId, spell.Level))
                .ToArray(),
            startingManaMaximum: initial.ManaMaximum,
            startingManaShieldActive: initial.ManaShieldActive,
            startingReflectCharges: initial.ReflectCharges,
            startingSpells: spells,
            startingCombatTargets: [target],
            startingMonsterTypes: LoadReplayMonsterTypes(fixture, "skeleton-melee"),
            startingRandomSeed: checked((uint)fixture.RngSeed),
            gameMode: fixture.GameMode);

        var result = ReplayFixtureExecutor.Execute(
            fixture,
            executor,
            new AuthoritativeCommandServer(executor));
        var player = Assert.Single(result.FinalSnapshot.Players);
        var monster = Assert.Single(result.FinalSnapshot.Monsters);

        Assert.Equal(CommandStatus.Accepted, Assert.Single(result.Results).Status);
        Assert.Equal(100, player.Life);
        Assert.Equal(90, player.Mana);
        Assert.Equal(18, monster.HitPoints);
        Assert.Equal(204259294U, result.FinalSnapshot.RandomState);
        Assert.Equal(0U, player.ReflectCharges);
        Assert.Equal(
            fixture.Checkpoints.Select(checkpoint => checkpoint.StateSha256),
            result.Checkpoints.Select(checkpoint => checkpoint.ActualStateSha256));
    }

    [Fact]
    public void GameplaySkeletonKingTargetsNearestMultiplayerParticipant()
    {
        var fixture = LoadReplayFixture("gameplay-skeleton-king-multiplayer-target.json");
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
            skeletonKingDelayTicks: initial.CombatTargetSkeletonKingDelayTicks);
        var catalog = new StoreCatalog();
        catalog.AddStore(1, []);
        var executor = new StoreSimulationExecutor(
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
            startingRandomSeed: checked((uint)fixture.RngSeed),
            gameMode: fixture.GameMode);

        var result = ReplayFixtureExecutor.Execute(
            fixture,
            executor,
            new AuthoritativeCommandServer(executor));
        var monster = Assert.Single(result.FinalSnapshot.Monsters);
        var primary = Assert.Single(result.FinalSnapshot.Players, player => player.EntityId == 1);
        var secondary = Assert.Single(result.FinalSnapshot.Players, player => player.EntityId == 8);

        Assert.Equal(2, result.Results.Count);
        Assert.All(result.Results, command => Assert.Equal(CommandStatus.Accepted, command.Status));
        Assert.Equal((6, 0), (primary.PositionX, primary.PositionY));
        Assert.Equal((3, 1), (secondary.PositionX, secondary.PositionY));
        Assert.Equal((0, 0), (monster.PositionX, monster.PositionY));
        Assert.False(monster.Moving);
        Assert.Equal(9, monster.SkeletonKingDelayTicks);
        Assert.Equal(
            fixture.Checkpoints.Select(checkpoint => checkpoint.StateSha256),
            result.Checkpoints.Select(checkpoint => checkpoint.ActualStateSha256));
    }

    [Fact]
    public void GameplaySkeletonKingAutonomousMultiplayerMeleeMatchesNativeCheckpoint()
    {
        var fixture = LoadReplayFixture("gameplay-skeleton-king-autonomous-multiplayer.json");
        var initial = fixture.InitialState;
        var secondary = Assert.IsType<ReplaySecondaryPlayer>(initial.SecondaryPlayer);
        var target = new AuthoritativeCombatTarget(
            initial.CombatTargetEntityId,
            initial.CombatTargetPositionX,
            initial.CombatTargetPositionY,
            initial.CombatTargetHitPoints,
            maxHitPoints: initial.CombatTargetMaxHitPoints,
            levelId: initial.CombatTargetLevelId,
            aggroRange: initial.CombatTargetAggroRange,
            attackDamage: initial.CombatTargetAttackDamage,
            toHit: initial.CombatTargetToHit,
            minDamage: initial.CombatTargetMinDamage,
            maxDamage: initial.CombatTargetMaxDamage,
            nativeAi: initial.CombatTargetNativeAi,
            intelligence: initial.CombatTargetIntelligence,
            skeletonKingDelayTicks: initial.CombatTargetSkeletonKingDelayTicks);
        var catalog = new StoreCatalog();
        catalog.AddStore(1, []);
        var executor = new StoreSimulationExecutor(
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
            startingRandomSeed: checked((uint)fixture.RngSeed),
            gameMode: fixture.GameMode);

        var result = ReplayFixtureExecutor.Execute(
            fixture,
            executor,
            new AuthoritativeCommandServer(executor));
        var primary = Assert.Single(result.FinalSnapshot.Players, player => player.EntityId == 1);
        var secondaryState = executor.GetPlayerState(secondary.Player);
        var monster = Assert.Single(result.FinalSnapshot.Monsters);

        Assert.Equal(CommandStatus.Accepted, Assert.Single(result.Results).Status);
        Assert.Equal(100, primary.Life);
        Assert.Equal(97, secondaryState.Life);
        Assert.False(monster.Moving);
        Assert.Equal(0, monster.SkeletonKingDelayTicks);
        Assert.Equal(
            fixture.Checkpoints.Select(checkpoint => checkpoint.StateSha256),
            result.Checkpoints.Select(checkpoint => checkpoint.ActualStateSha256));
    }

    [Fact]
    public void GameplaySnotspillUsesSkeletonAiAliasAgainstNativeCheckpoints()
    {
        var fixture = LoadReplayFixture("gameplay-snotspill-multiplayer-target.json");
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
            skeletonMeleeDelayTicks: initial.CombatTargetSkeletonMeleeDelayTicks);
        var catalog = new StoreCatalog();
        catalog.AddStore(1, []);
        var executor = new StoreSimulationExecutor(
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
            startingRandomSeed: checked((uint)fixture.RngSeed),
            gameMode: fixture.GameMode);

        var result = ReplayFixtureExecutor.Execute(
            fixture,
            executor,
            new AuthoritativeCommandServer(executor));
        var monster = Assert.Single(result.FinalSnapshot.Monsters);
        var primary = Assert.Single(result.FinalSnapshot.Players, player => player.EntityId == 1);
        var secondary = Assert.Single(result.FinalSnapshot.Players, player => player.EntityId == 8);

        Assert.Equal(2, result.Results.Count);
        Assert.All(result.Results, command => Assert.Equal(CommandStatus.Accepted, command.Status));
        Assert.Equal((6, 0), (primary.PositionX, primary.PositionY));
        Assert.Equal((2, 0), (secondary.PositionX, secondary.PositionY));
        Assert.Equal((0, 0), (monster.PositionX, monster.PositionY));
        Assert.False(monster.Moving);
        Assert.Equal(14, monster.SkeletonMeleeDelayTicks);
        Assert.Equal(
            fixture.Checkpoints.Select(checkpoint => checkpoint.StateSha256),
            result.Checkpoints.Select(checkpoint => checkpoint.ActualStateSha256));
    }

    [Fact]
    public void GameplaySnotspillAutonomousMultiplayerMatchesNative()
    {
        var fixture = LoadReplayFixture("gameplay-snotspill-autonomous-multiplayer.json");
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
            monsterItemSeed: initial.CombatTargetMonsterItemSeed,
            monsterAiSeed: initial.CombatTargetMonsterAiSeed,
            skeletonMeleeDelayTicks: initial.CombatTargetSkeletonMeleeDelayTicks);
        var catalog = new StoreCatalog();
        catalog.AddStore(1, []);
        var executor = new StoreSimulationExecutor(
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
            startingMonsterTypes: LoadReplayMonsterTypes(fixture, "skeleton-melee"),
            startingRandomSeed: checked((uint)fixture.RngSeed),
            gameMode: fixture.GameMode);

        var result = ReplayFixtureExecutor.Execute(
            fixture,
            executor,
            new AuthoritativeCommandServer(executor));
        var monster = Assert.Single(result.FinalSnapshot.Monsters);
        var primary = Assert.Single(result.FinalSnapshot.Players, player => player.EntityId == 1);
        var secondary = Assert.Single(result.FinalSnapshot.Players, player => player.EntityId == 8);

        Assert.Equal(2, result.Results.Count);
        Assert.All(result.Results, command => Assert.Equal(CommandStatus.Accepted, command.Status));
        Assert.Equal(100, primary.Life);
        Assert.Equal(100, secondary.Life);
        Assert.False(monster.Moving);
        Assert.Equal(14, monster.SkeletonMeleeDelayTicks);
        Assert.Equal(33838566U, monster.MonsterAiSeed);
        Assert.Equal(4261128730U, result.FinalSnapshot.RandomState);
        Assert.Equal(
            fixture.Checkpoints.Select(checkpoint => checkpoint.StateSha256),
            result.Checkpoints.Select(checkpoint => checkpoint.ActualStateSha256));
    }

    [Fact]
    public void GameplayWarlordUsesSkeletonAiAliasAgainstNativeCheckpoints()
    {
        var fixture = LoadReplayFixture("gameplay-warlord-multiplayer-target.json");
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
            skeletonMeleeDelayTicks: initial.CombatTargetSkeletonMeleeDelayTicks);
        var catalog = new StoreCatalog();
        catalog.AddStore(1, []);
        var executor = new StoreSimulationExecutor(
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
            startingRandomSeed: checked((uint)fixture.RngSeed),
            gameMode: fixture.GameMode);

        var result = ReplayFixtureExecutor.Execute(
            fixture,
            executor,
            new AuthoritativeCommandServer(executor));
        var monster = Assert.Single(result.FinalSnapshot.Monsters);
        var primary = Assert.Single(result.FinalSnapshot.Players, player => player.EntityId == 1);
        var secondary = Assert.Single(result.FinalSnapshot.Players, player => player.EntityId == 8);

        Assert.Equal(2, result.Results.Count);
        Assert.All(result.Results, command => Assert.Equal(CommandStatus.Accepted, command.Status));
        Assert.Equal((6, 0), (primary.PositionX, primary.PositionY));
        Assert.Equal((2, 0), (secondary.PositionX, secondary.PositionY));
        Assert.Equal((0, 0), (monster.PositionX, monster.PositionY));
        Assert.False(monster.Moving);
        Assert.Equal(14, monster.SkeletonMeleeDelayTicks);
        Assert.Equal(
            fixture.Checkpoints.Select(checkpoint => checkpoint.StateSha256),
            result.Checkpoints.Select(checkpoint => checkpoint.ActualStateSha256));
    }

    [Fact]
    public void GameplayWarlordAutonomousMultiplayerMatchesNative()
    {
        var fixture = LoadReplayFixture("gameplay-warlord-autonomous-multiplayer.json");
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
            monsterItemSeed: initial.CombatTargetMonsterItemSeed,
            monsterAiSeed: initial.CombatTargetMonsterAiSeed,
            skeletonMeleeDelayTicks: initial.CombatTargetSkeletonMeleeDelayTicks);
        var catalog = new StoreCatalog();
        catalog.AddStore(1, []);
        var executor = new StoreSimulationExecutor(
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
            startingMonsterTypes: LoadReplayMonsterTypes(fixture, "skeleton-melee"),
            startingRandomSeed: checked((uint)fixture.RngSeed),
            gameMode: fixture.GameMode);

        var result = ReplayFixtureExecutor.Execute(
            fixture,
            executor,
            new AuthoritativeCommandServer(executor));
        var monster = Assert.Single(result.FinalSnapshot.Monsters);
        var primary = Assert.Single(result.FinalSnapshot.Players, player => player.EntityId == 1);
        var secondary = Assert.Single(result.FinalSnapshot.Players, player => player.EntityId == 8);

        Assert.Equal(2, result.Results.Count);
        Assert.All(result.Results, command => Assert.Equal(CommandStatus.Accepted, command.Status));
        Assert.Equal(100, primary.Life);
        Assert.Equal(100, secondary.Life);
        Assert.False(monster.Moving);
        Assert.Equal(14, monster.SkeletonMeleeDelayTicks);
        Assert.Equal(33838566U, monster.MonsterAiSeed);
        Assert.Equal(4261128730U, result.FinalSnapshot.RandomState);
        Assert.Equal(
            fixture.Checkpoints.Select(checkpoint => checkpoint.StateSha256),
            result.Checkpoints.Select(checkpoint => checkpoint.ActualStateSha256));
    }

    [Fact]
    public void GameplayRhinoChargeMatchesNativeLifecycle()
    {
        var path = Path.Combine(
            AppContext.BaseDirectory,
            "Fixtures",
            "gameplay-rhino-charge.json");
        var fixture = ReplayFixtureLoader.Load(File.ReadAllText(path));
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
            monsterLevel: initial.CombatTargetMonsterLevel,
            minDamage: initial.CombatTargetMinDamage,
            maxDamage: initial.CombatTargetMaxDamage,
            toHit: initial.CombatTargetToHit,
            toHitSpecial: initial.CombatTargetToHitSpecial,
            nativeAi: initial.CombatTargetNativeAi,
            intelligence: initial.CombatTargetIntelligence);
        var catalog = new StoreCatalog();
        catalog.AddStore(1, []);
        var executor = new StoreSimulationExecutor(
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
            startingMonsterTypes: LoadReplayMonsterTypes(fixture, "rhino-charge"),
            startingRandomSeed: checked((uint)fixture.RngSeed),
            gameMode: fixture.GameMode);

        var result = ReplayFixtureExecutor.Execute(
            fixture,
            executor,
            new AuthoritativeCommandServer(executor));
        var monster = Assert.Single(result.FinalSnapshot.Monsters);
        var player = Assert.Single(result.FinalSnapshot.Players);

        Assert.Equal(CommandStatus.Accepted, Assert.Single(result.Results).Status);
        Assert.Equal(97, player.Life);
        Assert.Equal((6, 0), (player.PositionX, player.PositionY));
        Assert.Equal((4, 0), (monster.PositionX, monster.PositionY));
        Assert.False(monster.Moving);
        Assert.Equal(9U, result.FinalSnapshot.RandomState);
        Assert.Equal(1UL, result.FinalSnapshot.Tick);
        Assert.Single(result.Checkpoints);
        Assert.Equal(
            fixture.Checkpoints.Select(checkpoint => checkpoint.StateSha256),
            result.Checkpoints.Select(checkpoint => checkpoint.ActualStateSha256));
    }

    [Fact]
    public void GameplayRhinoChargeNativeStreamUsesQ6SpecialDamageRange()
    {
        var fixture = LoadReplayFixture("gameplay-rhino-charge-native-q6-range.json");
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
            monsterLevel: initial.CombatTargetMonsterLevel,
            minDamage: initial.CombatTargetMinDamage,
            maxDamage: initial.CombatTargetMaxDamage,
            toHit: initial.CombatTargetToHit,
            toHitSpecial: initial.CombatTargetToHitSpecial,
            nativeAi: initial.CombatTargetNativeAi,
            intelligence: initial.CombatTargetIntelligence,
            monsterItemSeed: initial.CombatTargetMonsterItemSeed,
            monsterAiSeed: initial.CombatTargetMonsterAiSeed);
        var catalog = new StoreCatalog();
        catalog.AddStore(1, []);
        var executor = new StoreSimulationExecutor(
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
            startingMonsterTypes: LoadReplayMonsterTypes(fixture, "rhino-charge"),
            startingRandomSeed: checked((uint)fixture.RngSeed),
            gameMode: fixture.GameMode);

        var result = ReplayFixtureExecutor.Execute(
            fixture,
            executor,
            new AuthoritativeCommandServer(executor));
        Assert.Equal(CommandStatus.Accepted, Assert.Single(result.Results).Status);
        Assert.Equal(fixture.Checkpoints.Select(checkpoint => checkpoint.StateSha256), result.Checkpoints.Select(checkpoint => checkpoint.ActualStateSha256));
    }

    [Fact]
    public void GameplayRhinoChargeAppliesIncomingGetHitEquipment()
    {
        var fixture = LoadReplayFixture("gameplay-rhino-charge-get-hit.json");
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
            monsterLevel: initial.CombatTargetMonsterLevel,
            minDamage: initial.CombatTargetMinDamage,
            maxDamage: initial.CombatTargetMaxDamage,
            toHit: initial.CombatTargetToHit,
            toHitSpecial: initial.CombatTargetToHitSpecial,
            nativeAi: initial.CombatTargetNativeAi,
            intelligence: initial.CombatTargetIntelligence);
        var catalog = new StoreCatalog();
        catalog.AddStore(1, []);
        var executor = new StoreSimulationExecutor(
            catalog,
            initial.Gold,
            initial.Experience,
            initial.Life,
            initial.Mana,
            startingLifeMaximum: initial.LifeMaximum,
            startingPositionX: initial.PositionX,
            startingPositionY: initial.PositionY,
            startingLevelId: initial.LevelId,
            startingEquipment: initial.Equipment
                .Select(item => item.ToEquippedStoreItem())
                .ToArray(),
            startingCombatTargets: [target],
            startingMonsterTypes: LoadReplayMonsterTypes(fixture, "rhino-charge"),
            startingRandomSeed: checked((uint)fixture.RngSeed),
            gameMode: fixture.GameMode);

        var result = ReplayFixtureExecutor.Execute(
            fixture,
            executor,
            new AuthoritativeCommandServer(executor));
        var player = Assert.Single(result.FinalSnapshot.Players);
        var monster = Assert.Single(result.FinalSnapshot.Monsters);

        Assert.Equal(CommandStatus.Accepted, Assert.Single(result.Results).Status);
        Assert.Equal(95, player.Life);
        Assert.Equal((6, 0), (player.PositionX, player.PositionY));
        Assert.Equal((4, 0), (monster.PositionX, monster.PositionY));
        Assert.Equal(
            fixture.Checkpoints.Select(checkpoint => checkpoint.StateSha256),
            result.Checkpoints.Select(checkpoint => checkpoint.ActualStateSha256));
    }

    [Fact]
    public void GameplayRhinoChargeDoesNotApplyGenericThornsRetaliation()
    {
        var fixture = LoadReplayFixture("gameplay-rhino-charge-thorns-boundary.json");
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
            monsterLevel: initial.CombatTargetMonsterLevel,
            minDamage: initial.CombatTargetMinDamage,
            maxDamage: initial.CombatTargetMaxDamage,
            toHit: initial.CombatTargetToHit,
            toHitSpecial: initial.CombatTargetToHitSpecial,
            nativeAi: initial.CombatTargetNativeAi,
            intelligence: initial.CombatTargetIntelligence);
        var catalog = new StoreCatalog();
        catalog.AddStore(1, []);
        var executor = new StoreSimulationExecutor(
            catalog,
            initial.Gold,
            initial.Experience,
            initial.Life,
            initial.Mana,
            startingLifeMaximum: initial.LifeMaximum,
            startingPositionX: initial.PositionX,
            startingPositionY: initial.PositionY,
            startingLevelId: initial.LevelId,
            startingEquipment: initial.Equipment
                .Select(item => item.ToEquippedStoreItem())
                .ToArray(),
            startingCombatTargets: [target],
            startingMonsterTypes: LoadReplayMonsterTypes(fixture, "rhino-charge"),
            startingRandomSeed: checked((uint)fixture.RngSeed),
            gameMode: fixture.GameMode);

        var result = ReplayFixtureExecutor.Execute(
            fixture,
            executor,
            new AuthoritativeCommandServer(executor));
        var player = Assert.Single(result.FinalSnapshot.Players);
        var monster = Assert.Single(result.FinalSnapshot.Monsters);

        Assert.Equal(CommandStatus.Accepted, Assert.Single(result.Results).Status);
        Assert.Equal(97, player.Life);
        Assert.Equal(20, monster.HitPoints);
        Assert.Equal(9U, result.FinalSnapshot.RandomState);
        Assert.Equal(
            fixture.Checkpoints.Select(checkpoint => checkpoint.StateSha256),
            result.Checkpoints.Select(checkpoint => checkpoint.ActualStateSha256));
    }

    [Fact]
    public void GameplayRhinoChargeTargetsNearestMultiplayerParticipant()
    {
        var fixture = LoadReplayFixture("gameplay-rhino-multiplayer-target.json");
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
            monsterLevel: initial.CombatTargetMonsterLevel,
            minDamage: initial.CombatTargetMinDamage,
            maxDamage: initial.CombatTargetMaxDamage,
            toHit: initial.CombatTargetToHit,
            toHitSpecial: initial.CombatTargetToHitSpecial,
            nativeAi: initial.CombatTargetNativeAi,
            intelligence: initial.CombatTargetIntelligence);
        var catalog = new StoreCatalog();
        catalog.AddStore(1, []);
        var executor = new StoreSimulationExecutor(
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
            startingMonsterTypes: LoadReplayMonsterTypes(fixture, "rhino-charge"),
            startingRandomSeed: checked((uint)fixture.RngSeed),
            gameMode: fixture.GameMode);

        var result = ReplayFixtureExecutor.Execute(
            fixture,
            executor,
            new AuthoritativeCommandServer(executor));
        var monster = Assert.Single(result.FinalSnapshot.Monsters);
        var primary = Assert.Single(result.FinalSnapshot.Players, player => player.EntityId == 1);
        var secondary = Assert.Single(result.FinalSnapshot.Players, player => player.EntityId == 8);

        Assert.Equal(CommandStatus.Accepted, Assert.Single(result.Results).Status);
        Assert.Equal(100, primary.Life);
        Assert.Equal((8, 0), (primary.PositionX, primary.PositionY));
        Assert.Equal(97, secondary.Life);
        Assert.Equal((6, 0), (secondary.PositionX, secondary.PositionY));
        Assert.Equal((4, 0), (monster.PositionX, monster.PositionY));
        Assert.False(monster.Moving);
        Assert.Equal(9U, result.FinalSnapshot.RandomState);
        Assert.Equal(1UL, result.FinalSnapshot.Tick);
        Assert.Equal(
            fixture.Checkpoints.Select(checkpoint => checkpoint.StateSha256),
            result.Checkpoints.Select(checkpoint => checkpoint.ActualStateSha256));
    }

    [Fact]
    public void GameplayRhinoAutonomousMultiplayerChargeMatchesNative()
    {
        var fixture = LoadReplayFixture("gameplay-rhino-autonomous-multiplayer.json");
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
            monsterLevel: initial.CombatTargetMonsterLevel,
            minDamage: initial.CombatTargetMinDamage,
            maxDamage: initial.CombatTargetMaxDamage,
            toHit: initial.CombatTargetToHit,
            toHitSpecial: initial.CombatTargetToHitSpecial,
            nativeAi: initial.CombatTargetNativeAi,
            intelligence: initial.CombatTargetIntelligence,
            monsterItemSeed: initial.CombatTargetMonsterItemSeed,
            monsterAiSeed: initial.CombatTargetMonsterAiSeed);
        var catalog = new StoreCatalog();
        catalog.AddStore(1, []);
        var executor = new StoreSimulationExecutor(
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
            startingMonsterTypes: LoadReplayMonsterTypes(fixture, "rhino-charge"),
            startingRandomSeed: checked((uint)fixture.RngSeed),
            gameMode: fixture.GameMode);

        var result = ReplayFixtureExecutor.Execute(
            fixture,
            executor,
            new AuthoritativeCommandServer(executor));
        var monster = Assert.Single(result.FinalSnapshot.Monsters);
        var primary = Assert.Single(result.FinalSnapshot.Players, player => player.EntityId == 1);
        var secondary = Assert.Single(result.FinalSnapshot.Players, player => player.EntityId == 8);

        Assert.Equal(CommandStatus.Accepted, Assert.Single(result.Results).Status);
        Assert.Equal(100, primary.Life);
        Assert.Equal(97, secondary.Life);
        Assert.Equal((8, 0), (primary.PositionX, primary.PositionY));
        Assert.Equal((6, 0), (secondary.PositionX, secondary.PositionY));
        Assert.Equal((4, 0), (monster.PositionX, monster.PositionY));
        Assert.False(monster.Moving);
        Assert.Equal(1788971303U, monster.MonsterAiSeed);
        Assert.Equal(
            fixture.Checkpoints.Select(checkpoint => checkpoint.StateSha256),
            result.Checkpoints.Select(checkpoint => checkpoint.ActualStateSha256));
    }

    [Fact]
    public void GameplaySnakeDistantDelayMatchesNativeLifecycle()
    {
        var fixture = LoadReplayFixture("gameplay-snake-distant-delay.json");
        var executor = CreateSnakeReplayExecutor(fixture);

        var result = ReplayFixtureExecutor.Execute(
            fixture,
            executor,
            new AuthoritativeCommandServer(executor));
        var monster = Assert.Single(result.FinalSnapshot.Monsters);

        Assert.Equal(CommandStatus.Accepted, Assert.Single(result.Results).Status);
        Assert.False(monster.Moving);
        Assert.Equal((1, 0), (monster.PositionX, monster.PositionY));
        Assert.Equal(15, monster.SnakeDelayTicks);
        Assert.Equal(9U, result.FinalSnapshot.RandomState);
        Assert.Equal(
            fixture.Checkpoints.Select(checkpoint => checkpoint.StateSha256),
            result.Checkpoints.Select(checkpoint => checkpoint.ActualStateSha256));
    }

    [Fact]
    public void GameplaySnakeAdjacentDelayMatchesNativeLifecycle()
    {
        var fixture = LoadReplayFixture("gameplay-snake-adjacent-delay.json");
        var executor = CreateSnakeReplayExecutor(fixture);

        var result = ReplayFixtureExecutor.Execute(
            fixture,
            executor,
            new AuthoritativeCommandServer(executor));
        var monster = Assert.Single(result.FinalSnapshot.Monsters);

        Assert.Equal(CommandStatus.Accepted, Assert.Single(result.Results).Status);
        Assert.False(monster.Moving);
        Assert.Equal((1, 0), (monster.PositionX, monster.PositionY));
        Assert.Equal(10, monster.SnakeDelayTicks);
        Assert.Equal(9U, result.FinalSnapshot.RandomState);
        Assert.Equal(
            fixture.Checkpoints.Select(checkpoint => checkpoint.StateSha256),
            result.Checkpoints.Select(checkpoint => checkpoint.ActualStateSha256));
    }

    [Fact]
    public void GameplaySnakeChargeLifecycleMatchesNative()
    {
        var fixture = LoadReplayFixture("gameplay-snake-charge-lifecycle.json");
        var executor = CreateSnakeChargeReplayExecutor(fixture);

        var result = ReplayFixtureExecutor.Execute(
            fixture,
            executor,
            new AuthoritativeCommandServer(executor));
        var monster = Assert.Single(result.FinalSnapshot.Monsters);
        var player = Assert.Single(result.FinalSnapshot.Players);
        var projectile = Assert.Single(result.FinalSnapshot.Projectiles);

        Assert.Equal(CommandStatus.Accepted, Assert.Single(result.Results).Status);
        Assert.Equal(6144, player.Life);
        Assert.Equal(PlayerCombatMode.GotHit, player.CombatMode);
        Assert.Equal(10UL, player.CombatModeEndTick);
        Assert.Equal((3, 0), (player.PositionX, player.PositionY));
        Assert.Equal((3, 0), (monster.PositionX, monster.PositionY));
        Assert.Equal(54, projectile.Behavior);
        Assert.Equal((int)AuthoritativeProjectilePhase.Impact, projectile.Phase);
        Assert.Equal(2U, projectile.RemainingTicks);
        Assert.Equal(4261773604U, result.FinalSnapshot.RandomState);
        Assert.Equal(
            fixture.Checkpoints.Select(checkpoint => checkpoint.StateSha256),
            result.Checkpoints.Select(checkpoint => checkpoint.ActualStateSha256));
    }

    [Fact]
    public void GameplaySnakeChargeTargetsNearestMultiplayerParticipant()
    {
        var fixture = LoadReplayFixture("gameplay-snake-multiplayer-target.json");
        var executor = CreateSnakeChargeReplayExecutor(fixture);

        var result = ReplayFixtureExecutor.Execute(
            fixture,
            executor,
            new AuthoritativeCommandServer(executor));
        var monster = Assert.Single(result.FinalSnapshot.Monsters);
        var primary = Assert.Single(result.FinalSnapshot.Players, player => player.EntityId == 1);
        var secondary = Assert.Single(result.FinalSnapshot.Players, player => player.EntityId == 8);

        Assert.Equal(CommandStatus.Accepted, Assert.Single(result.Results).Status);
        Assert.Equal(6400, primary.Life);
        Assert.Equal((8, 0), (primary.PositionX, primary.PositionY));
        Assert.Equal(6400, secondary.Life);
        Assert.Equal((2, 0), (secondary.PositionX, secondary.PositionY));
        Assert.Equal((2, 0), (monster.PositionX, monster.PositionY));
        Assert.Empty(result.FinalSnapshot.Projectiles);
        Assert.Equal(2042977527U, result.FinalSnapshot.RandomState);
        Assert.Equal(4UL, result.FinalSnapshot.Tick);
        Assert.Equal(
            fixture.Checkpoints.Select(checkpoint => checkpoint.StateSha256),
            result.Checkpoints.Select(checkpoint => checkpoint.ActualStateSha256));
    }

    [Fact]
    public void GameplaySnakeAutonomousMultiplayerChargeMatchesNative()
    {
        var fixture = LoadReplayFixture("gameplay-snake-autonomous-multiplayer.json");
        var executor = CreateSnakeChargeReplayExecutor(fixture);

        var result = ReplayFixtureExecutor.Execute(
            fixture,
            executor,
            new AuthoritativeCommandServer(executor));
        var monster = Assert.Single(result.FinalSnapshot.Monsters);
        var primary = Assert.Single(result.FinalSnapshot.Players, player => player.EntityId == 1);
        var secondary = Assert.Single(result.FinalSnapshot.Players, player => player.EntityId == 8);

        Assert.Equal(CommandStatus.Accepted, Assert.Single(result.Results).Status);
        Assert.Equal(6400, primary.Life);
        Assert.Equal((8, 0), (primary.PositionX, primary.PositionY));
        Assert.Equal(6400, secondary.Life);
        Assert.Equal((2, 0), (secondary.PositionX, secondary.PositionY));
        Assert.Equal((2, 0), (monster.PositionX, monster.PositionY));
        Assert.Empty(result.FinalSnapshot.Projectiles);
        Assert.Equal(1599376446U, monster.MonsterAiSeed);
        Assert.Equal(
            fixture.Checkpoints.Select(checkpoint => checkpoint.StateSha256),
            result.Checkpoints.Select(checkpoint => checkpoint.ActualStateSha256));
    }

    [Fact]
    public void GameplaySneakConcealmentMatchesNativeLifecycle()
    {
        var fixture = LoadReplayFixture("gameplay-sneak-conceal.json");
        var executor = CreateStealthReplayExecutor(fixture, "sneak");
        var result = ReplayFixtureExecutor.Execute(
            fixture,
            executor,
            new AuthoritativeCommandServer(executor));
        var monster = Assert.Single(result.FinalSnapshot.Monsters);

        Assert.Equal(CommandStatus.Accepted, Assert.Single(result.Results).Status);
        Assert.True(monster.SneakHidden);
        Assert.Equal((4, 10), (monster.PositionX, monster.PositionY));
        Assert.Equal(
            fixture.Checkpoints.Select(checkpoint => checkpoint.StateSha256),
            result.Checkpoints.Select(checkpoint => checkpoint.ActualStateSha256));
    }

    [Fact]
    public void GameplaySneakRevealMatchesNativeLifecycle()
    {
        var fixture = LoadReplayFixture("gameplay-sneak-reveal.json");
        var executor = CreateStealthReplayExecutor(fixture, "sneak");
        var result = ReplayFixtureExecutor.Execute(
            fixture,
            executor,
            new AuthoritativeCommandServer(executor));
        var monster = Assert.Single(result.FinalSnapshot.Monsters);

        Assert.Equal(CommandStatus.Accepted, Assert.Single(result.Results).Status);
        Assert.False(monster.SneakHidden);
        Assert.Equal((4, 10), (monster.PositionX, monster.PositionY));
        Assert.Equal(
            fixture.Checkpoints.Select(checkpoint => checkpoint.StateSha256),
            result.Checkpoints.Select(checkpoint => checkpoint.ActualStateSha256));
    }

    [Fact]
    public void GameplaySneakMultiplayerTargetSelectionMatchesNative()
    {
        var fixture = LoadReplayFixture("gameplay-sneak-multiplayer-target.json");
        var executor = CreateStealthReplayExecutor(fixture, "sneak");
        var result = ReplayFixtureExecutor.Execute(
            fixture,
            executor,
            new AuthoritativeCommandServer(executor));
        var monster = Assert.Single(result.FinalSnapshot.Monsters);
        var primary = Assert.Single(result.FinalSnapshot.Players, player => player.EntityId == 1);
        var secondary = Assert.Single(result.FinalSnapshot.Players, player => player.EntityId == 8);

        Assert.Equal(CommandStatus.Accepted, Assert.Single(result.Results).Status);
        Assert.False(monster.SneakHidden);
        Assert.Equal((0, 10), (monster.PositionX, monster.PositionY));
        Assert.Equal((10, 10), (primary.PositionX, primary.PositionY));
        Assert.Equal((4, 10), (secondary.PositionX, secondary.PositionY));
        Assert.Equal(
            fixture.Checkpoints.Select(checkpoint => checkpoint.StateSha256),
            result.Checkpoints.Select(checkpoint => checkpoint.ActualStateSha256));
    }

    [Fact]
    public void GameplaySneakAutonomousMultiplayerMatchesNative()
    {
        var fixture = LoadReplayFixture("gameplay-sneak-autonomous-multiplayer.json");
        var executor = CreateStealthReplayExecutor(fixture, "sneak", useSeededState: true);
        var result = ReplayFixtureExecutor.Execute(
            fixture,
            executor,
            new AuthoritativeCommandServer(executor));
        var monster = Assert.Single(result.FinalSnapshot.Monsters);
        var primary = Assert.Single(result.FinalSnapshot.Players, player => player.EntityId == 1);
        var secondary = Assert.Single(result.FinalSnapshot.Players, player => player.EntityId == 8);

        Assert.Equal(CommandStatus.Accepted, Assert.Single(result.Results).Status);
        Assert.True(monster.SneakHidden);
        Assert.Equal(100, primary.Life);
        Assert.Equal(100, secondary.Life);
        Assert.Equal(22695478U, monster.MonsterAiSeed);
        Assert.Equal(2156045615U, result.FinalSnapshot.RandomState);
        Assert.Equal(
            fixture.Checkpoints.Select(checkpoint => checkpoint.StateSha256),
            result.Checkpoints.Select(checkpoint => checkpoint.ActualStateSha256));
    }

    [Fact]
    public void GameplayBatRetreatMatchesNativeLifecycle()
    {
        var fixture = LoadReplayFixture("gameplay-bat-retreat.json");
        var executor = CreateStealthReplayExecutor(fixture, "bat-retreat");
        var result = ReplayFixtureExecutor.Execute(
            fixture,
            executor,
            new AuthoritativeCommandServer(executor));
        var monster = Assert.Single(result.FinalSnapshot.Monsters);

        Assert.Equal(2, result.Results.Count);
        Assert.All(result.Results, command => Assert.Equal(CommandStatus.Accepted, command.Status));
        Assert.Equal((9, 9), (monster.PositionX, monster.PositionY));
        Assert.Equal(0, monster.BatRetreatTicks);
        Assert.Equal(0, monster.BatRetreatDirection);
        Assert.Equal(
            fixture.Checkpoints.Select(checkpoint => checkpoint.StateSha256),
            result.Checkpoints.Select(checkpoint => checkpoint.ActualStateSha256));
    }

    [Fact]
    public void GameplayBatMultiplayerTargetSelectionMatchesNative()
    {
        var fixture = LoadReplayFixture("gameplay-bat-multiplayer-target.json");
        var executor = CreateStealthReplayExecutor(fixture, "bat-retreat");
        var result = ReplayFixtureExecutor.Execute(
            fixture,
            executor,
            new AuthoritativeCommandServer(executor));
        var monster = Assert.Single(result.FinalSnapshot.Monsters);
        var primary = Assert.Single(result.FinalSnapshot.Players, player => player.EntityId == 1);
        var secondary = Assert.Single(result.FinalSnapshot.Players, player => player.EntityId == 8);

        Assert.Equal(2, result.Results.Count);
        Assert.All(result.Results, command => Assert.Equal(CommandStatus.Accepted, command.Status));
        Assert.Equal((0, 10), (monster.PositionX, monster.PositionY));
        Assert.True(monster.Moving);
        Assert.Equal((1, 10), (monster.FuturePositionX, monster.FuturePositionY));
        Assert.Equal(7, monster.Direction);
        Assert.Equal(0, monster.BatRetreatTicks);
        Assert.Equal((10, 10), (primary.PositionX, primary.PositionY));
        Assert.Equal((4, 4), (secondary.PositionX, secondary.PositionY));
        Assert.Equal(
            fixture.Checkpoints.Select(checkpoint => checkpoint.StateSha256),
            result.Checkpoints.Select(checkpoint => checkpoint.ActualStateSha256));
    }

    [Fact]
    public void GameplayBatAutonomousMultiplayerMeleeMatchesNative()
    {
        var fixture = LoadReplayFixture("gameplay-bat-autonomous-multiplayer.json");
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
            toHit: initial.CombatTargetToHit,
            minDamage: initial.CombatTargetMinDamage,
            maxDamage: initial.CombatTargetMaxDamage,
            nativeAi: initial.CombatTargetNativeAi,
            intelligence: initial.CombatTargetIntelligence,
            monsterItemSeed: initial.CombatTargetMonsterItemSeed,
            monsterAiSeed: initial.CombatTargetMonsterAiSeed);
        var catalog = new StoreCatalog();
        catalog.AddStore(1, []);
        var executor = new StoreSimulationExecutor(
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
            startingMonsterTypes: LoadReplayMonsterTypes(fixture, "bat-retreat"),
            startingRandomSeed: checked((uint)fixture.RngSeed),
            startingCombatRules: CreateReplayCombatRules(fixture),
            gameMode: fixture.GameMode);

        var result = ReplayFixtureExecutor.Execute(
            fixture,
            executor,
            new AuthoritativeCommandServer(executor));
        var primary = Assert.Single(result.FinalSnapshot.Players, player => player.EntityId == 1);
        var secondary = Assert.Single(result.FinalSnapshot.Players, player => player.EntityId == 8);
        var monster = Assert.Single(result.FinalSnapshot.Monsters);

        Assert.Equal(CommandStatus.Accepted, Assert.Single(result.Results).Status);
        Assert.Equal(100, primary.Life);
        Assert.Equal(97, secondary.Life);
        Assert.Equal(PlayerCombatMode.Stand, secondary.CombatMode);
        Assert.Equal(1788971303U, monster.MonsterAiSeed);
        Assert.Equal(
            fixture.Checkpoints.Select(checkpoint => checkpoint.StateSha256),
            result.Checkpoints.Select(checkpoint => checkpoint.ActualStateSha256));
    }

}
