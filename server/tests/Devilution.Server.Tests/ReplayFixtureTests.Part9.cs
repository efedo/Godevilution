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
    public void GameplaySuccubusBloodStarMultiplayerTargetSelectionMatchesNativeLifecycle()
    {
        var path = Path.Combine(
            AppContext.BaseDirectory,
            "Fixtures",
            "gameplay-blood-star-multiplayer-target.json");
        var fixture = ReplayFixtureLoader.Load(File.ReadAllText(path));
        var initial = fixture.InitialState;
        var secondary = Assert.IsType<ReplaySecondaryPlayer>(initial.SecondaryPlayer);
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
        var missiles = LoadReplayMonsterMissiles(fixture, "blood-star");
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
            startingMonsterMissiles: missiles,
            startingRandomSeed: checked((uint)fixture.RngSeed),
            gameMode: DiabloGameMode.Multiplayer);

        var result = ReplayFixtureExecutor.Execute(
            fixture,
            executor,
            new AuthoritativeCommandServer(executor));
        var projectile = Assert.Single(result.FinalSnapshot.Projectiles);

        Assert.Equal(CommandStatus.Accepted, Assert.Single(result.Results).Status);
        Assert.Equal([1U, secondary.EntityId], result.FinalSnapshot.Players.Select(player => player.EntityId));
        Assert.Equal(100, Assert.Single(result.FinalSnapshot.Players, player => player.EntityId == 1).Life);
        Assert.Equal(100, executor.GetPlayerState(secondary.Player).Life);
        Assert.Equal(secondary.EntityId, projectile.TargetEntityId);
        Assert.Equal((int)AuthoritativeProjectileBehavior.BloodStar, projectile.Behavior);
        Assert.Equal(1UL, result.FinalSnapshot.Tick);
        Assert.Equal(
            fixture.Checkpoints.Select(checkpoint => checkpoint.StateSha256),
            result.Checkpoints.Select(checkpoint => checkpoint.ActualStateSha256));
    }

    [Fact]
    public void GameplayHorkDemonHorkSpawnMonkBlocksWithoutEquipment()
    {
        var path = Path.Combine(
            AppContext.BaseDirectory,
            "Fixtures",
            "gameplay-hork-spawn-primary-monk-block.json");
        var fixture = ReplayFixtureLoader.Load(File.ReadAllText(path));
        var executor = CreateHorkSpawnExecutor(fixture, enableSpawnPlanner: false);

        var result = ReplayFixtureExecutor.Execute(
            fixture,
            executor,
            new AuthoritativeCommandServer(executor));
        var player = Assert.Single(result.FinalSnapshot.Players);

        Assert.Equal(CommandStatus.Accepted, Assert.Single(result.Results).Status);
        Assert.Equal(6400, player.Life);
        Assert.Equal(PlayerCombatMode.Block, player.CombatMode);
        Assert.Equal(5UL, player.CombatModeEndTick);
        Assert.Empty(result.FinalSnapshot.Projectiles);
        Assert.Equal(1UL, result.FinalSnapshot.Tick);
        Assert.Equal(
            fixture.Checkpoints.Select(checkpoint => checkpoint.StateSha256),
            result.Checkpoints.Select(checkpoint => checkpoint.ActualStateSha256));
    }

    [Theory]
    [InlineData(
        "\"combat_target_ranged_retreat_minimum_distance\": 1",
        "\"combat_target_ranged_retreat_minimum_distance\": 65")]
    [InlineData(
        "\"combat_target_ranged_retreat_chance_base\": 1",
        "\"combat_target_ranged_retreat_chance_base\": 101")]
    [InlineData(
        "\"combat_target_ranged_retreat_chance_intelligence_scale\": 1",
        "\"combat_target_ranged_retreat_chance_intelligence_scale\": 101")]
    [InlineData(
        "\"combat_target_ranged_retreat_chance_base\": 1",
        "\"combat_target_ranged_retreat_chance_base\": 0")]
    public void InvalidCombatTargetRangedRetreatTuningIsRejected(
        string valid,
        string invalid)
    {
        var path = Path.Combine(
            AppContext.BaseDirectory,
            "Fixtures",
            "gameplay-monster-arrow-autonomous.json");
        var json = File.ReadAllText(path).Replace(valid, invalid, StringComparison.Ordinal);

        var exception = Assert.Throws<InvalidDataException>(
            () => ReplayFixtureLoader.Load(json));

        Assert.Equal(
            "Replay fixture contains invalid combat-target occupancy state.",
            exception.Message);
    }

    [Fact]
    public void RangedRetreatTuningRequiresACombatTarget()
    {
        const string json = """
            {
              "format_version": 1,
              "fixture_id": "gameplay/invalid-ranged-retreat-target",
              "protocol_schema_version": "0.1.0",
              "tick_rate_hz": 20,
              "rng_seed": 1,
              "initial_state": {
                "player": "A",
                "gold": 0,
                "experience": 0,
                "life": 1,
                "mana": 1,
                "combat_target_ranged_retreat_minimum_distance": 1,
                "combat_target_ranged_retreat_chance_base": 1,
                "combat_target_ranged_retreat_chance_intelligence_scale": 1
              },
              "commands": [{
                "client_sequence": 1,
                "target_tick": 0,
                "server_receipt_sequence": 1,
                "kind": "Move",
                "payload": { "direction_x": 0, "direction_y": 0 }
              }],
              "checkpoints": []
            }
            """;

        var exception = Assert.Throws<InvalidDataException>(
            () => ReplayFixtureLoader.Load(json));

        Assert.Equal(
            "Replay fixture contains invalid combat-target occupancy state.",
            exception.Message);
    }

    [Fact]
    public void GameplayLazarusSuccubusBloodStarMultiplayerTargetSelectionMatchesNativeLifecycle()
    {
        var path = Path.Combine(
            AppContext.BaseDirectory,
            "Fixtures",
            "gameplay-blood-star-lazarus-succubus-multiplayer-target.json");
        var fixture = ReplayFixtureLoader.Load(File.ReadAllText(path));
        var initial = fixture.InitialState;
        var secondary = Assert.IsType<ReplaySecondaryPlayer>(initial.SecondaryPlayer);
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
        var missiles = LoadReplayMonsterMissiles(fixture, "blood-star");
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
            startingMonsterMissiles: missiles,
            startingRandomSeed: checked((uint)fixture.RngSeed),
            gameMode: DiabloGameMode.Multiplayer);

        var result = ReplayFixtureExecutor.Execute(
            fixture,
            executor,
            new AuthoritativeCommandServer(executor));
        var projectile = Assert.Single(result.FinalSnapshot.Projectiles);

        Assert.Equal(CommandStatus.Accepted, Assert.Single(result.Results).Status);
        Assert.Equal([1U, secondary.EntityId], result.FinalSnapshot.Players.Select(player => player.EntityId));
        Assert.Equal(100, Assert.Single(result.FinalSnapshot.Players, player => player.EntityId == 1).Life);
        Assert.Equal(100, executor.GetPlayerState(secondary.Player).Life);
        Assert.Equal(secondary.EntityId, projectile.TargetEntityId);
        Assert.Equal((int)AuthoritativeProjectileBehavior.BloodStar, projectile.Behavior);
        Assert.Equal(1UL, result.FinalSnapshot.Tick);
        Assert.Equal(
            fixture.Checkpoints.Select(checkpoint => checkpoint.StateSha256),
            result.Checkpoints.Select(checkpoint => checkpoint.ActualStateSha256));
    }

    [Fact]
    public void GameplayFireBatFireboltMultiplayerTargetSelectionMatchesNativeLifecycle()
    {
        var path = Path.Combine(
            AppContext.BaseDirectory,
            "Fixtures",
            "gameplay-fire-bat-multiplayer-target.json");
        var fixture = ReplayFixtureLoader.Load(File.ReadAllText(path));
        var initial = fixture.InitialState;
        var secondary = Assert.IsType<ReplaySecondaryPlayer>(initial.SecondaryPlayer);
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
        var missiles = LoadReplayMonsterMissiles(fixture, "monster-firebolt");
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
            startingMonsterMissiles: missiles,
            startingRandomSeed: checked((uint)fixture.RngSeed),
            gameMode: DiabloGameMode.Multiplayer);

        var result = ReplayFixtureExecutor.Execute(
            fixture,
            executor,
            new AuthoritativeCommandServer(executor));
        var projectile = Assert.Single(result.FinalSnapshot.Projectiles);

        Assert.Equal(CommandStatus.Accepted, Assert.Single(result.Results).Status);
        Assert.Equal([1U, secondary.EntityId], result.FinalSnapshot.Players.Select(player => player.EntityId));
        Assert.Equal(100, Assert.Single(result.FinalSnapshot.Players, player => player.EntityId == 1).Life);
        Assert.Equal(100, executor.GetPlayerState(secondary.Player).Life);
        Assert.Equal(secondary.EntityId, projectile.TargetEntityId);
        Assert.Equal((int)AuthoritativeProjectileBehavior.Firebolt, projectile.Behavior);
        Assert.Equal(1U, projectile.SpellId);
        Assert.Equal((int)AuthoritativeDamageType.Fire, projectile.DamageType);
        Assert.Equal(1UL, result.FinalSnapshot.Tick);
        Assert.Equal(
            fixture.Checkpoints.Select(checkpoint => checkpoint.StateSha256),
            result.Checkpoints.Select(checkpoint => checkpoint.ActualStateSha256));
    }

    [Fact]
    public void GameplayFireBatFireboltAutonomousMultiplayerMatchesNativeLifecycle()
    {
        var fixture = LoadReplayFixture("gameplay-fire-bat-autonomous-multiplayer.json");
        var secondary = Assert.IsType<ReplaySecondaryPlayer>(fixture.InitialState.SecondaryPlayer);
        var executor = CreateMonsterMagicExecutor(fixture, "monster-firebolt");

        var result = ReplayFixtureExecutor.Execute(
            fixture,
            executor,
            new AuthoritativeCommandServer(executor));
        var primary = Assert.Single(result.FinalSnapshot.Players, player => player.EntityId == 1);
        var secondaryState = executor.GetPlayerState(secondary.Player);

        Assert.Equal(CommandStatus.Accepted, Assert.Single(result.Results).Status);
        Assert.Equal(100, primary.Life);
        Assert.Equal(0, secondaryState.Life);
        Assert.Equal(27UL, result.FinalSnapshot.Tick);
        Assert.Equal(
            fixture.Checkpoints.Select(checkpoint => checkpoint.StateSha256),
            result.Checkpoints.Select(checkpoint => checkpoint.ActualStateSha256));
    }

    [Fact]
    public void GameplayTorchantFireballMultiplayerTargetSelectionMatchesNativeLifecycle()
    {
        var path = Path.Combine(
            AppContext.BaseDirectory,
            "Fixtures",
            "gameplay-torchant-multiplayer-target.json");
        var fixture = ReplayFixtureLoader.Load(File.ReadAllText(path));
        var initial = fixture.InitialState;
        var secondary = Assert.IsType<ReplaySecondaryPlayer>(initial.SecondaryPlayer);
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
        var missiles = LoadReplayMonsterMissiles(fixture, "monster-fireball");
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
            startingMonsterMissiles: missiles,
            startingRandomSeed: checked((uint)fixture.RngSeed),
            gameMode: DiabloGameMode.Multiplayer);

        var result = ReplayFixtureExecutor.Execute(
            fixture,
            executor,
            new AuthoritativeCommandServer(executor));
        var projectile = Assert.Single(result.FinalSnapshot.Projectiles);

        Assert.Equal(CommandStatus.Accepted, Assert.Single(result.Results).Status);
        Assert.Equal([1U, secondary.EntityId], result.FinalSnapshot.Players.Select(player => player.EntityId));
        Assert.Equal(100, Assert.Single(result.FinalSnapshot.Players, player => player.EntityId == 1).Life);
        Assert.Equal(100, executor.GetPlayerState(secondary.Player).Life);
        Assert.Equal(secondary.EntityId, projectile.TargetEntityId);
        Assert.Equal((int)AuthoritativeProjectileBehavior.Fireball, projectile.Behavior);
        Assert.Equal(12U, projectile.SpellId);
        Assert.Equal((int)AuthoritativeDamageType.Fire, projectile.DamageType);
        Assert.Equal(1UL, result.FinalSnapshot.Tick);
        Assert.Equal(
            fixture.Checkpoints.Select(checkpoint => checkpoint.StateSha256),
            result.Checkpoints.Select(checkpoint => checkpoint.ActualStateSha256));
    }

    [Fact]
    public void GameplayTorchantFireballAutonomousMultiplayerMatchesNativeLifecycle()
    {
        var fixture = LoadReplayFixture("gameplay-torchant-autonomous-multiplayer.json");
        var secondary = Assert.IsType<ReplaySecondaryPlayer>(fixture.InitialState.SecondaryPlayer);
        var executor = CreateMonsterMagicExecutor(fixture, "monster-fireball");

        var result = ReplayFixtureExecutor.Execute(
            fixture,
            executor,
            new AuthoritativeCommandServer(executor));
        var primary = Assert.Single(result.FinalSnapshot.Players, player => player.EntityId == 1);
        var secondaryState = executor.GetPlayerState(secondary.Player);

        Assert.Equal(CommandStatus.Accepted, Assert.Single(result.Results).Status);
        Assert.Equal(100, primary.Life);
        Assert.Equal(0, secondaryState.Life);
        Assert.Equal(27UL, result.FinalSnapshot.Tick);
        Assert.Empty(result.FinalSnapshot.Projectiles);
        Assert.Equal(
            fixture.Checkpoints.Select(checkpoint => checkpoint.StateSha256),
            result.Checkpoints.Select(checkpoint => checkpoint.ActualStateSha256));
    }

    [Theory]
    [InlineData("gameplay-fire-bat-secondary-warrior-block-chance.json", "monster-firebolt", AuthoritativeProjectileBehavior.Firebolt, 1U)]
    [InlineData("gameplay-torchant-secondary-warrior-block-chance.json", "monster-fireball", AuthoritativeProjectileBehavior.Fireball, 12U)]
    public void GameplayMonsterRangedAliasesSecondaryWarriorBlockAtClassChance(
        string fixtureName,
        string missilePackDirectory,
        AuthoritativeProjectileBehavior expectedBehavior,
        uint expectedSpellId)
    {
        var fixture = LoadReplayFixture(fixtureName);
        var secondary = Assert.IsType<ReplaySecondaryPlayer>(fixture.InitialState.SecondaryPlayer);
        var executor = CreateMonsterMagicExecutor(fixture, missilePackDirectory);

        var result = ReplayFixtureExecutor.Execute(
            fixture,
            executor,
            new AuthoritativeCommandServer(executor));
        var primary = Assert.Single(result.FinalSnapshot.Players, player => player.EntityId == 1);
        var secondaryState = executor.GetPlayerState(secondary.Player);
        var projectile = Assert.Single(result.FinalSnapshot.Projectiles);

        Assert.Equal(CommandStatus.Accepted, Assert.Single(result.Results).Status);
        Assert.Equal(100, primary.Life);
        Assert.Equal(0U, secondary.CharacterClass);
        Assert.Equal(0, secondary.Dexterity);
        Assert.Equal(100, secondaryState.Life);
        Assert.Equal(DiabloPlayerCombatMode.Block, secondaryState.CombatMode);
        Assert.Equal(31UL, secondaryState.CombatModeEndTick);
        Assert.Equal(secondary.EntityId, projectile.TargetEntityId);
        Assert.Equal((int)expectedBehavior, projectile.Behavior);
        Assert.Equal(expectedSpellId, projectile.SpellId);
        Assert.Equal((int)AuthoritativeDamageType.Fire, projectile.DamageType);
        Assert.Equal((int)AuthoritativeProjectilePhase.Impact, projectile.Phase);
        Assert.Equal(1U, projectile.RemainingTicks);
        Assert.Equal(27UL, result.FinalSnapshot.Tick);
        Assert.Equal(
            fixture.Checkpoints.Select(checkpoint => checkpoint.StateSha256),
            result.Checkpoints.Select(checkpoint => checkpoint.ActualStateSha256));
    }

    [Theory]
    [InlineData("gameplay-fire-bat-primary-warrior-block-chance.json", "monster-firebolt", AuthoritativeProjectileBehavior.Firebolt, 1U, 13UL, 17UL)]
    [InlineData("gameplay-torchant-primary-warrior-block-chance.json", "monster-fireball", AuthoritativeProjectileBehavior.Fireball, 12U, 13UL, 17UL)]
    [InlineData("gameplay-magma-primary-warrior-block-chance.json", "monster-magma", AuthoritativeProjectileBehavior.MonsterMagic, 1U, 2UL, 6UL)]
    [InlineData("gameplay-blood-star-primary-warrior-block-chance.json", "blood-star", AuthoritativeProjectileBehavior.BloodStar, 36U, 27UL, 31UL)]
    [InlineData("gameplay-blood-star-lazarus-succubus-primary-warrior-block-chance.json", "blood-star", AuthoritativeProjectileBehavior.BloodStar, 36U, 27UL, 31UL)]
    [InlineData("gameplay-monster-magic-arch-lich-primary-warrior-block-chance.json", "monster-magic", AuthoritativeProjectileBehavior.MonsterMagic, 1U, 27UL, 31UL)]
    [InlineData("gameplay-monster-magic-psychorb-primary-warrior-block-chance.json", "monster-magic", AuthoritativeProjectileBehavior.MonsterMagic, 1U, 27UL, 31UL)]
    [InlineData("gameplay-monster-magic-necromorb-primary-warrior-block-chance.json", "monster-magic", AuthoritativeProjectileBehavior.MonsterMagic, 1U, 27UL, 31UL)]
    [InlineData("gameplay-monster-magic-bone-demon-primary-warrior-block-chance.json", "monster-magic", AuthoritativeProjectileBehavior.MonsterMagic, 1U, 27UL, 31UL)]
    public void GameplayMonsterProjectileAliasesPrimaryWarriorBlockAtClassChance(
        string fixtureName,
        string missilePackDirectory,
        AuthoritativeProjectileBehavior expectedBehavior,
        uint expectedSpellId,
        ulong expectedTick,
        ulong expectedBlockEndTick)
    {
        var fixture = LoadReplayFixture(fixtureName);
        var executor = CreateMonsterMagicExecutor(fixture, missilePackDirectory);

        var result = ReplayFixtureExecutor.Execute(
            fixture,
            executor,
            new AuthoritativeCommandServer(executor));
        var player = Assert.Single(result.FinalSnapshot.Players);
        var projectile = Assert.Single(result.FinalSnapshot.Projectiles);

        Assert.Equal(CommandStatus.Accepted, Assert.Single(result.Results).Status);
        Assert.Equal(6400, player.Life);
        Assert.Equal(PlayerCombatMode.Block, player.CombatMode);
        Assert.Equal(expectedBlockEndTick, player.CombatModeEndTick);
        Assert.Equal(expectedTick, result.FinalSnapshot.Tick);
        Assert.Equal((int)expectedBehavior, projectile.Behavior);
        Assert.Equal(expectedSpellId, projectile.SpellId);
        Assert.Equal((int)AuthoritativeProjectilePhase.Impact, projectile.Phase);
        Assert.Equal(1U, projectile.RemainingTicks);
        Assert.Equal(
            fixture.Checkpoints.Select(checkpoint => checkpoint.StateSha256),
            result.Checkpoints.Select(checkpoint => checkpoint.ActualStateSha256));
    }

    [Fact]
    public void GameplayMagmaMagmaBallMultiplayerTargetSelectionMatchesNativeLifecycle()
    {
        var path = Path.Combine(
            AppContext.BaseDirectory,
            "Fixtures",
            "gameplay-magma-multiplayer-target.json");
        var fixture = ReplayFixtureLoader.Load(File.ReadAllText(path));
        var initial = fixture.InitialState;
        var secondary = Assert.IsType<ReplaySecondaryPlayer>(initial.SecondaryPlayer);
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
        var missiles = LoadReplayMonsterMissiles(fixture, "monster-magma");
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
            startingMonsterMissiles: missiles,
            startingRandomSeed: checked((uint)fixture.RngSeed),
            startingCombatRules: new AuthoritativeCombatRules(
                10,
                1,
                100,
                gameVariant: fixture.GameVariant),
            gameMode: DiabloGameMode.Multiplayer);

        var result = ReplayFixtureExecutor.Execute(
            fixture,
            executor,
            new AuthoritativeCommandServer(executor));
        var projectile = Assert.Single(result.FinalSnapshot.Projectiles);

        Assert.Equal(CommandStatus.Accepted, Assert.Single(result.Results).Status);
        Assert.Equal([1U, secondary.EntityId], result.FinalSnapshot.Players.Select(player => player.EntityId));
        Assert.Equal(100, Assert.Single(result.FinalSnapshot.Players, player => player.EntityId == 1).Life);
        Assert.Equal(100, executor.GetPlayerState(secondary.Player).Life);
        Assert.Equal(secondary.EntityId, projectile.TargetEntityId);
        Assert.Equal((int)AuthoritativeProjectileBehavior.MonsterMagic, projectile.Behavior);
        Assert.Equal(1U, projectile.SpellId);
        Assert.Equal((int)AuthoritativeDamageType.Fire, projectile.DamageType);
        Assert.Equal(1UL, result.FinalSnapshot.Tick);
        Assert.Equal(
            fixture.Checkpoints.Select(checkpoint => checkpoint.StateSha256),
            result.Checkpoints.Select(checkpoint => checkpoint.ActualStateSha256));
    }

    [Fact]
    public void GameplayStormThinLightningMultiplayerTargetSelectionMatchesNativeLifecycle()
    {
        var path = Path.Combine(
            AppContext.BaseDirectory,
            "Fixtures",
            "gameplay-storm-multiplayer-target.json");
        var fixture = ReplayFixtureLoader.Load(File.ReadAllText(path));
        var initial = fixture.InitialState;
        var secondary = Assert.IsType<ReplaySecondaryPlayer>(initial.SecondaryPlayer);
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
            startingMonsterMissiles: missiles,
            startingSpells: spells,
            startingRandomSeed: checked((uint)fixture.RngSeed),
            startingCombatRules: new AuthoritativeCombatRules(
                10,
                1,
                100,
                gameVariant: fixture.GameVariant),
            gameMode: DiabloGameMode.Multiplayer);

        var result = ReplayFixtureExecutor.Execute(
            fixture,
            executor,
            new AuthoritativeCommandServer(executor));
        var controller = Assert.Single(
            result.FinalSnapshot.Projectiles,
            projectile => projectile.Behavior == (int)AuthoritativeProjectileBehavior.Lightning);
        var segment = Assert.Single(
            result.FinalSnapshot.Projectiles,
            projectile => projectile.Behavior == (int)AuthoritativeProjectileBehavior.LightningSegment);

        Assert.Equal(CommandStatus.Accepted, Assert.Single(result.Results).Status);
        Assert.Equal([1U, secondary.EntityId], result.FinalSnapshot.Players.Select(player => player.EntityId));
        Assert.Equal(100, Assert.Single(result.FinalSnapshot.Players, player => player.EntityId == 1).Life);
        Assert.Equal(100, executor.GetPlayerState(secondary.Player).Life);
        Assert.Equal(secondary.EntityId, controller.TargetEntityId);
        Assert.Equal(3U, controller.SpellId);
        Assert.Equal(32, controller.Speed);
        Assert.Equal(2, segment.DamageType);
        Assert.Equal(1UL, result.FinalSnapshot.Tick);
        Assert.Equal(
            fixture.Checkpoints.Select(checkpoint => checkpoint.StateSha256),
            result.Checkpoints.Select(checkpoint => checkpoint.ActualStateSha256));
    }

    [Fact]
    public void GameplayStormThinLightningAutonomousMultiplayerMatchesNativeLifecycle()
    {
        var fixture = LoadReplayFixture("gameplay-storm-autonomous-multiplayer.json");
        var secondary = Assert.IsType<ReplaySecondaryPlayer>(fixture.InitialState.SecondaryPlayer);
        var executor = CreateStormExecutor(fixture);

        var result = ReplayFixtureExecutor.Execute(
            fixture,
            executor,
            new AuthoritativeCommandServer(executor));
        var primary = Assert.Single(result.FinalSnapshot.Players, player => player.EntityId == 1);
        var secondaryState = executor.GetPlayerState(secondary.Player);
        var controller = Assert.Single(
            result.FinalSnapshot.Projectiles,
            projectile => projectile.Behavior == (int)AuthoritativeProjectileBehavior.Lightning);
        Assert.Equal(CommandStatus.Accepted, Assert.Single(result.Results).Status);
        Assert.Equal(100, primary.Life);
        Assert.Equal(0, secondaryState.Life);
        Assert.Equal(secondary.EntityId, controller.TargetEntityId);
        Assert.Equal(4UL, result.FinalSnapshot.Tick);
        Assert.Equal(
            fixture.Checkpoints.Select(checkpoint => checkpoint.StateSha256),
            result.Checkpoints.Select(checkpoint => checkpoint.ActualStateSha256));
    }

    [Theory]
    [InlineData("gameplay-fire-bat-multiplayer-secondary-impact.json", "monster-firebolt", 2, 1U, 1, 6144)]
    [InlineData("gameplay-torchant-multiplayer-secondary-impact.json", "monster-fireball", 16, 12U, 1, 6144)]
    [InlineData("gameplay-torchant-multiplayer-secondary-miss.json", "monster-fireball", 16, 12U, 1, 6400)]
    [InlineData("gameplay-magma-multiplayer-secondary-impact.json", "monster-magma", 50, 1U, 1, 6144)]
    public void MonsterProjectileSecondaryLifecyclesMatchNativeLifecycle(
        string fixtureName,
        string missileId,
        int behavior,
        uint spellId,
        int damageType,
        int expectedSecondaryLife)
    {
        var path = Path.Combine(AppContext.BaseDirectory, "Fixtures", fixtureName);
        var fixture = ReplayFixtureLoader.Load(File.ReadAllText(path));
        var initial = fixture.InitialState;
        var secondary = Assert.IsType<ReplaySecondaryPlayer>(initial.SecondaryPlayer);
        var initialProjectile = Assert.Single(fixture.InitialProjectiles);
        Assert.Equal(behavior, initialProjectile.Behavior);
        Assert.Equal(spellId, initialProjectile.SpellId);
        Assert.Equal(damageType, initialProjectile.DamageType);
        Assert.Equal(secondary.EntityId, initialProjectile.TargetEntityId);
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
        var catalog = new StoreCatalog();
        catalog.AddStore(1, []);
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
        var executor = new StoreSimulationExecutor(
            catalog,
            initial.Gold,
            initial.Experience,
            initial.Life,
            initial.Mana,
            startingLifeMaximum: initial.LifeMaximum,
            startingAttributes: PlayerAttributesState.Zero with {
                Magic = new PlayerAttributeState(initial.Magic, initial.Magic),
            },
            startingPositionX: initial.PositionX,
            startingPositionY: initial.PositionY,
            startingLevelId: initial.LevelId,
            startingCharacterLevel: initial.CharacterLevel,
            startingCombatTargets: [target],
            startingProjectiles: startingProjectiles,
            startingMonsterMissiles: LoadReplayMonsterMissiles(fixture, missileId),
            startingCombatRules: missileId is "monster-fireball" or "monster-magma"
                ? new AuthoritativeCombatRules(10, 1, 100, gameVariant: fixture.GameVariant)
                : null,
            startingRandomSeed: checked((uint)fixture.RngSeed),
            gameMode: DiabloGameMode.Multiplayer);

        var result = ReplayFixtureExecutor.Execute(
            fixture,
            executor,
            new AuthoritativeCommandServer(executor));
        var primary = Assert.Single(
            result.FinalSnapshot.Players,
            player => player.EntityId == 1);
        var secondaryState = executor.GetPlayerState(secondary.Player);

        Assert.Equal(CommandStatus.Accepted, Assert.Single(result.Results).Status);
        Assert.Equal(0, primary.Life);
        Assert.Equal(expectedSecondaryLife, secondaryState.Life);
        Assert.Equal([1U, secondary.EntityId], result.FinalSnapshot.Players.Select(player => player.EntityId));
        Assert.Equal(
            fixture.Checkpoints.Select(checkpoint => checkpoint.StateSha256),
            result.Checkpoints.Select(checkpoint => checkpoint.ActualStateSha256));
    }

    [Fact]
    public void GameplaySuccubusBloodStarImpactMatchesNativeLifecycle()
    {
        var path = Path.Combine(
            AppContext.BaseDirectory,
            "Fixtures",
            "gameplay-blood-star-impact.json");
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
            attackDamage: initial.CombatTargetAttackDamage,
            minDamage: initial.CombatTargetMinDamage,
            maxDamage: initial.CombatTargetMaxDamage,
            monsterLevel: initial.CombatTargetMonsterLevel,
            toHit: initial.CombatTargetToHit,
            nativeAi: initial.CombatTargetNativeAi,
            intelligence: initial.CombatTargetIntelligence);
        var missiles = LoadReplayMonsterMissiles(fixture, "blood-star");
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
            startingMonsterMissiles: missiles,
            startingRandomSeed: checked((uint)fixture.RngSeed));

        var result = ReplayFixtureExecutor.Execute(
            fixture,
            executor,
            new AuthoritativeCommandServer(executor));
        var player = Assert.Single(result.FinalSnapshot.Players);

        Assert.Equal(CommandStatus.Accepted, Assert.Single(result.Results).Status);
        Assert.Equal(6144, player.Life);
        Assert.Equal(27UL, result.FinalSnapshot.Tick);
        var projectile = Assert.Single(result.FinalSnapshot.Projectiles);
        Assert.Equal((int)AuthoritativeProjectilePhase.Impact, projectile.Phase);
        Assert.Equal(1U, projectile.RemainingTicks);
        Assert.Equal(
            fixture.Checkpoints.Select(checkpoint => checkpoint.StateSha256),
            result.Checkpoints.Select(checkpoint => checkpoint.ActualStateSha256));
    }

    [Fact]
    public void GameplaySuccubusBloodStarSecondaryBlockMatchesNativeLifecycle()
    {
        var path = Path.Combine(
            AppContext.BaseDirectory,
            "Fixtures",
            "gameplay-blood-star-secondary-block.json");
        var fixture = ReplayFixtureLoader.Load(File.ReadAllText(path));
        var initial = fixture.InitialState;
        var secondary = Assert.IsType<ReplaySecondaryPlayer>(initial.SecondaryPlayer);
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
        var missiles = LoadReplayMonsterMissiles(fixture, "blood-star");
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
            startingMonsterMissiles: missiles,
            startingRandomSeed: checked((uint)fixture.RngSeed),
            gameMode: DiabloGameMode.Multiplayer);

        var result = ReplayFixtureExecutor.Execute(
            fixture,
            executor,
            new AuthoritativeCommandServer(executor));
        var secondaryState = executor.GetPlayerState(secondary.Player);
        var projectile = Assert.Single(result.FinalSnapshot.Projectiles);

        Assert.Equal(CommandStatus.Accepted, Assert.Single(result.Results).Status);
        Assert.Equal([1U, secondary.EntityId], result.FinalSnapshot.Players.Select(player => player.EntityId));
        Assert.Equal(0, result.FinalSnapshot.Players[0].Life);
        Assert.Equal(secondary.Life, secondaryState.Life);
        Assert.Equal(DiabloPlayerCombatMode.Block, secondaryState.CombatMode);
        Assert.Equal(31UL, secondaryState.CombatModeEndTick);
        Assert.Equal((int)AuthoritativeProjectilePhase.Impact, projectile.Phase);
        Assert.Equal(1U, projectile.RemainingTicks);
        Assert.Equal(27UL, result.FinalSnapshot.Tick);
        Assert.Equal(
            fixture.Checkpoints.Select(checkpoint => checkpoint.StateSha256),
            result.Checkpoints.Select(checkpoint => checkpoint.ActualStateSha256));
    }

    [Theory]
    [InlineData("gameplay-blood-star-secondary-warrior-block-chance.json")]
    [InlineData("gameplay-blood-star-lazarus-succubus-secondary-warrior-block-chance.json")]
    public void GameplayBloodStarAliasesSecondaryWarriorUseClassBlockChance(string fixtureName)
    {
        var path = Path.Combine(
            AppContext.BaseDirectory,
            "Fixtures",
            fixtureName);
        var fixture = ReplayFixtureLoader.Load(File.ReadAllText(path));
        var initial = fixture.InitialState;
        var secondary = Assert.IsType<ReplaySecondaryPlayer>(initial.SecondaryPlayer);
        var classes = AuthoritativePlayerClassCatalog.LoadTsv(
            "classes.tsv",
            File.ReadAllText(Path.Combine(FindRepositoryRoot(), "server", "content", "base", "classes.tsv")));
        var executor = CreateBloodStarExecutor(fixture, classes);

        var result = ReplayFixtureExecutor.Execute(
            fixture,
            executor,
            new AuthoritativeCommandServer(executor));
        var secondaryState = executor.GetPlayerState(secondary.Player);
        var projectile = Assert.Single(result.FinalSnapshot.Projectiles);

        Assert.Equal(CommandStatus.Accepted, Assert.Single(result.Results).Status);
        Assert.Equal(0U, secondary.CharacterClass);
        Assert.Equal(0, secondary.Dexterity);
        Assert.Equal(secondary.Life, secondaryState.Life);
        Assert.Equal(DiabloPlayerCombatMode.Block, secondaryState.CombatMode);
        Assert.Equal(31UL, secondaryState.CombatModeEndTick);
        Assert.Equal((int)AuthoritativeProjectilePhase.Impact, projectile.Phase);
        Assert.Equal(1U, projectile.RemainingTicks);
        Assert.Equal(27UL, result.FinalSnapshot.Tick);
        Assert.Equal(
            fixture.Checkpoints.Select(checkpoint => checkpoint.StateSha256),
            result.Checkpoints.Select(checkpoint => checkpoint.ActualStateSha256));
    }

    [Fact]
    public void GameplaySuccubusBloodStarNativeAiSeedMatchesNativeLifecycle()
    {
        var path = Path.Combine(
            AppContext.BaseDirectory,
            "Fixtures",
            "gameplay-blood-star-native-ai-seed.json");
        var fixture = ReplayFixtureLoader.Load(File.ReadAllText(path));
        var secondary = Assert.IsType<ReplaySecondaryPlayer>(fixture.InitialState.SecondaryPlayer);
        var executor = CreateBloodStarExecutor(fixture);

        var result = ReplayFixtureExecutor.Execute(
            fixture,
            executor,
            new AuthoritativeCommandServer(executor));
        var projectile = Assert.Single(result.FinalSnapshot.Projectiles);
        var monster = Assert.Single(result.FinalSnapshot.Monsters);

        Assert.Equal(CommandStatus.Accepted, Assert.Single(result.Results).Status);
        Assert.Equal([1U, secondary.EntityId], result.FinalSnapshot.Players.Select(player => player.EntityId));
        Assert.Equal(secondary.EntityId, projectile.TargetEntityId);
        Assert.Equal((int)AuthoritativeProjectileBehavior.BloodStar, projectile.Behavior);
        Assert.Equal(36U, projectile.SpellId);
        Assert.Equal(255U, projectile.RemainingTicks);
        Assert.Equal(10, monster.RangedDelayTicks);
        Assert.Equal(1788971303U, monster.MonsterAiSeed);
        Assert.Equal(1UL, result.FinalSnapshot.Tick);
        Assert.Equal(
            fixture.Checkpoints.Select(checkpoint => checkpoint.StateSha256),
            result.Checkpoints.Select(checkpoint => checkpoint.ActualStateSha256));
    }

    [Theory]
    [InlineData("gameplay-blood-star-autonomous-multiplayer.json")]
    [InlineData("gameplay-blood-star-lazarus-succubus-autonomous-multiplayer.json")]
    public void GameplayBloodStarAliasesAutonomousMultiplayerMatchNativeLifecycle(string fixtureName)
    {
        var fixture = LoadReplayFixture(fixtureName);
        var secondary = Assert.IsType<ReplaySecondaryPlayer>(fixture.InitialState.SecondaryPlayer);
        var executor = CreateBloodStarExecutor(fixture);

        var result = ReplayFixtureExecutor.Execute(
            fixture,
            executor,
            new AuthoritativeCommandServer(executor));
        var primary = Assert.Single(result.FinalSnapshot.Players, player => player.EntityId == 1);
        var secondaryState = executor.GetPlayerState(secondary.Player);
        var projectile = Assert.Single(result.FinalSnapshot.Projectiles);

        Assert.Equal(CommandStatus.Accepted, Assert.Single(result.Results).Status);
        Assert.Equal(6400, primary.Life);
        Assert.Equal(6144, secondaryState.Life);
        Assert.Equal(secondary.EntityId, projectile.TargetEntityId);
        Assert.Equal((int)AuthoritativeProjectileBehavior.BloodStar, projectile.Behavior);
        Assert.Equal(36U, projectile.SpellId);
        Assert.Equal((int)AuthoritativeProjectilePhase.Impact, projectile.Phase);
        Assert.Equal(1U, projectile.RemainingTicks);
        Assert.Equal(27UL, result.FinalSnapshot.Tick);
        Assert.Equal(
            fixture.Checkpoints.Select(checkpoint => checkpoint.StateSha256),
            result.Checkpoints.Select(checkpoint => checkpoint.ActualStateSha256));
    }

    [Fact]
    public void GameplaySuccubusBloodStarCloseNativeAiSeedMatchesNativeLifecycle()
    {
        var path = Path.Combine(
            AppContext.BaseDirectory,
            "Fixtures",
            "gameplay-blood-star-close-native-ai-seed.json");
        var fixture = ReplayFixtureLoader.Load(File.ReadAllText(path));
        var executor = CreateBloodStarExecutor(fixture);

        var result = ReplayFixtureExecutor.Execute(
            fixture,
            executor,
            new AuthoritativeCommandServer(executor));
        var monster = Assert.Single(result.FinalSnapshot.Monsters);

        Assert.Equal(CommandStatus.Accepted, Assert.Single(result.Results).Status);
        Assert.Empty(result.FinalSnapshot.Projectiles);
        Assert.True(monster.Moving);
        Assert.Equal(4, monster.PositionX);
        Assert.Equal(0, monster.PositionY);
        Assert.Equal(5, monster.FuturePositionX);
        Assert.Equal(0, monster.FuturePositionY);
        Assert.Equal(1788971303U, monster.MonsterAiSeed);
        Assert.Equal(1UL, result.FinalSnapshot.Tick);
        Assert.Equal(
            fixture.Checkpoints.Select(checkpoint => checkpoint.StateSha256),
            result.Checkpoints.Select(checkpoint => checkpoint.ActualStateSha256));
    }

    [Fact]
    public void GameplayMegaInfernoMatchesNativeControllerLifecycle()
    {
        var path = Path.Combine(
            AppContext.BaseDirectory,
            "Fixtures",
            "gameplay-mega-inferno.json");
        var fixture = ReplayFixtureLoader.Load(File.ReadAllText(path));
        var executor = CreateMegaInfernoExecutor(fixture);

        var result = ReplayFixtureExecutor.Execute(
            fixture,
            executor,
            new AuthoritativeCommandServer(executor));
        var controller = Assert.Single(
            result.FinalSnapshot.Projectiles,
            projectile => projectile.Behavior
                == (int)AuthoritativeProjectileBehavior.InfernoController);
        var segment = Assert.Single(
            result.FinalSnapshot.Projectiles,
            projectile => projectile.Behavior
                == (int)AuthoritativeProjectileBehavior.InfernoSegment);
        var monster = Assert.Single(result.FinalSnapshot.Monsters);

        Assert.Equal(CommandStatus.Accepted, Assert.Single(result.Results).Status);
        Assert.Equal(9U, controller.SourceEntityId);
        Assert.Equal(1U, controller.TargetEntityId);
        Assert.Equal(21U, controller.SpellId);
        Assert.Equal(255U, controller.RemainingTicks);
        Assert.Equal(1, controller.PathIndex);
        Assert.Equal(4, segment.Damage);
        Assert.Equal(39U, segment.RemainingTicks);
        Assert.Equal(1UL, result.FinalSnapshot.Tick);
        Assert.Equal(5, monster.MegaDelayTicks);
        Assert.Equal(
            fixture.Checkpoints.Select(checkpoint => checkpoint.StateSha256),
            result.Checkpoints.Select(checkpoint => checkpoint.ActualStateSha256));
    }

    [Fact]
    public void GameplayMegaInfernoNativeAiSeedMatchesNativeLifecycle()
    {
        var path = Path.Combine(
            AppContext.BaseDirectory,
            "Fixtures",
            "gameplay-mega-inferno-native-ai-seed.json");
        var fixture = ReplayFixtureLoader.Load(File.ReadAllText(path));
        var executor = CreateMegaInfernoExecutor(fixture);

        var result = ReplayFixtureExecutor.Execute(
            fixture,
            executor,
            new AuthoritativeCommandServer(executor));
        var controller = Assert.Single(
            result.FinalSnapshot.Projectiles,
            projectile => projectile.Behavior
                == (int)AuthoritativeProjectileBehavior.InfernoController);
        var segment = Assert.Single(
            result.FinalSnapshot.Projectiles,
            projectile => projectile.Behavior
                == (int)AuthoritativeProjectileBehavior.InfernoSegment);
        var monster = Assert.Single(result.FinalSnapshot.Monsters);

        Assert.Equal(CommandStatus.Accepted, Assert.Single(result.Results).Status);
        Assert.Equal(1U, controller.TargetEntityId);
        Assert.Equal(255U, controller.RemainingTicks);
        Assert.Equal(1, controller.PathIndex);
        Assert.Equal(4, segment.Damage);
        Assert.Equal(39U, segment.RemainingTicks);
        Assert.Equal(15, monster.MegaDelayTicks);
        Assert.NotEqual(0U, monster.MonsterAiSeed);
        Assert.Equal(1UL, result.FinalSnapshot.Tick);
        Assert.Equal(
            fixture.Checkpoints.Select(checkpoint => checkpoint.StateSha256),
            result.Checkpoints.Select(checkpoint => checkpoint.ActualStateSha256));
    }

    [Fact]
    public void GameplayMegaInfernoMultiplayerTargetSelectionMatchesNativeLifecycle()
    {
        var path = Path.Combine(
            AppContext.BaseDirectory,
            "Fixtures",
            "gameplay-mega-inferno-multiplayer-target.json");
        var fixture = ReplayFixtureLoader.Load(File.ReadAllText(path));
        var secondary = Assert.IsType<ReplaySecondaryPlayer>(fixture.InitialState.SecondaryPlayer);
        var executor = CreateMegaInfernoExecutor(fixture);

        var result = ReplayFixtureExecutor.Execute(
            fixture,
            executor,
            new AuthoritativeCommandServer(executor));
        var controller = Assert.Single(
            result.FinalSnapshot.Projectiles,
            projectile => projectile.Behavior
                == (int)AuthoritativeProjectileBehavior.InfernoController);
        var segment = Assert.Single(
            result.FinalSnapshot.Projectiles,
            projectile => projectile.Behavior
                == (int)AuthoritativeProjectileBehavior.InfernoSegment);
        var monster = Assert.Single(result.FinalSnapshot.Monsters);
        var secondaryState = executor.GetPlayerState(secondary.Player);

        Assert.Equal(CommandStatus.Accepted, Assert.Single(result.Results).Status);
        Assert.Equal([1U, secondary.EntityId], result.FinalSnapshot.Players.Select(player => player.EntityId));
        Assert.Equal(100, Assert.Single(result.FinalSnapshot.Players, player => player.EntityId == 1).Life);
        Assert.Equal(100, secondaryState.Life);
        Assert.Equal(secondary.EntityId, controller.TargetEntityId);
        Assert.Equal(255U, controller.RemainingTicks);
        Assert.Equal(1, controller.PathIndex);
        Assert.Equal(4, segment.Damage);
        Assert.Equal(39U, segment.RemainingTicks);
        Assert.Equal(5, monster.MegaDelayTicks);
        Assert.Equal(1UL, result.FinalSnapshot.Tick);
        Assert.Equal(
            fixture.Checkpoints.Select(checkpoint => checkpoint.StateSha256),
            result.Checkpoints.Select(checkpoint => checkpoint.ActualStateSha256));
    }

    [Fact]
    public void GameplayMegaInfernoAutonomousMultiplayerMatchesNativeLifecycle()
    {
        var fixture = LoadReplayFixture("gameplay-mega-inferno-autonomous-multiplayer.json");
        var secondary = Assert.IsType<ReplaySecondaryPlayer>(fixture.InitialState.SecondaryPlayer);
        var executor = CreateMegaInfernoExecutor(fixture);

        var result = ReplayFixtureExecutor.Execute(
            fixture,
            executor,
            new AuthoritativeCommandServer(executor));
        var controller = Assert.Single(
            result.FinalSnapshot.Projectiles,
            projectile => projectile.Behavior
                == (int)AuthoritativeProjectileBehavior.InfernoController);
        var segments = result.FinalSnapshot.Projectiles
            .Where(projectile => projectile.Behavior
                == (int)AuthoritativeProjectileBehavior.InfernoSegment)
            .OrderBy(projectile => projectile.EntityId)
            .ToArray();
        var primary = Assert.Single(result.FinalSnapshot.Players, player => player.EntityId == 1);
        var secondaryState = executor.GetPlayerState(secondary.Player);

        Assert.Equal(CommandStatus.Accepted, Assert.Single(result.Results).Status);
        Assert.Equal(100, primary.Life);
        Assert.Equal(100, secondaryState.Life);
        Assert.Equal(secondary.EntityId, controller.TargetEntityId);
        Assert.Equal(253U, controller.RemainingTicks);
        Assert.Equal(2, controller.PathIndex);
        Assert.Equal(2, segments.Length);
        Assert.All(segments, segment => Assert.Equal(4, segment.Damage));
        Assert.Equal(37U, segments[0].RemainingTicks);
        Assert.Equal(40U, segments[1].RemainingTicks);
        Assert.Equal(3UL, result.FinalSnapshot.Tick);
        Assert.Equal(
            fixture.Checkpoints.Select(checkpoint => checkpoint.StateSha256),
            result.Checkpoints.Select(checkpoint => checkpoint.ActualStateSha256));
    }

    [Fact]
    public void GameplayLichMonsterMagicMultiplayerTargetSelectionMatchesNativeLifecycle()
    {
        var path = Path.Combine(
            AppContext.BaseDirectory,
            "Fixtures",
            "gameplay-monster-magic-multiplayer-target.json");
        var fixture = ReplayFixtureLoader.Load(File.ReadAllText(path));
        var secondary = Assert.IsType<ReplaySecondaryPlayer>(fixture.InitialState.SecondaryPlayer);
        var executor = CreateMonsterMagicExecutor(fixture);

        var result = ReplayFixtureExecutor.Execute(
            fixture,
            executor,
            new AuthoritativeCommandServer(executor));
        var projectile = Assert.Single(result.FinalSnapshot.Projectiles);
        var secondaryState = executor.GetPlayerState(secondary.Player);

        Assert.Equal(CommandStatus.Accepted, Assert.Single(result.Results).Status);
        Assert.Equal([1U, secondary.EntityId], result.FinalSnapshot.Players.Select(player => player.EntityId));
        Assert.Equal(6400, Assert.Single(result.FinalSnapshot.Players, player => player.EntityId == 1).Life);
        Assert.Equal(6400, secondaryState.Life);
        Assert.Equal(secondary.EntityId, projectile.TargetEntityId);
        Assert.Equal((int)AuthoritativeProjectileBehavior.MonsterMagic, projectile.Behavior);
        Assert.Equal((int)AuthoritativeProjectilePhase.Travel, projectile.Phase);
        Assert.Equal(255U, projectile.RemainingTicks);
        Assert.Equal(1UL, result.FinalSnapshot.Tick);
        Assert.Equal(
            fixture.Checkpoints.Select(checkpoint => checkpoint.StateSha256),
            result.Checkpoints.Select(checkpoint => checkpoint.ActualStateSha256));
    }

    [Theory]
    [InlineData("gameplay-monster-magic-bone-demon-multiplayer-target.json")]
    [InlineData("gameplay-monster-magic-arch-lich-multiplayer-target.json")]
    [InlineData("gameplay-monster-magic-psychorb-multiplayer-target.json")]
    [InlineData("gameplay-monster-magic-necromorb-multiplayer-target.json")]
    public void GameplayMonsterMagicAliasesMultiplayerTargetSelectionMatchesNativeLifecycle(string fixtureName)
    {
        var path = Path.Combine(AppContext.BaseDirectory, "Fixtures", fixtureName);
        var fixture = ReplayFixtureLoader.Load(File.ReadAllText(path));
        var secondary = Assert.IsType<ReplaySecondaryPlayer>(fixture.InitialState.SecondaryPlayer);
        var executor = CreateMonsterMagicExecutor(fixture);

        var result = ReplayFixtureExecutor.Execute(
            fixture,
            executor,
            new AuthoritativeCommandServer(executor));
        var projectile = Assert.Single(result.FinalSnapshot.Projectiles);
        var secondaryState = executor.GetPlayerState(secondary.Player);

        Assert.Equal(CommandStatus.Accepted, Assert.Single(result.Results).Status);
        Assert.Equal([1U, secondary.EntityId], result.FinalSnapshot.Players.Select(player => player.EntityId));
        Assert.Equal(6400, Assert.Single(result.FinalSnapshot.Players, player => player.EntityId == 1).Life);
        Assert.Equal(6400, secondaryState.Life);
        Assert.Equal(secondary.EntityId, projectile.TargetEntityId);
        Assert.Equal((int)AuthoritativeProjectileBehavior.MonsterMagic, projectile.Behavior);
        Assert.Equal((int)AuthoritativeProjectilePhase.Travel, projectile.Phase);
        Assert.Equal(255U, projectile.RemainingTicks);
        Assert.Equal(1UL, result.FinalSnapshot.Tick);
        Assert.Equal(
            fixture.Checkpoints.Select(checkpoint => checkpoint.StateSha256),
            result.Checkpoints.Select(checkpoint => checkpoint.ActualStateSha256));
    }

    [Fact]
    public void GameplayLichMonsterMagicActiveProjectilePersistsAcrossSaveRestore()
    {
        var path = Path.Combine(
            AppContext.BaseDirectory,
            "Fixtures",
            "gameplay-monster-magic-miss.json");
        var fixture = ReplayFixtureLoader.Load(File.ReadAllText(path));
        var executor = CreateMonsterMagicExecutor(fixture);

        var result = ReplayFixtureExecutor.Execute(
            fixture,
            executor,
            new AuthoritativeCommandServer(executor));
        var expected = result.FinalSnapshot;
        var expectedProjectile = Assert.Single(expected.Projectiles);
        var save = executor.ExportPlayerSave(fixture.InitialState.Player);

        var replacement = CreateMonsterMagicExecutor(fixture);
        replacement.ImportPlayerSave(fixture.InitialState.Player, save);

        var restored = replacement.CreateSnapshot(
            fixture.InitialState.Player,
            1,
            expected.Tick);
        var restoredProjectile = Assert.Single(restored.Projectiles);
        Assert.Equal(expected.StateSha256, restored.StateSha256);
        Assert.Equal(expectedProjectile.SourceEntityId, restoredProjectile.SourceEntityId);
        Assert.Equal(expectedProjectile.TargetEntityId, restoredProjectile.TargetEntityId);
        Assert.Equal(expectedProjectile.Behavior, restoredProjectile.Behavior);
        Assert.Equal(expectedProjectile.Phase, restoredProjectile.Phase);
        Assert.Equal(expectedProjectile.RemainingTicks, restoredProjectile.RemainingTicks);

        executor.AdvanceTo(expected.Tick + 1);
        replacement.AdvanceTo(expected.Tick + 1);
        var continued = executor.CreateSnapshot(
            fixture.InitialState.Player,
            1,
            expected.Tick + 1);
        var restoredContinued = replacement.CreateSnapshot(
            fixture.InitialState.Player,
            1,
            expected.Tick + 1);
        Assert.Equal(continued.StateSha256, restoredContinued.StateSha256);
    }

    [Fact]
    public void GameplayBoneDemonMonsterMagicMatchesNativeLifecycle()
    {
        var path = Path.Combine(
            AppContext.BaseDirectory,
            "Fixtures",
            "gameplay-monster-magic-bone-demon.json");
        var fixture = ReplayFixtureLoader.Load(File.ReadAllText(path));
        var executor = CreateMonsterMagicExecutor(fixture);

        var result = ReplayFixtureExecutor.Execute(
            fixture,
            executor,
            new AuthoritativeCommandServer(executor));
        var projectile = Assert.Single(result.FinalSnapshot.Projectiles);

        Assert.Equal(CommandStatus.Accepted, Assert.Single(result.Results).Status);
        Assert.Equal((int)AuthoritativeProjectileBehavior.MonsterMagic, projectile.Behavior);
        Assert.Equal(1U, projectile.SpellId);
        Assert.Equal((int)AuthoritativeDamageType.Magic, projectile.DamageType);
        Assert.Equal((int)AuthoritativeProjectilePhase.Travel, projectile.Phase);
        Assert.Equal(255U, projectile.RemainingTicks);
        Assert.Equal(
            fixture.Checkpoints.Select(checkpoint => checkpoint.StateSha256),
            result.Checkpoints.Select(checkpoint => checkpoint.ActualStateSha256));
    }

    [Fact]
    public void GameplayArchLichMonsterMagicMatchesNativeLifecycle()
    {
        var path = Path.Combine(
            AppContext.BaseDirectory,
            "Fixtures",
            "gameplay-monster-magic-arch-lich.json");
        var fixture = ReplayFixtureLoader.Load(File.ReadAllText(path));
        var executor = CreateMonsterMagicExecutor(fixture);

        var result = ReplayFixtureExecutor.Execute(
            fixture,
            executor,
            new AuthoritativeCommandServer(executor));
        var projectile = Assert.Single(result.FinalSnapshot.Projectiles);

        Assert.Equal(CommandStatus.Accepted, Assert.Single(result.Results).Status);
        Assert.Equal((int)AuthoritativeProjectileBehavior.MonsterMagic, projectile.Behavior);
        Assert.Equal(1U, projectile.SpellId);
        Assert.Equal((int)AuthoritativeDamageType.Magic, projectile.DamageType);
        Assert.Equal((int)AuthoritativeProjectilePhase.Travel, projectile.Phase);
        Assert.Equal(255U, projectile.RemainingTicks);
        Assert.Equal(
            fixture.Checkpoints.Select(checkpoint => checkpoint.StateSha256),
            result.Checkpoints.Select(checkpoint => checkpoint.ActualStateSha256));
    }

    [Fact]
    public void GameplayPsychorbMonsterMagicMatchesNativeLifecycle()
    {
        var path = Path.Combine(
            AppContext.BaseDirectory,
            "Fixtures",
            "gameplay-monster-magic-psychorb.json");
        var fixture = ReplayFixtureLoader.Load(File.ReadAllText(path));
        var executor = CreateMonsterMagicExecutor(fixture);

        var result = ReplayFixtureExecutor.Execute(
            fixture,
            executor,
            new AuthoritativeCommandServer(executor));
        var projectile = Assert.Single(result.FinalSnapshot.Projectiles);

        Assert.Equal(CommandStatus.Accepted, Assert.Single(result.Results).Status);
        Assert.Equal((int)AuthoritativeProjectileBehavior.MonsterMagic, projectile.Behavior);
        Assert.Equal(1U, projectile.SpellId);
        Assert.Equal((int)AuthoritativeDamageType.Magic, projectile.DamageType);
        Assert.Equal((int)AuthoritativeProjectilePhase.Travel, projectile.Phase);
        Assert.Equal(255U, projectile.RemainingTicks);
        Assert.Equal(
            fixture.Checkpoints.Select(checkpoint => checkpoint.StateSha256),
            result.Checkpoints.Select(checkpoint => checkpoint.ActualStateSha256));
    }

    [Fact]
    public void GameplayNecromorbMonsterMagicMatchesNativeLifecycle()
    {
        var path = Path.Combine(
            AppContext.BaseDirectory,
            "Fixtures",
            "gameplay-monster-magic-necromorb.json");
        var fixture = ReplayFixtureLoader.Load(File.ReadAllText(path));
        var executor = CreateMonsterMagicExecutor(fixture);

        var result = ReplayFixtureExecutor.Execute(
            fixture,
            executor,
            new AuthoritativeCommandServer(executor));
        var projectile = Assert.Single(result.FinalSnapshot.Projectiles);

        Assert.Equal(CommandStatus.Accepted, Assert.Single(result.Results).Status);
        Assert.Equal((int)AuthoritativeProjectileBehavior.MonsterMagic, projectile.Behavior);
        Assert.Equal(1U, projectile.SpellId);
        Assert.Equal((int)AuthoritativeDamageType.Magic, projectile.DamageType);
        Assert.Equal((int)AuthoritativeProjectilePhase.Travel, projectile.Phase);
        Assert.Equal(255U, projectile.RemainingTicks);
        Assert.Equal(
            fixture.Checkpoints.Select(checkpoint => checkpoint.StateSha256),
            result.Checkpoints.Select(checkpoint => checkpoint.ActualStateSha256));
    }

    [Fact]
    public void GameplaySkeletonRangedMonsterArrowMultiplayerTargetSelectionMatchesNativeLifecycle()
    {
        var path = Path.Combine(
            AppContext.BaseDirectory,
            "Fixtures",
            "gameplay-monster-arrow-multiplayer-target.json");
        var fixture = ReplayFixtureLoader.Load(File.ReadAllText(path));
        var secondary = Assert.IsType<ReplaySecondaryPlayer>(fixture.InitialState.SecondaryPlayer);
        var executor = CreateMonsterArrowExecutor(fixture);

        var result = ReplayFixtureExecutor.Execute(
            fixture,
            executor,
            new AuthoritativeCommandServer(executor));
        var projectile = Assert.Single(result.FinalSnapshot.Projectiles);
        var secondaryState = executor.GetPlayerState(secondary.Player);

        Assert.Equal(CommandStatus.Accepted, Assert.Single(result.Results).Status);
        Assert.Equal([1U, secondary.EntityId], result.FinalSnapshot.Players.Select(player => player.EntityId));
        Assert.Equal(100, Assert.Single(result.FinalSnapshot.Players, player => player.EntityId == 1).Life);
        Assert.Equal(100, secondaryState.Life);
        Assert.Equal(secondary.EntityId, projectile.TargetEntityId);
        Assert.Equal((int)AuthoritativeProjectileBehavior.MonsterArrow, projectile.Behavior);
        Assert.Equal((int)AuthoritativeProjectilePhase.Travel, projectile.Phase);
        Assert.Equal(6U, projectile.RemainingTicks);
        Assert.Equal(1UL, result.FinalSnapshot.Tick);
        Assert.Equal(
            fixture.Checkpoints.Select(checkpoint => checkpoint.StateSha256),
            result.Checkpoints.Select(checkpoint => checkpoint.ActualStateSha256));
    }

    [Fact]
    public void GameplayGoatRangedMonsterArrowMultiplayerTargetSelectionMatchesNativeLifecycle()
    {
        var path = Path.Combine(
            AppContext.BaseDirectory,
            "Fixtures",
            "gameplay-monster-arrow-goat-ranged-multiplayer-target.json");
        var fixture = ReplayFixtureLoader.Load(File.ReadAllText(path));
        var secondary = Assert.IsType<ReplaySecondaryPlayer>(fixture.InitialState.SecondaryPlayer);
        var executor = CreateMonsterArrowExecutor(fixture);

        var result = ReplayFixtureExecutor.Execute(
            fixture,
            executor,
            new AuthoritativeCommandServer(executor));
        var projectile = Assert.Single(result.FinalSnapshot.Projectiles);
        var secondaryState = executor.GetPlayerState(secondary.Player);

        Assert.Equal(CommandStatus.Accepted, Assert.Single(result.Results).Status);
        Assert.Equal([1U, secondary.EntityId], result.FinalSnapshot.Players.Select(player => player.EntityId));
        Assert.Equal(100, Assert.Single(result.FinalSnapshot.Players, player => player.EntityId == 1).Life);
        Assert.Equal(100, secondaryState.Life);
        Assert.Equal(secondary.EntityId, projectile.TargetEntityId);
        Assert.Equal((int)AuthoritativeProjectileBehavior.MonsterArrow, projectile.Behavior);
        Assert.Equal((int)AuthoritativeProjectilePhase.Travel, projectile.Phase);
        Assert.Equal(6U, projectile.RemainingTicks);
        Assert.Equal(1UL, result.FinalSnapshot.Tick);
        Assert.Equal(
            fixture.Checkpoints.Select(checkpoint => checkpoint.StateSha256),
            result.Checkpoints.Select(checkpoint => checkpoint.ActualStateSha256));
    }

    [Fact]
    public void GameplayGoatRangedSecondaryMonsterArrowUsesQ6ImpactDamageRange()
    {
        var fixture = LoadReplayFixture("gameplay-monster-arrow-goat-ranged-secondary-q6-range.json");
        var executor = CreateMonsterArrowExecutor(fixture);

        var result = ReplayFixtureExecutor.Execute(
            fixture,
            executor,
            new AuthoritativeCommandServer(executor));
        var secondary = Assert.Single(result.FinalSnapshot.Players, player => player.EntityId == 8);
        var projectile = Assert.Single(result.FinalSnapshot.Projectiles);

        Assert.Equal(CommandStatus.Accepted, Assert.Single(result.Results).Status);
        Assert.Equal(6144, secondary.Life);
        Assert.Equal(6400, secondary.LifeMaximum);
        Assert.Equal((int)AuthoritativeProjectilePhase.Impact, projectile.Phase);
        Assert.Equal(8U, projectile.TargetEntityId);
        Assert.Equal(
            fixture.Checkpoints.Select(checkpoint => checkpoint.StateSha256),
            result.Checkpoints.Select(checkpoint => checkpoint.ActualStateSha256));
    }

}
