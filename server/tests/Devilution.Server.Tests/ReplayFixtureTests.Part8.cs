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
    public void GameplayFamiliarAutonomousMultiplayerLightningMatchesNative()
    {
        var fixture = LoadReplayFixture("gameplay-familiar-autonomous-multiplayer.json");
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
            startingMonsterTypes: LoadReplayMonsterTypes(fixture, "familiar"),
            startingMonsterMissiles: LoadReplayMonsterMissiles(fixture, "familiar"),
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
        Assert.Equal(1788971303U, monster.MonsterAiSeed);
        Assert.Single(result.FinalSnapshot.Projectiles);
        Assert.Equal(
            fixture.Checkpoints.Select(checkpoint => checkpoint.StateSha256),
            result.Checkpoints.Select(checkpoint => checkpoint.ActualStateSha256));
    }

    [Fact]
    public void GameplayFamiliarMovementMultiplayerMatchesNative()
    {
        var fixture = LoadReplayFixture("gameplay-familiar-movement-multiplayer.json");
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
            batMovementIdleTicks: initial.CombatTargetBatMovementIdleTicks,
            batMovementMode: initial.CombatTargetBatMovementMode,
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
            startingMonsterTypes: LoadReplayMonsterTypes(fixture, "familiar"),
            startingMonsterMissiles: LoadReplayMonsterMissiles(fixture, "familiar"),
            startingRandomSeed: checked((uint)fixture.RngSeed),
            startingCombatRules: CreateReplayCombatRules(fixture),
            gameMode: fixture.GameMode);

        var result = ReplayFixtureExecutor.Execute(
            fixture,
            executor,
            new AuthoritativeCommandServer(executor));
        var monster = Assert.Single(result.FinalSnapshot.Monsters);

        Assert.Equal(CommandStatus.Accepted, Assert.Single(result.Results).Status);
        Assert.Equal(
            fixture.Checkpoints.Select(checkpoint => checkpoint.StateSha256),
            result.Checkpoints.Select(checkpoint => checkpoint.ActualStateSha256));
        Assert.Equal(1, monster.BatMovementMode);
        Assert.Equal(-1, monster.BatMovementIdleTicks);
    }

    [Fact]
    public void GameplayScavengerCorpseLifecycleMatchesNative()
    {
        var fixture = LoadReplayFixture("gameplay-scavenger-corpse.json");
        var executor = CreateScavengerReplayExecutor(fixture);
        var result = ReplayFixtureExecutor.Execute(
            fixture,
            executor,
            new AuthoritativeCommandServer(executor));
        var monster = Assert.Single(result.FinalSnapshot.Monsters);
        var corpse = Assert.Single(result.FinalSnapshot.Corpses);

        Assert.Equal(2, result.Results.Count);
        Assert.All(result.Results, command => Assert.Equal(CommandStatus.Accepted, command.Status));
        Assert.Equal(16, monster.HitPoints);
        Assert.Equal((5, 10), (monster.PositionX, monster.PositionY));
        Assert.False(monster.Moving);
        Assert.Equal(8, monster.ScavengerHealingTicks);
        Assert.Equal(30U, monster.ScavengerCorpseEntityId);
        Assert.Equal(30U, corpse.EntityId);
        Assert.Equal(
            fixture.Checkpoints.Select(checkpoint => checkpoint.StateSha256),
            result.Checkpoints.Select(checkpoint => checkpoint.ActualStateSha256));
    }

    [Fact]
    public void GameplayScavengerAutonomousMultiplayerMatchesNative()
    {
        var fixture = LoadReplayFixture("gameplay-scavenger-autonomous-multiplayer.json");
        var executor = CreateScavengerReplayExecutor(fixture, useSeededState: true);
        var result = ReplayFixtureExecutor.Execute(
            fixture,
            executor,
            new AuthoritativeCommandServer(executor));
        var monster = Assert.Single(result.FinalSnapshot.Monsters);
        var primary = Assert.Single(result.FinalSnapshot.Players, player => player.EntityId == 1);
        var secondary = Assert.Single(result.FinalSnapshot.Players, player => player.EntityId == 8);
        var corpse = Assert.Single(result.FinalSnapshot.Corpses);

        Assert.Equal(2, result.Results.Count);
        Assert.All(result.Results, command => Assert.Equal(CommandStatus.Accepted, command.Status));
        Assert.Equal(100, primary.Life);
        Assert.Equal(100, secondary.Life);
        Assert.Equal(16, monster.HitPoints);
        Assert.Equal((5, 10), (monster.PositionX, monster.PositionY));
        Assert.False(monster.Moving);
        Assert.Equal(8, monster.ScavengerHealingTicks);
        Assert.Equal(30U, monster.ScavengerCorpseEntityId);
        Assert.Equal(30U, corpse.EntityId);
        Assert.Equal(2138921681U, monster.MonsterAiSeed);
        Assert.Equal(2156045615U, result.FinalSnapshot.RandomState);
        Assert.Equal(
            fixture.Checkpoints.Select(checkpoint => checkpoint.StateSha256),
            result.Checkpoints.Select(checkpoint => checkpoint.ActualStateSha256));
    }

    [Fact]
    public void GameplayScavengerMultiCandidateSelectionMatchesNative()
    {
        var fixture = LoadReplayFixture("gameplay-scavenger-multicandidate-selection.json");
        var executor = CreateScavengerReplayExecutor(fixture);
        var result = ReplayFixtureExecutor.Execute(
            fixture,
            executor,
            new AuthoritativeCommandServer(executor));
        var monster = Assert.Single(result.FinalSnapshot.Monsters);
        var corpses = result.FinalSnapshot.Corpses.OrderBy(corpse => corpse.EntityId).ToArray();

        Assert.Equal(2, result.Results.Count);
        Assert.All(result.Results, command => Assert.Equal(CommandStatus.Accepted, command.Status));
        Assert.Equal(11U, monster.ScavengerCorpseEntityId);
        Assert.Equal((1, 1), (monster.PositionX, monster.PositionY));
        Assert.True(monster.Moving);
        Assert.Equal((2, 2), (monster.FuturePositionX, monster.FuturePositionY));
        Assert.Equal(new uint[] { 10, 11 }, corpses.Select(corpse => corpse.EntityId));
        Assert.Equal(
            fixture.Checkpoints.Select(checkpoint => checkpoint.StateSha256),
            result.Checkpoints.Select(checkpoint => checkpoint.ActualStateSha256));
    }

    [Fact]
    public void GameplayScavengerHellfireCorpseLifecycleMatchesNative()
    {
        var fixture = LoadReplayFixture("gameplay-scavenger-hellfire-corpse.json");
        var executor = CreateScavengerReplayExecutor(fixture);
        var result = ReplayFixtureExecutor.Execute(
            fixture,
            executor,
            new AuthoritativeCommandServer(executor));
        var monster = Assert.Single(result.FinalSnapshot.Monsters);

        Assert.Equal(5, result.Results.Count);
        Assert.All(result.Results, command => Assert.Equal(CommandStatus.Accepted, command.Status));
        Assert.Equal(64, monster.HitPoints);
        Assert.Equal(4096, monster.HitPointsQ6);
        Assert.Equal(0, monster.ScavengerHealingTicks);
        Assert.Equal(0U, monster.ScavengerCorpseEntityId);
        Assert.Empty(result.FinalSnapshot.Corpses);
        Assert.Equal(
            fixture.Checkpoints.Select(checkpoint => checkpoint.StateSha256),
            result.Checkpoints.Select(checkpoint => checkpoint.ActualStateSha256));
    }

    [Fact]
    public void GameplayZombieActionMatchesNative()
    {
        var fixture = LoadReplayFixture("gameplay-zombie-action.json");
        var executor = CreateZombieReplayExecutor(fixture);
        var result = ReplayFixtureExecutor.Execute(
            fixture,
            executor,
            new AuthoritativeCommandServer(executor));
        var monster = Assert.Single(result.FinalSnapshot.Monsters);

        Assert.Equal(2, result.Results.Count);
        Assert.All(result.Results, command => Assert.Equal(CommandStatus.Accepted, command.Status));
        Assert.Equal((5, 10), (monster.PositionX, monster.PositionY));
        Assert.False(monster.Moving);
        Assert.Equal(7, monster.Direction);
    }

    [Fact]
    public void GameplayZombieMultiplayerTargetSelectionMatchesNative()
    {
        var fixture = LoadReplayFixture("gameplay-zombie-multiplayer-target.json");
        var executor = CreateZombieReplayExecutor(fixture);
        var result = ReplayFixtureExecutor.Execute(
            fixture,
            executor,
            new AuthoritativeCommandServer(executor));
        var monster = Assert.Single(result.FinalSnapshot.Monsters);
        var primary = Assert.Single(result.FinalSnapshot.Players, player => player.EntityId == 1);
        var secondary = Assert.Single(result.FinalSnapshot.Players, player => player.EntityId == 8);

        Assert.Equal(2, result.Results.Count);
        Assert.All(result.Results, command => Assert.Equal(CommandStatus.Accepted, command.Status));
        Assert.Equal((1, 10), (monster.PositionX, monster.PositionY));
        Assert.True(monster.Moving);
        Assert.Equal((2, 10), (monster.FuturePositionX, monster.FuturePositionY));
        Assert.Equal(7, monster.Direction);
        Assert.Equal((10, 10), (primary.PositionX, primary.PositionY));
        Assert.Equal((4, 4), (secondary.PositionX, secondary.PositionY));
        Assert.Equal(
            fixture.Checkpoints.Select(checkpoint => checkpoint.StateSha256),
            result.Checkpoints.Select(checkpoint => checkpoint.ActualStateSha256));
    }

    [Fact]
    public void GameplayZombieAutonomousMultiplayerMeleeMatchesNative()
    {
        var fixture = LoadReplayFixture("gameplay-zombie-autonomous-multiplayer.json");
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
            startingMonsterTypes: LoadReplayMonsterTypes(fixture, "zombie-action"),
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

    [Fact]
    public void GameplaySecondaryMonsterPathingMatchesNativeLifecycle()
    {
        var path = Path.Combine(
            AppContext.BaseDirectory,
            "Fixtures",
            "gameplay-multiplayer-secondary-monster-pathing.json");
        var fixture = ReplayFixtureLoader.Load(File.ReadAllText(path));
        var target = new AuthoritativeCombatTarget(
            fixture.InitialState.CombatTargetEntityId,
            fixture.InitialState.CombatTargetPositionX,
            fixture.InitialState.CombatTargetPositionY,
            fixture.InitialState.CombatTargetHitPoints,
            maxHitPoints: fixture.InitialState.CombatTargetMaxHitPoints,
            levelId: fixture.InitialState.CombatTargetLevelId,
            attackDamage: fixture.InitialState.CombatTargetAttackDamage,
            aggroRange: fixture.InitialState.CombatTargetAggroRange,
            monsterLevel: fixture.InitialState.CombatTargetMonsterLevel);
        var catalog = new StoreCatalog();
        catalog.AddStore(1, []);
        var executor = new StoreSimulationExecutor(
            catalog,
            fixture.InitialState.Gold,
            fixture.InitialState.Experience,
            fixture.InitialState.Life,
            fixture.InitialState.Mana,
            startingLifeMaximum: fixture.InitialState.LifeMaximum,
            startingPositionX: fixture.InitialState.PositionX,
            startingPositionY: fixture.InitialState.PositionY,
            startingLevelId: fixture.InitialState.LevelId,
            startingCombatTargets: [target],
            startingRandomSeed: checked((uint)fixture.RngSeed),
            gameMode: fixture.GameMode);

        var result = ReplayFixtureExecutor.Execute(
            fixture,
            executor,
            new AuthoritativeCommandServer(executor));
        var monster = Assert.Single(result.FinalSnapshot.Monsters);
        var secondary = Assert.Single(result.FinalSnapshot.Players, player => player.EntityId == 8);

        Assert.True(monster.Moving);
        Assert.Equal(3, monster.PositionX);
        Assert.Equal(3, monster.PositionY);
        Assert.Equal(2, monster.FuturePositionX);
        Assert.Equal(2, monster.FuturePositionY);
        Assert.Equal(100, secondary.Life);
        Assert.Equal(
            fixture.Checkpoints.Select(checkpoint => checkpoint.StateSha256),
            result.Checkpoints.Select(checkpoint => checkpoint.ActualStateSha256));
    }

    [Fact]
    public void GameplayFatMovementMatchesNative()
    {
        var fixture = LoadReplayFixture("gameplay-fat-movement.json");
        var executor = CreateFatReplayExecutor(fixture);
        var result = ReplayFixtureExecutor.Execute(
            fixture,
            executor,
            new AuthoritativeCommandServer(executor));
        var monster = Assert.Single(result.FinalSnapshot.Monsters);

        Assert.Equal(2, result.Results.Count);
        Assert.All(result.Results, command => Assert.Equal(CommandStatus.Accepted, command.Status));
        Assert.Equal((5, 10), (monster.PositionX, monster.PositionY));
        Assert.True(monster.Moving);
        Assert.Equal((6, 10), (monster.FuturePositionX, monster.FuturePositionY));
        Assert.Equal(7, monster.Direction);
        Assert.Equal(0, monster.FatMovementIdleTicks);
        Assert.Equal(1, monster.FatMovementMode);
        Assert.Equal(
            fixture.Checkpoints.Select(checkpoint => checkpoint.StateSha256),
            result.Checkpoints.Select(checkpoint => checkpoint.ActualStateSha256));
    }

    [Fact]
    public void GameplayGoatMeleeMovementMatchesNative()
    {
        var fixture = LoadReplayFixture("gameplay-goat-melee-movement.json");
        var executor = CreateGoatMeleeReplayExecutor(fixture);
        var result = ReplayFixtureExecutor.Execute(
            fixture,
            executor,
            new AuthoritativeCommandServer(executor));
        var monster = Assert.Single(result.FinalSnapshot.Monsters);

        Assert.Equal(2, result.Results.Count);
        Assert.All(result.Results, command => Assert.Equal(CommandStatus.Accepted, command.Status));
        Assert.Equal((8, 10), (monster.PositionX, monster.PositionY));
        Assert.True(monster.Moving);
        Assert.Equal((9, 10), (monster.FuturePositionX, monster.FuturePositionY));
        Assert.Equal(7, monster.Direction);
        Assert.Equal(0, monster.AvoidanceMovementIdleTicks);
        Assert.Equal(1, monster.AvoidanceMovementMode);
        Assert.Equal(
            fixture.Checkpoints.Select(checkpoint => checkpoint.StateSha256),
            result.Checkpoints.Select(checkpoint => checkpoint.ActualStateSha256));
    }

    [Fact]
    public void GameplayGoatMeleeAutonomousMultiplayerMatchesNative()
    {
        var fixture = LoadReplayFixture("gameplay-goat-melee-autonomous-multiplayer.json");
        var executor = CreateGoatMeleeReplayExecutor(fixture, useSeededState: true);
        var result = ReplayFixtureExecutor.Execute(
            fixture,
            executor,
            new AuthoritativeCommandServer(executor));
        var monster = Assert.Single(result.FinalSnapshot.Monsters);
        var primary = Assert.Single(result.FinalSnapshot.Players, player => player.EntityId == 1);
        var secondary = Assert.Single(result.FinalSnapshot.Players, player => player.EntityId == 8);

        Assert.Equal(CommandStatus.Accepted, Assert.Single(result.Results).Status);
        Assert.Equal(100, primary.Life);
        Assert.Equal(100, secondary.Life);
        Assert.False(monster.Moving);
        Assert.Equal(0, monster.AvoidanceMovementIdleTicks);
        Assert.Equal(0, monster.AvoidanceMovementMode);
        Assert.Equal(22695478U, monster.MonsterAiSeed);
        Assert.Equal(2156045615U, result.FinalSnapshot.RandomState);
        Assert.Equal(
            fixture.Checkpoints.Select(checkpoint => checkpoint.StateSha256),
            result.Checkpoints.Select(checkpoint => checkpoint.ActualStateSha256));
    }

    [Fact]
    public void GameplayGoatMeleeSeededMovementMultiplayerMatchesNative()
    {
        var fixture = LoadReplayFixture("gameplay-goat-melee-seeded-movement-multiplayer.json");
        var executor = CreateGoatMeleeReplayExecutor(fixture, useSeededState: true);
        var result = ReplayFixtureExecutor.Execute(
            fixture,
            executor,
            new AuthoritativeCommandServer(executor));
        var monster = Assert.Single(result.FinalSnapshot.Monsters);
        var primary = Assert.Single(result.FinalSnapshot.Players, player => player.EntityId == 1);
        var secondary = Assert.Single(result.FinalSnapshot.Players, player => player.EntityId == 8);

        Assert.Equal(CommandStatus.Accepted, Assert.Single(result.Results).Status);
        Assert.Equal(100, primary.Life);
        Assert.Equal(100, secondary.Life);
        Assert.True(monster.Moving);
        Assert.Equal((2, 0), (monster.PositionX, monster.PositionY));
        Assert.Equal((2, 1), (monster.FuturePositionX, monster.FuturePositionY));
        Assert.Equal(2, monster.AvoidanceMovementTicks);
        Assert.Equal(1, monster.AvoidanceMovementIdleTicks);
        Assert.Equal(0, monster.AvoidanceMovementMode);
        Assert.Equal(26093185U, monster.MonsterAiSeed);
        Assert.Equal(
            fixture.Checkpoints.Select(checkpoint => checkpoint.StateSha256),
            result.Checkpoints.Select(checkpoint => checkpoint.ActualStateSha256));
    }

    [Fact]
    public void GameplayFatMultiplayerTargetSelectionMatchesNative()
    {
        var fixture = LoadReplayFixture("gameplay-fat-multiplayer-target.json");
        var executor = CreateFatReplayExecutor(fixture);
        var result = ReplayFixtureExecutor.Execute(
            fixture,
            executor,
            new AuthoritativeCommandServer(executor));
        var monster = Assert.Single(result.FinalSnapshot.Monsters);
        var primary = Assert.Single(result.FinalSnapshot.Players, player => player.EntityId == 1);
        var secondary = Assert.Single(result.FinalSnapshot.Players, player => player.EntityId == 8);

        Assert.Equal(2, result.Results.Count);
        Assert.All(result.Results, command => Assert.Equal(CommandStatus.Accepted, command.Status));
        Assert.Equal((1, 9), (monster.PositionX, monster.PositionY));
        Assert.True(monster.Moving);
        Assert.Equal((2, 8), (monster.FuturePositionX, monster.FuturePositionY));
        Assert.Equal(6, monster.Direction);
        Assert.Equal(-1, monster.FatMovementIdleTicks);
        Assert.Equal(1, monster.FatMovementMode);
        Assert.Equal((10, 10), (primary.PositionX, primary.PositionY));
        Assert.Equal((4, 4), (secondary.PositionX, secondary.PositionY));
        Assert.Equal(
            fixture.Checkpoints.Select(checkpoint => checkpoint.StateSha256),
            result.Checkpoints.Select(checkpoint => checkpoint.ActualStateSha256));
    }

    [Fact]
    public void GameplayFatAutonomousMultiplayerMeleeMatchesNative()
    {
        var fixture = LoadReplayFixture("gameplay-fat-autonomous-multiplayer.json");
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
            startingMonsterTypes: LoadReplayMonsterTypes(fixture, "fat-movement"),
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

    [Fact]
    public void GameplayGoatMeleeMultiplayerTargetSelectionMatchesNative()
    {
        var fixture = LoadReplayFixture("gameplay-goat-melee-multiplayer-target.json");
        var executor = CreateGoatMeleeReplayExecutor(fixture);
        var result = ReplayFixtureExecutor.Execute(
            fixture,
            executor,
            new AuthoritativeCommandServer(executor));
        var monster = Assert.Single(result.FinalSnapshot.Monsters);
        var primary = Assert.Single(result.FinalSnapshot.Players, player => player.EntityId == 1);
        var secondary = Assert.Single(result.FinalSnapshot.Players, player => player.EntityId == 8);

        Assert.Equal(2, result.Results.Count);
        Assert.All(result.Results, command => Assert.Equal(CommandStatus.Accepted, command.Status));
        Assert.Equal((1, 11), (monster.PositionX, monster.PositionY));
        Assert.True(monster.Moving);
        Assert.Equal((2, 12), (monster.FuturePositionX, monster.FuturePositionY));
        Assert.Equal(0, monster.Direction);
        Assert.Equal((10, 10), (primary.PositionX, primary.PositionY));
        Assert.Equal((4, 4), (secondary.PositionX, secondary.PositionY));
        Assert.Equal(
            fixture.Checkpoints.Select(checkpoint => checkpoint.StateSha256),
            result.Checkpoints.Select(checkpoint => checkpoint.ActualStateSha256));
    }

    [Fact]
    public void GameplayGharbadMultiplayerTargetSelectionMatchesNative()
    {
        var fixture = LoadReplayFixture("gameplay-gharbad-multiplayer-target.json");
        var executor = CreateGoatMeleeReplayExecutor(fixture);
        var result = ReplayFixtureExecutor.Execute(
            fixture,
            executor,
            new AuthoritativeCommandServer(executor));
        var monster = Assert.Single(result.FinalSnapshot.Monsters);
        var primary = Assert.Single(result.FinalSnapshot.Players, player => player.EntityId == 1);
        var secondary = Assert.Single(result.FinalSnapshot.Players, player => player.EntityId == 8);

        Assert.Equal(2, result.Results.Count);
        Assert.All(result.Results, command => Assert.Equal(CommandStatus.Accepted, command.Status));
        Assert.Equal((1, 11), (monster.PositionX, monster.PositionY));
        Assert.True(monster.Moving);
        Assert.Equal((2, 12), (monster.FuturePositionX, monster.FuturePositionY));
        Assert.Equal(0, monster.Direction);
        Assert.Equal((10, 10), (primary.PositionX, primary.PositionY));
        Assert.Equal((4, 4), (secondary.PositionX, secondary.PositionY));
        Assert.Equal(
            fixture.Checkpoints.Select(checkpoint => checkpoint.StateSha256),
            result.Checkpoints.Select(checkpoint => checkpoint.ActualStateSha256));
    }

    [Fact]
    public void GameplayGharbadAutonomousMultiplayerMeleeMatchesNative()
    {
        var fixture = LoadReplayFixture("gameplay-gharbad-autonomous-multiplayer.json");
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
            startingCharacterLevel: initial.CharacterLevel,
            startingCombatTargets: [target],
            startingMonsterTypes: LoadReplayMonsterTypes(fixture, "goat-melee"),
            startingRandomSeed: checked((uint)fixture.RngSeed),
            startingCombatRules: CreateReplayCombatRules(fixture),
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
        Assert.Equal(1788971303U, monster.MonsterAiSeed);
        Assert.Equal(
            fixture.Checkpoints.Select(checkpoint => checkpoint.StateSha256),
            result.Checkpoints.Select(checkpoint => checkpoint.ActualStateSha256));
    }

    [Fact]
    public void GameplaySecondaryMonsterObjectPathingMatchesNativeLifecycle()
    {
        var path = Path.Combine(
            AppContext.BaseDirectory,
            "Fixtures",
            "gameplay-multiplayer-secondary-monster-object-pathing.json");
        var fixture = ReplayFixtureLoader.Load(File.ReadAllText(path));
        var target = new AuthoritativeCombatTarget(
            fixture.InitialState.CombatTargetEntityId,
            fixture.InitialState.CombatTargetPositionX,
            fixture.InitialState.CombatTargetPositionY,
            fixture.InitialState.CombatTargetHitPoints,
            maxHitPoints: fixture.InitialState.CombatTargetMaxHitPoints,
            levelId: fixture.InitialState.CombatTargetLevelId,
            attackDamage: fixture.InitialState.CombatTargetAttackDamage,
            aggroRange: fixture.InitialState.CombatTargetAggroRange,
            monsterLevel: fixture.InitialState.CombatTargetMonsterLevel);
        var @object = new AuthoritativeWorldObject(
            fixture.InitialState.ObjectEntityId,
            fixture.InitialState.ObjectId,
            fixture.InitialState.LevelId,
            fixture.InitialState.ObjectPositionX,
            fixture.InitialState.ObjectPositionY,
            questId: fixture.InitialState.ObjectQuestId,
            missilePassable: fixture.InitialState.ObjectMissilePassable,
            breakable: fixture.InitialState.ObjectBreakable,
            destroyed: fixture.InitialState.ObjectDestroyed,
            isShrine: fixture.InitialState.ObjectIsShrine);
        var catalog = new StoreCatalog();
        catalog.AddStore(1, []);
        var executor = new StoreSimulationExecutor(
            catalog,
            fixture.InitialState.Gold,
            fixture.InitialState.Experience,
            fixture.InitialState.Life,
            fixture.InitialState.Mana,
            startingLifeMaximum: fixture.InitialState.LifeMaximum,
            startingPositionX: fixture.InitialState.PositionX,
            startingPositionY: fixture.InitialState.PositionY,
            startingLevelId: fixture.InitialState.LevelId,
            startingCombatTargets: [target],
            startingObjects: [@object],
            startingRandomSeed: checked((uint)fixture.RngSeed),
            gameMode: fixture.GameMode);

        var result = ReplayFixtureExecutor.Execute(
            fixture,
            executor,
            new AuthoritativeCommandServer(executor));
        var monster = Assert.Single(result.FinalSnapshot.Monsters);
        var secondary = Assert.Single(result.FinalSnapshot.Players, player => player.EntityId == 8);

        Assert.True(monster.Moving);
        Assert.Equal(3, monster.PositionX);
        Assert.Equal(3, monster.PositionY);
        Assert.Equal(2, monster.FuturePositionX);
        Assert.Equal(2, monster.FuturePositionY);
        Assert.Equal(100, secondary.Life);
        Assert.Equal(
            fixture.Checkpoints.Select(checkpoint => checkpoint.StateSha256),
            result.Checkpoints.Select(checkpoint => checkpoint.ActualStateSha256));
    }

    [Fact]
    public void GameplayMonsterArrowAutonomousAdmissionMatchesNativeLifecycle()
    {
        var path = Path.Combine(
            AppContext.BaseDirectory,
            "Fixtures",
            "gameplay-monster-arrow-autonomous.json");
        var fixture = ReplayFixtureLoader.Load(File.ReadAllText(path));
        Assert.Empty(fixture.InitialProjectiles);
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
            minDamage: fixture.InitialState.CombatTargetMinDamage,
            maxDamage: fixture.InitialState.CombatTargetMaxDamage,
            monsterLevel: fixture.InitialState.CombatTargetMonsterLevel,
            toHit: fixture.InitialState.CombatTargetToHit,
            nativeAi: fixture.InitialState.CombatTargetNativeAi,
            intelligence: fixture.InitialState.CombatTargetIntelligence);
        var missiles = LoadReplayMonsterMissiles(fixture, "monster-arrow-autonomous");
        var catalog = new StoreCatalog();
        catalog.AddStore(1, []);
        var executor = new StoreSimulationExecutor(
            catalog,
            fixture.InitialState.Gold,
            fixture.InitialState.Experience,
            fixture.InitialState.Life,
            fixture.InitialState.Mana,
            startingLifeMaximum: fixture.InitialState.LifeMaximum,
            startingPositionX: fixture.InitialState.PositionX,
            startingPositionY: fixture.InitialState.PositionY,
            startingLevelId: fixture.InitialState.LevelId,
            startingCharacterLevel: fixture.InitialState.CharacterLevel,
            startingCombatTargets: [target],
            startingMonsterMissiles: missiles,
            startingRandomSeed: checked((uint)fixture.RngSeed));

        var result = ReplayFixtureExecutor.Execute(
            fixture,
            executor,
            new AuthoritativeCommandServer(executor));
        var player = result.FinalSnapshot.Players.Single(candidate => candidate.EntityId == 1);

        Assert.Equal(CommandStatus.Accepted, Assert.Single(result.Results).Status);
        Assert.Equal(100, player.Life);
        Assert.Equal(76, result.FinalSnapshot.Players.Single(candidate => candidate.EntityId == 8).Life);
        Assert.Empty(result.FinalSnapshot.Projectiles);
        Assert.Equal(2UL, result.FinalSnapshot.Tick);
        Assert.Equal(
            fixture.Checkpoints.Select(checkpoint => checkpoint.StateSha256),
            result.Checkpoints.Select(checkpoint => checkpoint.ActualStateSha256));
    }

    [Fact]
    public void GameplayMonsterArrowAutonomousMultiplayerMatchesNativeLifecycle()
    {
        var fixture = LoadReplayFixture("gameplay-monster-arrow-autonomous-multiplayer.json");
        var secondary = Assert.IsType<ReplaySecondaryPlayer>(fixture.InitialState.SecondaryPlayer);
        var executor = CreateMonsterArrowExecutor(fixture, "monster-arrow-autonomous");

        var result = ReplayFixtureExecutor.Execute(
            fixture,
            executor,
            new AuthoritativeCommandServer(executor));
        var primary = Assert.Single(result.FinalSnapshot.Players, player => player.EntityId == 1);
        var secondaryState = executor.GetPlayerState(secondary.Player);
        var projectile = Assert.Single(result.FinalSnapshot.Projectiles);

        Assert.Equal(CommandStatus.Accepted, Assert.Single(result.Results).Status);
        Assert.Equal(100, primary.Life);
        Assert.Equal(76, secondaryState.Life);
        Assert.Equal(secondary.EntityId, projectile.TargetEntityId);
        Assert.Equal((int)AuthoritativeProjectileBehavior.MonsterArrow, projectile.Behavior);
        Assert.Equal((int)AuthoritativeProjectilePhase.Impact, projectile.Phase);
        Assert.Equal(1U, projectile.RemainingTicks);
        Assert.Equal(2UL, result.FinalSnapshot.Tick);
        Assert.Equal(
            fixture.Checkpoints.Select(checkpoint => checkpoint.StateSha256),
            result.Checkpoints.Select(checkpoint => checkpoint.ActualStateSha256));
    }

    [Fact]
    public void GameplayMonsterArrowSkeletonRangedAutonomousMultiplayerMatchesNativeLifecycle()
    {
        var fixture = LoadReplayFixture(
            "gameplay-monster-arrow-skeleton-ranged-autonomous-multiplayer.json");
        var secondary = Assert.IsType<ReplaySecondaryPlayer>(fixture.InitialState.SecondaryPlayer);
        var executor = CreateMonsterArrowExecutor(fixture);

        var result = ReplayFixtureExecutor.Execute(
            fixture,
            executor,
            new AuthoritativeCommandServer(executor));
        var primary = Assert.Single(result.FinalSnapshot.Players, player => player.EntityId == 1);
        var secondaryState = executor.GetPlayerState(secondary.Player);
        var projectile = Assert.Single(result.FinalSnapshot.Projectiles);

        Assert.Equal(CommandStatus.Accepted, Assert.Single(result.Results).Status);
        Assert.Equal(100, primary.Life);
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

    [Theory]
    [InlineData("gameplay-monster-arrow-goat-ranged-secondary-warrior-block-chance.json", "monster-arrow-autonomous", 2UL, 80)]
    [InlineData("gameplay-monster-arrow-skeleton-ranged-secondary-warrior-block-chance.json", "monster-arrow", 7UL, 100)]
    public void GameplayMonsterArrowAliasesSecondaryWarriorBlockAtClassChance(
        string fixtureName,
        string missilePackDirectory,
        ulong expectedTick,
        int expectedLife)
    {
        var fixture = LoadReplayFixture(fixtureName);
        var secondary = Assert.IsType<ReplaySecondaryPlayer>(fixture.InitialState.SecondaryPlayer);
        var executor = CreateMonsterArrowExecutor(fixture, missilePackDirectory);

        var result = ReplayFixtureExecutor.Execute(
            fixture,
            executor,
            new AuthoritativeCommandServer(executor));
        var secondaryState = executor.GetPlayerState(secondary.Player);
        var projectile = Assert.Single(result.FinalSnapshot.Projectiles);

        Assert.Equal(CommandStatus.Accepted, Assert.Single(result.Results).Status);
        Assert.Equal(0U, secondary.CharacterClass);
        Assert.Equal(0, secondary.Dexterity);
        Assert.Equal(expectedLife, secondaryState.Life);
        Assert.Equal(DiabloPlayerCombatMode.Block, secondaryState.CombatMode);
        Assert.Equal(expectedTick + 4, secondaryState.CombatModeEndTick);
        Assert.Equal(secondary.EntityId, projectile.TargetEntityId);
        Assert.Equal((int)AuthoritativeProjectileBehavior.MonsterArrow, projectile.Behavior);
        Assert.Equal((int)AuthoritativeProjectilePhase.Impact, projectile.Phase);
        Assert.Equal(1U, projectile.RemainingTicks);
        Assert.Equal(expectedTick, result.FinalSnapshot.Tick);
        Assert.Equal(
            fixture.Checkpoints.Select(checkpoint => checkpoint.StateSha256),
            result.Checkpoints.Select(checkpoint => checkpoint.ActualStateSha256));
    }

    [Theory]
    [InlineData("gameplay-monster-arrow-goat-ranged-primary-warrior-block-chance.json", "monster-arrow-autonomous", 2UL, 80)]
    [InlineData("gameplay-monster-arrow-skeleton-ranged-primary-warrior-block-chance.json", "monster-arrow", 7UL, 100)]
    public void GameplayMonsterArrowAliasesPrimaryWarriorBlockAtClassChance(
        string fixtureName,
        string missilePackDirectory,
        ulong expectedTick,
        int expectedLife)
    {
        var fixture = LoadReplayFixture(fixtureName);
        var executor = CreateMonsterArrowExecutor(fixture, missilePackDirectory);

        var result = ReplayFixtureExecutor.Execute(
            fixture,
            executor,
            new AuthoritativeCommandServer(executor));
        var player = Assert.Single(result.FinalSnapshot.Players);
        var projectile = Assert.Single(result.FinalSnapshot.Projectiles);

        Assert.Equal(CommandStatus.Accepted, Assert.Single(result.Results).Status);
        Assert.Equal(expectedLife, player.Life);
        Assert.Equal(PlayerCombatMode.Block, player.CombatMode);
        Assert.Equal(expectedTick + 4, player.CombatModeEndTick);
        Assert.Equal((int)AuthoritativeProjectileBehavior.MonsterArrow, projectile.Behavior);
        Assert.Equal((int)AuthoritativeProjectilePhase.Impact, projectile.Phase);
        Assert.Equal(1U, projectile.RemainingTicks);
        Assert.Equal(expectedTick, result.FinalSnapshot.Tick);
        Assert.Equal(
            fixture.Checkpoints.Select(checkpoint => checkpoint.StateSha256),
            result.Checkpoints.Select(checkpoint => checkpoint.ActualStateSha256));
    }

    [Fact]
    public void GameplayMonsterArrowSkeletonRangedAdmissionMatchesNativeLifecycle()
    {
        var path = Path.Combine(
            AppContext.BaseDirectory,
            "Fixtures",
            "gameplay-monster-arrow-skeleton-ranged.json");
        var fixture = ReplayFixtureLoader.Load(File.ReadAllText(path));
        Assert.Empty(fixture.InitialProjectiles);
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
            minDamage: fixture.InitialState.CombatTargetMinDamage,
            maxDamage: fixture.InitialState.CombatTargetMaxDamage,
            monsterLevel: fixture.InitialState.CombatTargetMonsterLevel,
            toHit: fixture.InitialState.CombatTargetToHit,
            nativeAi: fixture.InitialState.CombatTargetNativeAi,
            intelligence: fixture.InitialState.CombatTargetIntelligence);
        var missiles = LoadReplayMonsterMissiles(fixture, "monster-arrow-admission");
        var catalog = new StoreCatalog();
        catalog.AddStore(1, []);
        var executor = new StoreSimulationExecutor(
            catalog,
            fixture.InitialState.Gold,
            fixture.InitialState.Experience,
            fixture.InitialState.Life,
            fixture.InitialState.Mana,
            startingLifeMaximum: fixture.InitialState.LifeMaximum,
            startingPositionX: fixture.InitialState.PositionX,
            startingPositionY: fixture.InitialState.PositionY,
            startingLevelId: fixture.InitialState.LevelId,
            startingCharacterLevel: fixture.InitialState.CharacterLevel,
            startingCombatTargets: [target],
            startingMonsterMissiles: missiles,
            startingRandomSeed: checked((uint)fixture.RngSeed));

        var result = ReplayFixtureExecutor.Execute(
            fixture,
            executor,
            new AuthoritativeCommandServer(executor));
        var player = Assert.Single(result.FinalSnapshot.Players);

        Assert.Equal(CommandStatus.Accepted, Assert.Single(result.Results).Status);
        Assert.Equal(96, player.Life);
        Assert.Empty(result.FinalSnapshot.Projectiles);
        Assert.Equal(13UL, result.FinalSnapshot.Tick);
        Assert.Equal(
            fixture.Checkpoints.Select(checkpoint => checkpoint.StateSha256),
            result.Checkpoints.Select(checkpoint => checkpoint.ActualStateSha256));
    }

    [Fact]
    public void GameplayHorkDemonHorkSpawnAdmissionMatchesNativeLifecycle()
    {
        var path = Path.Combine(
            AppContext.BaseDirectory,
            "Fixtures",
            "gameplay-hork-spawn-autonomous.json");
        var fixture = ReplayFixtureLoader.Load(File.ReadAllText(path));
        Assert.Empty(fixture.InitialProjectiles);
        var executor = CreateHorkSpawnExecutor(fixture);

        var result = ReplayFixtureExecutor.Execute(
            fixture,
            executor,
            new AuthoritativeCommandServer(executor));
        var player = Assert.Single(result.FinalSnapshot.Players);
        var projectile = Assert.Single(result.FinalSnapshot.Projectiles);

        Assert.Equal(CommandStatus.Accepted, Assert.Single(result.Results).Status);
        Assert.Equal(100, player.Life);
        Assert.Equal((int)AuthoritativeProjectileBehavior.HorkSpawn, projectile.Behavior);
        Assert.Equal(117U, projectile.SpellId);
        Assert.Equal(8U, projectile.RemainingTicks);
        Assert.Equal(1UL, result.FinalSnapshot.Tick);
        Assert.Equal(
            fixture.Checkpoints.Select(checkpoint => checkpoint.StateSha256),
            result.Checkpoints.Select(checkpoint => checkpoint.ActualStateSha256));
    }

    [Fact]
    public void GameplayHorkDemonMultiplayerTargetSelectionMatchesNativeLifecycle()
    {
        var path = Path.Combine(
            AppContext.BaseDirectory,
            "Fixtures",
            "gameplay-hork-spawn-multiplayer-target.json");
        var fixture = ReplayFixtureLoader.Load(File.ReadAllText(path));
        var executor = CreateHorkSpawnExecutor(fixture);

        var result = ReplayFixtureExecutor.Execute(
            fixture,
            executor,
            new AuthoritativeCommandServer(executor));
        var secondary = Assert.IsType<ReplaySecondaryPlayer>(fixture.InitialState.SecondaryPlayer);
        var projectile = Assert.Single(result.FinalSnapshot.Projectiles);

        Assert.Equal(CommandStatus.Accepted, Assert.Single(result.Results).Status);
        Assert.Equal(100, executor.GetPlayerState(secondary.Player).Life);
        Assert.Equal(secondary.EntityId, projectile.TargetEntityId);
        Assert.Equal(1UL, result.FinalSnapshot.Tick);
        Assert.Equal(
            fixture.Checkpoints.Select(checkpoint => checkpoint.StateSha256),
            result.Checkpoints.Select(checkpoint => checkpoint.ActualStateSha256));
    }

    [Fact]
    public void GameplayHorkDemonAutonomousMultiplayerMatchesNativeLifecycle()
    {
        var fixture = LoadReplayFixture("gameplay-hork-spawn-autonomous-multiplayer.json");
        var secondary = Assert.IsType<ReplaySecondaryPlayer>(fixture.InitialState.SecondaryPlayer);
        var executor = CreateHorkSpawnExecutor(fixture);

        var result = ReplayFixtureExecutor.Execute(
            fixture,
            executor,
            new AuthoritativeCommandServer(executor));
        var primary = Assert.Single(result.FinalSnapshot.Players, player => player.EntityId == 1);
        var secondaryState = executor.GetPlayerState(secondary.Player);
        var projectile = Assert.Single(result.FinalSnapshot.Projectiles);

        Assert.Equal(CommandStatus.Accepted, Assert.Single(result.Results).Status);
        Assert.Equal(100, primary.Life);
        Assert.Equal(100, secondaryState.Life);
        Assert.Equal(secondary.EntityId, projectile.TargetEntityId);
        Assert.Equal((int)AuthoritativeProjectileBehavior.HorkSpawn, projectile.Behavior);
        Assert.Equal(117U, projectile.SpellId);
        Assert.Equal(8U, projectile.RemainingTicks);
        var monster = Assert.Single(result.FinalSnapshot.Monsters);
        Assert.Equal(1788971303U, monster.MonsterAiSeed);
        // Native HorkDemonAi consumes its action draw after the MP seed prefix;
        // the independent native SeededMultiplayerReplaySpawn test pins this.
        Assert.Equal(1443805422U, result.FinalSnapshot.RandomState);
        var preActionTranscript = result.FinalSnapshot.Clone();
        preActionTranscript.RandomState = 2505995993U;
        Assert.Equal("d0787f057e4f5c6aff9fc735a7ad6298a2b00307e26f1aefaad8c6d9875b4361",
            Devilution.Server.Snapshots.SnapshotStateHasher.Compute(preActionTranscript));
        Assert.Equal(1UL, result.FinalSnapshot.Tick);
        Assert.Equal(
            fixture.Checkpoints.Select(checkpoint => checkpoint.StateSha256),
            result.Checkpoints.Select(checkpoint => checkpoint.ActualStateSha256));
    }

    [Fact]
    public void GameplayMultiplayerSecondaryPortalTransitionRoutesTheSecondarySession()
    {
        var path = Path.Combine(
            AppContext.BaseDirectory,
            "Fixtures",
            "gameplay-multiplayer-secondary-portal.json");
        var fixture = ReplayFixtureLoader.Load(File.ReadAllText(path));
        var world = new AuthoritativeWorld();
        world.AddLevel(new AuthoritativeLevel(1, 40, 40, []));
        world.AddLevel(new AuthoritativeLevel(2, 40, 40, []));
        var executor = new StoreSimulationExecutor(
            new StoreCatalog(),
            fixture.InitialState.Gold,
            fixture.InitialState.Experience,
            fixture.InitialState.Life,
            fixture.InitialState.Mana,
            startingManaMaximum: fixture.InitialState.ManaMaximum,
            startingLifeMaximum: fixture.InitialState.LifeMaximum,
            startingPositionX: fixture.InitialState.PositionX,
            startingPositionY: fixture.InitialState.PositionY,
            startingLevelId: fixture.InitialState.LevelId,
            startingWorld: world,
            startingPortals: [new AuthoritativePortal(5, 1, 1, 1, 2, 3, 4)],
            startingRandomSeed: checked((uint)fixture.RngSeed),
            gameMode: fixture.GameMode);

        var result = ReplayFixtureExecutor.Execute(
            fixture,
            executor,
            new AuthoritativeCommandServer(executor));

        Assert.Equal(
            [1U, 8U],
            result.InitialSnapshot.Players
                .OrderBy(player => player.EntityId)
                .Select(player => player.EntityId));
        Assert.Equal(CommandStatus.Accepted, Assert.Single(result.Results).Status);
        var players = result.FinalSnapshot.Players.OrderBy(player => player.EntityId).ToArray();
        Assert.Equal([1U, 8U], players.Select(player => player.EntityId));
        Assert.Equal((1U, 0, 0), (players[0].LevelId, players[0].PositionX, players[0].PositionY));
        Assert.Equal((2U, 3, 4), (players[1].LevelId, players[1].PositionX, players[1].PositionY));
        Assert.Equal([1U, 2U], players[1].VisitedLevelIds.OrderBy(levelId => levelId));
        Assert.Equal(
            fixture.Checkpoints.Select(checkpoint => checkpoint.StateSha256),
            result.Checkpoints.Select(checkpoint => checkpoint.ActualStateSha256));
        Assert.Equal(fixture.Checkpoints[^1].StateSha256, result.FinalSnapshot.StateSha256);

        var secondary = Assert.IsType<ReplaySecondaryPlayer>(fixture.InitialState.SecondaryPlayer);
        var restored = new StoreSimulationExecutor(new StoreCatalog(), startingGold: 0);
        // Import in the opposite order as the replay setup to prove that the
        // persisted participant set and visited-level state do not depend on
        // which reconnecting session is restored first.
        restored.ImportPlayerSave(secondary.Player, executor.ExportPlayerSave(secondary.Player));
        restored.ImportPlayerSave(fixture.InitialState.Player, executor.ExportPlayerSave(fixture.InitialState.Player));
        var restoredSnapshot = restored.CreateSnapshot(fixture.InitialState.Player, 1, result.FinalSnapshot.Tick);

        Assert.Equal(result.FinalSnapshot.StateSha256, restoredSnapshot.StateSha256);
        var restoredSecondary = Assert.Single(
            restoredSnapshot.Players,
            player => player.EntityId == secondary.EntityId);
        Assert.Equal([1U, 2U], restoredSecondary.VisitedLevelIds.OrderBy(levelId => levelId));
    }

    [Fact]
    public void GameplayHorkDemonDelayMatchesNativeLifecycle()
    {
        var path = Path.Combine(
            AppContext.BaseDirectory,
            "Fixtures",
            "gameplay-hork-spawn-delay.json");
        var fixture = ReplayFixtureLoader.Load(File.ReadAllText(path));
        var executor = CreateHorkSpawnExecutor(fixture);

        var result = ReplayFixtureExecutor.Execute(
            fixture,
            executor,
            new AuthoritativeCommandServer(executor));
        var player = Assert.Single(result.FinalSnapshot.Players);
        var monster = Assert.Single(result.FinalSnapshot.Monsters);

        Assert.Equal(CommandStatus.Accepted, Assert.Single(result.Results).Status);
        Assert.Equal(100, player.Life);
        Assert.Equal(1, monster.HorkDemonDelayTicks);
        Assert.Empty(result.FinalSnapshot.Projectiles);
        Assert.Equal(1UL, result.FinalSnapshot.Tick);
        Assert.Equal(
            fixture.Checkpoints.Select(checkpoint => checkpoint.StateSha256),
            result.Checkpoints.Select(checkpoint => checkpoint.ActualStateSha256));
    }

    [Fact]
    public void GameplayHorkDemonHorkSpawnPlayerImpactMatchesNativeLifecycle()
    {
        var path = Path.Combine(
            AppContext.BaseDirectory,
            "Fixtures",
            "gameplay-hork-spawn-impact.json");
        var fixture = ReplayFixtureLoader.Load(File.ReadAllText(path));
        var executor = CreateHorkSpawnExecutor(fixture, enableSpawnPlanner: false);

        var result = ReplayFixtureExecutor.Execute(
            fixture,
            executor,
            new AuthoritativeCommandServer(executor));
        var player = Assert.Single(result.FinalSnapshot.Players);

        Assert.Equal(CommandStatus.Accepted, Assert.Single(result.Results).Status);
        Assert.Equal(6336, player.Life);
        Assert.Single(result.FinalSnapshot.Monsters);
        Assert.Empty(result.FinalSnapshot.Projectiles);
        Assert.Equal(1UL, result.FinalSnapshot.Tick);
        Assert.Equal(
            fixture.Checkpoints.Select(checkpoint => checkpoint.StateSha256),
            result.Checkpoints.Select(checkpoint => checkpoint.ActualStateSha256));
    }

    [Fact]
    public void GameplayHorkDemonHorkSpawnMissPreservesTravelBeforeExpiry()
    {
        var path = Path.Combine(
            AppContext.BaseDirectory,
            "Fixtures",
            "gameplay-hork-spawn-miss.json");
        var fixture = ReplayFixtureLoader.Load(File.ReadAllText(path));
        var executor = CreateHorkSpawnExecutor(fixture, enableSpawnPlanner: false);

        var result = ReplayFixtureExecutor.Execute(
            fixture,
            executor,
            new AuthoritativeCommandServer(executor));
        var player = Assert.Single(result.FinalSnapshot.Players);

        Assert.Equal(CommandStatus.Accepted, Assert.Single(result.Results).Status);
        Assert.Equal(6400, player.Life);
        Assert.Empty(result.FinalSnapshot.Projectiles);
        Assert.Equal(2UL, result.FinalSnapshot.Tick);
        Assert.Equal(
            fixture.Checkpoints.Select(checkpoint => checkpoint.StateSha256),
            result.Checkpoints.Select(checkpoint => checkpoint.ActualStateSha256));
    }

    [Fact]
    public void GameplayHorkDemonHorkSpawnSecondaryBlockMatchesNativeLifecycle()
    {
        var path = Path.Combine(
            AppContext.BaseDirectory,
            "Fixtures",
            "gameplay-hork-spawn-secondary-block.json");
        var fixture = ReplayFixtureLoader.Load(File.ReadAllText(path));
        var executor = CreateHorkSpawnExecutor(fixture, enableSpawnPlanner: false);

        var result = ReplayFixtureExecutor.Execute(
            fixture,
            executor,
            new AuthoritativeCommandServer(executor));
        var secondary = Assert.Single(
            result.FinalSnapshot.Players,
            player => player.EntityId == 8);

        Assert.Equal(CommandStatus.Accepted, Assert.Single(result.Results).Status);
        Assert.Equal(6400, secondary.Life);
        Assert.Equal(PlayerCombatMode.Block, secondary.CombatMode);
        Assert.Equal(5UL, secondary.CombatModeEndTick);
        Assert.Empty(result.FinalSnapshot.Projectiles);
        Assert.Equal(1UL, result.FinalSnapshot.Tick);
        Assert.Equal(
            fixture.Checkpoints.Select(checkpoint => checkpoint.StateSha256),
            result.Checkpoints.Select(checkpoint => checkpoint.ActualStateSha256));
    }

    [Fact]
    public void GameplayHorkDemonHorkSpawnSecondaryWarriorBlocksAtClassChance()
    {
        var path = Path.Combine(
            AppContext.BaseDirectory,
            "Fixtures",
            "gameplay-hork-spawn-secondary-warrior-block-chance.json");
        var fixture = ReplayFixtureLoader.Load(File.ReadAllText(path));
        var executor = CreateHorkSpawnExecutor(fixture, enableSpawnPlanner: false);

        var result = ReplayFixtureExecutor.Execute(
            fixture,
            executor,
            new AuthoritativeCommandServer(executor));
        var secondary = Assert.Single(
            result.FinalSnapshot.Players,
            player => player.EntityId == 8);

        Assert.Equal(CommandStatus.Accepted, Assert.Single(result.Results).Status);
        Assert.Equal(6400, secondary.Life);
        Assert.Equal(PlayerCombatMode.Block, secondary.CombatMode);
        Assert.Equal(5UL, secondary.CombatModeEndTick);
        Assert.Empty(result.FinalSnapshot.Projectiles);
        Assert.Equal(1UL, result.FinalSnapshot.Tick);
        Assert.Equal(
            fixture.Checkpoints.Select(checkpoint => checkpoint.StateSha256),
            result.Checkpoints.Select(checkpoint => checkpoint.ActualStateSha256));
    }

    [Fact]
    public void GameplayHorkDemonHorkSpawnPrimaryWarriorBlocksAtClassChance()
    {
        var fixture = LoadReplayFixture(
            "gameplay-hork-spawn-primary-warrior-block-chance.json");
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

    [Fact]
    public void GameplayHorkDemonHorkSpawnSecondaryImpactMatchesNativeLifecycle()
    {
        var path = Path.Combine(
            AppContext.BaseDirectory,
            "Fixtures",
            "gameplay-hork-spawn-secondary-impact.json");
        var fixture = ReplayFixtureLoader.Load(File.ReadAllText(path));
        var executor = CreateHorkSpawnExecutor(fixture, enableSpawnPlanner: false);

        var result = ReplayFixtureExecutor.Execute(
            fixture,
            executor,
            new AuthoritativeCommandServer(executor));
        var secondary = Assert.Single(
            result.FinalSnapshot.Players,
            player => player.EntityId == 8);

        Assert.Equal(CommandStatus.Accepted, Assert.Single(result.Results).Status);
        Assert.Equal(6336, secondary.Life);
        Assert.Equal(PlayerCombatMode.GotHit, secondary.CombatMode);
        Assert.Equal(7UL, secondary.CombatModeEndTick);
        Assert.Empty(result.FinalSnapshot.Projectiles);
        Assert.Equal(1UL, result.FinalSnapshot.Tick);
        Assert.Equal(
            fixture.Checkpoints.Select(checkpoint => checkpoint.StateSha256),
            result.Checkpoints.Select(checkpoint => checkpoint.ActualStateSha256));
    }

    [Fact]
    public void GameplayHorkDemonHorkSpawnBreaksCurrentMissileBlockingObject()
    {
        var path = Path.Combine(
            AppContext.BaseDirectory,
            "Fixtures",
            "gameplay-hork-spawn-object-break.json");
        var fixture = ReplayFixtureLoader.Load(File.ReadAllText(path));
        var executor = CreateHorkSpawnExecutor(fixture, enableSpawnPlanner: false);

        var result = ReplayFixtureExecutor.Execute(
            fixture,
            executor,
            new AuthoritativeCommandServer(executor));
        var @object = Assert.Single(result.FinalSnapshot.Objects);

        Assert.Equal(CommandStatus.Accepted, Assert.Single(result.Results).Status);
        Assert.True(@object.Destroyed);
        Assert.Empty(result.FinalSnapshot.Projectiles);
        Assert.Equal(1UL, result.FinalSnapshot.Tick);
        Assert.Equal(
            fixture.Checkpoints.Select(checkpoint => checkpoint.StateSha256),
            result.Checkpoints.Select(checkpoint => checkpoint.ActualStateSha256));
    }

    [Fact]
    public void GameplayHorkDemonHorkSpawnPrimaryBlockMatchesNativeLifecycle()
    {
        var path = Path.Combine(
            AppContext.BaseDirectory,
            "Fixtures",
            "gameplay-hork-spawn-primary-block.json");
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

    [Fact]
    public void GameplaySuccubusBloodStarAdmissionMatchesNativeLifecycle()
    {
        var path = Path.Combine(
            AppContext.BaseDirectory,
            "Fixtures",
            "gameplay-blood-star-autonomous.json");
        var fixture = ReplayFixtureLoader.Load(File.ReadAllText(path));
        Assert.Empty(fixture.InitialProjectiles);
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
            minDamage: fixture.InitialState.CombatTargetMinDamage,
            maxDamage: fixture.InitialState.CombatTargetMaxDamage,
            monsterLevel: fixture.InitialState.CombatTargetMonsterLevel,
            toHit: fixture.InitialState.CombatTargetToHit,
            nativeAi: fixture.InitialState.CombatTargetNativeAi,
            intelligence: fixture.InitialState.CombatTargetIntelligence);
        var missiles = LoadReplayMonsterMissiles(fixture, "blood-star");
        var catalog = new StoreCatalog();
        catalog.AddStore(1, []);
        var executor = new StoreSimulationExecutor(
            catalog,
            fixture.InitialState.Gold,
            fixture.InitialState.Experience,
            fixture.InitialState.Life,
            fixture.InitialState.Mana,
            startingLifeMaximum: fixture.InitialState.LifeMaximum,
            startingPositionX: fixture.InitialState.PositionX,
            startingPositionY: fixture.InitialState.PositionY,
            startingLevelId: fixture.InitialState.LevelId,
            startingCharacterLevel: fixture.InitialState.CharacterLevel,
            startingCombatTargets: [target],
            startingMonsterMissiles: missiles,
            startingRandomSeed: checked((uint)fixture.RngSeed));

        var result = ReplayFixtureExecutor.Execute(
            fixture,
            executor,
            new AuthoritativeCommandServer(executor));
        var player = Assert.Single(result.FinalSnapshot.Players);
        var projectile = Assert.Single(result.FinalSnapshot.Projectiles);

        Assert.Equal(CommandStatus.Accepted, Assert.Single(result.Results).Status);
        Assert.Equal(100, player.Life);
        Assert.Equal((int)AuthoritativeProjectileBehavior.BloodStar, projectile.Behavior);
        Assert.Equal(36U, projectile.SpellId);
        Assert.Equal(255U, projectile.RemainingTicks);
        Assert.Equal(3, projectile.OriginalDirection);
        Assert.Equal(-741440, projectile.VelocityX);
        Assert.Equal(-370720, projectile.VelocityY);
        Assert.Equal(1UL, result.FinalSnapshot.Tick);
        Assert.Equal(
            fixture.Checkpoints.Select(checkpoint => checkpoint.StateSha256),
            result.Checkpoints.Select(checkpoint => checkpoint.ActualStateSha256));
    }

    [Fact]
    public void GameplayLazarusSuccubusBloodStarAdmissionMatchesNativeLifecycle()
    {
        var path = Path.Combine(
            AppContext.BaseDirectory,
            "Fixtures",
            "gameplay-blood-star-lazarus-succubus.json");
        var fixture = ReplayFixtureLoader.Load(File.ReadAllText(path));
        Assert.Empty(fixture.InitialProjectiles);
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
            minDamage: fixture.InitialState.CombatTargetMinDamage,
            maxDamage: fixture.InitialState.CombatTargetMaxDamage,
            monsterLevel: fixture.InitialState.CombatTargetMonsterLevel,
            toHit: fixture.InitialState.CombatTargetToHit,
            nativeAi: fixture.InitialState.CombatTargetNativeAi,
            intelligence: fixture.InitialState.CombatTargetIntelligence);
        var missiles = LoadReplayMonsterMissiles(fixture, "blood-star");
        var catalog = new StoreCatalog();
        catalog.AddStore(1, []);
        var executor = new StoreSimulationExecutor(
            catalog,
            fixture.InitialState.Gold,
            fixture.InitialState.Experience,
            fixture.InitialState.Life,
            fixture.InitialState.Mana,
            startingLifeMaximum: fixture.InitialState.LifeMaximum,
            startingPositionX: fixture.InitialState.PositionX,
            startingPositionY: fixture.InitialState.PositionY,
            startingLevelId: fixture.InitialState.LevelId,
            startingCharacterLevel: fixture.InitialState.CharacterLevel,
            startingCombatTargets: [target],
            startingMonsterMissiles: missiles,
            startingRandomSeed: checked((uint)fixture.RngSeed));

        var result = ReplayFixtureExecutor.Execute(
            fixture,
            executor,
            new AuthoritativeCommandServer(executor));
        var player = Assert.Single(result.FinalSnapshot.Players);
        var projectile = Assert.Single(result.FinalSnapshot.Projectiles);

        Assert.Equal(CommandStatus.Accepted, Assert.Single(result.Results).Status);
        Assert.Equal(100, player.Life);
        Assert.Equal((int)AuthoritativeProjectileBehavior.BloodStar, projectile.Behavior);
        Assert.Equal(36U, projectile.SpellId);
        Assert.Equal(255U, projectile.RemainingTicks);
        Assert.Equal(3, projectile.OriginalDirection);
        Assert.Equal(-741440, projectile.VelocityX);
        Assert.Equal(-370720, projectile.VelocityY);
        Assert.Equal(1UL, result.FinalSnapshot.Tick);
        Assert.Equal(
            fixture.Checkpoints.Select(checkpoint => checkpoint.StateSha256),
            result.Checkpoints.Select(checkpoint => checkpoint.ActualStateSha256));
    }

}
