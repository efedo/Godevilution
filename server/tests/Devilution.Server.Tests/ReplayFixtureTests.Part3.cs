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
    public void RageFixtureMatchesNativeActiveCooldownAndExpiryDamage()
    {
        var path = Path.Combine(
            AppContext.BaseDirectory,
            "Fixtures",
            "gameplay-rage-resolution.json");
        var fixture = ReplayFixtureLoader.Load(File.ReadAllText(path));
        var spells = LoadBaseSpells(fixture);
        var initial = fixture.InitialState;
        var executor = new StoreSimulationExecutor(
            new StoreCatalog(),
            initial.Gold,
            initial.Experience,
            initial.Life,
            initial.Mana,
            startingLifeMaximum: initial.LifeMaximum,
            startingManaMaximum: initial.ManaMaximum,
            startingPositionX: initial.PositionX,
            startingPositionY: initial.PositionY,
            startingLevelId: initial.LevelId,
            startingCharacterLevel: initial.CharacterLevel,
            startingCharacterClassId: checked((uint)initial.CharacterClass),
            startingAbilitySpellId: initial.AbilitySpellId,
            startingSpells: spells,
            startingRandomSeed: checked((uint)fixture.RngSeed));

        var result = ReplayFixtureExecutor.Execute(
            fixture,
            executor,
            new AuthoritativeCommandServer(executor));

        Assert.Equal([CommandStatus.Accepted, CommandStatus.Accepted], result.Results.Select(command => command.Status));
        Assert.Equal(495UL, result.FinalSnapshot.Tick);
        Assert.Equal(6394, Assert.Single(result.FinalSnapshot.Players).Life);
        Assert.Empty(result.FinalSnapshot.Projectiles);
    }

    [Fact]
    public void InfernoFixtureMatchesNativeControllerAndPersistentSegments()
    {
        var path = Path.Combine(
            AppContext.BaseDirectory,
            "Fixtures",
            "gameplay-inferno-resolution.json");
        var fixture = ReplayFixtureLoader.Load(File.ReadAllText(path));
        var spells = LoadBaseSpells(fixture);
        var initial = fixture.InitialState;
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
            startingPositionX: initial.PositionX,
            startingPositionY: initial.PositionY,
            startingLevelId: initial.LevelId,
            startingCharacterLevel: initial.CharacterLevel,
            startingWorld: world,
            startingAbilitySpellId: initial.AbilitySpellId,
            startingSpells: spells,
            startingRandomSeed: checked((uint)fixture.RngSeed));

        var result = ReplayFixtureExecutor.Execute(
            fixture,
            executor,
            new AuthoritativeCommandServer(executor));

        Assert.Equal(CommandStatus.Accepted, Assert.Single(result.Results).Status);
        Assert.Equal(6UL, result.FinalSnapshot.Tick);
        var projectiles = result.FinalSnapshot.Projectiles;
        Assert.Equal(3, projectiles.Count);
        Assert.DoesNotContain(
            projectiles,
            projectile => projectile.Behavior == (int)AuthoritativeProjectileBehavior.InfernoController);
        Assert.All(
            projectiles,
            projectile => {
                Assert.Equal((int)AuthoritativeProjectileBehavior.InfernoSegment, projectile.Behavior);
                Assert.True(projectile.Damage > 0);
            });
        Assert.Equal([15U, 18U, 20U], projectiles.Select(projectile => projectile.RemainingTicks));
    }

    [Fact]
    public void ApocalypseFixtureMatchesNativeRowMajorScanAndBoomLifecycle()
    {
        var path = Path.Combine(
            AppContext.BaseDirectory,
            "Fixtures",
            "gameplay-apocalypse-resolution.json");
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
            monsterLevel: initial.CombatTargetMonsterLevel,
            petrified: initial.CombatTargetPetrified);
        var executor = new StoreSimulationExecutor(
            new StoreCatalog(),
            initial.Gold,
            initial.Experience,
            initial.Life,
            initial.Mana,
            startingLifeMaximum: initial.LifeMaximum,
            startingManaMaximum: initial.ManaMaximum,
            startingPositionX: initial.PositionX,
            startingPositionY: initial.PositionY,
            startingLevelId: initial.LevelId,
            startingCharacterLevel: initial.CharacterLevel,
            startingCombatTargets: [target],
            startingSpells: spells,
            startingAbilitySpellId: initial.AbilitySpellId,
            startingRandomSeed: checked((uint)fixture.RngSeed));

        var result = ReplayFixtureExecutor.Execute(
            fixture,
            executor,
            new AuthoritativeCommandServer(executor));

        Assert.Equal(CommandStatus.Accepted, Assert.Single(result.Results).Status);
        Assert.Equal(3UL, result.FinalSnapshot.Tick);
        var boom = Assert.Single(
            result.FinalSnapshot.Projectiles,
            projectile => projectile.Behavior == (int)AuthoritativeProjectileBehavior.ApocalypseBoom);
        Assert.Equal(4, boom.PositionX);
        Assert.Equal(2, boom.PositionY);
        Assert.Equal(13U, boom.RemainingTicks);
        Assert.True(boom.ApocalypseHit);
        Assert.Equal(4, boom.Damage);
        // The managed world advances native ProcessMonsters regeneration on tick 3,
        // after this boom's tick-2 hit.
        Assert.Equal(96 * 64 + 1, Assert.Single(result.FinalSnapshot.Monsters).HitPointsQ6);
        Assert.Equal(1058065735U, result.FinalSnapshot.RandomState);
    }

    [Fact]
    public void SecondaryApocalypseFixtureMatchesNativeOwnerRngAndSameTickImpact()
    {
        var fixture = LoadReplayFixture("gameplay-apocalypse-secondary-cast-primary-player.json");
        var initial = fixture.InitialState;
        var secondary = Assert.IsType<ReplaySecondaryPlayer>(initial.SecondaryPlayer);
        var executor = CreateApocalypseSecondaryReplayExecutor(fixture);

        var result = ReplayFixtureExecutor.Execute(
            fixture,
            executor,
            new AuthoritativeCommandServer(executor));

        var primary = Assert.Single(result.FinalSnapshot.Players, player => player.EntityId == 1);
        var secondaryState = executor.GetPlayerState(secondary.Player);
        var controller = Assert.Single(
            result.FinalSnapshot.Projectiles,
            projectile => projectile.Behavior == (int)AuthoritativeProjectileBehavior.ApocalypseController);
        var boom = Assert.Single(
            result.FinalSnapshot.Projectiles,
            projectile => projectile.Behavior == (int)AuthoritativeProjectileBehavior.ApocalypseBoom);
        var monster = Assert.Single(result.FinalSnapshot.Monsters);

        Assert.Equal(CommandStatus.Accepted, Assert.Single(result.Results).Status);
        Assert.Equal(2UL, result.FinalSnapshot.Tick);
        Assert.Equal(initial.Mana, primary.Mana);
        Assert.Equal(1168, secondaryState.Mana);
        Assert.Equal((DiabloPlayerDirection)7, secondaryState.FacingDirection);
        Assert.Equal(secondary.EntityId, controller.SourceEntityId);
        Assert.Equal((10, 10), (controller.PositionX, controller.PositionY));
        Assert.Equal((5, 2), (controller.ApocalypseScanX, controller.ApocalypseScanY));
        Assert.Equal(secondary.EntityId, boom.SourceEntityId);
        Assert.Equal((4, 2), (boom.PositionX, boom.PositionY));
        Assert.Equal(14U, boom.RemainingTicks);
        Assert.True(boom.ApocalypseHit);
        Assert.Equal(49, boom.Damage);
        Assert.Equal(100 - boom.Damage, monster.HitPoints);
        Assert.Equal(4107751618U, result.FinalSnapshot.RandomState);
    }

    [Fact]
    public void ApocalypseAdmissionMatchesNativeSolidAndHellfireMissileGeometry()
    {
        var fixture = LoadReplayFixture("gameplay-apocalypse-secondary-cast-primary-player.json");
        ReplayExecutionResult Run(
            ReplayFixture candidate,
            IReadOnlyList<AuthoritativeProjectile>? startingProjectiles = null)
        {
            var executor = CreateApocalypseSecondaryReplayExecutor(candidate, startingProjectiles);
            return ReplayFixtureExecutor.Execute(
                candidate,
                executor,
                new AuthoritativeCommandServer(executor));
        }

        var repeatImpactFixture = fixture with {
            Checkpoints = [
                new ReplayCheckpoint(1, "timeline-apocalypse-repeat-impact-cast"),
                new ReplayCheckpoint(2, "timeline-apocalypse-repeat-impact-first"),
                new ReplayCheckpoint(3, "timeline-apocalypse-repeat-impact-second"),
            ],
            InitialState = fixture.InitialState with { MissileBlockedCells = [84] },
        };
        var missileOnlyBlocked = Run(repeatImpactFixture);
        var repeatedBoom = Assert.Single(
            missileOnlyBlocked.FinalSnapshot.Projectiles,
            projectile => projectile.Behavior == (int)AuthoritativeProjectileBehavior.ApocalypseBoom);
        Assert.False(repeatedBoom.ApocalypseHit);
        Assert.Equal(13U, repeatedBoom.RemainingTicks);
        Assert.Equal(49, repeatedBoom.Damage);
        // Tick 3 regeneration follows the tick-2 impact, then the blocked tile
        // lets the same boom resolve its second native collision.
        Assert.Equal(3, Assert.Single(missileOnlyBlocked.FinalSnapshot.Monsters).HitPoints);
        Assert.Equal(1480132328U, missileOnlyBlocked.FinalSnapshot.RandomState);

        var breakableObjectFixture = repeatImpactFixture with {
            Commands = [],
            Checkpoints = [
                new ReplayCheckpoint(1, "timeline-apocalypse-breakable-object-hit"),
                new ReplayCheckpoint(2, "timeline-apocalypse-breakable-object-cleared"),
            ],
            InitialState = repeatImpactFixture.InitialState with {
                MissileBlockedCells = [],
                CombatTargetPositionX = 5,
                CombatTargetFuturePositionX = 5,
                ObjectEntityId = 500,
                ObjectId = 1,
                ObjectPositionX = 4,
                ObjectPositionY = 2,
                ObjectBreakable = true,
            },
        };
        var breakableBoomSeed = new AuthoritativeProjectile(
            20,
            Assert.IsType<ReplaySecondaryPlayer>(fixture.InitialState.SecondaryPlayer).EntityId,
            fixture.InitialState.CombatTargetEntityId,
            25,
            fixture.InitialState.LevelId,
            4,
            2,
            4,
            2,
            10,
            AuthoritativeDamageType.Physical,
            0,
            15) {
            Behavior = AuthoritativeProjectileBehavior.ApocalypseBoom,
        };
        var breakableObject = Run(breakableObjectFixture, [breakableBoomSeed]);
        var breakableBoom = Assert.Single(
            breakableObject.FinalSnapshot.Projectiles,
            projectile => projectile.Behavior == (int)AuthoritativeProjectileBehavior.ApocalypseBoom);
        Assert.True(Assert.Single(breakableObject.FinalSnapshot.Objects).Destroyed);
        Assert.False(breakableBoom.ApocalypseHit);
        Assert.Equal(13U, breakableBoom.RemainingTicks);
        Assert.Equal(100, Assert.Single(breakableObject.FinalSnapshot.Monsters).HitPoints);
        Assert.Equal(fixture.RngSeed, breakableObject.FinalSnapshot.RandomState);

        var missileOnlyAdmission = Run(fixture with {
            InitialState = fixture.InitialState with { MissileBlockedCells = [84] },
        });
        Assert.Contains(
            missileOnlyAdmission.FinalSnapshot.Projectiles,
            projectile => projectile.Behavior == (int)AuthoritativeProjectileBehavior.ApocalypseBoom);

        var playerMinion = Run(fixture with {
            InitialState = fixture.InitialState with { CombatTargetPlayerMinion = true },
        });
        Assert.DoesNotContain(
            playerMinion.FinalSnapshot.Projectiles,
            projectile => projectile.Behavior == (int)AuthoritativeProjectileBehavior.ApocalypseBoom);
        Assert.Equal(100, Assert.Single(playerMinion.FinalSnapshot.Monsters).HitPoints);

        var hellfireWall = Run(fixture with {
            GameVariant = DiabloGameVariant.Hellfire,
            InitialState = fixture.InitialState with { MissileBlockedCells = [328] },
        });
        Assert.DoesNotContain(
            hellfireWall.FinalSnapshot.Projectiles,
            projectile => projectile.Behavior == (int)AuthoritativeProjectileBehavior.ApocalypseBoom);
        Assert.Equal(100, Assert.Single(hellfireWall.FinalSnapshot.Monsters).HitPoints);

        var missedTarget = Run(fixture with {
            InitialState = fixture.InitialState with {
                CombatTargetMonsterLevel = 50,
                CombatTargetPetrified = false,
                SecondaryPlayer = Assert.IsType<ReplaySecondaryPlayer>(fixture.InitialState.SecondaryPlayer) with {
                    CharacterClass = 0,
                    Magic = 0,
                },
            },
        });
        var missedBoom = Assert.Single(
            missedTarget.FinalSnapshot.Projectiles,
            projectile => projectile.Behavior == (int)AuthoritativeProjectileBehavior.ApocalypseBoom);
        Assert.False(missedBoom.ApocalypseHit);
        Assert.Equal(100, Assert.Single(missedTarget.FinalSnapshot.Monsters).HitPoints);
        Assert.Equal(597178845U, missedTarget.FinalSnapshot.RandomState);

        var retreatTarget = Run(fixture with {
            InitialState = fixture.InitialState with {
                CombatTargetNativeAi = "Counselor",
                CombatTargetCounselorRetreatTicks = 64,
                CombatTargetCounselorDelayTicks = 100,
            },
        });
        var retreatBoom = Assert.Single(
            retreatTarget.FinalSnapshot.Projectiles,
            projectile => projectile.Behavior == (int)AuthoritativeProjectileBehavior.ApocalypseBoom);
        Assert.False(retreatBoom.ApocalypseHit);
        Assert.Equal(100, Assert.Single(retreatTarget.FinalSnapshot.Monsters).HitPoints);
        Assert.Equal(2240789996U, retreatTarget.FinalSnapshot.RandomState);

        var gargoyleTarget = Run(fixture with {
            InitialState = fixture.InitialState with {
                CombatTargetNativeAi = "Gargoyle",
                CombatTargetMaxHitPoints = 100,
                CombatTargetGargoyleSpecialActive = true,
                CombatTargetMonsterLevel = 50,
                CombatTargetPetrified = false,
                SecondaryPlayer = Assert.IsType<ReplaySecondaryPlayer>(fixture.InitialState.SecondaryPlayer) with {
                    CharacterClass = 0,
                    Magic = 0,
                },
            },
        });
        var gargoyleBoom = Assert.Single(
            gargoyleTarget.FinalSnapshot.Projectiles,
            projectile => projectile.Behavior == (int)AuthoritativeProjectileBehavior.ApocalypseBoom);
        var gargoyle = Assert.Single(gargoyleTarget.FinalSnapshot.Monsters);
        Assert.True(gargoyleBoom.ApocalypseHit);
        Assert.Equal(14U, gargoyleBoom.RemainingTicks);
        Assert.Equal(100, gargoyle.HitPoints);
        Assert.False(gargoyle.GargoyleSpecialActive);
        Assert.Equal(597178845U, gargoyleTarget.FinalSnapshot.RandomState);

        var petrifiedTarget = Run(fixture with {
            InitialState = fixture.InitialState with {
                CombatTargetMonsterLevel = 50,
                CombatTargetPetrified = true,
                SecondaryPlayer = Assert.IsType<ReplaySecondaryPlayer>(fixture.InitialState.SecondaryPlayer) with {
                    CharacterClass = 0,
                    Magic = 0,
                },
            },
        });
        var petrifiedBoom = Assert.Single(
            petrifiedTarget.FinalSnapshot.Projectiles,
            projectile => projectile.Behavior == (int)AuthoritativeProjectileBehavior.ApocalypseBoom);
        Assert.True(petrifiedBoom.ApocalypseHit);
        Assert.Equal(100 - petrifiedBoom.Damage, Assert.Single(petrifiedTarget.FinalSnapshot.Monsters).HitPoints);
        Assert.Equal(4107751618U, petrifiedTarget.FinalSnapshot.RandomState);

        var movingFixture = fixture with {
            Commands = [],
            Checkpoints = [new ReplayCheckpoint(1, "timeline-apocalypse-moving-target")],
            InitialState = fixture.InitialState with {
                CombatTargetMoving = true,
                CombatTargetFuturePositionX = 5,
                CombatTargetFuturePositionY = 2,
                CombatTargetPetrified = false,
            },
        };
        var movingBoomSeed = new AuthoritativeProjectile(
            20,
            Assert.IsType<ReplaySecondaryPlayer>(fixture.InitialState.SecondaryPlayer).EntityId,
            fixture.InitialState.CombatTargetEntityId,
            25,
            fixture.InitialState.LevelId,
            fixture.InitialState.CombatTargetPositionX,
            fixture.InitialState.CombatTargetPositionY,
            fixture.InitialState.CombatTargetPositionX,
            fixture.InitialState.CombatTargetPositionY,
            10,
            AuthoritativeDamageType.Physical,
            0,
            15) {
            Behavior = AuthoritativeProjectileBehavior.ApocalypseBoom,
        };
        var movingExecutor = CreateApocalypseSecondaryReplayExecutor(movingFixture, [movingBoomSeed]);
        var movingTarget = ReplayFixtureExecutor.Execute(
            movingFixture,
            movingExecutor,
            new AuthoritativeCommandServer(movingExecutor));
        var movingBoom = Assert.Single(
            movingTarget.FinalSnapshot.Projectiles,
            projectile => projectile.Behavior == (int)AuthoritativeProjectileBehavior.ApocalypseBoom);
        Assert.False(movingBoom.ApocalypseHit);
        Assert.Equal(100, Assert.Single(movingTarget.FinalSnapshot.Monsters).HitPoints);
        Assert.Equal(fixture.RngSeed, movingTarget.FinalSnapshot.RandomState);

        var seededJson = JsonNode.Parse(File.ReadAllText(Path.Combine(
            AppContext.BaseDirectory,
            "Fixtures",
            "gameplay-apocalypse-secondary-cast-primary-player.json")))!.AsObject();
        seededJson["initial_projectiles"] = JsonNode.Parse("""
            [{
              "entity_id": 20,
              "source_entity_id": 8,
              "target_entity_id": 10,
              "level_id": 1,
              "position_x": 4,
              "position_y": 2,
              "target_x": 4,
              "target_y": 2,
              "damage": 49,
              "damage_type": 0,
              "remaining_ticks": 100,
              "spell_id": 25,
              "behavior": 33,
              "apocalypse_scan_x": 7,
              "apocalypse_scan_y": 6,
              "apocalypse_hit": true
            }]
            """)!.AsArray();
        var seededFixture = ReplayFixtureLoader.Load(seededJson.ToJsonString());
        var parsedSeed = Assert.Single(seededFixture.InitialProjectiles);
        Assert.Equal((7, 6, true), (parsedSeed.ApocalypseScanX, parsedSeed.ApocalypseScanY, parsedSeed.ApocalypseHit));
        var seededExecution = Run(seededFixture);
        var hydratedSeed = Assert.Single(
            seededExecution.FinalSnapshot.Projectiles,
            projectile => projectile.EntityId == 20);
        Assert.Equal((7, 6, true), (hydratedSeed.ApocalypseScanX, hydratedSeed.ApocalypseScanY, hydratedSeed.ApocalypseHit));
        Assert.Equal(98U, hydratedSeed.RemainingTicks);
    }

    [Fact]
    public void ApocalypseControllersAndNewBoomsAdvanceInEntityIdOrder()
    {
        var source = LoadReplayFixture("gameplay-apocalypse-secondary-cast-primary-player.json");
        var fixture = source with {
            Commands = [],
            Checkpoints = [new ReplayCheckpoint(1, "timeline-apocalypse-controller-order-hit")],
        };
        AuthoritativeProjectile Controller(uint entityId, uint sourceEntityId, int damage)
            => new(
                entityId,
                sourceEntityId,
                0,
                25,
                1,
                10,
                10,
                10,
                10,
                damage,
                AuthoritativeDamageType.Physical,
                0,
                255) {
                Behavior = AuthoritativeProjectileBehavior.ApocalypseController,
                StartX = 10,
                StartY = 10,
                ApocalypseScanX = 2,
                ApocalypseScanY = 2,
            };
        ReplayExecutionResult Run(IReadOnlyList<AuthoritativeProjectile> projectiles)
        {
            var executor = CreateApocalypseSecondaryReplayExecutor(fixture, projectiles);
            return ReplayFixtureExecutor.Execute(
                fixture,
                executor,
                new AuthoritativeCommandServer(executor));
        }

        var ascending = Run([Controller(30, 1, 10), Controller(20, 8, 20)]);
        var descending = Run([Controller(20, 8, 20), Controller(30, 1, 10)]);
        Assert.Equal(ascending.FinalSnapshot.RandomState, descending.FinalSnapshot.RandomState);
        Assert.Equal(
            Assert.Single(ascending.FinalSnapshot.Monsters).HitPointsQ6,
            Assert.Single(descending.FinalSnapshot.Monsters).HitPointsQ6);
        Assert.Equal(
            ascending.FinalSnapshot.Projectiles.Select(projectile =>
                (projectile.EntityId, projectile.SourceEntityId, projectile.Behavior, projectile.Damage, projectile.RemainingTicks, projectile.ApocalypseHit)),
            descending.FinalSnapshot.Projectiles.Select(projectile =>
                (projectile.EntityId, projectile.SourceEntityId, projectile.Behavior, projectile.Damage, projectile.RemainingTicks, projectile.ApocalypseHit)));
        var booms = ascending.FinalSnapshot.Projectiles
            .Where(projectile => projectile.Behavior == (int)AuthoritativeProjectileBehavior.ApocalypseBoom)
            .OrderBy(projectile => projectile.EntityId)
            .ToArray();
        Assert.Equal(2, booms.Length);
        Assert.Equal([8U, 1U], booms.Select(projectile => projectile.SourceEntityId));
        Assert.Equal(30, booms.Sum(projectile => projectile.Damage));
        Assert.Equal(70 * 64, Assert.Single(ascending.FinalSnapshot.Monsters).HitPointsQ6);
        Assert.All(booms, projectile => Assert.True(projectile.ApocalypseHit));
    }

    [Fact]
    public void MagiFixtureMatchesNativeFullManaRestoration()
    {
        var path = Path.Combine(
            AppContext.BaseDirectory,
            "Fixtures",
            "gameplay-magi-resolution.json");
        var fixture = ReplayFixtureLoader.Load(File.ReadAllText(path));
        var spells = LoadBaseSpells(fixture);
        var initial = fixture.InitialState;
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
            startingAbilitySpellId: initial.AbilitySpellId,
            startingMemorizedSpells: initial.MemorizedSpells
                .Select(spell => new MemorizedSpellState(spell.SpellId, spell.Level))
                .ToArray(),
            startingSpells: spells,
            startingRandomSeed: checked((uint)fixture.RngSeed));

        var result = ReplayFixtureExecutor.Execute(
            fixture,
            executor,
            new AuthoritativeCommandServer(executor));

        Assert.Equal([CommandStatus.Accepted], result.Results.Select(command => command.Status));
        Assert.Equal(initial.ManaMaximum, Assert.Single(result.FinalSnapshot.Players).Mana);
        Assert.Equal(fixture.Checkpoints[0].StateSha256, result.Checkpoints[0].ActualStateSha256);
    }

    [Fact]
    public void ManaFixtureMatchesNativeSeededClassScaledRestoration()
    {
        var path = Path.Combine(
            AppContext.BaseDirectory,
            "Fixtures",
            "gameplay-mana-resolution.json");
        var fixture = ReplayFixtureLoader.Load(File.ReadAllText(path));
        var spells = LoadBaseSpells(fixture);
        var initial = fixture.InitialState;
        var repositoryRoot = FindRepositoryRoot();
        var classes = AuthoritativePlayerClassCatalog.LoadTsv(
            "classes.tsv",
            File.ReadAllText(Path.Combine(repositoryRoot, "server", "content", "base", "classes.tsv")));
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
            startingAbilitySpellId: initial.AbilitySpellId,
            startingMemorizedSpells: initial.MemorizedSpells
                .Select(spell => new MemorizedSpellState(spell.SpellId, spell.Level))
                .ToArray(),
            startingSpells: spells,
            startingRandomSeed: checked((uint)fixture.RngSeed));

        var result = ReplayFixtureExecutor.Execute(
            fixture,
            executor,
            new AuthoritativeCommandServer(executor));

        Assert.Equal([CommandStatus.Accepted], result.Results.Select(command => command.Status));
        Assert.Equal(3208, Assert.Single(result.FinalSnapshot.Players).Mana);
        Assert.Equal(fixture.Checkpoints[0].StateSha256, result.Checkpoints[0].ActualStateSha256);
    }

    [Fact]
    public void ReflectFixtureMatchesNativeLevelScaledChargeCreation()
    {
        var fixture = LoadReplayFixture("gameplay-reflect-resolution.json");
        var initial = fixture.InitialState;
        var spells = LoadBaseSpells(fixture);
        var executor = new StoreSimulationExecutor(
            new StoreCatalog(),
            initial.Gold,
            initial.Experience,
            initial.Life,
            initial.Mana,
            startingLifeMaximum: initial.LifeMaximum,
            startingManaMaximum: initial.ManaMaximum,
            startingCharacterLevel: initial.CharacterLevel,
            startingAbilitySpellId: initial.AbilitySpellId,
            startingSpells: spells,
            startingRandomSeed: checked((uint)fixture.RngSeed));

        var result = ReplayFixtureExecutor.Execute(
            fixture,
            executor,
            new AuthoritativeCommandServer(executor));

        Assert.Equal(CommandStatus.Accepted, Assert.Single(result.Results).Status);
        Assert.Equal(6U, Assert.Single(result.FinalSnapshot.Players).ReflectCharges);
        Assert.Equal(fixture.Checkpoints[0].StateSha256, result.Checkpoints[0].ActualStateSha256);
    }

    [Fact]
    public void ReflectRetaliationFixtureMatchesNativeChargeConsumptionAndDamage()
    {
        var fixture = LoadReplayFixture("gameplay-reflect-retaliation.json");
        var initial = fixture.InitialState;
        var target = new AuthoritativeCombatTarget(
            initial.CombatTargetEntityId,
            initial.CombatTargetPositionX,
            initial.CombatTargetPositionY,
            initial.CombatTargetHitPoints,
            maxHitPoints: initial.CombatTargetMaxHitPoints,
            levelId: initial.CombatTargetLevelId,
            attackDamage: initial.CombatTargetAttackDamage,
            aggroRange: initial.CombatTargetAggroRange);
        var spells = LoadBaseSpells(fixture);
        var stores = new StoreCatalog();
        stores.AddStore(1, []);
        var executor = new StoreSimulationExecutor(
            stores,
            initial.Gold,
            initial.Experience,
            initial.Life,
            initial.Mana,
            startingLifeMaximum: initial.LifeMaximum,
            startingPositionX: initial.PositionX,
            startingPositionY: initial.PositionY,
            startingLevelId: initial.LevelId,
            startingReflectCharges: initial.ReflectCharges,
            startingCombatTargets: [target],
            startingSpells: spells,
            startingRandomSeed: checked((uint)fixture.RngSeed));

        var result = ReplayFixtureExecutor.Execute(
            fixture,
            executor,
            new AuthoritativeCommandServer(executor));

        Assert.Equal(CommandStatus.Accepted, Assert.Single(result.Results).Status);
        var player = Assert.Single(result.FinalSnapshot.Players);
        Assert.Equal(12, player.Life);
        Assert.Equal(0U, player.ReflectCharges);
        var monster = Assert.Single(result.FinalSnapshot.Monsters);
        Assert.Equal(18, monster.HitPoints);
        Assert.Equal(fixture.Checkpoints[0].StateSha256, result.Checkpoints[0].ActualStateSha256);
    }

    [Theory]
    [InlineData("gameplay-reflect-blocked-monster-melee.json")]
    [InlineData("gameplay-singleplayer-blocked-monster-melee.json")]
    [InlineData("gameplay-singleplayer-monster-melee-warrior-block-chance.json")]
    public void BlockedMonsterMeleeReflectFixturesPreserveNativeTransition(string fixtureName)
    {
        var fixture = LoadReplayFixture(fixtureName);
        var initial = fixture.InitialState;
        var target = new AuthoritativeCombatTarget(
            initial.CombatTargetEntityId,
            initial.CombatTargetPositionX,
            initial.CombatTargetPositionY,
            initial.CombatTargetHitPoints,
            maxHitPoints: initial.CombatTargetMaxHitPoints,
            levelId: initial.CombatTargetLevelId,
            attackDamage: initial.CombatTargetAttackDamage,
            minDamage: initial.CombatTargetMinDamage,
            maxDamage: initial.CombatTargetMaxDamage,
            monsterLevel: initial.CombatTargetMonsterLevel,
            toHit: initial.CombatTargetToHit,
            monsterItemSeed: initial.CombatTargetMonsterItemSeed,
            monsterAiSeed: initial.CombatTargetMonsterAiSeed,
            aggroRange: initial.CombatTargetAggroRange);
        var classes = AuthoritativePlayerClassCatalog.LoadTsv(
            "classes.tsv",
            File.ReadAllText(Path.Combine(FindRepositoryRoot(), "server", "content", "base", "classes.tsv")));
        var catalog = new StoreCatalog();
        catalog.AddStore(1, []);
        var executor = new StoreSimulationExecutor(
            catalog,
            initial.Gold,
            initial.Experience,
            initial.Life,
            initial.Mana,
            startingLifeMaximum: initial.LifeMaximum,
            startingAttributes: PlayerAttributesState.Zero with {
                Dexterity = new PlayerAttributeState(initial.Dexterity, initial.Dexterity),
            },
            startingCharacterLevel: initial.CharacterLevel,
            startingCharacterClassId: checked((uint)initial.CharacterClass),
            startingPlayerClasses: classes,
            startingEquipment: initial.Equipment
                .Select(item => item.ToEquippedStoreItem())
                .ToArray(),
            startingReflectCharges: initial.ReflectCharges,
            startingPositionX: initial.PositionX,
            startingPositionY: initial.PositionY,
            startingLevelId: initial.LevelId,
            startingCombatTargets: [target],
            startingSpells: LoadBaseSpells(fixture),
            startingRandomSeed: checked((uint)fixture.RngSeed),
            startingCombatRules: CreateReplayCombatRules(fixture),
            difficulty: fixture.Difficulty,
            gameMode: fixture.GameMode);

        var result = ReplayFixtureExecutor.Execute(
            fixture,
            executor,
            new AuthoritativeCommandServer(executor));

        Assert.Equal(CommandStatus.Accepted, Assert.Single(result.Results).Status);
        var player = Assert.Single(result.FinalSnapshot.Players);
        var monster = Assert.Single(result.FinalSnapshot.Monsters);
        Assert.Equal(100, player.Life);
        Assert.Equal(0U, player.ReflectCharges);
        Assert.Equal(6, (int)player.CombatMode);
        Assert.Equal(5UL, player.CombatModeEndTick);
        Assert.Equal(18, monster.HitPoints);
        Assert.Equal(fixture.Checkpoints[0].StateSha256, result.Checkpoints[0].ActualStateSha256);
    }

    [Fact]
    public void SinglePlayerMonsterMeleeRangeUsesNativeQ6DamageRoll()
    {
        var fixture = LoadReplayFixture("gameplay-singleplayer-monster-melee-q6-range.json");
        var initial = fixture.InitialState;
        var target = new AuthoritativeCombatTarget(
            initial.CombatTargetEntityId,
            initial.CombatTargetPositionX,
            initial.CombatTargetPositionY,
            initial.CombatTargetHitPoints,
            maxHitPoints: initial.CombatTargetMaxHitPoints,
            levelId: initial.CombatTargetLevelId,
            attackDamage: initial.CombatTargetAttackDamage,
            minDamage: initial.CombatTargetMinDamage,
            maxDamage: initial.CombatTargetMaxDamage,
            monsterLevel: initial.CombatTargetMonsterLevel,
            toHit: initial.CombatTargetToHit,
            aggroRange: initial.CombatTargetAggroRange);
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
            startingCombatRules: CreateReplayCombatRules(fixture),
            difficulty: fixture.Difficulty,
            gameMode: fixture.GameMode);

        var result = ReplayFixtureExecutor.Execute(
            fixture,
            executor,
            new AuthoritativeCommandServer(executor));

        Assert.Equal(CommandStatus.Accepted, Assert.Single(result.Results).Status);
        var player = Assert.Single(result.FinalSnapshot.Players);
        var monster = Assert.Single(result.FinalSnapshot.Monsters);
        Assert.Equal(94, player.Life);
        Assert.Equal(20, monster.HitPoints);
        Assert.Equal(fixture.Checkpoints[0].StateSha256, result.Checkpoints[0].ActualStateSha256);
    }

    [Fact]
    public void EtherealizeFixtureMatchesNativePermanentStatusAndDamageImmunity()
    {
        var fixture = LoadReplayFixture("gameplay-etherealize-resolution.json");
        var initial = fixture.InitialState;
        var target = new AuthoritativeCombatTarget(
            initial.CombatTargetEntityId,
            initial.CombatTargetPositionX,
            initial.CombatTargetPositionY,
            initial.CombatTargetHitPoints,
            maxHitPoints: initial.CombatTargetMaxHitPoints,
            levelId: initial.CombatTargetLevelId,
            attackDamage: initial.CombatTargetAttackDamage,
            aggroRange: initial.CombatTargetAggroRange);
        var spells = LoadBaseSpells(fixture);
        var executor = new StoreSimulationExecutor(
            new StoreCatalog(),
            initial.Gold,
            initial.Experience,
            initial.Life,
            initial.Mana,
            startingLifeMaximum: initial.LifeMaximum,
            startingManaMaximum: initial.ManaMaximum,
            startingPositionX: initial.PositionX,
            startingPositionY: initial.PositionY,
            startingLevelId: initial.LevelId,
            startingCombatTargets: [target],
            startingSpells: spells,
            startingAbilitySpellId: initial.AbilitySpellId,
            startingRandomSeed: checked((uint)fixture.RngSeed));

        var result = ReplayFixtureExecutor.Execute(
            fixture,
            executor,
            new AuthoritativeCommandServer(executor));

        Assert.Equal(CommandStatus.Accepted, Assert.Single(result.Results).Status);
        var player = Assert.Single(result.FinalSnapshot.Players);
        var status = Assert.Single(player.StatusEffects);
        Assert.Equal(53U, status.EffectId);
        Assert.Equal(uint.MaxValue, status.RemainingTicks);
        Assert.Equal((int)AuthoritativeStatusEffectBehavior.Etherealize, (int)status.Behavior);
        Assert.Equal(initial.Life, player.Life);
        Assert.Equal(initial.CombatTargetHitPoints, Assert.Single(result.FinalSnapshot.Monsters).HitPoints);
        Assert.Equal(
            fixture.Checkpoints.Select(checkpoint => checkpoint.StateSha256),
            result.Checkpoints.Select(checkpoint => checkpoint.ActualStateSha256));
    }

    [Fact]
    public void BerserkFixtureMatchesNativeDamageMutationAndRecastRejection()
    {
        var fixture = LoadReplayFixture("gameplay-berserk-resolution.json");
        var initial = fixture.InitialState;
        var target = new AuthoritativeCombatTarget(
            initial.CombatTargetEntityId,
            initial.CombatTargetPositionX,
            initial.CombatTargetPositionY,
            initial.CombatTargetHitPoints,
            maxHitPoints: initial.CombatTargetMaxHitPoints,
            levelId: initial.CombatTargetLevelId,
            attackDamage: initial.CombatTargetAttackDamage,
            minDamage: initial.CombatTargetMinDamage,
            maxDamage: initial.CombatTargetMaxDamage,
            minDamageSpecial: initial.CombatTargetMinDamageSpecial,
            maxDamageSpecial: initial.CombatTargetMaxDamageSpecial,
            magicResistance: initial.CombatTargetMagicResistance);
        target.IsBerserked = initial.CombatTargetBerserked;
        var spells = LoadBaseSpells(fixture);
        var executor = new StoreSimulationExecutor(
            new StoreCatalog(),
            initial.Gold,
            initial.Experience,
            initial.Life,
            initial.Mana,
            startingLifeMaximum: initial.LifeMaximum,
            startingManaMaximum: initial.ManaMaximum,
            startingPositionX: initial.PositionX,
            startingPositionY: initial.PositionY,
            startingLevelId: initial.LevelId,
            startingCharacterLevel: initial.CharacterLevel,
            startingCombatTargets: [target],
            startingSpells: spells,
            startingMemorizedSpells: initial.MemorizedSpells
                .Select(spell => new MemorizedSpellState(spell.SpellId, spell.Level))
                .ToArray(),
            startingRandomSeed: checked((uint)fixture.RngSeed));

        var result = ReplayFixtureExecutor.Execute(
            fixture,
            executor,
            new AuthoritativeCommandServer(executor));

        Assert.Equal(
            [CommandStatus.Accepted, CommandStatus.Rejected],
            result.Results.Select(command => command.Status));
        Assert.Equal(
            [CommandRejectReason.InvalidTarget],
            result.Results.Where(command => command.Status == CommandStatus.Rejected)
                .Select(command => command.RejectReason));
        var monster = Assert.Single(result.FinalSnapshot.Monsters);
        Assert.True(monster.IsBerserked);
        Assert.Equal(14, monster.MinDamage);
        Assert.Equal(26, monster.MaxDamage);
        Assert.Equal(39, monster.MinDamageSpecial);
        Assert.Equal(52, monster.MaxDamageSpecial);
        Assert.Equal(26, monster.AttackDamage);
        Assert.Equal(2440, Assert.Single(result.FinalSnapshot.Players).Mana);
        Assert.Equal(
            fixture.Checkpoints.Select(checkpoint => checkpoint.StateSha256),
            result.Checkpoints.Select(checkpoint => checkpoint.ActualStateSha256));
    }

    [Fact]
    public void ChargedBoltPvpFixtureDamagesTheSecondAuthoritativeParticipant()
    {
        var path = Path.Combine(
            AppContext.BaseDirectory,
            "Fixtures",
            "gameplay-charged-bolt-pvp.json");
        var fixture = ReplayFixtureLoader.Load(File.ReadAllText(path));
        var spells = LoadReplaySpells(fixture, "charged-bolt");
        var initial = fixture.InitialState;
        var executor = new StoreSimulationExecutor(
            new StoreCatalog(),
            initial.Gold,
            initial.Experience,
            initial.Life,
            initial.Mana,
            startingManaMaximum: initial.ManaMaximum,
            startingLifeMaximum: initial.Life,
            startingPositionX: initial.PositionX,
            startingPositionY: initial.PositionY,
            startingAttributes: PlayerAttributesState.Zero with {
                Magic = new PlayerAttributeState(initial.Magic, initial.Magic),
            },
            startingSpells: spells,
            startingMemorizedSpells: initial.MemorizedSpells
                .Select(spell => new MemorizedSpellState(spell.SpellId, spell.Level))
                .ToArray(),
            startingRandomSeed: checked((uint)fixture.RngSeed));

        var result = ReplayFixtureExecutor.Execute(
            fixture,
            executor,
            new AuthoritativeCommandServer(executor));

        var secondary = Assert.IsType<ReplaySecondaryPlayer>(initial.SecondaryPlayer);
        Assert.True(executor.GetPlayerState(secondary.Player).Life < secondary.Life);
        Assert.Equal(
            [1U, secondary.EntityId],
            result.FinalSnapshot.Players.Select(player => player.EntityId));
        Assert.Equal(
            executor.GetPlayerState(secondary.Player).Life,
            result.FinalSnapshot.Players[1].Life);
        Assert.Equal(5UL, result.FinalSnapshot.Tick);
        Assert.Equal(2, result.Checkpoints.Count);
        Assert.Equal(
            fixture.Checkpoints.Select(checkpoint => checkpoint.StateSha256),
            result.Checkpoints.Select(checkpoint => checkpoint.ActualStateSha256));
    }

    [Fact]
    public void FireboltPvpFixtureDamagesTheSecondAuthoritativeParticipant()
    {
        var path = Path.Combine(
            AppContext.BaseDirectory,
            "Fixtures",
            "gameplay-firebolt-pvp.json");
        var fixture = ReplayFixtureLoader.Load(File.ReadAllText(path));
        var spells = LoadBaseSpells(fixture);
        var initial = fixture.InitialState;
        var executor = new StoreSimulationExecutor(
            new StoreCatalog(),
            initial.Gold,
            initial.Experience,
            initial.Life,
            initial.Mana,
            startingManaMaximum: initial.ManaMaximum,
            startingLifeMaximum: initial.Life,
            startingPositionX: initial.PositionX,
            startingPositionY: initial.PositionY,
            startingAttributes: PlayerAttributesState.Zero with {
                Magic = new PlayerAttributeState(initial.Magic, initial.Magic),
            },
            startingSpells: spells,
            startingMemorizedSpells: initial.MemorizedSpells
                .Select(spell => new MemorizedSpellState(spell.SpellId, spell.Level))
                .ToArray(),
            startingRandomSeed: checked((uint)fixture.RngSeed),
            gameMode: DiabloGameMode.Multiplayer);

        var result = ReplayFixtureExecutor.Execute(
            fixture,
            executor,
            new AuthoritativeCommandServer(executor));

        var secondary = Assert.IsType<ReplaySecondaryPlayer>(initial.SecondaryPlayer);
        var victim = executor.GetPlayerState(secondary.Player);
        Assert.True(victim.Life < secondary.Life);
        Assert.Equal(
            [1U, secondary.EntityId],
            result.FinalSnapshot.Players.Select(player => player.EntityId));
        Assert.Equal(5UL, result.FinalSnapshot.Tick);
        Assert.Equal(0x3F10CD47U, result.FinalSnapshot.RandomState);
        Assert.Equal(
            fixture.Checkpoints.Select(checkpoint => checkpoint.StateSha256),
            result.Checkpoints.Select(checkpoint => checkpoint.ActualStateSha256));
    }

    [Fact]
    public void FireballPvpFixtureDamagesTheSecondAuthoritativeParticipant()
    {
        var path = Path.Combine(
            AppContext.BaseDirectory,
            "Fixtures",
            "gameplay-fireball-pvp.json");
        var fixture = ReplayFixtureLoader.Load(File.ReadAllText(path));
        var spells = LoadBaseSpells(fixture);
        var initial = fixture.InitialState;
        var executor = new StoreSimulationExecutor(
            new StoreCatalog(),
            initial.Gold,
            initial.Experience,
            initial.Life,
            initial.Mana,
            startingManaMaximum: initial.ManaMaximum,
            startingLifeMaximum: initial.Life,
            startingCharacterLevel: initial.CharacterLevel,
            startingPositionX: initial.PositionX,
            startingPositionY: initial.PositionY,
            startingSpells: spells,
            startingMemorizedSpells: initial.MemorizedSpells
                .Select(spell => new MemorizedSpellState(spell.SpellId, spell.Level))
                .ToArray(),
            startingAttributes: PlayerAttributesState.Zero with {
                Magic = new PlayerAttributeState(initial.Magic, initial.Magic),
            },
            startingRandomSeed: checked((uint)fixture.RngSeed),
            gameMode: DiabloGameMode.Multiplayer);

        var result = ReplayFixtureExecutor.Execute(
            fixture,
            executor,
            new AuthoritativeCommandServer(executor));

        var secondary = Assert.IsType<ReplaySecondaryPlayer>(initial.SecondaryPlayer);
        var victim = executor.GetPlayerState(secondary.Player);
        Assert.Equal(1123, victim.Life);
        Assert.Equal([1U, secondary.EntityId], result.FinalSnapshot.Players.Select(player => player.EntityId));
        Assert.Equal(17UL, result.FinalSnapshot.Tick);
        Assert.Empty(result.FinalSnapshot.Projectiles);
        Assert.Equal(
            fixture.Checkpoints.Select(checkpoint => checkpoint.StateSha256),
            result.Checkpoints.Select(checkpoint => checkpoint.ActualStateSha256));
    }

    [Fact]
    public void BoneSpiritPvpFixtureAppliesNativeCurrentLifeHalfDamage()
    {
        var path = Path.Combine(
            AppContext.BaseDirectory,
            "Fixtures",
            "gameplay-bone-spirit-pvp.json");
        var fixture = ReplayFixtureLoader.Load(File.ReadAllText(path));
        var spells = LoadBaseSpells(fixture);
        var initial = fixture.InitialState;
        var executor = new StoreSimulationExecutor(
            new StoreCatalog(),
            initial.Gold,
            initial.Experience,
            initial.Life,
            initial.Mana,
            startingManaMaximum: initial.ManaMaximum,
            startingLifeMaximum: initial.LifeMaximum,
            startingCharacterLevel: initial.CharacterLevel,
            startingPositionX: initial.PositionX,
            startingPositionY: initial.PositionY,
            startingSpells: spells,
            startingMemorizedSpells: initial.MemorizedSpells
                .Select(spell => new MemorizedSpellState(spell.SpellId, spell.Level))
                .ToArray(),
            startingAttributes: PlayerAttributesState.Zero with {
                Magic = new PlayerAttributeState(initial.Magic, initial.Magic),
            },
            startingRandomSeed: checked((uint)fixture.RngSeed),
            gameMode: DiabloGameMode.Multiplayer);

        var result = ReplayFixtureExecutor.Execute(
            fixture,
            executor,
            new AuthoritativeCommandServer(executor));

        var secondary = Assert.IsType<ReplaySecondaryPlayer>(initial.SecondaryPlayer);
        var victim = executor.GetPlayerState(secondary.Player);
        Assert.Equal(CommandStatus.Accepted, Assert.Single(result.Results).Status);
        Assert.Equal(1667, victim.Life);
        Assert.Equal(896, result.FinalSnapshot.Players[0].Life);
        Assert.Equal(10UL, result.FinalSnapshot.Tick);
        Assert.Empty(result.FinalSnapshot.Projectiles);
        Assert.Equal(
            fixture.Checkpoints.Select(checkpoint => checkpoint.StateSha256),
            result.Checkpoints.Select(checkpoint => checkpoint.ActualStateSha256));
    }

    [Fact]
    public void BoneSpiritHomingFixtureRetargetsAndAppliesResistantMonsterDamage()
    {
        var path = Path.Combine(
            AppContext.BaseDirectory,
            "Fixtures",
            "gameplay-bone-spirit-homing.json");
        var fixture = ReplayFixtureLoader.Load(File.ReadAllText(path));
        var spells = LoadReplaySpells(fixture, "projectile-variants");
        var initial = fixture.InitialState;
        var target = new AuthoritativeCombatTarget(
            initial.CombatTargetEntityId,
            initial.CombatTargetPositionX,
            initial.CombatTargetPositionY,
            initial.CombatTargetHitPoints,
            maxHitPoints: initial.CombatTargetMaxHitPoints,
            magicResistance: initial.CombatTargetMagicResistance,
            monsterLevel: initial.CombatTargetMonsterLevel,
            petrified: initial.CombatTargetPetrified);
        var executor = new StoreSimulationExecutor(
            new StoreCatalog(),
            initial.Gold,
            initial.Experience,
            initial.Life,
            initial.Mana,
            startingManaMaximum: initial.ManaMaximum,
            startingLifeMaximum: initial.LifeMaximum,
            startingCharacterLevel: initial.CharacterLevel,
            startingPositionX: initial.PositionX,
            startingPositionY: initial.PositionY,
            startingAttributes: PlayerAttributesState.Zero with {
                Magic = new PlayerAttributeState(initial.Magic, initial.Magic),
            },
            startingCombatTargets: [target],
            startingSpells: spells,
            startingMemorizedSpells: initial.MemorizedSpells
                .Select(spell => new MemorizedSpellState(spell.SpellId, spell.Level))
                .ToArray(),
            startingRandomSeed: checked((uint)fixture.RngSeed));

        var result = ReplayFixtureExecutor.Execute(
            fixture,
            executor,
            new AuthoritativeCommandServer(executor));

        var monster = Assert.Single(result.FinalSnapshot.Monsters);
        Assert.Equal(37, monster.HitPoints);
        Assert.Equal(2353, monster.HitPointsQ6);
        Assert.Equal(10UL, result.FinalSnapshot.Tick);
        var projectile = Assert.Single(result.FinalSnapshot.Projectiles);
        Assert.Equal(9U, projectile.LastCollisionTargetEntityId);
        Assert.Equal(6U, projectile.RemainingTicks);
        Assert.Equal((int)AuthoritativeProjectileBehavior.BoneSpirit, projectile.Behavior);
        Assert.Equal((int)AuthoritativeProjectilePhase.Impact, projectile.Phase);
        Assert.Equal(4, projectile.ResistantDamageDivisor);
        Assert.Equal(
            fixture.Checkpoints.Select(checkpoint => checkpoint.StateSha256),
            result.Checkpoints.Select(checkpoint => checkpoint.ActualStateSha256));
    }

    [Fact]
    public void HellfireFireballBlockFixtureRetainsImpactAndResolvesSplash()
    {
        var path = Path.Combine(
            AppContext.BaseDirectory,
            "Fixtures",
            "gameplay-fireball-hellfire-block.json");
        var fixture = ReplayFixtureLoader.Load(File.ReadAllText(path));
        var spells = LoadReplaySpells(fixture, "projectile-variants");
        var initial = fixture.InitialState;
        var executor = new StoreSimulationExecutor(
            new StoreCatalog(),
            initial.Gold,
            initial.Experience,
            initial.Life,
            initial.Mana,
            startingManaMaximum: initial.ManaMaximum,
            startingLifeMaximum: initial.Life,
            startingCharacterLevel: initial.CharacterLevel,
            startingPositionX: initial.PositionX,
            startingPositionY: initial.PositionY,
            startingSpells: spells,
            startingMemorizedSpells: initial.MemorizedSpells
                .Select(spell => new MemorizedSpellState(spell.SpellId, spell.Level))
                .ToArray(),
            startingAttributes: PlayerAttributesState.Zero with {
                Magic = new PlayerAttributeState(initial.Magic, initial.Magic),
            },
            startingCombatRules: new AuthoritativeCombatRules(
                10,
                1,
                100,
                gameVariant: fixture.GameVariant),
            startingRandomSeed: checked((uint)fixture.RngSeed),
            gameMode: DiabloGameMode.Multiplayer);

        var result = ReplayFixtureExecutor.Execute(
            fixture,
            executor,
            new AuthoritativeCommandServer(executor));

        var secondary = Assert.IsType<ReplaySecondaryPlayer>(initial.SecondaryPlayer);
        var victim = executor.GetPlayerState(secondary.Player);
        Assert.Equal(1987, victim.Life);
        Assert.Equal(DiabloGameVariant.Hellfire, fixture.GameVariant);
        Assert.Equal(17UL, result.FinalSnapshot.Tick);
        Assert.Equal(2, result.Checkpoints.Count);
        Assert.Empty(result.FinalSnapshot.Projectiles);
        Assert.Equal(
            fixture.Checkpoints.Select(checkpoint => checkpoint.StateSha256),
            result.Checkpoints.Select(checkpoint => checkpoint.ActualStateSha256));
    }

    [Fact]
    public void HellfireFireballSecondaryWarriorBlocksAtClassChanceBeforeSplash()
    {
        var path = Path.Combine(
            AppContext.BaseDirectory,
            "Fixtures",
            "gameplay-fireball-hellfire-secondary-warrior-block-chance.json");
        var fixture = ReplayFixtureLoader.Load(File.ReadAllText(path));
        var spells = LoadReplaySpells(fixture, "projectile-variants");
        var classes = AuthoritativePlayerClassCatalog.LoadTsv(
            "classes.tsv",
            File.ReadAllText(Path.Combine(FindRepositoryRoot(), "server", "content", "base", "classes.tsv")));
        var initial = fixture.InitialState;
        var executor = new StoreSimulationExecutor(
            new StoreCatalog(),
            initial.Gold,
            initial.Experience,
            initial.Life,
            initial.Mana,
            startingManaMaximum: initial.ManaMaximum,
            startingLifeMaximum: initial.LifeMaximum,
            startingCharacterLevel: initial.CharacterLevel,
            startingLevelId: initial.LevelId,
            startingPlayerClasses: classes,
            startingPositionX: initial.PositionX,
            startingPositionY: initial.PositionY,
            startingAttributes: PlayerAttributesState.Zero with {
                Magic = new PlayerAttributeState(initial.Magic, initial.Magic),
            },
            startingCombatRules: new AuthoritativeCombatRules(
                10,
                1,
                100,
                gameVariant: fixture.GameVariant),
            startingSpells: spells,
            startingMemorizedSpells: initial.MemorizedSpells
                .Select(spell => new MemorizedSpellState(spell.SpellId, spell.Level))
                .ToArray(),
            startingRandomSeed: checked((uint)fixture.RngSeed),
            gameMode: DiabloGameMode.Multiplayer);

        var result = ReplayFixtureExecutor.Execute(
            fixture,
            executor,
            new AuthoritativeCommandServer(executor));

        var secondary = Assert.IsType<ReplaySecondaryPlayer>(initial.SecondaryPlayer);
        var victim = executor.GetPlayerState(secondary.Player);
        Assert.Equal(CommandStatus.Accepted, Assert.Single(result.Results).Status);
        Assert.Equal(1984, victim.Life);
        Assert.Equal(17UL, result.FinalSnapshot.Tick);
        Assert.Equal(3, result.Checkpoints.Count);
        Assert.Empty(result.FinalSnapshot.Projectiles);
        Assert.Equal(
            fixture.Checkpoints.Select(checkpoint => checkpoint.StateSha256),
            result.Checkpoints.Select(checkpoint => checkpoint.ActualStateSha256));
    }

    [Fact]
    public void HellfireChargedBoltBlockFixturePreservesLifeAndConsumesVariantRng()
    {
        var path = Path.Combine(
            AppContext.BaseDirectory,
            "Fixtures",
            "gameplay-charged-bolt-hellfire-block.json");
        var fixture = ReplayFixtureLoader.Load(File.ReadAllText(path));
        var spells = LoadReplaySpells(fixture, "charged-bolt");
        var initial = fixture.InitialState;
        var executor = new StoreSimulationExecutor(
            new StoreCatalog(),
            initial.Gold,
            initial.Experience,
            initial.Life,
            initial.Mana,
            startingManaMaximum: initial.ManaMaximum,
            startingLifeMaximum: initial.Life,
            startingPositionX: initial.PositionX,
            startingPositionY: initial.PositionY,
            startingAttributes: PlayerAttributesState.Zero with {
                Magic = new PlayerAttributeState(initial.Magic, initial.Magic),
            },
            startingSpells: spells,
            startingCombatRules: new AuthoritativeCombatRules(
                10,
                1,
                100,
                gameVariant: fixture.GameVariant),
            startingMemorizedSpells: initial.MemorizedSpells
                .Select(spell => new MemorizedSpellState(spell.SpellId, spell.Level))
                .ToArray(),
            startingRandomSeed: checked((uint)fixture.RngSeed));

        var result = ReplayFixtureExecutor.Execute(
            fixture,
            executor,
            new AuthoritativeCommandServer(executor));

        var secondary = Assert.IsType<ReplaySecondaryPlayer>(initial.SecondaryPlayer);
        var victim = executor.GetPlayerState(secondary.Player);
        Assert.True(victim.Life < secondary.Life);
        Assert.Equal(DiabloPlayerCombatMode.GotHit, victim.CombatMode);
        Assert.Equal(
            [1U, secondary.EntityId],
            result.FinalSnapshot.Players.Select(player => player.EntityId));
        Assert.Equal((int)victim.CombatMode, (int)result.FinalSnapshot.Players[1].CombatMode);
        Assert.Equal(DiabloGameVariant.Hellfire, fixture.GameVariant);
        Assert.Equal(5UL, result.FinalSnapshot.Tick);
        Assert.Equal(
            fixture.Checkpoints.Select(checkpoint => checkpoint.StateSha256),
            result.Checkpoints.Select(checkpoint => checkpoint.ActualStateSha256));
    }

    [Fact]
    public void HellfireChargedBoltSecondaryWarriorUsesClassBlockChance()
    {
        var path = Path.Combine(
            AppContext.BaseDirectory,
            "Fixtures",
            "gameplay-charged-bolt-hellfire-secondary-warrior-block-chance.json");
        var fixture = ReplayFixtureLoader.Load(File.ReadAllText(path));
        var spells = LoadReplaySpells(fixture, "charged-bolt");
        var classes = AuthoritativePlayerClassCatalog.LoadTsv(
            "classes.tsv",
            File.ReadAllText(Path.Combine(FindRepositoryRoot(), "server", "content", "base", "classes.tsv")));
        var initial = fixture.InitialState;
        var executor = new StoreSimulationExecutor(
            new StoreCatalog(),
            initial.Gold,
            initial.Experience,
            initial.Life,
            initial.Mana,
            startingManaMaximum: initial.ManaMaximum,
            startingLifeMaximum: initial.LifeMaximum,
            startingCharacterLevel: initial.CharacterLevel,
            startingLevelId: initial.LevelId,
            startingPlayerClasses: classes,
            startingPositionX: initial.PositionX,
            startingPositionY: initial.PositionY,
            startingAttributes: PlayerAttributesState.Zero with {
                Magic = new PlayerAttributeState(initial.Magic, initial.Magic),
            },
            startingCombatRules: new AuthoritativeCombatRules(
                10,
                1,
                100,
                gameVariant: fixture.GameVariant),
            startingSpells: spells,
            startingMemorizedSpells: initial.MemorizedSpells
                .Select(spell => new MemorizedSpellState(spell.SpellId, spell.Level))
                .ToArray(),
            startingRandomSeed: checked((uint)fixture.RngSeed),
            gameMode: DiabloGameMode.Multiplayer);

        var result = ReplayFixtureExecutor.Execute(
            fixture,
            executor,
            new AuthoritativeCommandServer(executor));

        var secondary = Assert.IsType<ReplaySecondaryPlayer>(initial.SecondaryPlayer);
        var victim = executor.GetPlayerState(secondary.Player);
        Assert.True(victim.Life < secondary.Life);
        Assert.Equal(DiabloGameVariant.Hellfire, fixture.GameVariant);
        Assert.Equal(5UL, result.FinalSnapshot.Tick);
        Assert.Equal(2, result.Checkpoints.Count);
        Assert.Equal(
            fixture.Checkpoints.Select(checkpoint => checkpoint.StateSha256),
            result.Checkpoints.Select(checkpoint => checkpoint.ActualStateSha256));
    }

    [Fact]
    public void HellfireChargedBoltPrimaryWarriorUsesClassBlockChanceFromSecondaryCast()
    {
        var fixture = LoadReplayFixture(
            "gameplay-charged-bolt-hellfire-primary-warrior-block-chance.json");
        var spells = LoadReplaySpells(fixture, "charged-bolt");
        var classes = AuthoritativePlayerClassCatalog.LoadTsv(
            "classes.tsv",
            File.ReadAllText(Path.Combine(FindRepositoryRoot(), "server", "content", "base", "classes.tsv")));
        var initial = fixture.InitialState;
        var executor = new StoreSimulationExecutor(
            new StoreCatalog(),
            initial.Gold,
            initial.Experience,
            initial.Life,
            initial.Mana,
            startingManaMaximum: initial.ManaMaximum,
            startingLifeMaximum: initial.LifeMaximum,
            startingCharacterLevel: initial.CharacterLevel,
            startingCharacterClassId: checked((uint)initial.CharacterClass),
            startingPlayerClasses: classes,
            startingEquipment: initial.Equipment
                .Select(item => item.ToEquippedStoreItem())
                .ToArray(),
            startingPositionX: initial.PositionX,
            startingPositionY: initial.PositionY,
            startingAttributes: PlayerAttributesState.Zero with {
                Magic = new PlayerAttributeState(initial.Magic, initial.Magic),
                Dexterity = new PlayerAttributeState(initial.Dexterity, initial.Dexterity),
            },
            startingCombatRules: new AuthoritativeCombatRules(
                10,
                1,
                100,
                gameVariant: fixture.GameVariant),
            startingSpells: spells,
            startingRandomSeed: checked((uint)fixture.RngSeed),
            gameMode: DiabloGameMode.Multiplayer);

        var result = ReplayFixtureExecutor.Execute(
            fixture,
            executor,
            new AuthoritativeCommandServer(executor));

        var player = executor.GetPlayerState(initial.Player);
        var secondarySnapshot = Assert.Single(
            result.FinalSnapshot.Players,
            candidate => candidate.EntityId == 8);
        Assert.Equal(CommandStatus.Accepted, Assert.Single(result.Results).Status);
        Assert.Equal(608, player.Life);
        Assert.Equal(DiabloPlayerCombatMode.Block, player.CombatMode);
        Assert.Equal(9UL, player.CombatModeEndTick);
        Assert.Equal(634, secondarySnapshot.Mana);
        Assert.Equal(5UL, result.FinalSnapshot.Tick);
        Assert.Equal(2, result.Checkpoints.Count);
        Assert.Equal(3, result.FinalSnapshot.Projectiles.Count);
        Assert.Equal(
            2,
            result.FinalSnapshot.Projectiles.Count(
                projectile => projectile.LastCollisionTargetEntityId == 1U));
        Assert.Equal(
            fixture.Checkpoints.Select(checkpoint => checkpoint.StateSha256),
            result.Checkpoints.Select(checkpoint => checkpoint.ActualStateSha256));
    }

    [Fact]
    public void HellfireFireboltBlockFixtureRetainsImpactAndPreservesLife()
    {
        var path = Path.Combine(
            AppContext.BaseDirectory,
            "Fixtures",
            "gameplay-firebolt-hellfire-block.json");
        var fixture = ReplayFixtureLoader.Load(File.ReadAllText(path));
        var spells = LoadReplaySpells(fixture, "projectile-variants");
        var initial = fixture.InitialState;
        var executor = new StoreSimulationExecutor(
            new StoreCatalog(),
            initial.Gold,
            initial.Experience,
            initial.Life,
            initial.Mana,
            startingManaMaximum: initial.ManaMaximum,
            startingLifeMaximum: initial.Life,
            startingPositionX: initial.PositionX,
            startingPositionY: initial.PositionY,
            startingAttributes: PlayerAttributesState.Zero with {
                Magic = new PlayerAttributeState(initial.Magic, initial.Magic),
            },
            startingCombatRules: new AuthoritativeCombatRules(
                10,
                1,
                100,
                gameVariant: fixture.GameVariant),
            startingSpells: spells,
            startingMemorizedSpells: initial.MemorizedSpells
                .Select(spell => new MemorizedSpellState(spell.SpellId, spell.Level))
                .ToArray(),
            startingRandomSeed: checked((uint)fixture.RngSeed),
            gameMode: DiabloGameMode.Multiplayer);

        var result = ReplayFixtureExecutor.Execute(
            fixture,
            executor,
            new AuthoritativeCommandServer(executor));

        var secondary = Assert.IsType<ReplaySecondaryPlayer>(initial.SecondaryPlayer);
        var victim = executor.GetPlayerState(secondary.Player);
        Assert.Equal(secondary.Life, victim.Life);
        Assert.Equal(DiabloPlayerCombatMode.Block, victim.CombatMode);
        Assert.Equal(5UL, result.FinalSnapshot.Tick);
        Assert.Equal(3, result.Checkpoints.Count);
        Assert.Empty(result.FinalSnapshot.Projectiles);
        Assert.Equal(
            fixture.Checkpoints.Select(checkpoint => checkpoint.StateSha256),
            result.Checkpoints.Select(checkpoint => checkpoint.ActualStateSha256));
    }

}
