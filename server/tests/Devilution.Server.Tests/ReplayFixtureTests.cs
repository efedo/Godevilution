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
    public void ShippedBaseAndHellfireFixturesUseCurrentManifestIdentities()
    {
        var repositoryRoot = FindRepositoryRoot();
        var baseRoot = Path.Combine(repositoryRoot, "server", "content", "base");
        var hellfireRoot = Path.Combine(repositoryRoot, "server", "content", "hellfire");
        var baseCompatibilityPack = ContentPackLoader.LoadDirectory(
            "devilution.base",
            "0.1.0",
            baseRoot);
        var basePack = ContentPackLoader.LoadManifestDirectory(
            baseRoot);
        var hellfirePack = ContentPackLoader.LoadManifestDirectory(
            hellfireRoot);
        var expected = new Dictionary<string, string>(StringComparer.Ordinal) {
            ["devilution.base"] = new ContentManifest(
                "devilution.base",
                "0.1.0",
                [baseCompatibilityPack]).Sha256,
            ["hellfire"] = new ContentManifest(
                "hellfire",
                "1",
                [basePack, hellfirePack]).Sha256,
        };
        var fixtures = Directory.EnumerateFiles(
                Path.Combine(repositoryRoot, "test", "fixtures", "replay"),
                "*.json",
                SearchOption.TopDirectoryOnly)
            .Select(path => (Path: path, Fixture: ReplayFixtureLoader.Load(File.ReadAllText(path))))
            .Where(entry => entry.Fixture.ContentManifest is ReplayContentManifest identity
                && expected.ContainsKey(identity.Id))
            .ToArray();

        Assert.NotEmpty(fixtures);
        foreach (var entry in fixtures) {
            var identity = Assert.IsType<ReplayContentManifest>(entry.Fixture.ContentManifest);
            Assert.True(
                string.Equals(expected[identity.Id], identity.Sha256, StringComparison.Ordinal),
                $"Replay fixture '{Path.GetFileName(entry.Path)}' uses a stale {identity.Id} manifest.");
        }
    }

    [Fact]
    public void ProjectionOnlyCheckpointMarkerLoadsWithoutHashValidation()
    {
        const string json = """
            {
              "format_version": 1,
              "fixture_id": "gameplay/projection-only",
              "protocol_schema_version": "0.1.0",
              "tick_rate_hz": 20,
              "rng_seed": 1,
              "initial_state": {
                "player": "A",
                "gold": 0,
                "experience": 0,
                "life": 1,
                "mana": 1
              },
              "commands": [{
                "client_sequence": 1,
                "target_tick": 1,
                "server_receipt_sequence": 1,
                "kind": "Move",
                "payload": {
                  "direction_x": 0,
                  "direction_y": 0
                }
              }],
              "checkpoints": [{
                "tick": 1,
                "state_sha256": "timeline-only"
              }]
            }
            """;

        var fixture = ReplayFixtureLoader.Load(json);

        var checkpoint = Assert.Single(fixture.Checkpoints);
        Assert.Equal(1UL, checkpoint.Tick);
        Assert.Equal("timeline-only", checkpoint.StateSha256);
    }

    [Fact]
    public void ReplayFixtureCarriesSemanticAbilityKindIntoTheInitialSnapshot()
    {
        const string json = """
            {
              "format_version": 1,
              "fixture_id": "gameplay/ability-kind",
              "protocol_schema_version": "0.1.0",
              "tick_rate_hz": 20,
              "rng_seed": 1,
              "initial_state": {
                "player": "A",
                "gold": 0,
                "experience": 0,
                "life": 1,
                "mana": 1,
                "ability_kind": 1
              },
              "commands": [{
                "client_sequence": 1,
                "target_tick": 0,
                "server_receipt_sequence": 1,
                "kind": "Move",
                "payload": {
                  "direction_x": 0,
                  "direction_y": 0
                }
              }],
              "checkpoints": []
            }
            """;

        var fixture = ReplayFixtureLoader.Load(json);
        Assert.Equal(DiabloPlayerAbilityKind.Repair, fixture.InitialState.AbilityKind);

        var executor = new StoreSimulationExecutor(
            new StoreCatalog(),
            startingGold: 0,
            startingLife: 1,
            startingMana: 1,
            startingAbilityKind: fixture.InitialState.AbilityKind,
            startingRandomSeed: checked((uint)fixture.RngSeed));
        var result = ReplayFixtureExecutor.Execute(
            fixture,
            executor,
            new AuthoritativeCommandServer(executor));

        Assert.Equal(
            PlayerAbilityKind.Repair,
            Assert.Single(result.InitialSnapshot.Players).AbilityKind);
    }

    [Fact]
    public void ReplayFixtureParsesCombatTargetAcidResistance()
    {
        const string json = """
            {
              "format_version": 1,
              "fixture_id": "gameplay/acid-resistance",
              "protocol_schema_version": "0.1.0",
              "tick_rate_hz": 20,
              "rng_seed": 1,
              "initial_state": {
                "player": "A",
                "gold": 0,
                "experience": 0,
                "life": 1,
                "mana": 1,
                "combat_target_entity_id": 9,
                "combat_target_hit_points": 5,
                "combat_target_max_hit_points": 5,
                "combat_target_acid_resistance": 100
              },
              "commands": [{
                "client_sequence": 1,
                "target_tick": 0,
                "server_receipt_sequence": 1,
                "kind": "Move",
                "payload": {
                  "direction_x": 0,
                  "direction_y": 0
                }
              }],
              "checkpoints": []
            }
            """;

        var fixture = ReplayFixtureLoader.Load(json);

        Assert.Equal(100, fixture.InitialState.CombatTargetAcidResistance);
    }

    [Fact]
    public void ReplayFixtureParsesCombatTargetBerserkedState()
    {
        const string json = """
            {
              "format_version": 1,
              "fixture_id": "gameplay/berserked-state",
              "protocol_schema_version": "0.1.0",
              "tick_rate_hz": 20,
              "rng_seed": 1,
              "initial_state": {
                "player": "A",
                "gold": 0,
                "experience": 0,
                "life": 1,
                "mana": 1,
                "combat_target_entity_id": 9,
                "combat_target_hit_points": 5,
                "combat_target_max_hit_points": 5,
                "combat_target_berserked": true
              },
              "commands": [{
                "client_sequence": 1,
                "target_tick": 0,
                "server_receipt_sequence": 1,
                "kind": "Move",
                "payload": {
                  "direction_x": 0,
                  "direction_y": 0
                }
              }],
              "checkpoints": []
            }
            """;

        var fixture = ReplayFixtureLoader.Load(json);

        Assert.True(fixture.InitialState.CombatTargetBerserked);
    }

    [Fact]
    public void ReplayFixtureRejectsBerserkedStateWithoutCombatTarget()
    {
        const string json = """
            {
              "format_version": 1,
              "fixture_id": "gameplay/invalid-berserked-state",
              "protocol_schema_version": "0.1.0",
              "tick_rate_hz": 20,
              "rng_seed": 1,
              "initial_state": {
                "player": "A",
                "gold": 0,
                "experience": 0,
                "life": 1,
                "mana": 1,
                "combat_target_berserked": true
              },
              "commands": [{
                "client_sequence": 1,
                "target_tick": 0,
                "server_receipt_sequence": 1,
                "kind": "Move",
                "payload": {
                  "direction_x": 0,
                  "direction_y": 0
                }
              }],
              "checkpoints": []
            }
            """;

        var exception = Assert.Throws<InvalidDataException>(() => ReplayFixtureLoader.Load(json));

        Assert.Equal(
            "Replay fixture contains invalid combat-target occupancy state.",
            exception.Message);
    }

    [Fact]
    public void BasicBuyFixtureLoadsAndSortsByAuthoritativeOrder()
    {
        var fixture = LoadFixture();

        Assert.Equal("stores/basic-buy", fixture.FixtureId);
        Assert.Equal(305419896UL, fixture.RngSeed);
        Assert.Equal([1UL, 2UL], fixture.OrderedCommands.Select(command => command.ClientSequence));
        Assert.Equal("OpenStore", fixture.OrderedCommands[0].Kind);
        Assert.Equal("BuyItem", fixture.OrderedCommands[1].Kind);
        Assert.Equal(0U, fixture.OrderedCommands[1].StoreSlot);
    }

    [Fact]
    public void BasicBuyFixtureExecutesCommandsAndMatchesLegacyInitialHash()
    {
        var fixture = LoadFixture();
        var catalog = new StoreCatalog();
        catalog.AddStore(1, [new StoreItem(0, 42, 75)]);
        fixture = StoreOfferTestCommands.BindFixture(fixture, catalog);
        var executor = new StoreSimulationExecutor(
            catalog,
            fixture.InitialState.Gold,
            fixture.InitialState.Experience,
            fixture.InitialState.Life,
            fixture.InitialState.Mana,
            startingManaMaximum: fixture.InitialState.ManaMaximum,
            startingRandomSeed: checked((uint)fixture.RngSeed));
        var commandServer = new AuthoritativeCommandServer(executor);

        var result = ReplayFixtureExecutor.Execute(fixture, executor, commandServer);

        Assert.Equal([CommandStatus.Accepted, CommandStatus.Accepted], result.Results.Select(command => command.Status));
        Assert.Equal([1UL, 2UL], result.Results.Select(command => command.ServerReceiptSequence));
        Assert.Equal(25U, Assert.Single(result.FinalSnapshot.Players).Gold);
        var checkpoint = Assert.Single(fixture.Checkpoints);
        Assert.Equal(0UL, checkpoint.Tick);
        Assert.Equal(checkpoint.StateSha256, LegacyReplayStateHasher.Compute(fixture));
        Assert.NotEqual(checkpoint.StateSha256, result.InitialSnapshot.StateSha256);
    }

    [Fact]
    public void TransactionParityFixtureExecutesPurchaseSaleAndManaRefill()
    {
        var path = Path.Combine(AppContext.BaseDirectory, "Fixtures", "transaction-parity.json");
        var fixture = ReplayFixtureLoader.Load(File.ReadAllText(path));
        var catalog = new StoreCatalog();
        catalog.AddStore(1, [new StoreItem(0, 42, 75, AuthoritativeItemState.Empty with { ItemType = 1, Value = 75, IdentifiedValue = 75, Durability = 1, MaxDurability = 1 })]);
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

        Assert.Equal([CommandStatus.Accepted, CommandStatus.Accepted, CommandStatus.Accepted, CommandStatus.Accepted, CommandStatus.Accepted], result.Results.Select(command => command.Status));
        var player = Assert.Single(result.FinalSnapshot.Players);
        Assert.Equal(33U, player.Gold);
        Assert.Equal(640, player.Mana);
        Assert.Empty(player.Inventory);
    }

    [Fact]
    public void GoldTopologyFixtureMatchesNativeStorePileAndGridTransitions()
    {
        var path = Path.Combine(
            AppContext.BaseDirectory,
            "Fixtures",
            "gold-topology-parity.json");
        var fixture = ReplayFixtureLoader.Load(File.ReadAllText(path));
        var catalog = new StoreCatalog();
        catalog.AddStore(1, [new StoreItem(
            0,
            42,
            100,
            AuthoritativeItemState.Empty with {
                ItemType = 1,
                Value = 100,
                IdentifiedValue = 100,
                Durability = 1,
                MaxDurability = 1,
            })]);
        var combatRules = new AuthoritativeCombatRules(10, 1, 100);
        var goldState = AuthoritativeItemState.Empty with {
            ItemType = combatRules.DeathGoldItemType,
            Value = checked((int)fixture.InitialState.Gold),
            IdentifiedValue = checked((int)fixture.InitialState.Gold),
            ItemIndex = combatRules.DeathGoldItemIndex,
            StatFlag = true,
        };
        var inventoryGrid = Enumerable.Repeat(-1, 40).ToArray();
        inventoryGrid[checked((int)fixture.InitialState.GoldStackCell)] = 0;
        fixture = StoreOfferTestCommands.BindFixture(fixture, catalog);
        var executor = new StoreSimulationExecutor(
            catalog,
            fixture.InitialState.Gold,
            fixture.InitialState.Experience,
            fixture.InitialState.Life,
            fixture.InitialState.Mana,
            startingInventoryGrid: inventoryGrid,
            startingManaMaximum: fixture.InitialState.ManaMaximum,
            startingCombatRules: combatRules,
            startingInventory: [new OwnedStoreItem(
                0,
                0,
                fixture.InitialState.GoldStackSeed,
                fixture.InitialState.Gold,
                0,
                goldState)],
            startingRandomSeed: checked((uint)fixture.RngSeed));

        var result = ReplayFixtureExecutor.Execute(
            fixture,
            executor,
            new AuthoritativeCommandServer(executor));

        Assert.All(result.Results, command => Assert.Equal(CommandStatus.Accepted, command.Status));
        var player = Assert.Single(result.FinalSnapshot.Players);
        Assert.Equal(15U, player.Gold);
        var gold = Assert.Single(player.Inventory);
        var expectedRandom = new DiabloRandom(checked((uint)fixture.RngSeed));
        Assert.Equal(unchecked((uint)expectedRandom.AdvanceRndSeed()), gold.ItemSeed);
        Assert.Equal(15U, gold.Price);
        Assert.Equal(0, player.InventoryGrid[39]);
        Assert.Equal(640, player.Mana);
        Assert.Equal(expectedRandom.State, result.FinalSnapshot.RandomState);
    }

    [Fact]
    public void GameplayFixtureExecutesMovementAndCombatTransitions()
    {
        var path = Path.Combine(AppContext.BaseDirectory, "Fixtures", "gameplay-movement-combat.json");
        var fixture = ReplayFixtureLoader.Load(File.ReadAllText(path));
        var executor = new StoreSimulationExecutor(
            new StoreCatalog(),
            fixture.InitialState.Gold,
            fixture.InitialState.Experience,
            fixture.InitialState.Life,
            fixture.InitialState.Mana,
            startingManaMaximum: fixture.InitialState.ManaMaximum,
            startingPositionX: fixture.InitialState.PositionX,
            startingPositionY: fixture.InitialState.PositionY,
            startingLifeMaximum: fixture.InitialState.Life,
            startingCharacterLevel: fixture.InitialState.CharacterLevel,
            startingCombatTargets: [new AuthoritativeCombatTarget(9, 2, 0, 11, 2)],
            startingRandomSeed: checked((uint)fixture.RngSeed));
        var result = ReplayFixtureExecutor.Execute(fixture, executor, new AuthoritativeCommandServer(executor));
        var player = Assert.Single(result.FinalSnapshot.Players);

        Assert.Equal([CommandStatus.Accepted, CommandStatus.Accepted, CommandStatus.Accepted], result.Results.Select(command => command.Status));
        Assert.Equal(1, player.PositionX);
        Assert.Equal(100U, player.Experience);
        Assert.Equal(40, player.Life);
    }

    [Fact]
    public void GameplaySpellFixtureExecutesDataDrivenHealingTransition()
    {
        var path = Path.Combine(AppContext.BaseDirectory, "Fixtures", "gameplay-spell-cast.json");
        var fixture = ReplayFixtureLoader.Load(File.ReadAllText(path));
        var spells = LoadReplaySpells(fixture, "spell-cast");
        var executor = new StoreSimulationExecutor(
            new StoreCatalog(),
            fixture.InitialState.Gold,
            fixture.InitialState.Experience,
            fixture.InitialState.Life,
            fixture.InitialState.Mana,
            startingManaMaximum: fixture.InitialState.ManaMaximum,
            startingLifeMaximum: 40,
            startingSpells: spells,
            startingAbilitySpellId: fixture.InitialState.AbilitySpellId,
            startingMemorizedSpells: fixture.InitialState.MemorizedSpells
                .Select(spell => new MemorizedSpellState(spell.SpellId, spell.Level))
                .ToArray(),
            startingRandomSeed: checked((uint)fixture.RngSeed));

        var result = ReplayFixtureExecutor.Execute(fixture, executor, new AuthoritativeCommandServer(executor));
        var player = Assert.Single(result.FinalSnapshot.Players);
        Assert.Equal([CommandStatus.Accepted], result.Results.Select(command => command.Status));
        Assert.Equal(5, player.Mana);
        Assert.Equal(40, player.Life);
    }

    [Fact]
    public void ChargedBoltFixtureMatchesNativeSpawnVectorAndRngState()
    {
        var path = Path.Combine(AppContext.BaseDirectory, "Fixtures", "gameplay-charged-bolt.json");
        var fixture = ReplayFixtureLoader.Load(File.ReadAllText(path));
        var spells = LoadReplaySpells(fixture, "charged-bolt");
        var executor = new StoreSimulationExecutor(
            new StoreCatalog(),
            fixture.InitialState.Gold,
            fixture.InitialState.Experience,
            fixture.InitialState.Life,
            fixture.InitialState.Mana,
            startingManaMaximum: fixture.InitialState.ManaMaximum,
            startingLifeMaximum: fixture.InitialState.Life,
            startingPositionX: fixture.InitialState.PositionX,
            startingPositionY: fixture.InitialState.PositionY,
            startingAttributes: PlayerAttributesState.Zero with {
                Magic = new PlayerAttributeState(
                    fixture.InitialState.Magic,
                    fixture.InitialState.Magic),
            },
            startingSpells: spells,
            startingMemorizedSpells: fixture.InitialState.MemorizedSpells
                .Select(spell => new MemorizedSpellState(spell.SpellId, spell.Level))
                .ToArray(),
            startingRandomSeed: checked((uint)fixture.RngSeed));

        var result = ReplayFixtureExecutor.Execute(
            fixture,
            executor,
            new AuthoritativeCommandServer(executor));

        Assert.Equal(CommandStatus.Accepted, Assert.Single(result.Results).Status);
        Assert.Equal(14, Assert.Single(result.FinalSnapshot.Players).Mana);
        Assert.Equal(5, result.FinalSnapshot.Projectiles.Count);
        Assert.Equal([13, 11, 7, 11, 8], result.FinalSnapshot.Projectiles.Select(projectile => projectile.PathIndex));
        Assert.Equal([7, 8, 6, 6, 1], result.FinalSnapshot.Projectiles.Select(projectile => projectile.Damage));
        Assert.Equal(0x7162D42BU, result.FinalSnapshot.RandomState);
        Assert.Equal(
            Assert.Single(fixture.Checkpoints).StateSha256,
            result.FinalSnapshot.StateSha256);
    }

    [Fact]
    public void ChargedBoltResolutionFixtureAdvancesCheckpointOnlyTicks()
    {
        var path = Path.Combine(
            AppContext.BaseDirectory,
            "Fixtures",
            "gameplay-charged-bolt-resolution.json");
        var fixture = ReplayFixtureLoader.Load(File.ReadAllText(path));
        var spells = LoadReplaySpells(fixture, "charged-bolt");
        var target = new AuthoritativeCombatTarget(
            fixture.InitialState.CombatTargetEntityId,
            fixture.InitialState.CombatTargetPositionX,
            fixture.InitialState.CombatTargetPositionY,
            fixture.InitialState.CombatTargetHitPoints,
            maxHitPoints: fixture.InitialState.CombatTargetMaxHitPoints,
            lightningResistance: fixture.InitialState.CombatTargetLightningResistance,
            monsterLevel: fixture.InitialState.CombatTargetMonsterLevel,
            moving: fixture.InitialState.CombatTargetMoving,
            futurePositionX: fixture.InitialState.CombatTargetFuturePositionX,
            futurePositionY: fixture.InitialState.CombatTargetFuturePositionY,
            petrified: fixture.InitialState.CombatTargetPetrified,
            stoneCurseImmune: fixture.InitialState.CombatTargetStoneCurseImmune,
            demon: fixture.InitialState.CombatTargetDemon);
        var executor = new StoreSimulationExecutor(
            new StoreCatalog(),
            fixture.InitialState.Gold,
            fixture.InitialState.Experience,
            fixture.InitialState.Life,
            fixture.InitialState.Mana,
            startingManaMaximum: fixture.InitialState.ManaMaximum,
            startingLifeMaximum: fixture.InitialState.Life,
            startingPositionX: fixture.InitialState.PositionX,
            startingPositionY: fixture.InitialState.PositionY,
            startingAttributes: PlayerAttributesState.Zero with {
                Magic = new PlayerAttributeState(
                    fixture.InitialState.Magic,
                    fixture.InitialState.Magic),
            },
            startingCombatTargets: [target],
            startingSpells: spells,
            startingMemorizedSpells: fixture.InitialState.MemorizedSpells
                .Select(spell => new MemorizedSpellState(spell.SpellId, spell.Level))
                .ToArray(),
            startingRandomSeed: checked((uint)fixture.RngSeed));

        var result = ReplayFixtureExecutor.Execute(
            fixture,
            executor,
            new AuthoritativeCommandServer(executor));

        Assert.Equal(5UL, result.FinalSnapshot.Tick);
        Assert.Equal(2, result.Checkpoints.Count);
        var monster = Assert.Single(result.FinalSnapshot.Monsters);
        Assert.Equal(27, monster.HitPoints);
        Assert.Equal(1696, monster.HitPointsQ6);
        Assert.Equal(0x80DD0724U, result.FinalSnapshot.RandomState);
        Assert.Equal(4, result.FinalSnapshot.Projectiles.Count);
        Assert.Equal(
            2,
            result.FinalSnapshot.Projectiles.Count(projectile =>
                projectile.Phase == (int)AuthoritativeProjectilePhase.Impact));
        Assert.Equal(
            fixture.Checkpoints.Select(checkpoint => checkpoint.StateSha256),
            result.Checkpoints.Select(checkpoint => checkpoint.ActualStateSha256));
    }

    [Fact]
    public void FireWallResolutionFixtureMatchesValidatedBaseContentAndNativeLifecycle()
    {
        var fixture = LoadReplayFixture("gameplay-fire-wall-resolution.json");
        var contentRoot = Path.Combine(FindRepositoryRoot(), "server", "content", "base");
        AssertUsesBaseContentManifest(fixture, contentRoot);
        var spells = AuthoritativeSpellCatalog.LoadTsv(
            "spells.tsv",
            File.ReadAllText(Path.Combine(contentRoot, "spells.tsv")));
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
            startingAbilitySpellId: fixture.InitialState.AbilitySpellId,
            startingMemorizedSpells: fixture.InitialState.MemorizedSpells
                .Select(spell => new MemorizedSpellState(spell.SpellId, spell.Level))
                .ToArray(),
            startingRandomSeed: checked((uint)fixture.RngSeed));

        var result = ReplayFixtureExecutor.Execute(
            fixture,
            executor,
            new AuthoritativeCommandServer(executor));
        Assert.Equal(
            [CommandStatus.Accepted, CommandStatus.Accepted],
            result.Results.Select(command => command.Status));
        Assert.Equal(8UL, result.FinalSnapshot.Tick);
        Assert.DoesNotContain(
            result.FinalSnapshot.Projectiles,
            projectile => projectile.Behavior == (int)AuthoritativeProjectileBehavior.FireWallController);
        Assert.NotEmpty(result.FinalSnapshot.Projectiles);
        Assert.All(
            result.FinalSnapshot.Projectiles,
            projectile => Assert.Equal(
                (int)AuthoritativeProjectileBehavior.FireWallSegment,
                projectile.Behavior));
        Assert.Contains(
            result.FinalSnapshot.Projectiles,
            projectile => projectile.PositionX == 14 && projectile.PositionY == 10);
        Assert.Equal(
            fixture.Checkpoints.Select(checkpoint => checkpoint.StateSha256),
            result.Checkpoints.Select(checkpoint => checkpoint.ActualStateSha256));
    }

    [Fact]
    public void FireWallSecondaryCastDamagesOnlyThePrimaryPlayer()
    {
        var fixture = LoadReplayFixture("gameplay-fire-wall-secondary-cast-primary-player.json");
        var initial = fixture.InitialState;
        var secondary = Assert.IsType<ReplaySecondaryPlayer>(initial.SecondaryPlayer);
        Assert.Equal((DiabloPlayerDirection)2, secondary.FacingDirection);
        var spells = LoadBaseSpells(fixture);
        var classes = AuthoritativePlayerClassCatalog.LoadTsv(
            "classes.tsv",
            File.ReadAllText(Path.Combine(FindRepositoryRoot(), "server", "content", "base", "classes.tsv")));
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
            startingFacingDirection: (DiabloPlayerDirection)initial.FacingDirection,
            startingLevelId: initial.LevelId,
            startingAttributes: PlayerAttributesState.Zero with {
                Magic = new PlayerAttributeState(initial.Magic, initial.Magic),
            },
            startingSpells: spells,
            startingCombatRules: CreateReplayCombatRules(fixture),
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
        Assert.Equal(8UL, result.FinalSnapshot.Tick);
        Assert.True(primary.Life < initial.Life);
        Assert.Equal(secondary.Life, secondaryState.Life);
        Assert.Equal(1464, secondaryState.Mana);
        Assert.Equal((DiabloPlayerDirection)7, secondaryState.FacingDirection);
        Assert.NotEqual(secondary.FacingDirection, secondaryState.FacingDirection);
        Assert.NotEmpty(result.FinalSnapshot.Projectiles);
        Assert.DoesNotContain(
            result.FinalSnapshot.Projectiles,
            projectile => projectile.Behavior == (int)AuthoritativeProjectileBehavior.FireWallController);
        Assert.All(result.FinalSnapshot.Projectiles, projectile => {
            Assert.Equal(
                (int)AuthoritativeProjectileBehavior.FireWallSegment,
                projectile.Behavior);
            Assert.Equal(secondary.EntityId, projectile.SourceEntityId);
            Assert.True(projectile.Damage >= 112);
            Assert.True(projectile.RemainingTicks > 700);
        });
        Assert.Contains(
            result.FinalSnapshot.Projectiles,
            projectile => projectile.SourceEntityId == secondary.EntityId
                && projectile.PositionX == initial.PositionX
                && projectile.PositionY == initial.PositionY);
        Assert.Equal(
            fixture.Checkpoints.Select(checkpoint => checkpoint.StateSha256),
            result.Checkpoints.Select(checkpoint => checkpoint.ActualStateSha256));
    }

    [Fact]
    public void LightningWallSecondaryCastDamagesOnlyThePrimaryPlayer()
    {
        var fixture = LoadReplayFixture("gameplay-lightning-wall-secondary-cast-primary-player.json");
        var initial = fixture.InitialState;
        var secondary = Assert.IsType<ReplaySecondaryPlayer>(initial.SecondaryPlayer);
        Assert.Equal((DiabloPlayerDirection)2, secondary.FacingDirection);
        var spells = LoadBaseSpells(fixture);
        var classes = AuthoritativePlayerClassCatalog.LoadTsv(
            "classes.tsv",
            File.ReadAllText(Path.Combine(FindRepositoryRoot(), "server", "content", "base", "classes.tsv")));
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
            startingFacingDirection: (DiabloPlayerDirection)initial.FacingDirection,
            startingLevelId: initial.LevelId,
            startingAttributes: PlayerAttributesState.Zero with {
                Magic = new PlayerAttributeState(initial.Magic, initial.Magic),
            },
            startingSpells: spells,
            startingCombatRules: CreateReplayCombatRules(fixture),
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
        Assert.Equal(8UL, result.FinalSnapshot.Tick);
        Assert.True(primary.Life < initial.Life);
        Assert.Equal(secondary.Life, secondaryState.Life);
        Assert.Equal(1144, secondaryState.Mana);
        Assert.Equal((DiabloPlayerDirection)7, secondaryState.FacingDirection);
        Assert.NotEqual(secondary.FacingDirection, secondaryState.FacingDirection);
        Assert.NotEmpty(result.FinalSnapshot.Projectiles);
        Assert.DoesNotContain(
            result.FinalSnapshot.Projectiles,
            projectile => projectile.Behavior == (int)AuthoritativeProjectileBehavior.LightningWallController);
        Assert.All(result.FinalSnapshot.Projectiles, projectile => {
            Assert.Equal(
                (int)AuthoritativeProjectileBehavior.FireWallSegment,
                projectile.Behavior);
            Assert.Equal((int)AuthoritativeDamageType.Lightning, projectile.DamageType);
            Assert.Equal(secondary.EntityId, projectile.SourceEntityId);
            Assert.True(projectile.Damage >= 224);
            Assert.True(projectile.RemainingTicks > 1000);
        });
        Assert.Contains(
            result.FinalSnapshot.Projectiles,
            projectile => projectile.SourceEntityId == secondary.EntityId
                && projectile.PositionX == initial.PositionX
                && projectile.PositionY == initial.PositionY);
        Assert.Equal(
            fixture.Checkpoints.Select(checkpoint => checkpoint.StateSha256),
            result.Checkpoints.Select(checkpoint => checkpoint.ActualStateSha256));
    }

    [Fact]
    public void DisabledFriendlyFireSkipsSecondaryFireWallPlayerCollision()
    {
        var source = LoadReplayFixture("gameplay-fire-wall-secondary-cast-primary-player.json");
        var secondary = Assert.IsType<ReplaySecondaryPlayer>(source.InitialState.SecondaryPlayer) with {
            FriendlyMode = true,
        };
        var fixture = source with {
            InitialState = source.InitialState with {
                SecondaryPlayer = secondary,
            },
            Checkpoints = [
                new ReplayCheckpoint(
                    1,
                    "3c3ad004d5c54cba18eb4a72aa1345f9d2912113cc5eda43c136b6d7c0befbde"),
                new ReplayCheckpoint(
                    2,
                    "d0a03f9cfc6aa3d0defbb94c4e6606514e77877b6d0c43ab538288bf13683905"),
            ],
        };
        var initial = fixture.InitialState;
        var spells = LoadBaseSpells(fixture);
        var classes = AuthoritativePlayerClassCatalog.LoadTsv(
            "classes.tsv",
            File.ReadAllText(Path.Combine(FindRepositoryRoot(), "server", "content", "base", "classes.tsv")));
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
            startingFacingDirection: (DiabloPlayerDirection)initial.FacingDirection,
            startingLevelId: initial.LevelId,
            startingAttributes: PlayerAttributesState.Zero with {
                Magic = new PlayerAttributeState(initial.Magic, initial.Magic),
            },
            startingSpells: spells,
            startingCombatRules: CreateReplayCombatRules(fixture, friendlyFire: false),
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
        Assert.Equal(2UL, result.FinalSnapshot.Tick);
        Assert.Equal(initial.Life, primary.Life);
        Assert.Equal(secondary.Life, secondaryState.Life);
        Assert.Contains(
            result.FinalSnapshot.Projectiles,
            projectile => projectile.Behavior == (int)AuthoritativeProjectileBehavior.FireWallSegment
                && projectile.PositionX == initial.PositionX
                && projectile.PositionY == initial.PositionY);
        Assert.Equal(
            fixture.Checkpoints.Select(checkpoint => checkpoint.StateSha256),
            result.Checkpoints.Select(checkpoint => checkpoint.ActualStateSha256));
    }

    [Fact]
    public void LightningWallResolutionFixtureMatchesNativeControllerAndSegmentLifecycle()
    {
        var path = Path.Combine(
            AppContext.BaseDirectory,
            "Fixtures",
            "gameplay-lightning-wall-resolution.json");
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
            startingAbilitySpellId: fixture.InitialState.AbilitySpellId,
            startingRandomSeed: checked((uint)fixture.RngSeed));

        var result = ReplayFixtureExecutor.Execute(
            fixture,
            executor,
            new AuthoritativeCommandServer(executor));

        Assert.Equal(
            [CommandStatus.Accepted, CommandStatus.Accepted],
            result.Results.Select(command => command.Status));
        Assert.Equal(8UL, result.FinalSnapshot.Tick);
        Assert.DoesNotContain(
            result.FinalSnapshot.Projectiles,
            projectile => projectile.Behavior == (int)AuthoritativeProjectileBehavior.LightningWallController);
        Assert.NotEmpty(result.FinalSnapshot.Projectiles);
        Assert.All(
            result.FinalSnapshot.Projectiles,
            projectile => {
                Assert.Equal((int)AuthoritativeProjectileBehavior.FireWallSegment, projectile.Behavior);
                Assert.Equal((int)AuthoritativeDamageType.Lightning, projectile.DamageType);
                Assert.InRange(projectile.RemainingTicks, 248U, 253U);
            });
    }

    [Fact]
    public void RingOfFireResolutionFixtureMatchesNativeCrawlAndWallSegments()
    {
        var path = Path.Combine(
            AppContext.BaseDirectory,
            "Fixtures",
            "gameplay-ring-of-fire-resolution.json");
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
            startingAbilitySpellId: fixture.InitialState.AbilitySpellId,
            startingRandomSeed: checked((uint)fixture.RngSeed));

        var result = ReplayFixtureExecutor.Execute(
            fixture,
            executor,
            new AuthoritativeCommandServer(executor));

        Assert.Equal(
            [CommandStatus.Accepted, CommandStatus.Accepted],
            result.Results.Select(command => command.Status));
        Assert.Equal(8UL, result.FinalSnapshot.Tick);
        Assert.Equal(24, result.FinalSnapshot.Projectiles.Count);
        Assert.All(
            result.FinalSnapshot.Projectiles,
            projectile => {
                Assert.Equal((int)AuthoritativeProjectileBehavior.FireWallSegment, projectile.Behavior);
                Assert.Equal((int)AuthoritativeDamageType.Fire, projectile.DamageType);
                Assert.True(projectile.RemainingTicks > 0);
            });
    }

    [Fact]
    public void NovaRadialFanFixtureMatchesNativeControllerAndBallAdmission()
    {
        var path = Path.Combine(
            AppContext.BaseDirectory,
            "Fixtures",
            "gameplay-nova-radial-fan-resolution.json");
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
                Assert.Equal((int)AuthoritativeProjectileBehavior.NovaBall, projectile.Behavior);
                Assert.Equal((int)AuthoritativeDamageType.Lightning, projectile.DamageType);
                Assert.Equal(254U, projectile.RemainingTicks);
                Assert.Equal(16, projectile.Speed);
            });
    }

    [Fact]
    public void NovaSecondaryCastUsesSecondaryCasterAndDamagesPrimaryPlayer()
    {
        var fixture = LoadReplayFixture("gameplay-nova-secondary-cast-primary-player.json");
        var initial = fixture.InitialState;
        var secondary = Assert.IsType<ReplaySecondaryPlayer>(initial.SecondaryPlayer);
        var prospectiveHitRolls = new DiabloRandom(checked((uint)fixture.RngSeed));
        for (var castDamageRoll = 0; castDamageRoll < 5; castDamageRoll++)
            _ = prospectiveHitRolls.RandomIntLessThan(6);
        for (var projectileAnimationRoll = 0; projectileAnimationRoll < 36; projectileAnimationRoll++)
            _ = prospectiveHitRolls.RandomIntBetween(1, 8);
        var prospectiveHitRoll = prospectiveHitRolls.RandomIntLessThan(100);
        Assert.Equal(87, prospectiveHitRoll);
        // The secondary Sorcerer's 95% chance hits; incorrectly using the
        // primary Warrior as caster would give 33% and miss this same roll.
        Assert.InRange(prospectiveHitRoll, 33, 94);
        var spells = LoadBaseSpells(fixture);
        var classes = AuthoritativePlayerClassCatalog.LoadTsv(
            "classes.tsv",
            File.ReadAllText(Path.Combine(FindRepositoryRoot(), "server", "content", "base", "classes.tsv")));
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
            startingFacingDirection: (DiabloPlayerDirection)initial.FacingDirection,
            startingLevelId: initial.LevelId,
            startingAttributes: PlayerAttributesState.Zero with {
                Magic = new PlayerAttributeState(initial.Magic, initial.Magic),
            },
            startingWorld: world,
            startingSpells: spells,
            startingCombatRules: CreateReplayCombatRules(fixture),
            startingRandomSeed: checked((uint)fixture.RngSeed),
            gameMode: DiabloGameMode.Multiplayer);

        var result = ReplayFixtureExecutor.Execute(
            fixture,
            executor,
            new AuthoritativeCommandServer(executor));
        var primary = Assert.Single(result.FinalSnapshot.Players, player => player.EntityId == 1);
        var secondaryState = executor.GetPlayerState(secondary.Player);
        var projectiles = result.FinalSnapshot.Projectiles
            .OrderBy(projectile => projectile.EntityId)
            .ToArray();

        Assert.True(
            Assert.Single(result.Results).Status == CommandStatus.Accepted,
            result.Results[0].RejectReason.ToString());
        Assert.Equal(4UL, result.FinalSnapshot.Tick);
        Assert.Equal(36, projectiles.Length);
        Assert.All(projectiles, projectile => {
            Assert.Equal((int)AuthoritativeProjectileBehavior.NovaBall, projectile.Behavior);
            Assert.Equal((int)AuthoritativeDamageType.Lightning, projectile.DamageType);
            Assert.Equal(secondary.EntityId, projectile.SourceEntityId);
            Assert.Equal(18U, projectile.SpellId);
            Assert.Equal(3, projectile.EffectiveSpellLevel);
            Assert.Equal(252U, projectile.RemainingTicks);
            Assert.Equal(16, projectile.Speed);
        });
        Assert.Equal(
            Enumerable.Range(0, 36).Select(index => 0x80000001U + (uint)index),
            projectiles.Select(projectile => projectile.EntityId));
        Assert.Equal((11, 10), (projectiles[0].PositionX, projectiles[0].PositionY));
        Assert.Equal((2_224_320, 1_112_160), (projectiles[0].TraveledX, projectiles[0].TraveledY));
        Assert.Equal((741_440, 370_720), (projectiles[0].VelocityX, projectiles[0].VelocityY));
        Assert.Equal(1U, projectiles[0].LastCollisionTargetEntityId);
        Assert.Equal((10, 9), (projectiles[^1].PositionX, projectiles[^1].PositionY));
        Assert.Equal((2_224_320, -1_112_160), (projectiles[^1].TraveledX, projectiles[^1].TraveledY));
        Assert.Equal((741_440, -370_720), (projectiles[^1].VelocityX, projectiles[^1].VelocityY));
        Assert.Equal(0U, projectiles[^1].LastCollisionTargetEntityId);
        Assert.Equal(15392, primary.Life);
        Assert.Equal(PlayerCombatMode.GotHit, primary.CombatMode);
        Assert.Equal(9UL, primary.CombatModeEndTick);
        Assert.Equal(1152, projectiles[0].Damage);
        Assert.Equal(secondary.Life, secondaryState.Life);
        Assert.Equal(6544, secondaryState.Mana);
        Assert.Equal(DiabloPlayerDirection.SouthEast, secondaryState.FacingDirection);
        Assert.Equal(2_935_866_451U, result.FinalSnapshot.RandomState);
        Assert.Equal(
            fixture.Checkpoints.Select(checkpoint => checkpoint.StateSha256),
            result.Checkpoints.Select(checkpoint => checkpoint.ActualStateSha256));
    }

    [Fact]
    public void FlameWaveFixtureMatchesNativeBranchAdmissionAndMovement()
    {
        var path = Path.Combine(
            AppContext.BaseDirectory,
            "Fixtures",
            "gameplay-flame-wave-resolution.json");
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
            startingAbilitySpellId: fixture.InitialState.AbilitySpellId,
            startingRandomSeed: checked((uint)fixture.RngSeed));

        var result = ReplayFixtureExecutor.Execute(
            fixture,
            executor,
            new AuthoritativeCommandServer(executor));

        Assert.Equal([CommandStatus.Accepted], result.Results.Select(command => command.Status));
        Assert.Equal(2UL, result.FinalSnapshot.Tick);
        Assert.Equal(9, result.FinalSnapshot.Projectiles.Count);
        Assert.All(
            result.FinalSnapshot.Projectiles,
            projectile => {
                Assert.Equal((int)AuthoritativeProjectileBehavior.FlameWaveSegment, projectile.Behavior);
                Assert.Equal((int)AuthoritativeDamageType.Fire, projectile.DamageType);
                Assert.Equal(254U, projectile.RemainingTicks);
                Assert.Equal(16, projectile.Speed);
            });
    }

    [Fact]
    public void FlameWaveSecondaryCastDamagesOnlyThePrimaryPlayer()
    {
        var fixture = LoadReplayFixture("gameplay-flame-wave-secondary-cast-primary-player.json");
        var initial = fixture.InitialState;
        var secondary = Assert.IsType<ReplaySecondaryPlayer>(initial.SecondaryPlayer);
        Assert.Equal((DiabloPlayerDirection)2, secondary.FacingDirection);
        var spells = LoadBaseSpells(fixture);
        var classes = AuthoritativePlayerClassCatalog.LoadTsv(
            "classes.tsv",
            File.ReadAllText(Path.Combine(FindRepositoryRoot(), "server", "content", "base", "classes.tsv")));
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
            startingFacingDirection: (DiabloPlayerDirection)initial.FacingDirection,
            startingLevelId: initial.LevelId,
            startingAttributes: PlayerAttributesState.Zero with {
                Magic = new PlayerAttributeState(initial.Magic, initial.Magic),
            },
            startingWorld: world,
            startingSpells: spells,
            startingCombatRules: CreateReplayCombatRules(fixture),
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
        Assert.Equal(10UL, result.FinalSnapshot.Tick);
        Assert.True(primary.Life < initial.Life);
        Assert.Equal(secondary.Life, secondaryState.Life);
        Assert.Equal(1144, secondaryState.Mana);
        Assert.Equal((DiabloPlayerDirection)7, secondaryState.FacingDirection);
        Assert.NotEqual(secondary.FacingDirection, secondaryState.FacingDirection);
        Assert.NotEmpty(result.FinalSnapshot.Projectiles);
        Assert.All(result.FinalSnapshot.Projectiles, projectile => {
            Assert.Equal(
                (int)AuthoritativeProjectileBehavior.FlameWaveSegment,
                projectile.Behavior);
            Assert.Equal((int)AuthoritativeDamageType.Fire, projectile.DamageType);
            Assert.Equal(secondary.EntityId, projectile.SourceEntityId);
            Assert.Equal(15U, projectile.SpellId);
            Assert.True(projectile.Damage >= 13);
        });
        Assert.Contains(
            result.FinalSnapshot.Projectiles,
            projectile => projectile.SourceEntityId == secondary.EntityId
                && projectile.PositionX == initial.PositionX
                && projectile.PositionY == initial.PositionY);
        Assert.Equal(
            fixture.Checkpoints.Select(checkpoint => checkpoint.StateSha256),
            result.Checkpoints.Select(checkpoint => checkpoint.ActualStateSha256));
    }

    [Fact]
    public void ChainLightningFixtureMatchesNativeFanOutAndImpactResolution()
    {
        var path = Path.Combine(
            AppContext.BaseDirectory,
            "Fixtures",
            "gameplay-chain-lightning-resolution.json");
        var fixture = ReplayFixtureLoader.Load(File.ReadAllText(path));
        var spells = LoadBaseSpells(fixture);
        var target = new AuthoritativeCombatTarget(
            fixture.InitialState.CombatTargetEntityId,
            fixture.InitialState.CombatTargetPositionX,
            fixture.InitialState.CombatTargetPositionY,
            fixture.InitialState.CombatTargetHitPoints,
            maxHitPoints: fixture.InitialState.CombatTargetMaxHitPoints,
            levelId: fixture.InitialState.LevelId,
            lightningResistance: fixture.InitialState.CombatTargetLightningResistance,
            monsterLevel: fixture.InitialState.CombatTargetMonsterLevel,
            petrified: fixture.InitialState.CombatTargetPetrified);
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
            startingCombatTargets: [target],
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
        Assert.Equal(2, result.FinalSnapshot.Projectiles.Count(projectile =>
            projectile.Behavior == (int)AuthoritativeProjectileBehavior.ChainLightningBolt));
        Assert.Equal(2, result.FinalSnapshot.Projectiles.Count(projectile =>
            projectile.Behavior == (int)AuthoritativeProjectileBehavior.LightningSegment));
        Assert.All(
            result.FinalSnapshot.Projectiles.Where(projectile =>
                projectile.Behavior == (int)AuthoritativeProjectileBehavior.ChainLightningBolt),
            projectile => {
                Assert.Equal(254U, projectile.RemainingTicks);
                Assert.Equal(32, projectile.Speed);
            });
    }

    [Fact]
    public void SecondaryChainLightningMatchesNativeFanOutAndControllerOrdering()
    {
        var fixture = LoadReplayFixture("gameplay-chain-lightning-secondary-cast-primary-player.json");
        var initial = fixture.InitialState;
        var secondary = Assert.IsType<ReplaySecondaryPlayer>(initial.SecondaryPlayer);
        var classes = AuthoritativePlayerClassCatalog.LoadTsv(
            "classes.tsv",
            File.ReadAllText(Path.Combine(FindRepositoryRoot(), "server", "content", "base", "classes.tsv")));
        var projectiles = fixture.InitialProjectiles.Select(definition =>
            new AuthoritativeProjectile(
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
                definition.RemainingTicks) {
                Behavior = (AuthoritativeProjectileBehavior)definition.Behavior,
                Phase = (AuthoritativeProjectilePhase)definition.Phase,
                Speed = definition.Speed,
                ImpactLifetime = definition.ImpactLifetime,
                DamageMinimum = definition.DamageMinimum,
                DamageMaximum = definition.DamageMaximum,
            }).ToArray();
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
            startingCombatRules: CreateReplayCombatRules(fixture),
            startingRandomSeed: checked((uint)fixture.RngSeed),
            gameMode: DiabloGameMode.Multiplayer);

        var result = ReplayFixtureExecutor.Execute(
            fixture,
            executor,
            new AuthoritativeCommandServer(executor));
        var primary = Assert.Single(result.FinalSnapshot.Players, player => player.EntityId == 1);
        var secondaryState = executor.GetPlayerState(secondary.Player);

        Assert.Equal(CommandStatus.Accepted, Assert.Single(result.Results).Status);
        Assert.Equal(3UL, result.FinalSnapshot.Tick);
        Assert.True(primary.Life < initial.Life);
        Assert.Equal(secondary.Life, secondaryState.Life);
        Assert.Equal(1208, secondaryState.Mana);
        Assert.DoesNotContain(result.FinalSnapshot.Projectiles, projectile =>
            projectile.Behavior == (int)AuthoritativeProjectileBehavior.ChainLightningController);
        var bolts = result.FinalSnapshot.Projectiles.Where(projectile =>
            projectile.Behavior == (int)AuthoritativeProjectileBehavior.ChainLightningBolt).ToArray();
        Assert.Equal(2, bolts.Length);
        Assert.Contains(bolts, projectile => projectile.SourceEntityId == 1);
        Assert.Contains(bolts, projectile => projectile.SourceEntityId == secondary.EntityId);
        Assert.Equal(
            fixture.Checkpoints.Select(checkpoint => checkpoint.StateSha256),
            result.Checkpoints.Select(checkpoint => checkpoint.ActualStateSha256));
    }

    [Fact]
    public void ChainLightningBoltsAdvanceInEntityOrderIncludingNewSegments()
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
                0x80000011,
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
        var lowIdSegment = Assert.Single(result.FinalSnapshot.Projectiles, projectile =>
            projectile.EntityId == 0x80000012);
        Assert.Equal((int)AuthoritativeProjectileBehavior.LightningSegment, lowIdSegment.Behavior);
        Assert.Equal(5U, lowIdSegment.RemainingTicks);
        Assert.Equal(192, lowIdSegment.Damage);
        var higherIdSegment = Assert.Single(result.FinalSnapshot.Projectiles, projectile =>
            projectile.EntityId == 0x80000013);
        Assert.Equal((int)AuthoritativeProjectileBehavior.LightningSegment, higherIdSegment.Behavior);
        Assert.Equal(5U, higherIdSegment.RemainingTicks);
        Assert.Equal(256, higherIdSegment.Damage);
        Assert.Equal(2, result.FinalSnapshot.Projectiles.Count(projectile =>
            projectile.Behavior == (int)AuthoritativeProjectileBehavior.ChainLightningBolt));
        Assert.Equal(2, result.FinalSnapshot.Projectiles.Count(projectile =>
            projectile.Behavior == (int)AuthoritativeProjectileBehavior.LightningSegment));
        Assert.Equal(254U, Assert.Single(result.FinalSnapshot.Projectiles, projectile =>
            projectile.EntityId == 0x80000010).RemainingTicks);
        Assert.Equal(254U, Assert.Single(result.FinalSnapshot.Projectiles, projectile =>
            projectile.EntityId == 0x80000011).RemainingTicks);
        Assert.Equal(3892940362U, result.FinalSnapshot.RandomState);
    }

}
