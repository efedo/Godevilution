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
    public void ChainLightningControllersAndPreexistingBoltsAdvanceInGlobalEntityOrder()
    {
        var sourceFixture = LoadReplayFixture("gameplay-chain-lightning-secondary-cast-primary-player.json");
        var fixture = sourceFixture with {
            Commands = [new ReplayFixtureCommand(1, 1, 1, "Move", 0, 0) {
                DirectionY = 1,
            }],
            Checkpoints = [],
            FinalStateSha256 = null,
            InitialProjectiles = [],
        };
        var initial = fixture.InitialState;
        var classes = AuthoritativePlayerClassCatalog.LoadTsv(
            "classes.tsv",
            File.ReadAllText(Path.Combine(FindRepositoryRoot(), "server", "content", "base", "classes.tsv")));
        var projectiles = new AuthoritativeProjectile[] {
            new(
                0x80000010,
                1,
                0,
                16,
                initial.LevelId,
                initial.PositionX,
                initial.PositionY,
                20,
                10,
                0,
                AuthoritativeDamageType.Lightning,
                0,
                256) {
                Behavior = AuthoritativeProjectileBehavior.ChainLightningBolt,
                VelocityX = 32 << 16,
                Speed = 32,
                ResistantDamageDivisor = 4,
            },
            new(
                0x80000012,
                1,
                0,
                16,
                initial.LevelId,
                5,
                5,
                8,
                7,
                0,
                AuthoritativeDamageType.Lightning,
                0,
                1) {
                Behavior = AuthoritativeProjectileBehavior.ChainLightningController,
                EffectiveSpellLevel = 1,
                ResistantDamageDivisor = 4,
            },
            new(
                0x80000011,
                1,
                0,
                16,
                initial.LevelId,
                5,
                5,
                8,
                5,
                0,
                AuthoritativeDamageType.Lightning,
                0,
                1) {
                Behavior = AuthoritativeProjectileBehavior.ChainLightningController,
                EffectiveSpellLevel = 1,
                ResistantDamageDivisor = 4,
            },
        };
        var world = new AuthoritativeWorld();
        world.AddLevel(new AuthoritativeLevel(initial.LevelId, 40, 40));
        var executor = new StoreSimulationExecutor(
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
            startingProjectiles: projectiles,
            startingRandomSeed: checked((uint)fixture.RngSeed),
            gameMode: DiabloGameMode.Multiplayer);

        var result = ReplayFixtureExecutor.Execute(
            fixture,
            executor,
            new AuthoritativeCommandServer(executor));

        Assert.Equal(CommandStatus.Accepted, Assert.Single(result.Results).Status);
        Assert.DoesNotContain(result.FinalSnapshot.Projectiles, projectile =>
            projectile.Behavior == (int)AuthoritativeProjectileBehavior.ChainLightningController);
        var lowerControllerBolt = Assert.Single(result.FinalSnapshot.Projectiles, projectile =>
            projectile.EntityId == 0x80000014);
        Assert.Equal(5, lowerControllerBolt.TargetY);
        var higherControllerBolt = Assert.Single(result.FinalSnapshot.Projectiles, projectile =>
            projectile.EntityId == 0x80000015);
        Assert.Equal(7, higherControllerBolt.TargetY);
        Assert.Equal(3, result.FinalSnapshot.Projectiles.Count(projectile =>
            projectile.Behavior == (int)AuthoritativeProjectileBehavior.ChainLightningBolt));
        Assert.Equal(3, result.FinalSnapshot.Projectiles.Count(projectile =>
            projectile.Behavior == (int)AuthoritativeProjectileBehavior.LightningSegment
                && projectile.SpellId == 16));
        Assert.Equal(5U, Assert.Single(result.FinalSnapshot.Projectiles, projectile =>
            projectile.EntityId == 0x80000013).RemainingTicks);
        Assert.Equal(1914036127U, result.FinalSnapshot.RandomState);
    }

    [Fact]
    public void ChainLightningControllerBeforeHigherIdFireballMatchesNativeRngOrder()
    {
        var sourceFixture = LoadReplayFixture("gameplay-chain-lightning-secondary-cast-primary-player.json");
        var initial = sourceFixture.InitialState with {
            Magic = 100,
            CombatTargetEntityId = 50,
            CombatTargetLevelId = sourceFixture.InitialState.LevelId,
            CombatTargetPositionX = 21,
            CombatTargetPositionY = 20,
            CombatTargetHitPoints = 100,
            CombatTargetMaxHitPoints = 100,
            CombatTargetActiveForTicks = 0,
            CombatTargetFireResistance = 0,
            CombatTargetMagicResistance = 0,
            CombatTargetPetrified = false,
            SecondaryPlayer = null,
        };
        var fixture = sourceFixture with {
            InitialState = initial,
            Commands = [new ReplayFixtureCommand(1, 1, 1, "Move", 0, 0) {
                DirectionY = 1,
            }],
            Checkpoints = [],
            FinalStateSha256 = null,
            InitialProjectiles = [],
            GameMode = DiabloGameMode.SinglePlayer,
        };
        var classes = AuthoritativePlayerClassCatalog.LoadTsv(
            "classes.tsv",
            File.ReadAllText(Path.Combine(FindRepositoryRoot(), "server", "content", "base", "classes.tsv")));
        var world = new AuthoritativeWorld();
        world.AddLevel(new AuthoritativeLevel(initial.LevelId, 40, 40));
        var target = new AuthoritativeCombatTarget(
            50,
            21,
            20,
            100,
            maxHitPoints: 100,
            levelId: initial.LevelId);
        var projectiles = new AuthoritativeProjectile[] {
            new(
                0x80000011,
                1,
                0,
                12,
                initial.LevelId,
                20,
                20,
                21,
                20,
                4,
                AuthoritativeDamageType.Fire,
                0,
                256) {
                Behavior = AuthoritativeProjectileBehavior.Fireball,
                VelocityX = 16 << 16,
                VelocityY = 8 << 16,
                Speed = 16,
                ResistantDamageDivisor = 4,
            },
            new(
                0x80000010,
                1,
                0,
                16,
                initial.LevelId,
                initial.PositionX,
                initial.PositionY,
                initial.PositionX + 3,
                initial.PositionY,
                0,
                AuthoritativeDamageType.Lightning,
                0,
                1) {
                Behavior = AuthoritativeProjectileBehavior.ChainLightningController,
                EffectiveSpellLevel = 1,
                ResistantDamageDivisor = 4,
            },
        };
        var executor = new StoreSimulationExecutor(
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
            startingProjectiles: projectiles,
            startingCombatTargets: [target],
            startingCombatRules: CreateReplayCombatRules(fixture),
            startingRandomSeed: checked((uint)fixture.RngSeed),
            gameMode: DiabloGameMode.SinglePlayer);

        var result = ReplayFixtureExecutor.Execute(
            fixture,
            executor,
            new AuthoritativeCommandServer(executor));

        Assert.Equal(CommandStatus.Accepted, Assert.Single(result.Results).Status);
        Assert.Equal(96, Assert.Single(result.FinalSnapshot.Monsters).HitPoints);
        var spawnedSegment = Assert.Single(result.FinalSnapshot.Projectiles, projectile =>
            projectile.EntityId == 0x80000013);
        Assert.Equal((int)AuthoritativeProjectileBehavior.LightningSegment, spawnedSegment.Behavior);
        Assert.Equal(192, spawnedSegment.Damage);
        Assert.Equal(3657601072U, result.FinalSnapshot.RandomState);
        Assert.Equal((int)AuthoritativeProjectilePhase.Impact, Assert.Single(
            result.FinalSnapshot.Projectiles,
            projectile => projectile.EntityId == 0x80000011).Phase);
    }

    [Fact]
    public void ChainLightningBoltsInterleaveWithFireballByEntityId()
    {
        var sourceFixture = LoadReplayFixture("gameplay-chain-lightning-secondary-cast-primary-player.json");
        var initial = sourceFixture.InitialState with {
            Magic = 100,
            CombatTargetEntityId = 50,
            CombatTargetLevelId = sourceFixture.InitialState.LevelId,
            CombatTargetPositionX = 21,
            CombatTargetPositionY = 20,
            CombatTargetHitPoints = 100,
            CombatTargetMaxHitPoints = 100,
            CombatTargetActiveForTicks = 0,
            CombatTargetFireResistance = 0,
            CombatTargetMagicResistance = 0,
            CombatTargetPetrified = false,
            SecondaryPlayer = null,
        };
        var fixture = sourceFixture with {
            InitialState = initial,
            Commands = [new ReplayFixtureCommand(1, 1, 1, "Move", 0, 0) {
                DirectionY = 1,
            }],
            Checkpoints = [],
            FinalStateSha256 = null,
            InitialProjectiles = [],
            GameMode = DiabloGameMode.SinglePlayer,
            RngSeed = 4,
        };
        var classes = AuthoritativePlayerClassCatalog.LoadTsv(
            "classes.tsv",
            File.ReadAllText(Path.Combine(FindRepositoryRoot(), "server", "content", "base", "classes.tsv")));
        var world = new AuthoritativeWorld();
        world.AddLevel(new AuthoritativeLevel(initial.LevelId, 40, 40));
        var target = new AuthoritativeCombatTarget(
            50,
            21,
            20,
            100,
            maxHitPoints: 100,
            levelId: initial.LevelId);
        var projectiles = new AuthoritativeProjectile[] {
            new(
                0x80000012,
                1,
                0,
                16,
                initial.LevelId,
                11,
                10,
                20,
                10,
                0,
                AuthoritativeDamageType.Lightning,
                0,
                256) {
                Behavior = AuthoritativeProjectileBehavior.ChainLightningBolt,
                VelocityX = 32 << 16,
                ResistantDamageDivisor = 4,
            },
            new(
                0x80000011,
                1,
                0,
                12,
                initial.LevelId,
                20,
                20,
                21,
                20,
                4,
                AuthoritativeDamageType.Fire,
                0,
                256) {
                Behavior = AuthoritativeProjectileBehavior.Fireball,
                VelocityX = 16 << 16,
                VelocityY = 8 << 16,
                Speed = 16,
                ResistantDamageDivisor = 4,
            },
            new(
                0x80000010,
                1,
                0,
                16,
                initial.LevelId,
                11,
                10,
                20,
                10,
                0,
                AuthoritativeDamageType.Lightning,
                0,
                256) {
                Behavior = AuthoritativeProjectileBehavior.ChainLightningBolt,
                VelocityX = 32 << 16,
                ResistantDamageDivisor = 4,
            },
        };
        var executor = new StoreSimulationExecutor(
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
            startingProjectiles: projectiles,
            startingCombatTargets: [target],
            startingCombatRules: CreateReplayCombatRules(fixture),
            startingRandomSeed: 4U,
            gameMode: DiabloGameMode.SinglePlayer);

        var result = ReplayFixtureExecutor.Execute(
            fixture,
            executor,
            new AuthoritativeCommandServer(executor));

        Assert.Equal(CommandStatus.Accepted, Assert.Single(result.Results).Status);
        Assert.Equal(96, Assert.Single(result.FinalSnapshot.Monsters).HitPoints);
        Assert.Equal((int)AuthoritativeProjectilePhase.Impact, Assert.Single(
            result.FinalSnapshot.Projectiles,
            projectile => projectile.EntityId == 0x80000011).Phase);
        var existingBolt = Assert.Single(result.FinalSnapshot.Projectiles, projectile =>
            projectile.EntityId == 0x80000010);
        Assert.Equal(254U, existingBolt.RemainingTicks);
        var laterBolt = Assert.Single(result.FinalSnapshot.Projectiles, projectile =>
            projectile.EntityId == 0x80000012);
        Assert.Equal(254U, laterBolt.RemainingTicks);
        var firstSegment = Assert.Single(result.FinalSnapshot.Projectiles, projectile =>
            projectile.EntityId == 0x80000013);
        Assert.Equal((int)AuthoritativeProjectileBehavior.LightningSegment, firstSegment.Behavior);
        Assert.Equal(5U, firstSegment.RemainingTicks);
        var secondSegment = Assert.Single(result.FinalSnapshot.Projectiles, projectile =>
            projectile.EntityId == 0x80000014);
        Assert.Equal((int)AuthoritativeProjectileBehavior.LightningSegment, secondSegment.Behavior);
        Assert.Equal(5U, secondSegment.RemainingTicks);
        Assert.Equal(3647662738U, result.FinalSnapshot.RandomState);
    }

    [Fact]
    public void ChainLightningProjectilesRejectInvalidOwnerSpellAndLevelBeforeAdvancement()
    {
        var sourceFixture = LoadReplayFixture("gameplay-chain-lightning-secondary-cast-primary-player.json");
        var fixture = sourceFixture with {
            Commands = [new ReplayFixtureCommand(1, 1, 1, "Move", 0, 0) {
                DirectionX = 1,
            }],
            Checkpoints = [],
            FinalStateSha256 = null,
            InitialProjectiles = [],
        };
        var initial = fixture.InitialState;
        var classes = AuthoritativePlayerClassCatalog.LoadTsv(
            "classes.tsv",
            File.ReadAllText(Path.Combine(FindRepositoryRoot(), "server", "content", "base", "classes.tsv")));
        AuthoritativeProjectile CreateInvalidProjectile(
            uint entityId,
            uint sourceEntityId,
            uint spellId,
            uint levelId,
            AuthoritativeProjectileBehavior behavior)
        {
            return new AuthoritativeProjectile(
                entityId,
                sourceEntityId,
                0,
                spellId,
                levelId,
                initial.PositionX,
                initial.PositionY,
                20,
                10,
                behavior == AuthoritativeProjectileBehavior.LightningSegment ? 128 : 0,
                AuthoritativeDamageType.Lightning,
                0,
                256) {
                Behavior = behavior,
                VelocityX = 32 << 16,
                Speed = behavior == AuthoritativeProjectileBehavior.ChainLightningBolt ? 32 : 0,
                ResistantDamageDivisor = 4,
            };
        }
        var projectiles = new[] {
            CreateInvalidProjectile(
                0x80000010,
                99,
                16,
                initial.LevelId,
                AuthoritativeProjectileBehavior.ChainLightningController),
            CreateInvalidProjectile(
                0x80000011,
                1,
                3,
                initial.LevelId,
                AuthoritativeProjectileBehavior.ChainLightningController),
            CreateInvalidProjectile(
                0x80000012,
                1,
                16,
                checked(initial.LevelId + 1),
                AuthoritativeProjectileBehavior.ChainLightningController),
            CreateInvalidProjectile(
                0x80000013,
                99,
                16,
                initial.LevelId,
                AuthoritativeProjectileBehavior.ChainLightningBolt),
            CreateInvalidProjectile(
                0x80000014,
                1,
                3,
                initial.LevelId,
                AuthoritativeProjectileBehavior.ChainLightningBolt),
            CreateInvalidProjectile(
                0x80000015,
                1,
                16,
                checked(initial.LevelId + 1),
                AuthoritativeProjectileBehavior.ChainLightningBolt),
            CreateInvalidProjectile(
                0x80000016,
                99,
                16,
                initial.LevelId,
                AuthoritativeProjectileBehavior.LightningSegment),
            CreateInvalidProjectile(
                0x80000017,
                1,
                16,
                checked(initial.LevelId + 1),
                AuthoritativeProjectileBehavior.LightningSegment),
        };
        var world = new AuthoritativeWorld();
        world.AddLevel(new AuthoritativeLevel(initial.LevelId, 40, 40));
        world.AddLevel(new AuthoritativeLevel(checked(initial.LevelId + 1), 40, 40));
        var executor = new StoreSimulationExecutor(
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
            startingProjectiles: projectiles,
            startingRandomSeed: checked((uint)fixture.RngSeed),
            gameMode: DiabloGameMode.Multiplayer);

        var result = ReplayFixtureExecutor.Execute(
            fixture,
            executor,
            new AuthoritativeCommandServer(executor));

        Assert.Equal(CommandStatus.Accepted, Assert.Single(result.Results).Status);
        Assert.Empty(result.FinalSnapshot.Projectiles);
        Assert.Equal(checked((uint)fixture.RngSeed), result.FinalSnapshot.RandomState);
    }

    [Fact]
    public void ImmolationRadialFanFixtureMatchesNativeControllerAndFireballs()
    {
        var path = Path.Combine(
            AppContext.BaseDirectory,
            "Fixtures",
            "gameplay-immolation-radial-fan-resolution.json");
        var fixture = ReplayFixtureLoader.Load(File.ReadAllText(path));
        var spells = LoadBaseSpells(fixture);
        var world = new AuthoritativeWorld();
        world.AddLevel(new AuthoritativeLevel(fixture.InitialState.LevelId, 40, 40));
        var executor = new StoreSimulationExecutor(
            new StoreCatalog(),
            fixture.InitialState.Gold,
            fixture.InitialState.Experience,
            fixture.InitialState.Life,
            fixture.InitialState.Mana,
            startingLifeMaximum: fixture.InitialState.LifeMaximum,
            startingManaMaximum: fixture.InitialState.ManaMaximum,
            startingPositionX: fixture.InitialState.PositionX,
            startingPositionY: fixture.InitialState.PositionY,
            startingLevelId: fixture.InitialState.LevelId,
            startingCharacterLevel: fixture.InitialState.CharacterLevel,
            startingWorld: world,
            startingSpells: spells,
            startingCharacterClassId: checked((uint)fixture.InitialState.CharacterClass),
            startingAbilitySpellId: fixture.InitialState.AbilitySpellId,
            startingRandomSeed: checked((uint)fixture.RngSeed));

        var result = ReplayFixtureExecutor.Execute(
            fixture,
            executor,
            new AuthoritativeCommandServer(executor));

        Assert.Equal([CommandStatus.Accepted], result.Results.Select(command => command.Status));
        Assert.Equal(2UL, result.FinalSnapshot.Tick);
        Assert.Equal(36, result.FinalSnapshot.Projectiles.Count);
        Assert.All(
            result.FinalSnapshot.Projectiles,
            projectile => {
                Assert.Equal((int)AuthoritativeProjectileBehavior.Fireball, projectile.Behavior);
                Assert.Equal((int)AuthoritativeDamageType.Fire, projectile.DamageType);
                Assert.Equal(255U, projectile.RemainingTicks);
                Assert.Equal(16, projectile.Speed);
                Assert.Equal(1, projectile.ImpactLifetime);
            });
    }

    [Fact]
    public void SecondaryImmolationMatchesNativeFanOutAndPrimaryImpact()
    {
        var fixture = LoadReplayFixture("gameplay-immolation-secondary-cast-primary-player.json");
        var initial = fixture.InitialState;
        var secondary = Assert.IsType<ReplaySecondaryPlayer>(initial.SecondaryPlayer);
        var executor = CreateImmolationReplayExecutor(fixture);

        var result = ReplayFixtureExecutor.Execute(
            fixture,
            executor,
            new AuthoritativeCommandServer(executor));
        var primary = Assert.Single(result.FinalSnapshot.Players, player => player.EntityId == 1);
        var secondaryState = executor.GetPlayerState(secondary.Player);

        Assert.Equal(CommandStatus.Accepted, Assert.Single(result.Results).Status);
        Assert.Equal(4UL, result.FinalSnapshot.Tick);
        Assert.Equal(
            fixture.Checkpoints.Select(checkpoint => checkpoint.StateSha256),
            result.Checkpoints.Select(checkpoint => checkpoint.ActualStateSha256));
        var tickOneProjectiles = ExecuteImmolationFixtureThroughTick(fixture, 1).FinalSnapshot.Projectiles
            .Where(projectile => projectile.SourceEntityId == secondary.EntityId)
            .ToArray();
        var controller = Assert.Single(tickOneProjectiles);
        Assert.Equal(45U, controller.SpellId);
        Assert.Equal((int)AuthoritativeProjectileBehavior.ImmolationController, controller.Behavior);
        var tickTwo = ExecuteImmolationFixtureThroughTick(fixture, 2).FinalSnapshot.Projectiles
            .Where(projectile => projectile.SourceEntityId == secondary.EntityId)
            .OrderBy(projectile => projectile.EntityId)
            .ToArray();
        Assert.Equal(36, tickTwo.Length);
        Assert.Equal(0x80000001U, tickTwo[0].EntityId);
        Assert.Equal(0x80000024U, tickTwo[^1].EntityId);
        Assert.Equal((14, 10), (tickTwo[0].TargetX, tickTwo[0].TargetY));
        Assert.Equal((6, 10), (tickTwo[1].TargetX, tickTwo[1].TargetY));
        Assert.Contains(tickTwo, projectile => projectile.TraveledX != 0 || projectile.TraveledY != 0);
        var tickThree = ExecuteImmolationFixtureThroughTick(fixture, 3).FinalSnapshot.Projectiles;
        var impactedIds = tickThree.Where(projectile =>
                projectile.Phase == (int)AuthoritativeProjectilePhase.Impact)
            .Select(projectile => projectile.EntityId)
            .ToArray();
        Assert.NotEmpty(impactedIds);
        Assert.All(impactedIds, entityId => {
            var impacted = Assert.Single(tickThree, projectile => projectile.EntityId == entityId);
            Assert.Equal(1U, impacted.RemainingTicks);
        });
        var tickFour = result.FinalSnapshot.Projectiles;
        Assert.All(impactedIds, entityId =>
            Assert.DoesNotContain(tickFour, projectile => projectile.EntityId == entityId));
        Assert.True(primary.Life < initial.Life);
        Assert.True(secondaryState.Mana < secondary.Mana);
        Assert.Equal((DiabloPlayerDirection)7, secondaryState.FacingDirection);
        Assert.DoesNotContain(result.FinalSnapshot.Projectiles, projectile =>
            projectile.Behavior == (int)AuthoritativeProjectileBehavior.ImmolationController);
        var fireballs = result.FinalSnapshot.Projectiles.Where(projectile =>
            projectile.SourceEntityId == secondary.EntityId).ToArray();
        Assert.NotEmpty(fireballs);
        Assert.All(fireballs, projectile => {
            Assert.Equal(45U, projectile.SpellId);
            Assert.Equal((int)AuthoritativeProjectileBehavior.Fireball, projectile.Behavior);
            Assert.Equal((int)AuthoritativeDamageType.Fire, projectile.DamageType);
        });
    }

    [Fact]
    public void ConcurrentImmolationControllersUseEntityOrderWithReversedStorage()
    {
        var sourceFixture = LoadReplayFixture("gameplay-immolation-secondary-cast-primary-player.json");
        var fixture = sourceFixture with {
            Commands = [new ReplayFixtureCommand(1, 1, 1, "Move", 0, 0) {
                DirectionY = 1,
            }],
            Checkpoints = [new ReplayCheckpoint(1, "pending")],
            FinalStateSha256 = null,
            InitialProjectiles = [],
        };
        var initial = fixture.InitialState;
        var projectiles = new[] {
            new AuthoritativeProjectile(
                0x80000012,
                8,
                0,
                45,
                initial.LevelId,
                10,
                10,
                14,
                10,
                128,
                AuthoritativeDamageType.Fire,
                0,
                1) {
                Behavior = AuthoritativeProjectileBehavior.ImmolationController,
            },
            new AuthoritativeProjectile(
                0x80000011,
                1,
                0,
                45,
                initial.LevelId,
                11,
                10,
                14,
                10,
                128,
                AuthoritativeDamageType.Fire,
                0,
                1) {
                Behavior = AuthoritativeProjectileBehavior.ImmolationController,
            },
        };
        var executor = CreateImmolationReplayExecutor(fixture, projectiles);

        var result = ReplayFixtureExecutor.Execute(
            fixture,
            executor,
            new AuthoritativeCommandServer(executor));
        var spawned = result.FinalSnapshot.Projectiles.OrderBy(projectile => projectile.EntityId).ToArray();

        Assert.Equal(CommandStatus.Accepted, Assert.Single(result.Results).Status);
        Assert.Equal(72, spawned.Length);
        for (var index = 0; index < spawned.Length; index++) {
            Assert.Equal(0x80000013U + checked((uint)index), spawned[index].EntityId);
            Assert.Equal(index < 36 ? 1U : 8U, spawned[index].SourceEntityId);
            Assert.Equal(45U, spawned[index].SpellId);
            Assert.Equal((int)AuthoritativeProjectileBehavior.Fireball, spawned[index].Behavior);
        }
    }

    [Fact]
    public void InvalidImmolationSpellIsRemovedWithoutRngOrFanAllocation()
    {
        var sourceFixture = LoadReplayFixture("gameplay-immolation-secondary-cast-primary-player.json");
        var fixture = sourceFixture with {
            Commands = [new ReplayFixtureCommand(1, 1, 1, "Move", 0, 0) {
                DirectionY = 1,
            }],
            Checkpoints = [new ReplayCheckpoint(1, "pending")],
            FinalStateSha256 = null,
            InitialProjectiles = [],
        };
        var initial = fixture.InitialState;
        var invalidController = new AuthoritativeProjectile(
            0x80000011,
            8,
            0,
            16,
            initial.LevelId,
            10,
            10,
            14,
            10,
            128,
            AuthoritativeDamageType.Lightning,
            0,
            1) {
            Behavior = AuthoritativeProjectileBehavior.ImmolationController,
        };
        var executor = CreateImmolationReplayExecutor(fixture, [invalidController]);

        var result = ReplayFixtureExecutor.Execute(
            fixture,
            executor,
            new AuthoritativeCommandServer(executor));

        Assert.Equal(CommandStatus.Accepted, Assert.Single(result.Results).Status);
        Assert.Empty(result.FinalSnapshot.Projectiles);
        Assert.Equal(checked((uint)fixture.RngSeed), result.FinalSnapshot.RandomState);
    }

    [Fact]
    public void ElementalFixtureMatchesNativeRetargetingProjectileLifecycle()
    {
        var path = Path.Combine(
            AppContext.BaseDirectory,
            "Fixtures",
            "gameplay-elemental-resolution.json");
        var fixture = ReplayFixtureLoader.Load(File.ReadAllText(path));
        var spells = LoadBaseSpells(fixture);
        var world = new AuthoritativeWorld();
        world.AddLevel(new AuthoritativeLevel(fixture.InitialState.LevelId, 40, 40));
        var executor = new StoreSimulationExecutor(
            new StoreCatalog(),
            fixture.InitialState.Gold,
            fixture.InitialState.Experience,
            fixture.InitialState.Life,
            fixture.InitialState.Mana,
            startingLifeMaximum: fixture.InitialState.LifeMaximum,
            startingManaMaximum: fixture.InitialState.ManaMaximum,
            startingPositionX: fixture.InitialState.PositionX,
            startingPositionY: fixture.InitialState.PositionY,
            startingLevelId: fixture.InitialState.LevelId,
            startingCharacterLevel: fixture.InitialState.CharacterLevel,
            startingWorld: world,
            startingSpells: spells,
            startingCharacterClassId: checked((uint)fixture.InitialState.CharacterClass),
            startingAbilitySpellId: fixture.InitialState.AbilitySpellId,
            startingRandomSeed: checked((uint)fixture.RngSeed));

        var result = ReplayFixtureExecutor.Execute(
            fixture,
            executor,
            new AuthoritativeCommandServer(executor));

        Assert.Equal([CommandStatus.Accepted], result.Results.Select(command => command.Status));
        Assert.Equal(2UL, result.FinalSnapshot.Tick);
        var projectile = Assert.Single(result.FinalSnapshot.Projectiles);
        Assert.Equal((int)AuthoritativeProjectileBehavior.Elemental, projectile.Behavior);
        Assert.Equal((int)AuthoritativeDamageType.Fire, projectile.DamageType);
        Assert.Equal(255U, projectile.RemainingTicks);
        Assert.Equal(16, projectile.Speed);
        Assert.Equal(14, projectile.ImpactLifetime);
    }

    [Fact]
    public void SecondaryElementalFixtureMatchesNativePlayerImpactAndLifetime()
    {
        var fixture = LoadReplayFixture("gameplay-elemental-secondary-cast-primary-player.json");
        var result = ExecuteElementalFixtureThroughTick(fixture, 17);
        var primary = Assert.Single(result.FinalSnapshot.Players, player => player.EntityId == 1);
        var secondary = Assert.Single(result.FinalSnapshot.Players, player => player.EntityId == 8);

        Assert.Equal([CommandStatus.Accepted], result.Results.Select(command => command.Status));
        Assert.Equal(17UL, result.FinalSnapshot.Tick);
        Assert.Equal(fixture.Checkpoints.Select(checkpoint => checkpoint.StateSha256),
            result.Checkpoints.Select(checkpoint => checkpoint.ActualStateSha256));
        Assert.Equal(18876, primary.Life);
        Assert.Equal(4016, secondary.Mana);
        Assert.Equal(PlayerDirection.SouthEast, secondary.FacingDirection);
        Assert.Empty(result.FinalSnapshot.Projectiles);
        Assert.Equal(2656185176U, result.FinalSnapshot.RandomState);

        var inFlight = ExecuteElementalFixtureThroughTick(fixture, 2);
        var movingProjectile = Assert.Single(inFlight.FinalSnapshot.Projectiles);
        Assert.Equal(8U, movingProjectile.SourceEntityId);
        Assert.Equal((int)AuthoritativeProjectileBehavior.Elemental, movingProjectile.Behavior);
        Assert.Equal(10, movingProjectile.PositionX);
        Assert.Equal(10, movingProjectile.PositionY);
        Assert.Equal(255U, movingProjectile.RemainingTicks);
        Assert.Equal(4016, Assert.Single(inFlight.FinalSnapshot.Players, player => player.EntityId == 8).Mana);

        var directHit = ExecuteElementalFixtureThroughTick(fixture, 3);
        var impact = Assert.Single(directHit.FinalSnapshot.Projectiles);
        Assert.Equal(19072, Assert.Single(directHit.FinalSnapshot.Players, player => player.EntityId == 1).Life);
        Assert.Equal((int)AuthoritativeProjectilePhase.Impact, impact.Phase);
        Assert.Equal(14U, impact.RemainingTicks);
        Assert.Equal(2667323828U, directHit.FinalSnapshot.RandomState);

        var finalImpactTick = ExecuteElementalFixtureThroughTick(fixture, 16);
        impact = Assert.Single(finalImpactTick.FinalSnapshot.Projectiles);
        Assert.Equal(18890, Assert.Single(finalImpactTick.FinalSnapshot.Players, player => player.EntityId == 1).Life);
        Assert.Equal((int)AuthoritativeProjectilePhase.Impact, impact.Phase);
        Assert.Equal(1U, impact.RemainingTicks);
        Assert.Equal(1818985650U, finalImpactTick.FinalSnapshot.RandomState);
    }

    [Fact]
    public void ElementalGeometryFixtureMatchesSolidBurstAndMovingPetrifiedFutureTile()
    {
        var fixture = LoadReplayFixture("gameplay-elemental-geometry-and-occupancy.json");
        var fixtureJson = File.ReadAllText(Path.Combine(
            AppContext.BaseDirectory,
            "Fixtures",
            "gameplay-elemental-geometry-and-occupancy.json"));
        foreach (var invalidJson in new[] {
            fixtureJson.Replace("\"level_width\": 40", "\"level_width\": 0", StringComparison.Ordinal),
            fixtureJson.Replace("\"blocked_cells\": [413]", "\"blocked_cells\": [413, 413]", StringComparison.Ordinal),
            fixtureJson.Replace("\"blocked_cells\": [413]", "\"blocked_cells\": [1600]", StringComparison.Ordinal),
        }) {
            Assert.Throws<InvalidDataException>(() => ReplayFixtureLoader.Load(invalidJson));
        }
        var narrowFixtureJson = fixtureJson.Replace(
            "\"level_width\": 40",
            "\"level_width\": 16",
            StringComparison.Ordinal);
        foreach (var invalidJson in new[] {
            narrowFixtureJson.Replace("\"position_x\": 10", "\"position_x\": 16", StringComparison.Ordinal),
            narrowFixtureJson.Replace("\"combat_target_position_x\": 15", "\"combat_target_position_x\": 16", StringComparison.Ordinal),
            narrowFixtureJson.Replace("\"combat_target_future_position_x\": 14", "\"combat_target_future_position_x\": 16", StringComparison.Ordinal),
        }) {
            var exception = Assert.Throws<InvalidDataException>(() =>
                ReplayFixtureLoader.Load(invalidJson));
            Assert.Contains("out-of-level initial actor", exception.Message, StringComparison.Ordinal);
        }
        var futureTileHit = ExecuteElementalFixtureThroughTick(fixture, 14);
        var futureTileMonster = Assert.Single(futureTileHit.FinalSnapshot.Monsters);

        var futureTileCommand = Assert.Single(futureTileHit.Results);
        Assert.True(
            futureTileCommand.Status == CommandStatus.Accepted,
            $"{futureTileCommand.Status}: {futureTileCommand.RejectReason}");
        Assert.Equal(14UL, futureTileHit.FinalSnapshot.Tick);
        Assert.Equal(639168, futureTileMonster.HitPointsQ6);
        Assert.True(futureTileMonster.HitPointsQ6 < futureTileMonster.MaxHitPointsQ6);

        var result = ExecuteElementalFixtureThroughTick(fixture, 20);
        var monster = Assert.Single(result.FinalSnapshot.Monsters);

        Assert.Equal(
            fixture.Checkpoints.Select(checkpoint => checkpoint.StateSha256),
            result.Checkpoints.Select(checkpoint => checkpoint.ActualStateSha256));
        Assert.Equal(20UL, result.FinalSnapshot.Tick);
        Assert.True(monster.HitPointsQ6 < monster.MaxHitPointsQ6);

        var openBurstFixture = fixture with {
            InitialState = fixture.InitialState with { BlockedCells = [] },
            Checkpoints = fixture.Checkpoints
                .Select(checkpoint => checkpoint with { StateSha256 = "pending" })
                .ToArray(),
        };
        var openBurst = ExecuteElementalFixtureThroughTick(openBurstFixture, 20);
        Assert.True(
            Assert.Single(openBurst.FinalSnapshot.Monsters).HitPointsQ6 < monster.HitPointsQ6);

        var hiddenTargetFixture = fixture with {
            InitialState = fixture.InitialState with { CombatTargetSneakHidden = true },
            Checkpoints = fixture.Checkpoints
                .Select(checkpoint => checkpoint with { StateSha256 = "pending" })
                .ToArray(),
        };
        var hiddenTarget = ExecuteElementalFixtureThroughTick(hiddenTargetFixture, 14);
        Assert.Equal(
            639168,
            Assert.Single(hiddenTarget.FinalSnapshot.Monsters).HitPointsQ6);

        var wallFixture = fixture with {
            InitialState = fixture.InitialState with { MissileBlockedCells = [412] },
            Checkpoints = fixture.Checkpoints
                .Select(checkpoint => checkpoint with { StateSha256 = "pending" })
                .ToArray(),
        };
        var wallResult = ExecuteElementalFixtureThroughTick(wallFixture, 8);
        var wallImpact = Assert.Single(wallResult.FinalSnapshot.Projectiles);
        Assert.Equal((int)AuthoritativeProjectilePhase.Impact, wallImpact.Phase);
        Assert.Equal((12, 10), (wallImpact.PositionX, wallImpact.PositionY));
        Assert.Equal(
            fixture.InitialState.CombatTargetHitPoints * 64,
            Assert.Single(wallResult.FinalSnapshot.Monsters).HitPointsQ6);

        var boundaryFixture = fixture with {
            InitialState = fixture.InitialState with {
                LevelWidth = 12,
                BlockedCells = [],
                MissileBlockedCells = [],
                CombatTargetEntityId = 0,
                CombatTargetLevelId = 0,
                CombatTargetPositionX = 0,
                CombatTargetPositionY = 0,
                CombatTargetHitPoints = 0,
                CombatTargetMaxHitPoints = 0,
                CombatTargetMoving = false,
                CombatTargetFuturePositionX = 0,
                CombatTargetFuturePositionY = 0,
                CombatTargetPetrified = false,
                CombatTargetSneakHidden = false,
            },
            Checkpoints = fixture.Checkpoints
                .Select(checkpoint => checkpoint with { StateSha256 = "pending" })
                .ToArray(),
        };
        var boundaryResult = ExecuteElementalFixtureThroughTick(boundaryFixture, 8);
        var boundaryImpact = Assert.Single(boundaryResult.FinalSnapshot.Projectiles);
        Assert.Equal((int)AuthoritativeProjectilePhase.Impact, boundaryImpact.Phase);
        Assert.Equal((12, 10), (boundaryImpact.PositionX, boundaryImpact.PositionY));
        Assert.Equal((12, 10), (boundaryImpact.TargetX, boundaryImpact.TargetY));
    }

    [Fact]
    public void ElementalProjectilesAdvanceInEntityOrderRegardlessOfStorageOrder()
    {
        var sourceFixture = LoadReplayFixture("gameplay-elemental-secondary-cast-primary-player.json");
        var secondaryInitial = Assert.IsType<ReplaySecondaryPlayer>(sourceFixture.InitialState.SecondaryPlayer);
        var fixture = sourceFixture with {
            InitialState = sourceFixture.InitialState with { Magic = 100 },
            Commands = [new ReplayFixtureCommand(1, 1, 1, "Move", 0, 0) { DirectionY = 1 }],
            Checkpoints = [],
            FinalStateSha256 = null,
            InitialProjectiles = [],
        };
        AuthoritativeProjectile[] CreateProjectiles(bool reverseStorage)
        {
            var highIdPrimary = new AuthoritativeProjectile(
                0x80000011,
                1,
                0,
                31,
                fixture.InitialState.LevelId,
                fixture.InitialState.PositionX,
                fixture.InitialState.PositionY,
                fixture.InitialState.PositionX,
                fixture.InitialState.PositionY,
                640,
                AuthoritativeDamageType.Fire,
                0,
                1) {
                Behavior = AuthoritativeProjectileBehavior.Elemental,
                Phase = AuthoritativeProjectilePhase.Impact,
                ImpactLifetime = 14,
                StartX = fixture.InitialState.PositionX,
                StartY = fixture.InitialState.PositionY,
                ElementalOriginX = fixture.InitialState.PositionX,
                ElementalOriginY = fixture.InitialState.PositionY,
            };
            var lowIdSecondary = new AuthoritativeProjectile(
                0x80000010,
                8,
                0,
                31,
                fixture.InitialState.LevelId,
                secondaryInitial.PositionX,
                secondaryInitial.PositionY,
                secondaryInitial.PositionX,
                secondaryInitial.PositionY,
                640,
                AuthoritativeDamageType.Fire,
                0,
                1) {
                Behavior = AuthoritativeProjectileBehavior.Elemental,
                Phase = AuthoritativeProjectilePhase.Impact,
                ImpactLifetime = 14,
                StartX = secondaryInitial.PositionX,
                StartY = secondaryInitial.PositionY,
                ElementalOriginX = secondaryInitial.PositionX,
                ElementalOriginY = secondaryInitial.PositionY,
            };
            return reverseStorage
                ? [highIdPrimary, lowIdSecondary]
                : [lowIdSecondary, highIdPrimary];
        }

        var reversed = ExecuteElementalProjectiles(fixture, CreateProjectiles(reverseStorage: true));
        var sortedStorage = ExecuteElementalProjectiles(fixture, CreateProjectiles(reverseStorage: false));
        Assert.Equal(reversed.FinalSnapshot.StateSha256, sortedStorage.FinalSnapshot.StateSha256);
        Assert.Equal(reversed.FinalSnapshot.RandomState, sortedStorage.FinalSnapshot.RandomState);
        Assert.Equal(
            reversed.FinalSnapshot.Players.Select(player => (player.EntityId, player.Life)),
            sortedStorage.FinalSnapshot.Players.Select(player => (player.EntityId, player.Life)));
        Assert.Empty(reversed.FinalSnapshot.Projectiles);
        Assert.Equal(20000, Assert.Single(reversed.FinalSnapshot.Players, player => player.EntityId == 1).Life);
        Assert.Equal(9680, Assert.Single(reversed.FinalSnapshot.Players, player => player.EntityId == 8).Life);
        Assert.Equal(1058065735U, reversed.FinalSnapshot.RandomState);
    }

    [Fact]
    public void ElementalProjectilesRejectInvalidOwnersSpellIdsLevelsAndLivesBeforeRng()
    {
        var sourceFixture = LoadReplayFixture("gameplay-elemental-secondary-cast-primary-player.json");
        var secondaryInitial = Assert.IsType<ReplaySecondaryPlayer>(sourceFixture.InitialState.SecondaryPlayer);
        var fixture = sourceFixture with {
            Commands = [new ReplayFixtureCommand(1, 1, 1, "Move", 0, 0) { DirectionY = 1 }],
            Checkpoints = [],
            FinalStateSha256 = null,
            InitialProjectiles = [],
        };
        var invalidSources = new[] {
            (Owner: 99U, Spell: 31U, Level: fixture.InitialState.LevelId, SecondaryLife: 10000),
            (Owner: 8U, Spell: 16U, Level: fixture.InitialState.LevelId, SecondaryLife: 10000),
            (Owner: 8U, Spell: 31U, Level: 2U, SecondaryLife: 10000),
            (Owner: 8U, Spell: 31U, Level: fixture.InitialState.LevelId, SecondaryLife: 0),
        };

        foreach (var invalid in invalidSources) {
            var invalidFixture = fixture with {
                InitialState = fixture.InitialState with {
                    SecondaryPlayer = secondaryInitial with { Life = invalid.SecondaryLife },
                },
            };
            var projectile = new AuthoritativeProjectile(
                0x80000010,
                invalid.Owner,
                0,
                invalid.Spell,
                invalid.Level,
                10,
                10,
                11,
                10,
                640,
                AuthoritativeDamageType.Fire,
                0,
                1) {
                Behavior = AuthoritativeProjectileBehavior.Elemental,
                Phase = AuthoritativeProjectilePhase.Impact,
                ImpactLifetime = 14,
            };
            var result = ExecuteElementalProjectiles(invalidFixture, [projectile]);

            Assert.Empty(result.FinalSnapshot.Projectiles);
            Assert.Equal(checked((uint)fixture.RngSeed), result.FinalSnapshot.RandomState);
        }

        foreach (var targetMode in new[] { DiabloPlayerCombatMode.NewLevel, DiabloPlayerCombatMode.Quit }) {
            var transitionFixture = fixture with {
                InitialState = fixture.InitialState with {
                    SecondaryPlayer = secondaryInitial with { CombatMode = targetMode },
                },
                Commands = [new ReplayFixtureCommand(1, 1, 1, "Move", 0, 0) { Player = "B" }],
                Checkpoints = [new ReplayCheckpoint(1, string.Empty)],
            };
            var primaryOwnedProjectile = new AuthoritativeProjectile(
                0x80000011,
                1,
                0,
                31,
                transitionFixture.InitialState.LevelId,
                secondaryInitial.PositionX,
                secondaryInitial.PositionY,
                secondaryInitial.PositionX,
                secondaryInitial.PositionY,
                640,
                AuthoritativeDamageType.Fire,
                0,
                14) {
                Behavior = AuthoritativeProjectileBehavior.Elemental,
                Phase = AuthoritativeProjectilePhase.Impact,
                ImpactLifetime = 14,
                ElementalOriginX = secondaryInitial.PositionX,
                ElementalOriginY = secondaryInitial.PositionY,
            };
            var transitionResult = ExecuteElementalProjectiles(
                transitionFixture,
                [primaryOwnedProjectile]);
            Assert.Equal(checked((uint)fixture.RngSeed), transitionResult.FinalSnapshot.RandomState);
            Assert.Equal(20000, Assert.Single(
                transitionResult.FinalSnapshot.Players,
                player => player.EntityId == 1).Life);
            Assert.Equal(10000, Assert.Single(
                transitionResult.FinalSnapshot.Players,
                player => player.EntityId == 8).Life);
        }

        var repeatedTargetFixture = fixture with {
            Commands = [new ReplayFixtureCommand(1, 1, 1, "Move", 0, 0) { Player = "B" }],
            Checkpoints = [new ReplayCheckpoint(1, string.Empty)],
        };
        var repeatedTargetProjectile = new AuthoritativeProjectile(
            0x80000012,
            8,
            0,
            31,
            repeatedTargetFixture.InitialState.LevelId,
            repeatedTargetFixture.InitialState.PositionX,
            repeatedTargetFixture.InitialState.PositionY,
            repeatedTargetFixture.InitialState.PositionX + 1,
            repeatedTargetFixture.InitialState.PositionY + 1,
            640,
            AuthoritativeDamageType.Fire,
            0,
            8) {
            Behavior = AuthoritativeProjectileBehavior.Elemental,
            PathIndex = 1,
            LastCollisionTargetEntityId = 1,
        };
        var repeatedTargetResult = ExecuteElementalProjectiles(
            repeatedTargetFixture,
            [repeatedTargetProjectile]);
        Assert.Equal(checked((uint)fixture.RngSeed), repeatedTargetResult.FinalSnapshot.RandomState);
        Assert.Equal(20000, Assert.Single(
            repeatedTargetResult.FinalSnapshot.Players,
            player => player.EntityId == 1).Life);
        Assert.Equal(
            (int)AuthoritativeProjectilePhase.Travel,
            Assert.Single(repeatedTargetResult.FinalSnapshot.Projectiles).Phase);

        var objectFixture = repeatedTargetFixture with {
            InitialState = repeatedTargetFixture.InitialState with {
                PositionX = 20,
                PositionY = 20,
            },
        };
        var blocker = new AuthoritativeWorldObject(
            0x80000030,
            1,
            objectFixture.InitialState.LevelId,
            11,
            10,
            missilePassable: false,
            breakable: true);
        var blockerProjectile = new AuthoritativeProjectile(
            0x80000013,
            8,
            0,
            31,
            objectFixture.InitialState.LevelId,
            10,
            10,
            11,
            10,
            640,
            AuthoritativeDamageType.Fire,
            0,
            8) {
            Behavior = AuthoritativeProjectileBehavior.Elemental,
            PathIndex = 1,
            VelocityX = 32 << 16,
            VelocityY = 16 << 16,
        };
        var blockedResult = ExecuteElementalProjectiles(
            objectFixture,
            [blockerProjectile],
            [blocker]);
        Assert.Equal(checked((uint)fixture.RngSeed), blockedResult.FinalSnapshot.RandomState);
        Assert.True(Assert.Single(blockedResult.FinalSnapshot.Objects).Destroyed);
        Assert.Equal(
            (int)AuthoritativeProjectilePhase.Impact,
            Assert.Single(blockedResult.FinalSnapshot.Projectiles).Phase);

        var burstBlocker = new AuthoritativeWorldObject(
            0x80000031,
            1,
            objectFixture.InitialState.LevelId,
            11,
            10,
            missilePassable: false,
            breakable: true);
        var burstProjectile = new AuthoritativeProjectile(
            0x80000014,
            8,
            0,
            31,
            objectFixture.InitialState.LevelId,
            10,
            10,
            11,
            10,
            640,
            AuthoritativeDamageType.Fire,
            0,
            14) {
            Behavior = AuthoritativeProjectileBehavior.Elemental,
            Phase = AuthoritativeProjectilePhase.Impact,
            ImpactLifetime = 14,
            ElementalOriginX = 10,
            ElementalOriginY = 10,
        };
        var burstResult = ExecuteElementalProjectiles(
            objectFixture,
            [burstProjectile],
            [burstBlocker]);
        Assert.Equal(checked((uint)fixture.RngSeed), burstResult.FinalSnapshot.RandomState);
        Assert.True(Assert.Single(burstResult.FinalSnapshot.Objects).Destroyed);
    }

    [Fact]
    public void GuardianFixtureMatchesNativeTurretAndFireboltAdmission()
    {
        var path = Path.Combine(
            AppContext.BaseDirectory,
            "Fixtures",
            "gameplay-guardian-resolution.json");
        var fixture = ReplayFixtureLoader.Load(File.ReadAllText(path));
        var spells = LoadBaseSpells(fixture);
        var initial = fixture.InitialState;
        var target = new AuthoritativeCombatTarget(
            initial.CombatTargetEntityId,
            initial.CombatTargetPositionX,
            initial.CombatTargetPositionY,
            initial.CombatTargetHitPoints,
            maxHitPoints: initial.CombatTargetMaxHitPoints,
            levelId: initial.CombatTargetLevelId,
            fireResistance: initial.CombatTargetFireResistance,
            monsterLevel: initial.CombatTargetMonsterLevel,
            petrified: initial.CombatTargetPetrified);
        var executor = new StoreSimulationExecutor(
            new StoreCatalog(),
            fixture.InitialState.Gold,
            fixture.InitialState.Experience,
            fixture.InitialState.Life,
            fixture.InitialState.Mana,
            startingLifeMaximum: fixture.InitialState.LifeMaximum,
            startingManaMaximum: fixture.InitialState.ManaMaximum,
            startingPositionX: fixture.InitialState.PositionX,
            startingPositionY: fixture.InitialState.PositionY,
            startingLevelId: fixture.InitialState.LevelId,
            startingCharacterLevel: fixture.InitialState.CharacterLevel,
            startingSpells: spells,
            startingAttributes: PlayerAttributesState.Zero with {
                Magic = new PlayerAttributeState(initial.Magic, initial.Magic),
            },
            startingCombatTargets: [target],
            startingCharacterClassId: checked((uint)fixture.InitialState.CharacterClass),
            startingAbilitySpellId: fixture.InitialState.AbilitySpellId,
            startingRandomSeed: checked((uint)fixture.RngSeed));

        var result = ReplayFixtureExecutor.Execute(
            fixture,
            executor,
            new AuthoritativeCommandServer(executor));

        Assert.Equal([CommandStatus.Accepted], result.Results.Select(command => command.Status));
        Assert.Equal(15UL, result.FinalSnapshot.Tick);
        var projectiles = result.FinalSnapshot.Projectiles;
        Assert.Contains(
            projectiles,
            projectile => projectile.Behavior == (int)AuthoritativeProjectileBehavior.GuardianController);
        var bolt = Assert.Single(
            projectiles,
            projectile => projectile.Behavior == (int)AuthoritativeProjectileBehavior.Firebolt);
        Assert.Equal(16, bolt.Speed);
        Assert.Equal(255U, bolt.RemainingTicks);
        Assert.Equal(1, bolt.ImpactLifetime);
    }

    [Fact]
    public void SecondaryGuardianFixtureMatchesNativeTurretOwnershipAndFireboltTiming()
    {
        var fixture = LoadReplayFixture("gameplay-guardian-secondary-cast-primary-player.json");
        var initial = fixture.InitialState;
        var secondary = Assert.IsType<ReplaySecondaryPlayer>(initial.SecondaryPlayer);

        var atCast = ExecuteGuardianFixtureThroughTick(fixture, 1);
        var primaryAtCast = Assert.Single(atCast.FinalSnapshot.Players, player => player.EntityId == 1);
        var secondaryAtCast = Assert.Single(atCast.FinalSnapshot.Players, player => player.EntityId == secondary.EntityId);
        var controller = Assert.Single(atCast.FinalSnapshot.Projectiles);
        Assert.Equal(CommandStatus.Accepted, Assert.Single(atCast.Results).Status);
        Assert.Equal(initial.Mana, primaryAtCast.Mana);
        Assert.Equal(10000 - 46 * 64, secondaryAtCast.Mana);
        Assert.Equal(PlayerDirection.SouthEast, secondaryAtCast.FacingDirection);
        Assert.Equal(secondary.EntityId, controller.SourceEntityId);
        Assert.Equal(7U, controller.SpellId);
        Assert.Equal((int)AuthoritativeProjectileBehavior.GuardianController, controller.Behavior);
        Assert.Equal(3, controller.EffectiveSpellLevel);
        Assert.Equal((12, 10), (controller.PositionX, controller.PositionY));
        Assert.Equal(144U, controller.RemainingTicks);

        var atFire = ExecuteGuardianFixtureThroughTick(fixture, 17);
        controller = Assert.Single(atFire.FinalSnapshot.Projectiles,
            projectile => projectile.Behavior == (int)AuthoritativeProjectileBehavior.GuardianController);
        var bolt = Assert.Single(atFire.FinalSnapshot.Projectiles,
            projectile => projectile.Behavior == (int)AuthoritativeProjectileBehavior.Firebolt);
        Assert.Equal(128U, controller.RemainingTicks);
        Assert.Equal(3, controller.GuardianState);
        Assert.Equal(secondary.EntityId, bolt.SourceEntityId);
        Assert.Equal(7U, bolt.SpellId);
        Assert.Equal((12, 10), (bolt.PositionX, bolt.PositionY));
        Assert.Equal((14, 10), (bolt.TargetX, bolt.TargetY));
        Assert.Equal(3, bolt.EffectiveSpellLevel);
        Assert.Equal(22, bolt.Speed);
        Assert.Equal(8, bolt.Damage);
        Assert.Equal(255U, bolt.RemainingTicks);
        Assert.Equal(5, Assert.Single(atFire.FinalSnapshot.Monsters).MonsterLevel);
        Assert.Equal(1443805422U, atFire.FinalSnapshot.RandomState);

        var final = ExecuteGuardianFixtureThroughTick(fixture, 26);
        var finalPrimary = Assert.Single(final.FinalSnapshot.Players, player => player.EntityId == 1);
        var finalSecondary = Assert.Single(final.FinalSnapshot.Players, player => player.EntityId == secondary.EntityId);
        Assert.Equal(initial.Life, finalPrimary.Life);
        Assert.Equal(10000 - 46 * 64, finalSecondary.Mana);

        var damageFixture = fixture with {
            Commands = fixture.Commands.Append(new ReplayFixtureCommand(2, 40, 2, "Move", 0, 0) {
                DirectionY = 1,
            }).ToArray(),
            Checkpoints = [],
            FinalStateSha256 = null,
        };
        var damageExecutor = CreateGuardianReplayExecutor(damageFixture);
        var damage = ReplayFixtureExecutor.Execute(
            damageFixture,
            damageExecutor,
            new AuthoritativeCommandServer(damageExecutor));
        Assert.True(Assert.Single(damage.FinalSnapshot.Monsters).HitPointsQ6
            < initial.CombatTargetHitPoints * 64);
    }

    [Fact]
    public void GuardianRejectsBlockedTargetsAndMalformedControllersBeforeRngButKeepsDeadOwnerTurrets()
    {
        var sourceFixture = LoadReplayFixture("gameplay-guardian-secondary-cast-primary-player.json");
        var fixture = sourceFixture with {
            Commands = sourceFixture.Commands.Append(new ReplayFixtureCommand(2, 17, 2, "Move", 0, 0) {
                DirectionY = 1,
            }).ToArray(),
            Checkpoints = [],
            FinalStateSha256 = null,
        };
        var blockedFixture = fixture with {
            InitialState = fixture.InitialState with { MissileBlockedCells = [413] },
        };
        var blockedExecutor = CreateGuardianReplayExecutor(blockedFixture);
        var blocked = ReplayFixtureExecutor.Execute(
            blockedFixture,
            blockedExecutor,
            new AuthoritativeCommandServer(blockedExecutor));
        Assert.DoesNotContain(blocked.FinalSnapshot.Projectiles,
            projectile => projectile.Behavior == (int)AuthoritativeProjectileBehavior.Firebolt);

        var owner = Assert.IsType<ReplaySecondaryPlayer>(sourceFixture.InitialState.SecondaryPlayer);
        var originalCommand = new ReplayFixtureCommand(1, 1, 1, "Move", 0, 0);
        var oneTickFixture = sourceFixture with {
            Commands = [originalCommand],
            Checkpoints = [],
            FinalStateSha256 = null,
        };
        AuthoritativeProjectile Controller(
            uint id,
            uint source,
            uint spell,
            uint level = 1,
            uint remainingTicks = 17) => new(
            id,
            source,
            0,
            spell,
            level,
            12,
            10,
            fixture.InitialState.CombatTargetPositionX,
            10,
            0,
            AuthoritativeDamageType.Fire,
            0,
            remainingTicks) {
            Behavior = AuthoritativeProjectileBehavior.GuardianController,
            EffectiveSpellLevel = 1,
        };

        var occupiedTarget = Controller(0x80000010, owner.EntityId, 7, remainingTicks: 18);
        var occupiedResult = ExecuteGuardianFixtureThroughTick(
            sourceFixture,
            1,
            [occupiedTarget]);
        Assert.Equal(CommandStatus.Accepted, Assert.Single(occupiedResult.Results).Status);
        var relocatedController = Assert.Single(
            occupiedResult.FinalSnapshot.Projectiles,
            projectile => projectile.Behavior == (int)AuthoritativeProjectileBehavior.GuardianController
                && projectile.EntityId != occupiedTarget.EntityId
                && projectile.SourceEntityId == owner.EntityId);
        Assert.NotEqual((12, 10), (relocatedController.PositionX, relocatedController.PositionY));

        foreach (var invalid in new[] {
            Controller(0x80000010, 99, 7),
            Controller(0x80000010, owner.EntityId, 1),
            Controller(0x80000010, owner.EntityId, 7, 2),
        }) {
            var invalidExecutor = CreateGuardianReplayExecutor(oneTickFixture, [invalid]);
            var result = ReplayFixtureExecutor.Execute(
                oneTickFixture,
                invalidExecutor,
                new AuthoritativeCommandServer(invalidExecutor));
            Assert.Empty(result.FinalSnapshot.Projectiles);
            Assert.Equal(checked((uint)sourceFixture.RngSeed), result.FinalSnapshot.RandomState);
        }

        var currentLevelExecutor = CreateGuardianReplayExecutor(
            oneTickFixture,
            [Controller(0x80000010, owner.EntityId, 7)]);
        var currentLevel = ReplayFixtureExecutor.Execute(
            oneTickFixture,
            currentLevelExecutor,
            new AuthoritativeCommandServer(currentLevelExecutor));
        var currentLevelBolt = Assert.Single(currentLevel.FinalSnapshot.Projectiles,
            projectile => projectile.Behavior == (int)AuthoritativeProjectileBehavior.Firebolt);
        Assert.Equal(3, currentLevelBolt.EffectiveSpellLevel);
        Assert.Equal(22, currentLevelBolt.Speed);

        var reversedExecutor = CreateGuardianReplayExecutor(
            oneTickFixture,
            [
                Controller(0x80000011, owner.EntityId, 7),
                Controller(0x80000010, 1, 7),
            ]);
        var reversed = ReplayFixtureExecutor.Execute(
            oneTickFixture,
            reversedExecutor,
            new AuthoritativeCommandServer(reversedExecutor));
        var orderedExecutor = CreateGuardianReplayExecutor(
            oneTickFixture,
            [
                Controller(0x80000010, 1, 7),
                Controller(0x80000011, owner.EntityId, 7),
            ]);
        var ordered = ReplayFixtureExecutor.Execute(
            oneTickFixture,
            orderedExecutor,
            new AuthoritativeCommandServer(orderedExecutor));
        Assert.Equal(reversed.FinalSnapshot.RandomState, ordered.FinalSnapshot.RandomState);
        Assert.Equal(
            reversed.FinalSnapshot.Projectiles.OrderBy(projectile => projectile.EntityId)
                .Select(projectile => (projectile.EntityId, projectile.SourceEntityId, projectile.Behavior,
                    projectile.RemainingTicks, projectile.Speed, projectile.PositionX, projectile.PositionY))
                .ToArray(),
            ordered.FinalSnapshot.Projectiles.OrderBy(projectile => projectile.EntityId)
                .Select(projectile => (projectile.EntityId, projectile.SourceEntityId, projectile.Behavior,
                    projectile.RemainingTicks, projectile.Speed, projectile.PositionX, projectile.PositionY))
                .ToArray());
        var spawned = reversed.FinalSnapshot.Projectiles
            .Where(projectile => projectile.Behavior == (int)AuthoritativeProjectileBehavior.Firebolt)
            .OrderBy(projectile => projectile.EntityId)
            .ToArray();
        Assert.Equal(2, spawned.Length);
        Assert.Equal(1U, spawned[0].SourceEntityId);
        Assert.Equal(owner.EntityId, spawned[1].SourceEntityId);
        Assert.All(reversed.FinalSnapshot.Projectiles
            .Where(projectile => projectile.Behavior == (int)AuthoritativeProjectileBehavior.GuardianController),
            projectile => Assert.Equal(16U, projectile.RemainingTicks));

        var deadOwnerFixture = oneTickFixture with {
            InitialState = oneTickFixture.InitialState with {
                SecondaryPlayer = owner with { Life = 0 },
            },
        };
        var deadOwnerController = Controller(0x80000010, owner.EntityId, 7, remainingTicks: 18);
        var deadExecutor = CreateGuardianReplayExecutor(deadOwnerFixture, [deadOwnerController]);
        var dead = ReplayFixtureExecutor.Execute(
            deadOwnerFixture,
            deadExecutor,
            new AuthoritativeCommandServer(deadExecutor));
        var persistent = Assert.Single(dead.FinalSnapshot.Projectiles);
        Assert.Equal(17U, persistent.RemainingTicks);
        Assert.Equal(checked((uint)sourceFixture.RngSeed), dead.FinalSnapshot.RandomState);
    }

}
