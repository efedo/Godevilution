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
    public void GameplayMultiplayerMonsterArrowVolleyRoutesBothImpactsDeterministically()
    {
        var path = Path.Combine(
            AppContext.BaseDirectory,
            "Fixtures",
            "gameplay-multiplayer-monster-arrow-volley.json");
        var fixture = ReplayFixtureLoader.Load(File.ReadAllText(path));
        var target = new AuthoritativeCombatTarget(
            fixture.InitialState.CombatTargetEntityId,
            fixture.InitialState.CombatTargetPositionX,
            fixture.InitialState.CombatTargetPositionY,
            fixture.InitialState.CombatTargetHitPoints,
            maxHitPoints: fixture.InitialState.CombatTargetMaxHitPoints,
            levelId: fixture.InitialState.CombatTargetLevelId,
            monsterLevel: fixture.InitialState.CombatTargetMonsterLevel);
        var projectiles = fixture.InitialProjectiles.Select(definition => new AuthoritativeProjectile(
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
        }).ToArray();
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
            startingProjectiles: projectiles,
            startingRandomSeed: checked((uint)fixture.RngSeed),
            gameMode: fixture.GameMode);

        var result = ReplayFixtureExecutor.Execute(
            fixture,
            executor,
            new AuthoritativeCommandServer(executor));
        var primary = Assert.Single(result.FinalSnapshot.Players, player => player.EntityId == 1);
        var secondary = Assert.Single(result.FinalSnapshot.Players, player => player.EntityId == 8);

        Assert.Equal(CommandStatus.Accepted, Assert.Single(result.Results).Status);
        Assert.Equal([1U, secondary.EntityId], result.FinalSnapshot.Players.Select(player => player.EntityId));
        Assert.Equal(96, primary.Life);
        Assert.Equal(76, secondary.Life);
        Assert.Empty(result.FinalSnapshot.Projectiles);
        Assert.Equal(3UL, result.FinalSnapshot.Tick);
        Assert.Equal(
            fixture.Checkpoints.Select(checkpoint => checkpoint.StateSha256),
            result.Checkpoints.Select(checkpoint => checkpoint.ActualStateSha256));
    }

    [Fact]
    public void GameplayMultiplayerMonsterArrowVolleyContinuesAfterBothParticipantSavesRestore()
    {
        var path = Path.Combine(
            AppContext.BaseDirectory,
            "Fixtures",
            "gameplay-multiplayer-monster-arrow-volley.json");
        var fixture = ReplayFixtureLoader.Load(File.ReadAllText(path));
        var target = new AuthoritativeCombatTarget(
            fixture.InitialState.CombatTargetEntityId,
            fixture.InitialState.CombatTargetPositionX,
            fixture.InitialState.CombatTargetPositionY,
            fixture.InitialState.CombatTargetHitPoints,
            maxHitPoints: fixture.InitialState.CombatTargetMaxHitPoints,
            levelId: fixture.InitialState.CombatTargetLevelId,
            monsterLevel: fixture.InitialState.CombatTargetMonsterLevel);
        var projectiles = fixture.InitialProjectiles.Select(definition => new AuthoritativeProjectile(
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
        }).ToArray();
        var catalog = new StoreCatalog();
        catalog.AddStore(1, []);
        var source = new StoreSimulationExecutor(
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
            startingProjectiles: projectiles,
            startingRandomSeed: checked((uint)fixture.RngSeed),
            gameMode: fixture.GameMode);
        source.CreateSnapshot("player-b", 8, 0);
        source.AdvanceTo(1);
        var expectedAtSave = source.CreateSnapshot("player-a", 1, 1);
        var primarySave = source.ExportPlayerSave("player-a");
        var secondarySave = source.ExportPlayerSave("player-b");

        var replacement = new StoreSimulationExecutor(new StoreCatalog(), startingGold: 0);
        replacement.ImportPlayerSave("player-a", primarySave);
        replacement.ImportPlayerSave("player-b", secondarySave);
        var restoredAtSave = replacement.CreateSnapshot("player-a", 1, 1);

        Assert.Equal(expectedAtSave.StateSha256, restoredAtSave.StateSha256);
        Assert.Equal(
            expectedAtSave.Players.Select(player => (player.EntityId, player.Life)),
            restoredAtSave.Players.Select(player => (player.EntityId, player.Life)));
        Assert.Equal(
            expectedAtSave.Projectiles.Select(projectile => (projectile.EntityId, projectile.TargetEntityId, projectile.RemainingTicks)),
            restoredAtSave.Projectiles.Select(projectile => (projectile.EntityId, projectile.TargetEntityId, projectile.RemainingTicks)));

        source.AdvanceTo(2);
        replacement.AdvanceTo(2);
        var expectedAfterResume = source.CreateSnapshot("player-a", 1, 2);
        var restoredAfterResume = replacement.CreateSnapshot("player-a", 1, 2);
        Assert.Equal(expectedAfterResume.StateSha256, restoredAfterResume.StateSha256);
        Assert.Equal(
            expectedAfterResume.Players.Select(player => (player.EntityId, player.Life)),
            restoredAfterResume.Players.Select(player => (player.EntityId, player.Life)));
        Assert.Equal(
            expectedAfterResume.Projectiles.Select(projectile => (projectile.EntityId, projectile.TargetEntityId, projectile.Phase, projectile.RemainingTicks)),
            restoredAfterResume.Projectiles.Select(projectile => (projectile.EntityId, projectile.TargetEntityId, projectile.Phase, projectile.RemainingTicks)));

        source.AdvanceTo(4);
        replacement.AdvanceTo(4);
        var expectedAfterImpact = source.CreateSnapshot("player-a", 1, 4);
        var restoredAfterImpact = replacement.CreateSnapshot("player-a", 1, 4);
        Assert.Equal(expectedAfterImpact.StateSha256, restoredAfterImpact.StateSha256);
        Assert.Empty(restoredAfterImpact.Projectiles);
    }

    [Fact]
    public void GameplayStatusExpiryFixtureAdvancesEffectsByAuthoritativeTick()
    {
        var path = Path.Combine(AppContext.BaseDirectory, "Fixtures", "gameplay-status-expiry.json");
        var fixture = ReplayFixtureLoader.Load(File.ReadAllText(path));
        var spells = LoadReplaySpells(fixture, "status-expiry");
        var executor = new StoreSimulationExecutor(
            new StoreCatalog(),
            fixture.InitialState.Gold,
            fixture.InitialState.Experience,
            fixture.InitialState.Life,
            fixture.InitialState.Mana,
            startingManaMaximum: fixture.InitialState.ManaMaximum,
            startingLifeMaximum: fixture.InitialState.Life,
            startingSpells: spells,
            startingAbilitySpellId: fixture.InitialState.AbilitySpellId,
            startingMemorizedSpells: fixture.InitialState.MemorizedSpells
                .Select(spell => new MemorizedSpellState(spell.SpellId, spell.Level))
                .ToArray(),
            startingRandomSeed: checked((uint)fixture.RngSeed));

        var result = ReplayFixtureExecutor.Execute(fixture, executor, new AuthoritativeCommandServer(executor));
        var player = Assert.Single(result.FinalSnapshot.Players);

        Assert.Equal([CommandStatus.Accepted, CommandStatus.Accepted], result.Results.Select(command => command.Status));
        Assert.Equal(2, result.Checkpoints.Count);
        Assert.Empty(player.StatusEffects);
    }

    [Fact]
    public void StructuredContentManifestLoadsAndRetainsEveryCheckpoint()
    {
        var fixture = ReplayFixtureLoader.Load(CreateStructuredFixture(
            """
            [
              { "tick": 1, "state_sha256": "legacy-open" },
              { "tick": 2, "state_sha256": "legacy-buy" }
            ]
            """));

        var contentManifestProperty = fixture.GetType().GetProperty("ContentManifest");
        Assert.NotNull(contentManifestProperty);
        var contentManifest = contentManifestProperty.GetValue(fixture);
        Assert.NotNull(contentManifest);
        Assert.Equal("test-content", contentManifest.GetType().GetProperty("Id")?.GetValue(contentManifest));
        Assert.Equal("1", contentManifest.GetType().GetProperty("Version")?.GetValue(contentManifest));
        Assert.Equal("a4f2d11cb54e18c5df07eae670a7ab9ab739f5efbd83dc84d5fcefe956315e97", contentManifest.GetType().GetProperty("Sha256")?.GetValue(contentManifest));
        Assert.Equal([1UL, 2UL], fixture.Checkpoints.Select(checkpoint => checkpoint.Tick));
        Assert.Equal(["legacy-open", "legacy-buy"], fixture.Checkpoints.Select(checkpoint => checkpoint.StateSha256));
    }

    [Fact]
    public void StableSpellIdsAboveTheNativeRangeLoadInReplayState()
    {
        var fixture = ReplayFixtureLoader.Load(
            CreateStructuredFixture(
                """
                [
                  { "tick": 1, "state_sha256": "legacy-open" },
                  { "tick": 2, "state_sha256": "legacy-buy" }
                ]
                """).Replace(
                    "\"life\": 640",
                    "\"life\": 640,\n            \"memorized_spells\": [{ \"spell_id\": 53, \"level\": 1 }]",
                    StringComparison.Ordinal));

        var spell = Assert.Single(fixture.InitialState.MemorizedSpells);
        Assert.Equal(53U, spell.SpellId);
        Assert.Equal(1U, spell.Level);
    }

    [Fact]
    public void StructuredFixtureWithoutACheckpointForEachCommandTickIsRejected()
    {
        var exception = Assert.Throws<InvalidDataException>(() => ReplayFixtureLoader.Load(CreateStructuredFixture(
            """
            [
              { "tick": 1, "state_sha256": "legacy-open" }
            ]
            """)));

        Assert.Equal("Replay fixture must include a checkpoint at command tick 2.", exception.Message);
    }

    [Fact]
    public void StructuredFixtureWithDuplicateCheckpointTicksIsRejected()
    {
        var exception = Assert.Throws<InvalidDataException>(() => ReplayFixtureLoader.Load(CreateStructuredFixture(
            """
            [
              { "tick": 1, "state_sha256": "first" },
              { "tick": 1, "state_sha256": "duplicate" },
              { "tick": 2, "state_sha256": "second" }
            ]
            """)));

        Assert.Equal("Replay fixture checkpoint ticks must be unique.", exception.Message);
    }

    [Fact]
    public void StructuredFixtureWithOversizedCheckpointHashIsRejected()
    {
        var exception = Assert.Throws<InvalidDataException>(() => ReplayFixtureLoader.Load(
            CreateStructuredFixture(
                """
                [
                  { "tick": 1, "state_sha256": "12345678901234567890123456789012345678901234567890123456789012345" },
                  { "tick": 2, "state_sha256": "legacy-buy" }
                ]
                """)));

        Assert.Equal(
            "Replay fixture checkpoint state_sha256 must not exceed 64 characters.",
            exception.Message);
    }

    [Fact]
    public void FinalSnapshotHashMismatchIsRejected()
    {
        var fixture = ReplayFixtureLoader.Load(CreateStructuredFixture(
            """
            [
              { "tick": 1, "state_sha256": "legacy-open" },
              { "tick": 2, "state_sha256": "legacy-buy" }
            ]
            """,
            "not-the-final-snapshot-hash"));
        var catalog = new StoreCatalog();
        catalog.AddStore(1, [new StoreItem(0, 42, 75)]);
        var executor = new StoreSimulationExecutor(
            catalog,
            fixture.InitialState.Gold,
            fixture.InitialState.Experience,
            fixture.InitialState.Life,
            fixture.InitialState.Mana,
            startingRandomSeed: checked((uint)fixture.RngSeed));
        var commandServer = new AuthoritativeCommandServer(executor);

        var exception = Assert.Throws<InvalidDataException>(() => ReplayFixtureExecutor.Execute(fixture, executor, commandServer));

        Assert.Equal("Replay final snapshot hash mismatch.", exception.Message);
    }

    [Fact]
    public void MalformedFixtureIsRejected()
    {
        Assert.Throws<InvalidDataException>(() => ReplayFixtureLoader.Load("{\"format_version\":1}"));
    }

    [Fact]
    public void SecondaryReplayParticipantRejectsUnsupportedCommand()
    {
        var path = Path.Combine(
            AppContext.BaseDirectory,
            "Fixtures",
            "gameplay-multiplayer-autonomous-tick.json");
        var json = File.ReadAllText(path)
            .Replace("\"kind\": \"Move\"", "\"kind\": \"OpenStore\"", StringComparison.Ordinal);

        var exception = Assert.Throws<InvalidDataException>(
            () => ReplayFixtureLoader.Load(json));

        Assert.Equal(
            "Secondary replay participant supports Move, Attack, Cast, UsePortal, DropItem, PickupWorldItem, and DropHeldItem commands only.",
            exception.Message);
    }

    [Fact]
    public void InitialLifeMaximumBelowCurrentLifeIsRejected()
    {
        var path = Path.Combine(
            AppContext.BaseDirectory,
            "Fixtures",
            "gameplay-healing-resolution.json");
        var json = File.ReadAllText(path)
            .Replace("\"life_maximum\": 5000", "\"life_maximum\": 999", StringComparison.Ordinal);

        var exception = Assert.Throws<InvalidDataException>(
            () => ReplayFixtureLoader.Load(json));

        Assert.Equal(
            "Replay fixture contains invalid initial player life.",
            exception.Message);
    }

    [Fact]
    public void InvalidPlayerActionTimingIsRejected()
    {
        var path = Path.Combine(
            AppContext.BaseDirectory,
            "Fixtures",
            "gameplay-player-action-lifecycle.json");
        var json = File.ReadAllText(path)
            .Replace("\"walking_frames\": 8", "\"walking_frames\": 0", StringComparison.Ordinal);

        var exception = Assert.Throws<InvalidDataException>(
            () => ReplayFixtureLoader.Load(json));

        Assert.Equal(
            "Replay fixture contains invalid player-action timing.",
            exception.Message);
    }

    [Fact]
    public void InvalidPlayerDeathTimingIsRejected()
    {
        var path = Path.Combine(
            AppContext.BaseDirectory,
            "Fixtures",
            "gameplay-player-death-lifecycle.json");
        var json = File.ReadAllText(path)
            .Replace("\"death_frames\": 20", "\"death_frames\": 128", StringComparison.Ordinal);

        var exception = Assert.Throws<InvalidDataException>(
            () => ReplayFixtureLoader.Load(json));

        Assert.Equal(
            "Replay fixture contains invalid player-action timing.",
            exception.Message);
    }

    [Fact]
    public void NegativeCombatTargetAttackDamageIsRejected()
    {
        var path = Path.Combine(
            AppContext.BaseDirectory,
            "Fixtures",
            "gameplay-player-death-lifecycle.json");
        var json = File.ReadAllText(path)
            .Replace(
                "\"combat_target_attack_damage\": 5",
                "\"combat_target_attack_damage\": -1",
                StringComparison.Ordinal);

        var exception = Assert.Throws<InvalidDataException>(
            () => ReplayFixtureLoader.Load(json));

        Assert.Equal(
            "Replay fixture contains invalid combat-target occupancy state.",
            exception.Message);
    }

    [Fact]
    public void InvalidCombatTargetFireResistanceIsRejected()
    {
        var path = Path.Combine(
            AppContext.BaseDirectory,
            "Fixtures",
            "gameplay-firebolt-resolution.json");
        var json = File.ReadAllText(path)
            .Replace(
                "\"combat_target_fire_resistance\": 25",
                "\"combat_target_fire_resistance\": 101",
                StringComparison.Ordinal);

        var exception = Assert.Throws<InvalidDataException>(
            () => ReplayFixtureLoader.Load(json));

        Assert.Equal(
            "Replay fixture contains invalid combat-target occupancy state.",
            exception.Message);
    }

    [Fact]
    public void InvalidCombatTargetLightningResistanceIsRejected()
    {
        var path = Path.Combine(
            AppContext.BaseDirectory,
            "Fixtures",
            "gameplay-lightning-resolution.json");
        var json = File.ReadAllText(path)
            .Replace(
                "\"combat_target_lightning_resistance\": 25",
                "\"combat_target_lightning_resistance\": 101",
                StringComparison.Ordinal);

        var exception = Assert.Throws<InvalidDataException>(
            () => ReplayFixtureLoader.Load(json));

        Assert.Equal(
            "Replay fixture contains invalid combat-target occupancy state.",
            exception.Message);
    }

    [Fact]
    public void InvalidCombatTargetMagicResistanceIsRejected()
    {
        var path = Path.Combine(
            AppContext.BaseDirectory,
            "Fixtures",
            "gameplay-flash-resolution.json");
        var json = File.ReadAllText(path)
            .Replace(
                "\"combat_target_magic_resistance\": 25",
                "\"combat_target_magic_resistance\": 101",
                StringComparison.Ordinal);

        var exception = Assert.Throws<InvalidDataException>(
            () => ReplayFixtureLoader.Load(json));

        Assert.Equal(
            "Replay fixture contains invalid combat-target occupancy state.",
            exception.Message);
    }

    [Fact]
    public void InvalidHorkDemonDelayIsRejected()
    {
        var path = Path.Combine(
            AppContext.BaseDirectory,
            "Fixtures",
            "gameplay-hork-spawn-delay.json");
        var json = File.ReadAllText(path)
            .Replace(
                "\"combat_target_hork_demon_delay_ticks\": 2",
                "\"combat_target_hork_demon_delay_ticks\": 1025",
                StringComparison.Ordinal);

        var exception = Assert.Throws<InvalidDataException>(
            () => ReplayFixtureLoader.Load(json));

        Assert.Equal(
            "Replay fixture contains invalid combat-target occupancy state.",
            exception.Message);
    }

}
