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
    [ReplayCheck]
    private static void GameplayGoatRangedSecondaryMonsterArrowAppliesGetHitAtImpact(ReplayFixture fixture)
    {
        var executor = CreateMonsterArrowExecutor(fixture);

        var result = ReplayFixtureExecutor.Execute(
            fixture,
            executor,
            new AuthoritativeCommandServer(executor));
        var secondary = Assert.Single(result.FinalSnapshot.Players, player => player.EntityId == 8);
        var projectile = Assert.Single(result.FinalSnapshot.Projectiles);

        Assert.Equal(CommandStatus.Accepted, Assert.Single(result.Results).Status);
        Assert.Equal(6016, secondary.Life);
        Assert.Equal(6400, secondary.LifeMaximum);
        Assert.Equal((int)AuthoritativeProjectilePhase.Impact, projectile.Phase);
        Assert.Equal(8U, projectile.TargetEntityId);
        Assert.Equal(
            fixture.Checkpoints.Select(checkpoint => checkpoint.StateSha256),
            result.Checkpoints.Select(checkpoint => checkpoint.ActualStateSha256));
    }

    [ReplayCheck]
    private static void GameplayGoatRangedCloseRetreatMatchesNativeLifecycle(ReplayFixture fixture)
    {
        var secondary = Assert.IsType<ReplaySecondaryPlayer>(fixture.InitialState.SecondaryPlayer);
        var executor = CreateMonsterArrowExecutor(fixture);

        var result = ReplayFixtureExecutor.Execute(
            fixture,
            executor,
            new AuthoritativeCommandServer(executor));
        var monster = Assert.Single(result.FinalSnapshot.Monsters);
        var secondaryState = executor.GetPlayerState(secondary.Player);

        Assert.Equal(CommandStatus.Accepted, Assert.Single(result.Results).Status);
        Assert.Equal([1U, secondary.EntityId], result.FinalSnapshot.Players.Select(player => player.EntityId));
        Assert.Equal(100, secondaryState.Life);
        Assert.Empty(result.FinalSnapshot.Projectiles);
        Assert.True(monster.Moving);
        Assert.Equal(4, monster.PositionX);
        Assert.Equal(0, monster.PositionY);
        Assert.Equal(5, monster.FuturePositionX);
        Assert.Equal(0, monster.FuturePositionY);
        Assert.Equal(1UL, result.FinalSnapshot.Tick);
        Assert.Equal(
            fixture.Checkpoints.Select(checkpoint => checkpoint.StateSha256),
            result.Checkpoints.Select(checkpoint => checkpoint.ActualStateSha256));
    }

    [ReplayCheck]
    private static void GameplayGoatRangedDelayMatchesNativeLifecycle(ReplayFixture fixture)
    {
        var secondary = Assert.IsType<ReplaySecondaryPlayer>(fixture.InitialState.SecondaryPlayer);
        var executor = CreateMonsterArrowExecutor(fixture);

        var result = ReplayFixtureExecutor.Execute(
            fixture,
            executor,
            new AuthoritativeCommandServer(executor));
        var projectile = Assert.Single(result.FinalSnapshot.Projectiles);
        var monster = Assert.Single(result.FinalSnapshot.Monsters);

        Assert.Equal(CommandStatus.Accepted, Assert.Single(result.Results).Status);
        Assert.Equal([1U, secondary.EntityId], result.FinalSnapshot.Players.Select(player => player.EntityId));
        Assert.Equal(secondary.EntityId, projectile.TargetEntityId);
        Assert.Equal((int)AuthoritativeProjectileBehavior.MonsterArrow, projectile.Behavior);
        Assert.Equal((int)AuthoritativeProjectilePhase.Travel, projectile.Phase);
        Assert.Equal(6U, projectile.RemainingTicks);
        Assert.Equal(0, monster.RangedDelayTicks);
        Assert.Equal(2UL, result.FinalSnapshot.Tick);
        Assert.Equal(
            fixture.Checkpoints.Select(checkpoint => checkpoint.StateSha256),
            result.Checkpoints.Select(checkpoint => checkpoint.ActualStateSha256));
    }

    [ReplayCheck]
    private static void GameplaySkeletonRangedCloseRetreatMatchesNativeLifecycle(ReplayFixture fixture)
    {
        var secondary = Assert.IsType<ReplaySecondaryPlayer>(fixture.InitialState.SecondaryPlayer);
        var executor = CreateMonsterArrowExecutor(fixture);

        var result = ReplayFixtureExecutor.Execute(
            fixture,
            executor,
            new AuthoritativeCommandServer(executor));
        var monster = Assert.Single(result.FinalSnapshot.Monsters);
        var secondaryState = executor.GetPlayerState(secondary.Player);

        Assert.Equal(CommandStatus.Accepted, Assert.Single(result.Results).Status);
        Assert.Equal([1U, secondary.EntityId], result.FinalSnapshot.Players.Select(player => player.EntityId));
        Assert.Equal(100, secondaryState.Life);
        Assert.Empty(result.FinalSnapshot.Projectiles);
        Assert.True(monster.Moving);
        Assert.Equal(3, monster.PositionX);
        Assert.Equal(0, monster.PositionY);
        Assert.Equal(4, monster.FuturePositionX);
        Assert.Equal(0, monster.FuturePositionY);
        Assert.Equal(0, monster.SkeletonRangedMovementIdleTicks);
        Assert.Equal(1, monster.SkeletonRangedMovementMode);
        Assert.Equal(1UL, result.FinalSnapshot.Tick);
        Assert.Equal(
            fixture.Checkpoints.Select(checkpoint => checkpoint.StateSha256),
            result.Checkpoints.Select(checkpoint => checkpoint.ActualStateSha256));
    }

    [ReplayCheck]
    private static void GameplaySkeletonRangedNativeAiSeedMatchesNativeLifecycle(ReplayFixture fixture)
    {
        var secondary = Assert.IsType<ReplaySecondaryPlayer>(fixture.InitialState.SecondaryPlayer);
        var executor = CreateMonsterArrowExecutor(fixture);

        var result = ReplayFixtureExecutor.Execute(
            fixture,
            executor,
            new AuthoritativeCommandServer(executor));
        var projectile = Assert.Single(result.FinalSnapshot.Projectiles);
        var monster = Assert.Single(result.FinalSnapshot.Monsters);

        Assert.Equal(CommandStatus.Accepted, Assert.Single(result.Results).Status);
        Assert.Equal([1U, secondary.EntityId], result.FinalSnapshot.Players.Select(player => player.EntityId));
        Assert.Equal(secondary.EntityId, projectile.TargetEntityId);
        Assert.Equal((int)AuthoritativeProjectileBehavior.MonsterArrow, projectile.Behavior);
        Assert.Equal((int)AuthoritativeProjectilePhase.Travel, projectile.Phase);
        Assert.Equal(6U, projectile.RemainingTicks);
        Assert.Equal(0, monster.RangedDelayTicks);
        Assert.Equal(1788971303U, monster.MonsterAiSeed);
        Assert.Equal(1UL, result.FinalSnapshot.Tick);
        Assert.Equal(
            fixture.Checkpoints.Select(checkpoint => checkpoint.StateSha256),
            result.Checkpoints.Select(checkpoint => checkpoint.ActualStateSha256));
    }

    [ReplayCheck]
    private static void GameplayGoatRangedNativeAiSeedMatchesNativeLifecycle(ReplayFixture fixture)
    {
        var secondary = Assert.IsType<ReplaySecondaryPlayer>(fixture.InitialState.SecondaryPlayer);
        var executor = CreateMonsterArrowExecutor(fixture);

        var result = ReplayFixtureExecutor.Execute(
            fixture,
            executor,
            new AuthoritativeCommandServer(executor));
        var projectile = Assert.Single(result.FinalSnapshot.Projectiles);
        var monster = Assert.Single(result.FinalSnapshot.Monsters);

        Assert.Equal(CommandStatus.Accepted, Assert.Single(result.Results).Status);
        Assert.Equal([1U, secondary.EntityId], result.FinalSnapshot.Players.Select(player => player.EntityId));
        Assert.Equal(secondary.EntityId, projectile.TargetEntityId);
        Assert.Equal((int)AuthoritativeProjectileBehavior.MonsterArrow, projectile.Behavior);
        Assert.Equal((int)AuthoritativeProjectilePhase.Travel, projectile.Phase);
        Assert.Equal(6U, projectile.RemainingTicks);
        Assert.Equal(10, monster.RangedDelayTicks);
        Assert.Equal(1788971303U, monster.MonsterAiSeed);
        Assert.Equal(1UL, result.FinalSnapshot.Tick);
        Assert.Equal(
            fixture.Checkpoints.Select(checkpoint => checkpoint.StateSha256),
            result.Checkpoints.Select(checkpoint => checkpoint.ActualStateSha256));
    }

    [ReplayCheck]
    private static void GameplayGoatRangedCloseNativeAiSeedMatchesNativeLifecycle(ReplayFixture fixture)
    {
        var executor = CreateMonsterArrowExecutor(fixture);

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

    [ReplayCheck]
    private static void GameplayLichMonsterMagicMatchesNativeLifecycle(ReplayFixture fixture)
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
        var missiles = LoadReplayMonsterMissiles(fixture, "monster-magic");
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
        var projectile = Assert.Single(result.FinalSnapshot.Projectiles);

        Assert.Equal(CommandStatus.Accepted, Assert.Single(result.Results).Status);
        Assert.Equal(6144, player.Life);
        Assert.Equal((int)AuthoritativeProjectileBehavior.MonsterMagic, projectile.Behavior);
        Assert.Equal(1U, projectile.SpellId);
        Assert.Equal((int)AuthoritativeDamageType.Magic, projectile.DamageType);
        Assert.Equal((int)AuthoritativeProjectilePhase.Impact, projectile.Phase);
        Assert.Equal(1U, projectile.RemainingTicks);
        Assert.Equal(27UL, result.FinalSnapshot.Tick);
        Assert.Equal(
            fixture.Checkpoints.Select(checkpoint => checkpoint.StateSha256),
            result.Checkpoints.Select(checkpoint => checkpoint.ActualStateSha256));
    }

    [ReplayCheck]
    private static void GameplayLichMonsterMagicAutonomousMultiplayerMatchesNativeLifecycle(ReplayFixture fixture)
    {
        var secondary = Assert.IsType<ReplaySecondaryPlayer>(fixture.InitialState.SecondaryPlayer);
        var executor = CreateMonsterMagicExecutor(fixture);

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
        Assert.Equal((int)AuthoritativeProjectileBehavior.MonsterMagic, projectile.Behavior);
        Assert.Equal((int)AuthoritativeProjectilePhase.Impact, projectile.Phase);
        Assert.Equal(1U, projectile.SpellId);
        Assert.Equal(1U, projectile.RemainingTicks);
        Assert.Equal(27UL, result.FinalSnapshot.Tick);
        Assert.Equal(
            fixture.Checkpoints.Select(checkpoint => checkpoint.StateSha256),
            result.Checkpoints.Select(checkpoint => checkpoint.ActualStateSha256));
    }

    [ReplayCheck]
    private static void GameplayMagmaMonsterMagicAutonomousMultiplayerMatchesNativeLifecycle(ReplayFixture fixture)
    {
        var secondary = Assert.IsType<ReplaySecondaryPlayer>(fixture.InitialState.SecondaryPlayer);
        var executor = CreateMonsterMagicExecutor(fixture, "monster-magma");

        var result = ReplayFixtureExecutor.Execute(
            fixture,
            executor,
            new AuthoritativeCommandServer(executor));
        var primary = Assert.Single(result.FinalSnapshot.Players, player => player.EntityId == 1);
        var secondaryState = executor.GetPlayerState(secondary.Player);

        Assert.Equal(CommandStatus.Accepted, Assert.Single(result.Results).Status);
        Assert.Equal(100, primary.Life);
        Assert.Equal(0, secondaryState.Life);
        Assert.Equal(2UL, result.FinalSnapshot.Tick);
        Assert.Equal(
            fixture.Checkpoints.Select(checkpoint => checkpoint.StateSha256),
            result.Checkpoints.Select(checkpoint => checkpoint.ActualStateSha256));
    }

    [ReplayCheck]
    private static void GameplayMagmaMonsterMagicSecondaryWarriorUsesClassBlockChance(ReplayFixture fixture)
    {
        var secondary = Assert.IsType<ReplaySecondaryPlayer>(fixture.InitialState.SecondaryPlayer);
        var executor = CreateMonsterMagicExecutor(fixture, "monster-magma");

        var result = ReplayFixtureExecutor.Execute(
            fixture,
            executor,
            new AuthoritativeCommandServer(executor));
        var secondaryState = executor.GetPlayerState(secondary.Player);

        Assert.Equal(CommandStatus.Accepted, Assert.Single(result.Results).Status);
        Assert.Equal(0U, secondary.CharacterClass);
        Assert.Equal(0, secondary.Dexterity);
        Assert.Equal(secondary.Life, secondaryState.Life);
        Assert.Equal(DiabloPlayerCombatMode.Block, secondaryState.CombatMode);
        Assert.Equal(6UL, secondaryState.CombatModeEndTick);
        Assert.Equal(2UL, result.FinalSnapshot.Tick);
        var projectile = Assert.Single(result.FinalSnapshot.Projectiles);
        Assert.Equal((int)AuthoritativeProjectileBehavior.MonsterMagic, projectile.Behavior);
        Assert.Equal((int)AuthoritativeProjectilePhase.Impact, projectile.Phase);
        Assert.Equal(1U, projectile.SpellId);
        Assert.Equal(1U, projectile.RemainingTicks);
        Assert.Equal(
            fixture.Checkpoints.Select(checkpoint => checkpoint.StateSha256),
            result.Checkpoints.Select(checkpoint => checkpoint.ActualStateSha256));
    }

    [ReplayCheck]
    private static void GameplayArchLichMonsterMagicAutonomousMultiplayerMatchesNativeLifecycle(ReplayFixture fixture)
    {
        var secondary = Assert.IsType<ReplaySecondaryPlayer>(fixture.InitialState.SecondaryPlayer);
        var executor = CreateMonsterMagicExecutor(fixture);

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
        Assert.Equal((int)AuthoritativeProjectileBehavior.MonsterMagic, projectile.Behavior);
        Assert.Equal((int)AuthoritativeProjectilePhase.Impact, projectile.Phase);
        Assert.Equal(1U, projectile.SpellId);
        Assert.Equal(1U, projectile.RemainingTicks);
        Assert.Equal(27UL, result.FinalSnapshot.Tick);
        Assert.Equal(
            fixture.Checkpoints.Select(checkpoint => checkpoint.StateSha256),
            result.Checkpoints.Select(checkpoint => checkpoint.ActualStateSha256));
    }

    [ReplayCheck]
    private static void GameplayMonsterMagicAliasesAutonomousMultiplayerMatchNativeLifecycle(ReplayFixture fixture)
    {
        var secondary = Assert.IsType<ReplaySecondaryPlayer>(fixture.InitialState.SecondaryPlayer);
        var executor = CreateMonsterMagicExecutor(fixture);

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
        Assert.Equal((int)AuthoritativeProjectileBehavior.MonsterMagic, projectile.Behavior);
        Assert.Equal((int)AuthoritativeProjectilePhase.Impact, projectile.Phase);
        Assert.Equal(1U, projectile.SpellId);
        Assert.Equal(1U, projectile.RemainingTicks);
        Assert.Equal(27UL, result.FinalSnapshot.Tick);
        Assert.Equal(
            fixture.Checkpoints.Select(checkpoint => checkpoint.StateSha256),
            result.Checkpoints.Select(checkpoint => checkpoint.ActualStateSha256));
    }

    [ReplayCheck]
    private static void GameplayLichMonsterMagicPrimaryAppliesGetHitAndManaShield(ReplayFixture fixture)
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
            minDamage: initial.CombatTargetMinDamage,
            maxDamage: initial.CombatTargetMaxDamage,
            monsterLevel: initial.CombatTargetMonsterLevel,
            nativeAi: initial.CombatTargetNativeAi);
        var spells = AuthoritativeSpellCatalog.LoadTsv(
            "spells.tsv",
            File.ReadAllText(Path.Combine(FindRepositoryRoot(), "server", "content", "base", "spells.tsv")));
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
            startingEquipment: initial.Equipment
                .Select(item => item.ToEquippedStoreItem())
                .ToArray(),
            startingMemorizedSpells: initial.MemorizedSpells
                .Select(spell => new MemorizedSpellState(spell.SpellId, spell.Level))
                .ToArray(),
            startingManaMaximum: initial.ManaMaximum,
            startingManaShieldActive: initial.ManaShieldActive,
            startingSpells: spells,
            startingCombatTargets: [target],
            startingMonsterMissiles: LoadReplayMonsterMissiles(fixture, "monster-magic"),
            startingRandomSeed: checked((uint)fixture.RngSeed),
            gameMode: fixture.GameMode);

        var result = ReplayFixtureExecutor.Execute(
            fixture,
            executor,
            new AuthoritativeCommandServer(executor));
        var player = Assert.Single(result.FinalSnapshot.Players);
        var projectile = Assert.Single(result.FinalSnapshot.Projectiles);

        Assert.Equal(CommandStatus.Accepted, Assert.Single(result.Results).Status);
        Assert.Equal(6400, player.Life);
        Assert.Equal(5634, player.Mana);
        Assert.True(player.ManaShieldActive);
        Assert.Equal((int)AuthoritativeProjectilePhase.Impact, projectile.Phase);
        Assert.Equal(27UL, result.FinalSnapshot.Tick);
        Assert.Equal(
            fixture.Checkpoints.Select(checkpoint => checkpoint.StateSha256),
            result.Checkpoints.Select(checkpoint => checkpoint.ActualStateSha256));
    }

    [ReplayCheck]
    private static void GameplayLichMonsterMagicPrimaryUsesWarriorBaseBlockChance(ReplayFixture fixture)
    {
        var executor = CreateMonsterMagicExecutor(fixture);

        var result = ReplayFixtureExecutor.Execute(
            fixture,
            executor,
            new AuthoritativeCommandServer(executor));
        var player = Assert.Single(result.FinalSnapshot.Players);
        var projectile = Assert.Single(result.FinalSnapshot.Projectiles);

        Assert.Equal(CommandStatus.Accepted, Assert.Single(result.Results).Status);
        Assert.Equal(6400, player.Life);
        Assert.Equal(PlayerCombatMode.Block, player.CombatMode);
        Assert.Equal(31UL, player.CombatModeEndTick);
        Assert.Equal((int)AuthoritativeProjectilePhase.Impact, projectile.Phase);
        Assert.Equal(27UL, result.FinalSnapshot.Tick);
        Assert.Equal(
            fixture.Checkpoints.Select(checkpoint => checkpoint.StateSha256),
            result.Checkpoints.Select(checkpoint => checkpoint.ActualStateSha256));
    }

    [ReplayCheck]
    private static void GameplayLichMonsterMagicPrimaryAppliesEquipmentResistanceBeforeManaShield(ReplayFixture fixture)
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
            minDamage: initial.CombatTargetMinDamage,
            maxDamage: initial.CombatTargetMaxDamage,
            monsterLevel: initial.CombatTargetMonsterLevel,
            nativeAi: initial.CombatTargetNativeAi);
        var spells = AuthoritativeSpellCatalog.LoadTsv(
            "spells.tsv",
            File.ReadAllText(Path.Combine(FindRepositoryRoot(), "server", "content", "base", "spells.tsv")));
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
            startingEquipment: initial.Equipment
                .Select(item => item.ToEquippedStoreItem())
                .ToArray(),
            startingMemorizedSpells: initial.MemorizedSpells
                .Select(spell => new MemorizedSpellState(spell.SpellId, spell.Level))
                .ToArray(),
            startingManaMaximum: initial.ManaMaximum,
            startingManaShieldActive: initial.ManaShieldActive,
            startingSpells: spells,
            startingCombatTargets: [target],
            startingMonsterMissiles: LoadReplayMonsterMissiles(fixture, "monster-magic"),
            startingRandomSeed: checked((uint)fixture.RngSeed),
            gameMode: fixture.GameMode);

        var result = ReplayFixtureExecutor.Execute(
            fixture,
            executor,
            new AuthoritativeCommandServer(executor));
        var player = Assert.Single(result.FinalSnapshot.Players);
        var projectile = Assert.Single(result.FinalSnapshot.Projectiles);

        Assert.Equal(CommandStatus.Accepted, Assert.Single(result.Results).Status);
        Assert.Equal(6400, player.Life);
        Assert.Equal(5817, player.Mana);
        Assert.True(player.ManaShieldActive);
        Assert.Equal((int)AuthoritativeProjectilePhase.Impact, projectile.Phase);
        Assert.Equal(27UL, result.FinalSnapshot.Tick);
        Assert.Equal(
            fixture.Checkpoints.Select(checkpoint => checkpoint.StateSha256),
            result.Checkpoints.Select(checkpoint => checkpoint.ActualStateSha256));
    }

    [ReplayCheck]
    private static void GameplayLichMonsterMagicPrimaryAppliesNaturalResistanceBeforeManaShield(ReplayFixture fixture)
    {
        var executor = CreateMonsterMagicExecutor(fixture);

        var result = ReplayFixtureExecutor.Execute(
            fixture,
            executor,
            new AuthoritativeCommandServer(executor));
        var player = Assert.Single(result.FinalSnapshot.Players);
        var projectile = Assert.Single(result.FinalSnapshot.Projectiles);

        Assert.Equal(CommandStatus.Accepted, Assert.Single(result.Results).Status);
        Assert.Equal(6400, player.Life);
        Assert.Equal(5780, player.Mana);
        Assert.True(player.ManaShieldActive);
        Assert.Equal((int)AuthoritativeProjectilePhase.Impact, projectile.Phase);
        Assert.Equal(27UL, result.FinalSnapshot.Tick);
        Assert.Equal(
            fixture.Checkpoints.Select(checkpoint => checkpoint.StateSha256),
            result.Checkpoints.Select(checkpoint => checkpoint.ActualStateSha256));
    }

    [ReplayCheck]
    private static void GameplayLichMonsterMagicBlocksOnPrimaryParticipant(ReplayFixture fixture)
    {
        var executor = CreateMonsterMagicExecutor(fixture);

        var result = ReplayFixtureExecutor.Execute(
            fixture,
            executor,
            new AuthoritativeCommandServer(executor));
        var player = Assert.Single(result.FinalSnapshot.Players);
        var projectile = Assert.Single(result.FinalSnapshot.Projectiles);

        Assert.Equal(CommandStatus.Accepted, Assert.Single(result.Results).Status);
        Assert.Equal(6400, player.Life);
        Assert.Equal(6000, player.Mana);
        Assert.Equal(PlayerCombatMode.Block, player.CombatMode);
        Assert.Equal(31UL, player.CombatModeEndTick);
        Assert.Equal((int)AuthoritativeProjectilePhase.Impact, projectile.Phase);
        Assert.Equal(27UL, result.FinalSnapshot.Tick);
        Assert.Equal(
            fixture.Checkpoints.Select(checkpoint => checkpoint.StateSha256),
            result.Checkpoints.Select(checkpoint => checkpoint.ActualStateSha256));
    }

    [ReplayCheck]
    private static void GameplayLichMonsterMagicMonkBlocksWithoutEquipment(ReplayFixture fixture)
    {
        var executor = CreateMonsterMagicExecutor(fixture);

        var result = ReplayFixtureExecutor.Execute(
            fixture,
            executor,
            new AuthoritativeCommandServer(executor));
        var player = Assert.Single(result.FinalSnapshot.Players);
        var projectile = Assert.Single(result.FinalSnapshot.Projectiles);

        Assert.Equal(CommandStatus.Accepted, Assert.Single(result.Results).Status);
        Assert.Equal(6400, player.Life);
        Assert.Equal(6000, player.Mana);
        Assert.Equal(PlayerCombatMode.Block, player.CombatMode);
        Assert.Equal(31UL, player.CombatModeEndTick);
        Assert.Equal((int)AuthoritativeProjectilePhase.Impact, projectile.Phase);
        Assert.Equal(27UL, result.FinalSnapshot.Tick);
        Assert.Equal(
            fixture.Checkpoints.Select(checkpoint => checkpoint.StateSha256),
            result.Checkpoints.Select(checkpoint => checkpoint.ActualStateSha256));
    }

    [ReplayCheck]
    private static void GameplayLichMonsterMagicMonkBlocksWithOneHandedWeapon(ReplayFixture fixture)
    {
        var executor = CreateMonsterMagicExecutor(fixture);

        var result = ReplayFixtureExecutor.Execute(
            fixture,
            executor,
            new AuthoritativeCommandServer(executor));
        var player = Assert.Single(result.FinalSnapshot.Players);
        var projectile = Assert.Single(result.FinalSnapshot.Projectiles);

        Assert.Equal(CommandStatus.Accepted, Assert.Single(result.Results).Status);
        Assert.Equal(6400, player.Life);
        Assert.Equal(6000, player.Mana);
        Assert.Equal(PlayerCombatMode.Block, player.CombatMode);
        Assert.Equal(31UL, player.CombatModeEndTick);
        Assert.Equal((int)AuthoritativeProjectilePhase.Impact, projectile.Phase);
        Assert.Equal(27UL, result.FinalSnapshot.Tick);
        Assert.Equal(
            fixture.Checkpoints.Select(checkpoint => checkpoint.StateSha256),
            result.Checkpoints.Select(checkpoint => checkpoint.ActualStateSha256));
    }

    [ReplayCheck]
    private static void GameplayLichMonsterMagicMonkDoesNotBlockWithTwoHandedWeapon(ReplayFixture fixture)
    {
        var executor = CreateMonsterMagicExecutor(fixture);

        var result = ReplayFixtureExecutor.Execute(
            fixture,
            executor,
            new AuthoritativeCommandServer(executor));
        var player = Assert.Single(result.FinalSnapshot.Players);
        var projectile = Assert.Single(result.FinalSnapshot.Projectiles);

        Assert.Equal(CommandStatus.Accepted, Assert.Single(result.Results).Status);
        Assert.Equal(6144, player.Life);
        Assert.Equal(6000, player.Mana);
        Assert.Equal(PlayerCombatMode.GotHit, player.CombatMode);
        Assert.Equal(33UL, player.CombatModeEndTick);
        Assert.Equal((int)AuthoritativeProjectilePhase.Impact, projectile.Phase);
        Assert.Equal(27UL, result.FinalSnapshot.Tick);
        Assert.Equal(
            fixture.Checkpoints.Select(checkpoint => checkpoint.StateSha256),
            result.Checkpoints.Select(checkpoint => checkpoint.ActualStateSha256));
    }

    [ReplayCheck]
    private static void GameplayLichMonsterMagicMissPreservesProjectileAndPlayerState(ReplayFixture fixture)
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
        var missiles = LoadReplayMonsterMissiles(fixture, "monster-magic");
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
        var projectile = Assert.Single(result.FinalSnapshot.Projectiles);

        Assert.Equal(CommandStatus.Accepted, Assert.Single(result.Results).Status);
        Assert.Equal(6400, player.Life);
        Assert.Equal((int)AuthoritativeProjectileBehavior.MonsterMagic, projectile.Behavior);
        Assert.Equal((int)AuthoritativeProjectilePhase.Travel, projectile.Phase);
        Assert.Equal(229U, projectile.RemainingTicks);
        Assert.Equal(1U, projectile.LastCollisionTargetEntityId);
        Assert.Equal(27UL, result.FinalSnapshot.Tick);
        Assert.Equal(
            fixture.Checkpoints.Select(checkpoint => checkpoint.StateSha256),
            result.Checkpoints.Select(checkpoint => checkpoint.ActualStateSha256));
    }

    [ReplayCheck]
    private static void GameplayAcidProjectileSplatAndPuddleLifecycleMatchesNative(ReplayFixture fixture)
    {
        var executor = CreateAcidReplayExecutor(fixture);

        var result = ReplayFixtureExecutor.Execute(
            fixture,
            executor,
            new AuthoritativeCommandServer(executor));

        Assert.Equal(CommandStatus.Accepted, Assert.Single(result.Results).Status);
        var player = Assert.Single(result.FinalSnapshot.Players);
        Assert.Equal(6400, player.Life);
        Assert.Empty(result.FinalSnapshot.Projectiles);
        Assert.Equal(4UL, result.FinalSnapshot.Tick);
        Assert.Equal(
            fixture.Checkpoints.Select(checkpoint => checkpoint.StateSha256),
            result.Checkpoints.Select(checkpoint => checkpoint.ActualStateSha256));
    }

    [ReplayCheck]
    private static void GameplayAcidAutonomousMultiplayerMatchesNativeLifecycle(ReplayFixture fixture)
    {
        var secondary = Assert.IsType<ReplaySecondaryPlayer>(fixture.InitialState.SecondaryPlayer);
        var executor = CreateAcidReplayExecutor(fixture);

        var result = ReplayFixtureExecutor.Execute(
            fixture,
            executor,
            new AuthoritativeCommandServer(executor));
        var primary = Assert.Single(result.FinalSnapshot.Players, player => player.EntityId == 1);
        var secondaryState = executor.GetPlayerState(secondary.Player);
        Assert.Equal(CommandStatus.Accepted, Assert.Single(result.Results).Status);
        Assert.Equal(6400, primary.Life);
        Assert.Equal(6144, secondaryState.Life);
        Assert.Equal(5UL, result.FinalSnapshot.Tick);
        var puddle = Assert.Single(result.FinalSnapshot.Projectiles);
        Assert.Equal((int)AuthoritativeProjectileBehavior.AcidPuddle, puddle.Behavior);
        Assert.Equal(7, puddle.PositionX);
        Assert.Equal(1, puddle.PositionY);
        Assert.Equal(2U, puddle.RemainingTicks);
        Assert.Equal(
            fixture.Checkpoints.Select(checkpoint => checkpoint.StateSha256),
            result.Checkpoints.Select(checkpoint => checkpoint.ActualStateSha256));
    }

    [ReplayCheck]
    private static void GameplayAcidUniqueAutonomousMultiplayerMatchesNativeLifecycle(ReplayFixture fixture)
    {
        var secondary = Assert.IsType<ReplaySecondaryPlayer>(fixture.InitialState.SecondaryPlayer);
        var executor = CreateAcidReplayExecutor(fixture);

        var result = ReplayFixtureExecutor.Execute(
            fixture,
            executor,
            new AuthoritativeCommandServer(executor));
        var primary = Assert.Single(result.FinalSnapshot.Players, player => player.EntityId == 1);
        var secondaryState = executor.GetPlayerState(secondary.Player);

        Assert.Equal(CommandStatus.Accepted, Assert.Single(result.Results).Status);
        Assert.Equal(6400, primary.Life);
        Assert.Equal(6400, secondaryState.Life);
        Assert.Equal(1UL, result.FinalSnapshot.Tick);
        var projectile = Assert.Single(result.FinalSnapshot.Projectiles);
        Assert.Equal((int)AuthoritativeProjectileBehavior.Acid, projectile.Behavior);
        Assert.Equal(secondary.EntityId, projectile.TargetEntityId);
        Assert.Equal(8, projectile.PositionX);
        Assert.Equal(0, projectile.PositionY);
        Assert.Equal(
            fixture.Checkpoints.Select(checkpoint => checkpoint.StateSha256),
            result.Checkpoints.Select(checkpoint => checkpoint.ActualStateSha256));
    }

    [ReplayCheck]
    private static void GameplayAcidUniqueProjectileSplatAndPuddleLifecycleMatchesNative(ReplayFixture fixture)
    {
        var executor = CreateAcidReplayExecutor(fixture);

        var result = ReplayFixtureExecutor.Execute(
            fixture,
            executor,
            new AuthoritativeCommandServer(executor));

        Assert.Equal(CommandStatus.Accepted, Assert.Single(result.Results).Status);
        var player = Assert.Single(result.FinalSnapshot.Players);
        Assert.Equal(6400, player.Life);
        Assert.Empty(result.FinalSnapshot.Projectiles);
        Assert.Equal(4UL, result.FinalSnapshot.Tick);
        Assert.Equal(
            fixture.Checkpoints.Select(checkpoint => checkpoint.StateSha256),
            result.Checkpoints.Select(checkpoint => checkpoint.ActualStateSha256));
    }

    [ReplayCheck]
    private static void GameplayAcidAliasesRoutePuddleLifecycleToSecondaryParticipant(ReplayFixture fixture)
    {
        var secondary = Assert.IsType<ReplaySecondaryPlayer>(fixture.InitialState.SecondaryPlayer);
        var executor = CreateAcidReplayExecutor(fixture);

        var result = ReplayFixtureExecutor.Execute(
            fixture,
            executor,
            new AuthoritativeCommandServer(executor));
        var secondaryState = executor.GetPlayerState(secondary.Player);

        Assert.Equal(CommandStatus.Accepted, Assert.Single(result.Results).Status);
        Assert.Equal([1U, secondary.EntityId], result.FinalSnapshot.Players.Select(player => player.EntityId));
        Assert.Equal(0, result.FinalSnapshot.Players[0].Life);
        Assert.Equal(6336, secondaryState.Life);
        Assert.Equal(4UL, result.FinalSnapshot.Tick);
        Assert.Equal(
            fixture.Checkpoints.Select(checkpoint => checkpoint.StateSha256),
            result.Checkpoints.Select(checkpoint => checkpoint.ActualStateSha256));
    }

    [ReplayCheck]
    private static void GameplayAcidPuddleSecondaryImpactAppliesEquipmentBeforeDamage(ReplayFixture fixture)
    {
        var secondary = Assert.IsType<ReplaySecondaryPlayer>(fixture.InitialState.SecondaryPlayer);
        var executor = CreateAcidReplayExecutor(fixture);

        var result = ReplayFixtureExecutor.Execute(
            fixture,
            executor,
            new AuthoritativeCommandServer(executor));
        var secondaryState = executor.GetPlayerState(secondary.Player);
        var puddle = Assert.Single(result.FinalSnapshot.Projectiles);

        Assert.Equal(CommandStatus.Accepted, Assert.Single(result.Results).Status);
        Assert.Equal(0, result.FinalSnapshot.Players[0].Life);
        Assert.Equal(6112, secondaryState.Life);
        Assert.Equal((int)AuthoritativeProjectileBehavior.AcidPuddle, puddle.Behavior);
        Assert.Equal(1U, puddle.RemainingTicks);
        Assert.Equal(4UL, result.FinalSnapshot.Tick);
        Assert.Equal(
            fixture.Checkpoints.Select(checkpoint => checkpoint.StateSha256),
            result.Checkpoints.Select(checkpoint => checkpoint.ActualStateSha256));
    }

    [ReplayCheck]
    private static void GameplayAcidPrimaryImpactAppliesEquipmentBeforeManaShield(ReplayFixture fixture)
    {
        var executor = CreateAcidReplayExecutor(fixture);

        var result = ReplayFixtureExecutor.Execute(
            fixture,
            executor,
            new AuthoritativeCommandServer(executor));
        var player = Assert.Single(result.FinalSnapshot.Players);

        Assert.Equal(CommandStatus.Accepted, Assert.Single(result.Results).Status);
        Assert.Equal(6400, player.Life);
        Assert.Equal(5908, player.Mana);
        Assert.True(player.ManaShieldActive);
        Assert.Empty(result.FinalSnapshot.Projectiles);
        Assert.Equal(4UL, result.FinalSnapshot.Tick);
        Assert.Equal(
            fixture.Checkpoints.Select(checkpoint => checkpoint.StateSha256),
            result.Checkpoints.Select(checkpoint => checkpoint.ActualStateSha256));
    }

    [ReplayCheck]
    private static void GameplayAcidPuddlePrimaryImpactAppliesEquipmentBeforeManaShield(ReplayFixture fixture)
    {
        var executor = CreateAcidReplayExecutor(fixture);

        var result = ReplayFixtureExecutor.Execute(
            fixture,
            executor,
            new AuthoritativeCommandServer(executor));
        var player = Assert.Single(result.FinalSnapshot.Players);
        var puddle = Assert.Single(result.FinalSnapshot.Projectiles);

        Assert.Equal(CommandStatus.Accepted, Assert.Single(result.Results).Status);
        Assert.Equal(6400, player.Life);
        Assert.Equal(5724, player.Mana);
        Assert.True(player.ManaShieldActive);
        Assert.Equal((int)AuthoritativeProjectileBehavior.AcidPuddle, puddle.Behavior);
        Assert.Equal(1U, puddle.RemainingTicks);
        Assert.Equal(4UL, result.FinalSnapshot.Tick);
        Assert.Equal(
            fixture.Checkpoints.Select(checkpoint => checkpoint.StateSha256),
            result.Checkpoints.Select(checkpoint => checkpoint.ActualStateSha256));
    }

    [ReplayCheck]
    private static void GameplayAcidPuddleBreaksOccupiedBreakableObject(ReplayFixture fixture)
    {
        var executor = CreateAcidReplayExecutor(fixture);

        var result = ReplayFixtureExecutor.Execute(
            fixture,
            executor,
            new AuthoritativeCommandServer(executor));
        var @object = Assert.Single(result.FinalSnapshot.Objects);
        var puddle = Assert.Single(result.FinalSnapshot.Projectiles);

        Assert.Equal(CommandStatus.Accepted, Assert.Single(result.Results).Status);
        Assert.True(@object.Destroyed);
        Assert.Equal((int)AuthoritativeProjectileBehavior.AcidPuddle, puddle.Behavior);
        Assert.Equal((int)AuthoritativeProjectilePhase.Impact, puddle.Phase);
        Assert.Equal(1U, puddle.RemainingTicks);
        Assert.Equal(2UL, result.FinalSnapshot.Tick);
        Assert.Equal(
            fixture.Checkpoints.Select(checkpoint => checkpoint.StateSha256),
            result.Checkpoints.Select(checkpoint => checkpoint.ActualStateSha256));
    }

    [ReplayCheck]
    private static void GameplayLichMonsterMagicRoutesImpactToSecondaryParticipant(ReplayFixture fixture)
    {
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
        var missiles = LoadReplayMonsterMissiles(fixture, "monster-magic");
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
        Assert.Equal(6144, secondaryState.Life);
        Assert.Equal((int)AuthoritativeProjectileBehavior.MonsterMagic, projectile.Behavior);
        Assert.Equal(secondary.EntityId, projectile.TargetEntityId);
        Assert.Equal((int)AuthoritativeProjectilePhase.Impact, projectile.Phase);
        Assert.Equal(1U, projectile.RemainingTicks);
        Assert.Equal(27UL, result.FinalSnapshot.Tick);
        Assert.Equal(
            fixture.Checkpoints.Select(checkpoint => checkpoint.StateSha256),
            result.Checkpoints.Select(checkpoint => checkpoint.ActualStateSha256));
    }

    [ReplayCheck]
    private static void GameplayMonsterMagicAliasesRouteImpactToSecondaryParticipant(ReplayFixture fixture)
    {
        var secondary = Assert.IsType<ReplaySecondaryPlayer>(fixture.InitialState.SecondaryPlayer);
        var executor = CreateMonsterMagicExecutor(fixture);

        var result = ReplayFixtureExecutor.Execute(
            fixture,
            executor,
            new AuthoritativeCommandServer(executor));
        var secondaryState = executor.GetPlayerState(secondary.Player);
        var projectile = Assert.Single(result.FinalSnapshot.Projectiles);

        Assert.Equal(CommandStatus.Accepted, Assert.Single(result.Results).Status);
        Assert.Equal([1U, secondary.EntityId], result.FinalSnapshot.Players.Select(player => player.EntityId));
        Assert.Equal(0, result.FinalSnapshot.Players[0].Life);
        Assert.Equal(6144, secondaryState.Life);
        Assert.Equal((int)AuthoritativeProjectileBehavior.MonsterMagic, projectile.Behavior);
        Assert.Equal(secondary.EntityId, projectile.TargetEntityId);
        Assert.Equal((int)AuthoritativeProjectilePhase.Impact, projectile.Phase);
        Assert.Equal(1U, projectile.RemainingTicks);
        Assert.Equal(27UL, result.FinalSnapshot.Tick);
        Assert.Equal(
            fixture.Checkpoints.Select(checkpoint => checkpoint.StateSha256),
            result.Checkpoints.Select(checkpoint => checkpoint.ActualStateSha256));
    }

    [ReplayCheck]
    private static void GameplayLichMonsterMagicAppliesSecondaryGetHitAtImpact(ReplayFixture fixture)
    {
        var secondary = Assert.IsType<ReplaySecondaryPlayer>(fixture.InitialState.SecondaryPlayer);
        var executor = CreateMonsterMagicExecutor(fixture);

        var result = ReplayFixtureExecutor.Execute(
            fixture,
            executor,
            new AuthoritativeCommandServer(executor));
        var secondaryState = executor.GetPlayerState(secondary.Player);
        var projectile = Assert.Single(result.FinalSnapshot.Projectiles);

        Assert.Equal(CommandStatus.Accepted, Assert.Single(result.Results).Status);
        Assert.Equal([1U, secondary.EntityId], result.FinalSnapshot.Players.Select(player => player.EntityId));
        Assert.Equal(0, result.FinalSnapshot.Players[0].Life);
        Assert.Equal(6016, secondaryState.Life);
        Assert.Equal((int)AuthoritativeProjectileBehavior.MonsterMagic, projectile.Behavior);
        Assert.Equal(secondary.EntityId, projectile.TargetEntityId);
        Assert.Equal((int)AuthoritativeProjectilePhase.Impact, projectile.Phase);
        Assert.Equal(1U, projectile.RemainingTicks);
        Assert.Equal(27UL, result.FinalSnapshot.Tick);
        Assert.Equal(
            fixture.Checkpoints.Select(checkpoint => checkpoint.StateSha256),
            result.Checkpoints.Select(checkpoint => checkpoint.ActualStateSha256));
    }

    [ReplayCheck]
    private static void GameplayLichMonsterMagicAppliesSecondaryResistanceAtImpact(ReplayFixture fixture)
    {
        var secondary = Assert.IsType<ReplaySecondaryPlayer>(fixture.InitialState.SecondaryPlayer);
        var executor = CreateMonsterMagicExecutor(fixture);

        var result = ReplayFixtureExecutor.Execute(
            fixture,
            executor,
            new AuthoritativeCommandServer(executor));
        var secondaryState = executor.GetPlayerState(secondary.Player);
        var projectile = Assert.Single(result.FinalSnapshot.Projectiles);

        Assert.Equal(CommandStatus.Accepted, Assert.Single(result.Results).Status);
        Assert.Equal([1U, secondary.EntityId], result.FinalSnapshot.Players.Select(player => player.EntityId));
        Assert.Equal(0, result.FinalSnapshot.Players[0].Life);
        Assert.Equal(6400, secondaryState.Life);
        Assert.Equal(5878, secondaryState.Mana);
        Assert.True(secondaryState.ManaShieldActive);
        Assert.Equal((int)AuthoritativeProjectileBehavior.MonsterMagic, projectile.Behavior);
        Assert.Equal(secondary.EntityId, projectile.TargetEntityId);
        Assert.Equal((int)AuthoritativeProjectilePhase.Impact, projectile.Phase);
        Assert.Equal(1U, projectile.RemainingTicks);
        Assert.Equal(27UL, result.FinalSnapshot.Tick);
        Assert.Equal(
            fixture.Checkpoints.Select(checkpoint => checkpoint.StateSha256),
            result.Checkpoints.Select(checkpoint => checkpoint.ActualStateSha256));
    }

    [ReplayCheck]
    private static void GameplayLichMonsterMagicBlocksOnSecondaryParticipant(ReplayFixture fixture)
    {
        var secondary = Assert.IsType<ReplaySecondaryPlayer>(fixture.InitialState.SecondaryPlayer);
        var executor = CreateMonsterMagicExecutor(fixture);

        var result = ReplayFixtureExecutor.Execute(
            fixture,
            executor,
            new AuthoritativeCommandServer(executor));
        var secondaryState = executor.GetPlayerState(secondary.Player);
        var projectile = Assert.Single(result.FinalSnapshot.Projectiles);

        Assert.Equal(CommandStatus.Accepted, Assert.Single(result.Results).Status);
        Assert.Equal([1U, secondary.EntityId], result.FinalSnapshot.Players.Select(player => player.EntityId));
        Assert.Equal(0, result.FinalSnapshot.Players[0].Life);
        Assert.Equal(6400, secondaryState.Life);
        Assert.Equal(DiabloPlayerCombatMode.Block, secondaryState.CombatMode);
        Assert.Equal(31UL, secondaryState.CombatModeEndTick);
        Assert.Equal((int)AuthoritativeProjectileBehavior.MonsterMagic, projectile.Behavior);
        Assert.Equal(secondary.EntityId, projectile.TargetEntityId);
        Assert.Equal((int)AuthoritativeProjectilePhase.Impact, projectile.Phase);
        Assert.Equal(1U, projectile.RemainingTicks);
        Assert.Equal(27UL, result.FinalSnapshot.Tick);
        Assert.Equal(
            fixture.Checkpoints.Select(checkpoint => checkpoint.StateSha256),
            result.Checkpoints.Select(checkpoint => checkpoint.ActualStateSha256));
    }

    [ReplayCheck]
    private static void GameplayLichMonsterMagicMonkBlocksOnSecondaryParticipantWithoutEquipment(ReplayFixture fixture)
    {
        var secondary = Assert.IsType<ReplaySecondaryPlayer>(fixture.InitialState.SecondaryPlayer);
        var executor = CreateMonsterMagicExecutor(fixture);

        var result = ReplayFixtureExecutor.Execute(
            fixture,
            executor,
            new AuthoritativeCommandServer(executor));
        var secondaryState = executor.GetPlayerState(secondary.Player);
        var projectile = Assert.Single(result.FinalSnapshot.Projectiles);

        Assert.Equal(CommandStatus.Accepted, Assert.Single(result.Results).Status);
        Assert.Equal([1U, secondary.EntityId], result.FinalSnapshot.Players.Select(player => player.EntityId));
        Assert.Equal(0, result.FinalSnapshot.Players[0].Life);
        Assert.Equal(6400, secondaryState.Life);
        Assert.Equal(DiabloPlayerCombatMode.Block, secondaryState.CombatMode);
        Assert.Equal(31UL, secondaryState.CombatModeEndTick);
        Assert.Equal((int)AuthoritativeProjectileBehavior.MonsterMagic, projectile.Behavior);
        Assert.Equal(secondary.EntityId, projectile.TargetEntityId);
        Assert.Equal((int)AuthoritativeProjectilePhase.Impact, projectile.Phase);
        Assert.Equal(1U, projectile.RemainingTicks);
        Assert.Equal(27UL, result.FinalSnapshot.Tick);
        Assert.Equal(
            fixture.Checkpoints.Select(checkpoint => checkpoint.StateSha256),
            result.Checkpoints.Select(checkpoint => checkpoint.ActualStateSha256));
    }

    [ReplayCheck]
    private static void GameplayAcidAliasesRouteAutonomousProjectileToPrimaryParticipant(
        ReplayFixture fixture,
        AuthoritativeProjectileBehavior expectedBehavior,
        uint expectedTargetEntityId,
        int expectedPositionX,
        int expectedPositionY,
        uint expectedRemainingTicks,
        int expectedLife,
        ulong expectedTick)
    {
        var executor = CreateAcidReplayExecutor(fixture);

        var result = ReplayFixtureExecutor.Execute(
            fixture,
            executor,
            new AuthoritativeCommandServer(executor));
        var player = Assert.Single(result.FinalSnapshot.Players);
        var projectile = Assert.Single(result.FinalSnapshot.Projectiles);
        Assert.Equal(CommandStatus.Accepted, Assert.Single(result.Results).Status);
        Assert.Equal(expectedLife, player.Life);
        Assert.Equal((int)expectedBehavior, projectile.Behavior);
        Assert.Equal(expectedTargetEntityId, projectile.TargetEntityId);
        Assert.Equal(expectedPositionX, projectile.PositionX);
        Assert.Equal(expectedPositionY, projectile.PositionY);
        Assert.Equal(expectedRemainingTicks, projectile.RemainingTicks);
        Assert.Equal(expectedTick, result.FinalSnapshot.Tick);
        Assert.Equal(
            fixture.Checkpoints.Select(checkpoint => checkpoint.StateSha256),
            result.Checkpoints.Select(checkpoint => checkpoint.ActualStateSha256));
    }

    [ReplayCheck]
    private static void GameplayLichMonsterMagicWarriorBlocksOnSecondaryParticipantAtClassChance(ReplayFixture fixture)
    {
        var secondary = Assert.IsType<ReplaySecondaryPlayer>(fixture.InitialState.SecondaryPlayer);
        var executor = CreateMonsterMagicExecutor(fixture);

        var result = ReplayFixtureExecutor.Execute(
            fixture,
            executor,
            new AuthoritativeCommandServer(executor));
        var secondaryState = executor.GetPlayerState(secondary.Player);
        var projectile = Assert.Single(result.FinalSnapshot.Projectiles);

        Assert.Equal(CommandStatus.Accepted, Assert.Single(result.Results).Status);
        Assert.Equal([1U, secondary.EntityId], result.FinalSnapshot.Players.Select(player => player.EntityId));
        Assert.Equal(0, result.FinalSnapshot.Players[0].Life);
        Assert.Equal(6400, secondaryState.Life);
        Assert.Equal(DiabloPlayerCombatMode.Block, secondaryState.CombatMode);
        Assert.Equal(31UL, secondaryState.CombatModeEndTick);
        Assert.Equal((int)AuthoritativeProjectileBehavior.MonsterMagic, projectile.Behavior);
        Assert.Equal(secondary.EntityId, projectile.TargetEntityId);
        Assert.Equal((int)AuthoritativeProjectilePhase.Impact, projectile.Phase);
        Assert.Equal(1U, projectile.RemainingTicks);
        Assert.Equal(27UL, result.FinalSnapshot.Tick);
        Assert.Equal(
            fixture.Checkpoints.Select(checkpoint => checkpoint.StateSha256),
            result.Checkpoints.Select(checkpoint => checkpoint.ActualStateSha256));
    }

    [ReplayCheck]
    private static void GameplayStormThinLightningPrimaryWarriorBlockChanceMatchesNativeLifecycle(ReplayFixture fixture)
    {
        var executor = CreateStormExecutor(fixture);

        var result = ReplayFixtureExecutor.Execute(
            fixture,
            executor,
            new AuthoritativeCommandServer(executor));
        var player = Assert.Single(result.FinalSnapshot.Players);
        var controller = Assert.Single(
            result.FinalSnapshot.Projectiles,
            projectile => projectile.Behavior == (int)AuthoritativeProjectileBehavior.Lightning);

        Assert.Equal(CommandStatus.Accepted, Assert.Single(result.Results).Status);
        Assert.Equal(6400, player.Life);
        Assert.Equal(PlayerCombatMode.Block, player.CombatMode);
        Assert.Equal(7UL, player.CombatModeEndTick);
        Assert.Equal(1U, controller.TargetEntityId);
        Assert.Equal(4UL, result.FinalSnapshot.Tick);
        Assert.Equal(
            fixture.Checkpoints.Select(checkpoint => checkpoint.StateSha256),
            result.Checkpoints.Select(checkpoint => checkpoint.ActualStateSha256));
    }

    [ReplayCheck]
    private static void GameplayStormThinLightningSecondaryWarriorBlockChanceMatchesNativeLifecycle(ReplayFixture fixture)
    {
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
        Assert.Equal(0U, secondary.CharacterClass);
        Assert.Equal(0, secondary.Dexterity);
        Assert.Equal(6400, secondaryState.Life);
        Assert.Equal(DiabloPlayerCombatMode.Block, secondaryState.CombatMode);
        Assert.Equal(7UL, secondaryState.CombatModeEndTick);
        Assert.Equal(secondary.EntityId, controller.TargetEntityId);
        Assert.Equal(4UL, result.FinalSnapshot.Tick);
        Assert.Equal(
            fixture.Checkpoints.Select(checkpoint => checkpoint.StateSha256),
            result.Checkpoints.Select(checkpoint => checkpoint.ActualStateSha256));
    }

    [ReplayCheck]
    private static void GameplayMonsterMagicAliasesWarriorBlockOnSecondaryParticipantAtClassChance(ReplayFixture fixture)
    {
        var secondary = Assert.IsType<ReplaySecondaryPlayer>(fixture.InitialState.SecondaryPlayer);
        var executor = CreateMonsterMagicExecutor(fixture);

        var result = ReplayFixtureExecutor.Execute(
            fixture,
            executor,
            new AuthoritativeCommandServer(executor));
        var secondaryState = executor.GetPlayerState(secondary.Player);
        var projectile = Assert.Single(result.FinalSnapshot.Projectiles);

        Assert.Equal(CommandStatus.Accepted, Assert.Single(result.Results).Status);
        Assert.Equal(0U, secondary.CharacterClass);
        Assert.Equal(0, secondary.Dexterity);
        Assert.Equal(6400, secondaryState.Life);
        Assert.Equal(DiabloPlayerCombatMode.Block, secondaryState.CombatMode);
        Assert.Equal(31UL, secondaryState.CombatModeEndTick);
        Assert.Equal((int)AuthoritativeProjectileBehavior.MonsterMagic, projectile.Behavior);
        Assert.Equal(secondary.EntityId, projectile.TargetEntityId);
        Assert.Equal((int)AuthoritativeProjectilePhase.Impact, projectile.Phase);
        Assert.Equal(1U, projectile.RemainingTicks);
        Assert.Equal(27UL, result.FinalSnapshot.Tick);
        Assert.Equal(
            fixture.Checkpoints.Select(checkpoint => checkpoint.StateSha256),
            result.Checkpoints.Select(checkpoint => checkpoint.ActualStateSha256));
    }

    [ReplayCheck]
    private static void GameplayMultiplayerMonsterArrowRoutesImpactToSecondaryParticipant(ReplayFixture fixture)
    {
        var target = new AuthoritativeCombatTarget(
            fixture.InitialState.CombatTargetEntityId,
            fixture.InitialState.CombatTargetPositionX,
            fixture.InitialState.CombatTargetPositionY,
            fixture.InitialState.CombatTargetHitPoints,
            maxHitPoints: fixture.InitialState.CombatTargetMaxHitPoints,
            levelId: fixture.InitialState.CombatTargetLevelId,
            monsterLevel: fixture.InitialState.CombatTargetMonsterLevel);
        var definition = Assert.Single(fixture.InitialProjectiles);
        var projectile = new AuthoritativeProjectile(
            definition.EntityId,
            definition.SourceEntityId,
            definition.TargetEntityId,
            definition.SpellId,
            definition.LevelId,
            definition.PositionX,
            definition.PositionY,
            definition.TargetX,
            definition.TargetY,
            definition.Damage,
            (AuthoritativeDamageType)definition.DamageType,
            definition.AreaRadius,
            definition.RemainingTicks,
            allowZeroSpellId: true) {
            Behavior = (AuthoritativeProjectileBehavior)definition.Behavior,
            Phase = (AuthoritativeProjectilePhase)definition.Phase,
            Speed = definition.Speed,
            ImpactLifetime = definition.ImpactLifetime,
            DamageMinimum = definition.DamageMinimum,
            DamageMaximum = definition.DamageMaximum,
        };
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
            startingProjectiles: [projectile],
            startingRandomSeed: checked((uint)fixture.RngSeed),
            gameMode: fixture.GameMode);

        var result = ReplayFixtureExecutor.Execute(
            fixture,
            executor,
            new AuthoritativeCommandServer(executor));
        var primary = Assert.Single(result.FinalSnapshot.Players, player => player.EntityId == 1);
        var secondary = Assert.Single(result.FinalSnapshot.Players, player => player.EntityId == 8);

        Assert.Equal(CommandStatus.Accepted, Assert.Single(result.Results).Status);
        Assert.Equal(100, primary.Life);
        Assert.Equal(76, secondary.Life);
        Assert.Empty(result.FinalSnapshot.Projectiles);
        Assert.Equal(3UL, result.FinalSnapshot.Tick);
        Assert.Equal(
            fixture.Checkpoints.Select(checkpoint => checkpoint.StateSha256),
            result.Checkpoints.Select(checkpoint => checkpoint.ActualStateSha256));
    }

}
