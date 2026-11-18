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
    public void HellfireFireboltSecondaryWarriorBlocksAtClassChance()
    {
        var path = Path.Combine(
            AppContext.BaseDirectory,
            "Fixtures",
            "gameplay-firebolt-hellfire-secondary-warrior-block-chance.json");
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
        Assert.Equal(secondary.Life, victim.Life);
        Assert.Equal(DiabloPlayerCombatMode.Block, victim.CombatMode);
        Assert.Equal(2UL, result.FinalSnapshot.Tick);
        Assert.Equal(2, result.Checkpoints.Count);
        Assert.Single(result.FinalSnapshot.Projectiles);
        Assert.Equal(
            fixture.Checkpoints.Select(checkpoint => checkpoint.StateSha256),
            result.Checkpoints.Select(checkpoint => checkpoint.ActualStateSha256));
    }

    [Fact]
    public void HellfireFireboltPrimaryWarriorBlocksAtClassChanceFromSecondaryCast()
    {
        var fixture = LoadReplayFixture(
            "gameplay-firebolt-hellfire-primary-warrior-block-chance.json");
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
        Assert.Equal(CommandStatus.Accepted, Assert.Single(result.Results).Status);
        Assert.Equal(initial.Life, player.Life);
        Assert.Equal(DiabloPlayerCombatMode.Block, player.CombatMode);
        Assert.Equal(6UL, player.CombatModeEndTick);
        Assert.Equal(2UL, result.FinalSnapshot.Tick);
        Assert.Equal(2, result.Checkpoints.Count);
        Assert.Single(result.FinalSnapshot.Projectiles);
        Assert.Equal(
            fixture.Checkpoints.Select(checkpoint => checkpoint.StateSha256),
            result.Checkpoints.Select(checkpoint => checkpoint.ActualStateSha256));
    }

    [Fact]
    public void HellfireFireballPrimaryWarriorBlocksAtClassChanceFromSecondaryCast()
    {
        var fixture = LoadReplayFixture(
            "gameplay-fireball-hellfire-primary-warrior-block-chance.json");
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
        Assert.Equal(CommandStatus.Accepted, Assert.Single(result.Results).Status);
        Assert.Equal(1984, player.Life);
        Assert.Equal(DiabloPlayerCombatMode.Stand, player.CombatMode);
        Assert.Equal(0UL, player.CombatModeEndTick);
        Assert.Equal(17UL, result.FinalSnapshot.Tick);
        Assert.Equal(3, result.Checkpoints.Count);
        Assert.Empty(result.FinalSnapshot.Projectiles);
        Assert.Equal(
            fixture.Checkpoints.Select(checkpoint => checkpoint.StateSha256),
            result.Checkpoints.Select(checkpoint => checkpoint.ActualStateSha256));
    }

    [Fact]
    public void ChargedBoltMovingOccupancyFixtureHitsPetrifiedFutureCell()
    {
        var path = Path.Combine(
            AppContext.BaseDirectory,
            "Fixtures",
            "gameplay-charged-bolt-moving-occupancy.json");
        var fixture = ReplayFixtureLoader.Load(File.ReadAllText(path));
        var initial = fixture.InitialState;
        var target = new AuthoritativeCombatTarget(
            initial.CombatTargetEntityId,
            initial.CombatTargetPositionX,
            initial.CombatTargetPositionY,
            initial.CombatTargetHitPoints,
            maxHitPoints: initial.CombatTargetMaxHitPoints,
            lightningResistance: initial.CombatTargetLightningResistance,
            monsterLevel: initial.CombatTargetMonsterLevel,
            moving: initial.CombatTargetMoving,
            futurePositionX: initial.CombatTargetFuturePositionX,
            futurePositionY: initial.CombatTargetFuturePositionY,
            petrified: initial.CombatTargetPetrified,
            stoneCurseImmune: initial.CombatTargetStoneCurseImmune,
            demon: initial.CombatTargetDemon);
        var spells = LoadReplaySpells(fixture, "charged-bolt");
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
        Assert.True(monster.Moving);
        Assert.True(monster.Petrified);
        Assert.Equal(1, monster.FuturePositionX);
        Assert.Equal(1, monster.FuturePositionY);
        Assert.True(monster.HitPoints < initial.CombatTargetHitPoints);
        Assert.Equal(
            fixture.Checkpoints.Select(checkpoint => checkpoint.StateSha256),
            result.Checkpoints.Select(checkpoint => checkpoint.ActualStateSha256));
    }

    [Fact]
    public void ChargedBoltMovingOccupancyFixtureRejectsNonAdjacentFutureCell()
    {
        var path = Path.Combine(
            AppContext.BaseDirectory,
            "Fixtures",
            "gameplay-charged-bolt-moving-occupancy.json");
        var json = File.ReadAllText(path).Replace(
            "\"combat_target_future_position_x\": 1",
            "\"combat_target_future_position_x\": 4",
            StringComparison.Ordinal);

        var exception = Assert.Throws<InvalidDataException>(
            () => ReplayFixtureLoader.Load(json));

        Assert.Equal(
            "Replay fixture contains invalid combat-target occupancy state.",
            exception.Message);
    }

    [Fact]
    public void ChargedBoltObjectCollisionFixtureBreaksServerOwnedObject()
    {
        var path = Path.Combine(
            AppContext.BaseDirectory,
            "Fixtures",
            "gameplay-charged-bolt-object-collision.json");
        var fixture = ReplayFixtureLoader.Load(File.ReadAllText(path));
        var spells = LoadReplaySpells(fixture, "charged-bolt");
        var initial = fixture.InitialState;
        var @object = new AuthoritativeWorldObject(
            initial.ObjectEntityId,
            initial.ObjectId,
            initial.LevelId,
            initial.ObjectPositionX,
            initial.ObjectPositionY,
            questId: initial.ObjectQuestId,
            missilePassable: initial.ObjectMissilePassable,
            breakable: initial.ObjectBreakable,
            destroyed: initial.ObjectDestroyed,
            isShrine: initial.ObjectIsShrine);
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
            startingLevelId: initial.LevelId,
            startingAttributes: PlayerAttributesState.Zero with {
                Magic = new PlayerAttributeState(initial.Magic, initial.Magic),
            },
            startingObjects: [@object],
            startingSpells: spells,
            startingMemorizedSpells: initial.MemorizedSpells
                .Select(spell => new MemorizedSpellState(spell.SpellId, spell.Level))
                .ToArray(),
            startingRandomSeed: checked((uint)fixture.RngSeed));

        var result = ReplayFixtureExecutor.Execute(
            fixture,
            executor,
            new AuthoritativeCommandServer(executor));

        Assert.True(@object.Destroyed);
        Assert.Equal(3, result.FinalSnapshot.Projectiles.Count);
        Assert.Equal(0x7162D42BU, result.FinalSnapshot.RandomState);
        Assert.Equal(
            fixture.Checkpoints.Select(checkpoint => checkpoint.StateSha256),
            result.Checkpoints.Select(checkpoint => checkpoint.ActualStateSha256));
    }

    [Fact]
    public void GameplayPortalFixtureExecutesLevelTransition()
    {
        var path = Path.Combine(AppContext.BaseDirectory, "Fixtures", "gameplay-portal-transition.json");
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
            startingPositionX: fixture.InitialState.PositionX,
            startingPositionY: fixture.InitialState.PositionY,
            startingLevelId: fixture.InitialState.LevelId,
            startingWorld: world,
            startingPortals: [new AuthoritativePortal(5, 1, 1, 1, 2, 3, 4)],
            startingRandomSeed: checked((uint)fixture.RngSeed));

        var result = ReplayFixtureExecutor.Execute(fixture, executor, new AuthoritativeCommandServer(executor));
        var player = Assert.Single(result.FinalSnapshot.Players);
        Assert.Equal([CommandStatus.Accepted], result.Results.Select(command => command.Status));
        Assert.Equal(2U, player.LevelId);
        Assert.Equal(3, player.PositionX);
        Assert.Equal(4, player.PositionY);
    }

    [Fact]
    public void GameplayMultiLevelFixtureRetainsEntitiesOnTheirOriginalLevel()
    {
        var path = Path.Combine(AppContext.BaseDirectory, "Fixtures", "gameplay-multi-level-occupancy.json");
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
            startingPositionX: fixture.InitialState.PositionX,
            startingPositionY: fixture.InitialState.PositionY,
            startingLevelId: fixture.InitialState.LevelId,
            startingWorld: world,
            startingWorldItems: [new AuthoritativeWorldItem(
                fixture.InitialState.WorldItemEntityId,
                fixture.InitialState.LevelId,
                2,
                0,
                fixture.InitialState.WorldItemSeed,
                fixture.InitialState.WorldItemPrice,
                AuthoritativeItemState.Empty)],
            startingObjects: [new AuthoritativeWorldObject(
                fixture.InitialState.ObjectEntityId,
                fixture.InitialState.ObjectId,
                fixture.InitialState.LevelId,
                fixture.InitialState.ObjectPositionX,
                fixture.InitialState.ObjectPositionY,
                questId: fixture.InitialState.ObjectQuestId)],
            startingPortals: [new AuthoritativePortal(5, 1, 0, 0, 2, 3, 4)],
            startingRandomSeed: checked((uint)fixture.RngSeed));

        var result = ReplayFixtureExecutor.Execute(fixture, executor, new AuthoritativeCommandServer(executor));

        Assert.Equal(CommandStatus.Accepted, Assert.Single(result.Results).Status);
        Assert.Equal(2U, Assert.Single(result.FinalSnapshot.Players).LevelId);
        Assert.Equal(20U, Assert.Single(result.FinalSnapshot.WorldItems).EntityId);
        Assert.Equal(1U, Assert.Single(result.FinalSnapshot.WorldItems).LevelId);
        Assert.Equal(30U, Assert.Single(result.FinalSnapshot.Objects).EntityId);
        Assert.Equal(1U, Assert.Single(result.FinalSnapshot.Objects).LevelId);
    }

    [Fact]
    public void GameplayWorldItemFixtureExecutesPickupTransition()
    {
        var path = Path.Combine(AppContext.BaseDirectory, "Fixtures", "gameplay-world-item-pickup.json");
        var fixture = ReplayFixtureLoader.Load(File.ReadAllText(path));
        var item = new AuthoritativeWorldItem(
            fixture.InitialState.WorldItemEntityId,
            fixture.InitialState.LevelId,
            fixture.InitialState.PositionX + 1,
            fixture.InitialState.PositionY,
            fixture.InitialState.WorldItemSeed,
            fixture.InitialState.WorldItemPrice,
            AuthoritativeItemState.Empty);
        var executor = new StoreSimulationExecutor(
            new StoreCatalog(),
            fixture.InitialState.Gold,
            fixture.InitialState.Experience,
            fixture.InitialState.Life,
            fixture.InitialState.Mana,
            startingPositionX: fixture.InitialState.PositionX,
            startingPositionY: fixture.InitialState.PositionY,
            startingLevelId: fixture.InitialState.LevelId,
            startingInventoryGrid: Enumerable.Repeat(-1, 40).ToArray(),
            startingWorldItems: [item],
            startingRandomSeed: checked((uint)fixture.RngSeed));

        var result = ReplayFixtureExecutor.Execute(fixture, executor, new AuthoritativeCommandServer(executor));
        Assert.Equal([CommandStatus.Accepted], result.Results.Select(command => command.Status));
        Assert.Empty(result.FinalSnapshot.WorldItems);
        Assert.Equal(fixture.InitialState.WorldItemSeed, Assert.Single(result.FinalSnapshot.Players[0].Inventory).ItemSeed);
        Assert.Equal(fixture.Checkpoints[0].StateSha256, result.Checkpoints[0].ActualStateSha256);
    }

    [Fact]
    public void GameplayPrimaryHeldItemPickupOnOccupiedTileIsRejected()
    {
        var path = Path.Combine(
            AppContext.BaseDirectory,
            "Fixtures",
            "gameplay-primary-held-item-pickup-rejection.json");
        var fixture = ReplayFixtureLoader.Load(File.ReadAllText(path));
        var worldItemState = AuthoritativeItemState.Empty with {
            ItemType = 1,
            ItemIndex = 1,
            StableItemId = 9920,
            StatFlag = true,
        };
        var heldItem = new OwnedStoreItem(
            0,
            0,
            9010,
            25,
            0,
            AuthoritativeItemState.Empty with {
                ItemType = 1,
                ItemIndex = 1,
                StableItemId = 9921,
                StatFlag = true,
            });
        var executor = new StoreSimulationExecutor(
            new StoreCatalog(),
            fixture.InitialState.Gold,
            fixture.InitialState.Experience,
            fixture.InitialState.Life,
            fixture.InitialState.Mana,
            startingLifeMaximum: fixture.InitialState.LifeMaximum,
            startingPositionX: fixture.InitialState.PositionX,
            startingPositionY: fixture.InitialState.PositionY,
            startingLevelId: fixture.InitialState.LevelId,
            startingHeldItem: heldItem,
            startingWorldItems: [new AuthoritativeWorldItem(
                fixture.InitialState.WorldItemEntityId,
                fixture.InitialState.LevelId,
                fixture.InitialState.PositionX,
                fixture.InitialState.PositionY + 1,
                fixture.InitialState.WorldItemSeed,
                fixture.InitialState.WorldItemPrice,
                worldItemState)],
            startingRandomSeed: checked((uint)fixture.RngSeed));

        var result = ReplayFixtureExecutor.Execute(
            fixture,
            executor,
            new AuthoritativeCommandServer(executor));

        Assert.Equal(CommandStatus.Rejected, result.Results[1].Status);
        Assert.Equal(CommandRejectReason.NotAllowed, result.Results[1].RejectReason);
        Assert.Equal(fixture.Checkpoints[0].StateSha256, result.Checkpoints[0].ActualStateSha256);
        Assert.Equal(fixture.Checkpoints[1].StateSha256, result.Checkpoints[1].ActualStateSha256);
        var player = Assert.Single(result.FinalSnapshot.Players);
        Assert.Equal(9010U, player.HeldItem?.ItemSeed);
        Assert.Single(result.FinalSnapshot.WorldItems);
    }

    [Fact]
    public void GameplayPrimaryHeldItemPickupReplacesCursorAtPickupOrigin()
    {
        var path = Path.Combine(
            AppContext.BaseDirectory,
            "Fixtures",
            "gameplay-primary-held-item-pickup-replacement.json");
        var fixture = ReplayFixtureLoader.Load(File.ReadAllText(path));
        var worldItemState = AuthoritativeItemState.Empty with {
            ItemType = 1,
            ItemIndex = 1,
            StableItemId = 9920,
            StatFlag = true,
        };
        var heldItem = new OwnedStoreItem(
            0,
            0,
            9010,
            25,
            0,
            AuthoritativeItemState.Empty with {
                ItemType = 1,
                ItemIndex = 1,
                StableItemId = 9921,
                StatFlag = true,
            });
        var executor = new StoreSimulationExecutor(
            new StoreCatalog(),
            fixture.InitialState.Gold,
            fixture.InitialState.Experience,
            fixture.InitialState.Life,
            fixture.InitialState.Mana,
            startingLifeMaximum: fixture.InitialState.LifeMaximum,
            startingPositionX: fixture.InitialState.PositionX,
            startingPositionY: fixture.InitialState.PositionY,
            startingLevelId: fixture.InitialState.LevelId,
            startingInventoryGrid: Enumerable.Repeat(-1, 40).ToArray(),
            startingHeldItem: heldItem,
            startingWorldItems: [new AuthoritativeWorldItem(
                fixture.InitialState.WorldItemEntityId,
                fixture.InitialState.LevelId,
                fixture.InitialState.PositionX,
                fixture.InitialState.PositionY + 1,
                fixture.InitialState.WorldItemSeed,
                fixture.InitialState.WorldItemPrice,
                worldItemState)],
            startingRandomSeed: checked((uint)fixture.RngSeed));

        var result = ReplayFixtureExecutor.Execute(
            fixture,
            executor,
            new AuthoritativeCommandServer(executor));

        var player = Assert.Single(result.FinalSnapshot.Players);
        var worldItem = Assert.Single(result.FinalSnapshot.WorldItems);
        var inventoryItem = Assert.Single(player.Inventory);
        Assert.Equal(CommandStatus.Accepted, Assert.Single(result.Results).Status);
        Assert.Null(player.HeldItem);
        Assert.Equal(fixture.InitialState.WorldItemSeed, inventoryItem.ItemSeed);
        Assert.Equal(9920U, inventoryItem.State.StableItemId);
        Assert.Equal(1U, inventoryItem.PurchasedAtTick);
        Assert.Equal(0x40000000U, worldItem.EntityId);
        Assert.Equal(9010U, worldItem.ItemSeed);
        Assert.Equal(9921U, worldItem.State.StableItemId);
        Assert.Equal(fixture.InitialState.PositionX, worldItem.PositionX);
        Assert.Equal(fixture.InitialState.PositionY, worldItem.PositionY);
        Assert.Equal(fixture.Checkpoints[0].StateSha256, result.Checkpoints[0].ActualStateSha256);
    }

    [Fact]
    public void GameplayStableItemDropFixtureUsesStableInventoryIdentity()
    {
        var result = ExecuteStableInventoryDropFixture("gameplay-stable-item-drop.json");

        Assert.Equal(CommandStatus.Accepted, Assert.Single(result.Results).Status);
        Assert.Empty(Assert.Single(result.FinalSnapshot.Players).Inventory);
        var dropped = Assert.Single(result.FinalSnapshot.WorldItems);
        Assert.Equal(123U, dropped.ItemSeed);
        Assert.Equal(7001U, dropped.State.StableItemId);
    }

    [Fact]
    public void GameplayStableItemDropRetryFixtureRejectsStaleStableIdentity()
    {
        var result = ExecuteStableInventoryDropFixture("gameplay-stable-item-drop-retry.json");
        Assert.Equal(
            [CommandStatus.Accepted, CommandStatus.Rejected],
            result.Results.Select(command => command.Status));
        Assert.Empty(Assert.Single(result.FinalSnapshot.Players).Inventory);
        var dropped = Assert.Single(result.FinalSnapshot.WorldItems);
        Assert.Equal(124U, dropped.ItemSeed);
        Assert.Equal(7004U, dropped.State.StableItemId);
    }

    [Fact]
    public void GameplayStableBeltDropFixtureUsesStableBeltIdentity()
    {
        var result = ExecuteStableSlottedDropFixture("gameplay-stable-belt-drop.json");
        Assert.Equal(CommandStatus.Accepted, Assert.Single(result.Results).Status);
        var player = Assert.Single(result.FinalSnapshot.Players);
        Assert.Empty(player.Belt);
        var dropped = Assert.Single(result.FinalSnapshot.WorldItems);
        Assert.Equal(321U, dropped.ItemSeed);
        Assert.Equal(7002U, dropped.State.StableItemId);
    }

    [Fact]
    public void GameplayStableBeltDropFixtureRejectsNonAdjacentDestination()
    {
        var result = ExecuteStableSlottedDropFixture("gameplay-stable-belt-drop-invalid-target.json");
        Assert.Equal(CommandStatus.Rejected, Assert.Single(result.Results).Status);
        var player = Assert.Single(result.FinalSnapshot.Players);
        Assert.Equal(7005U, Assert.Single(player.Belt).State.StableItemId);
        Assert.Empty(result.FinalSnapshot.WorldItems);
    }

    [Fact]
    public void GameplayStableEquipmentDropFixtureUsesStableEquipmentIdentity()
    {
        var result = ExecuteStableSlottedDropFixture("gameplay-stable-equipment-drop.json");
        Assert.Equal(CommandStatus.Accepted, Assert.Single(result.Results).Status);
        var player = Assert.Single(result.FinalSnapshot.Players);
        Assert.Empty(player.Equipment);
        var dropped = Assert.Single(result.FinalSnapshot.WorldItems);
        Assert.Equal(654U, dropped.ItemSeed);
        Assert.Equal(7003U, dropped.State.StableItemId);
    }

    private static ReplayExecutionResult ExecuteStableSlottedDropFixture(string fileName)
    {
        var path = Path.Combine(AppContext.BaseDirectory, "Fixtures", fileName);
        var fixture = ReplayFixtureLoader.Load(File.ReadAllText(path));
        var world = new AuthoritativeWorld();
        world.AddLevel(new AuthoritativeLevel(fixture.InitialState.LevelId, 40, 40));
        var executor = new StoreSimulationExecutor(
            new StoreCatalog(),
            fixture.InitialState.Gold,
            fixture.InitialState.Experience,
            fixture.InitialState.Life,
            fixture.InitialState.Mana,
            startingPositionX: fixture.InitialState.PositionX,
            startingPositionY: fixture.InitialState.PositionY,
            startingLevelId: fixture.InitialState.LevelId,
            startingEquipment: fixture.InitialState.Equipment
                .Select(item => item.ToEquippedStoreItem())
                .ToArray(),
            startingBelt: fixture.InitialState.Belt
                .Select(item => item.ToBeltStoreItem())
                .ToArray(),
            startingInventoryGrid: Enumerable.Repeat(-1, 40).ToArray(),
            startingWorld: world,
            startingRandomSeed: checked((uint)fixture.RngSeed));

        return ReplayFixtureExecutor.Execute(
            fixture,
            executor,
            new AuthoritativeCommandServer(executor));
    }

    private static ReplayExecutionResult ExecuteStableInventoryDropFixture(string fileName)
    {
        var path = Path.Combine(AppContext.BaseDirectory, "Fixtures", fileName);
        var fixture = ReplayFixtureLoader.Load(File.ReadAllText(path));
        var goldState = AuthoritativeItemState.Empty with {
            ItemType = 11,
            ItemIndex = 0,
            Value = checked((int)fixture.InitialState.Gold),
            IdentifiedValue = checked((int)fixture.InitialState.Gold),
            StatFlag = true,
            StableItemId = fixture.InitialState.GoldStackStableItemId,
        };
        var inventoryGrid = Enumerable.Repeat(-1, 40).ToArray();
        inventoryGrid[checked((int)fixture.InitialState.GoldStackCell)] = 0;
        var world = new AuthoritativeWorld();
        world.AddLevel(new AuthoritativeLevel(fixture.InitialState.LevelId, 40, 40));
        var executor = new StoreSimulationExecutor(
            new StoreCatalog(),
            fixture.InitialState.Gold,
            fixture.InitialState.Experience,
            fixture.InitialState.Life,
            fixture.InitialState.Mana,
            startingPositionX: fixture.InitialState.PositionX,
            startingPositionY: fixture.InitialState.PositionY,
            startingLevelId: fixture.InitialState.LevelId,
            startingInventoryGrid: inventoryGrid,
            startingInventory: [new OwnedStoreItem(
                0,
                0,
                fixture.InitialState.GoldStackSeed,
                fixture.InitialState.Gold,
                0,
                goldState)],
            startingWorld: world,
            startingRandomSeed: checked((uint)fixture.RngSeed));

        return ReplayFixtureExecutor.Execute(
            fixture,
            executor,
            new AuthoritativeCommandServer(executor));
    }

    [Fact]
    public void GameplayGoldOverflowFixtureCarriesAndDropsNativeRemainder()
    {
        var path = Path.Combine(
            AppContext.BaseDirectory,
            "Fixtures",
            "gameplay-gold-pickup-overflow.json");
        var fixture = ReplayFixtureLoader.Load(File.ReadAllText(path));
        var rules = new AuthoritativeCombatRules(10, 1, 100);
        var goldState = AuthoritativeItemState.Empty with {
            ItemType = rules.DeathGoldItemType,
            ItemIndex = rules.DeathGoldItemIndex,
            Value = checked((int)fixture.InitialState.Gold),
            IdentifiedValue = checked((int)fixture.InitialState.Gold),
            StatFlag = true,
        };
        var fillerState = AuthoritativeItemState.Empty with {
            ItemType = 1,
            StatFlag = true,
        };
        var inventory = new List<OwnedStoreItem> {
            new(
                0,
                0,
                fixture.InitialState.GoldStackSeed,
                fixture.InitialState.Gold,
                0,
                goldState),
        };
        for (var index = 0U; index < fixture.InitialState.InventoryFillerCount; index++) {
            inventory.Add(new OwnedStoreItem(
                0,
                0,
                200U + index,
                1,
                0,
                fillerState));
        }
        var worldGoldState = goldState with {
            Value = checked((int)fixture.InitialState.WorldItemPrice),
            IdentifiedValue = checked((int)fixture.InitialState.WorldItemPrice),
        };
        var executor = new StoreSimulationExecutor(
            new StoreCatalog(),
            fixture.InitialState.Gold,
            fixture.InitialState.Experience,
            fixture.InitialState.Life,
            fixture.InitialState.Mana,
            startingInventoryGrid: Enumerable.Range(0, 40).ToArray(),
            startingManaMaximum: fixture.InitialState.ManaMaximum,
            startingPositionX: fixture.InitialState.PositionX,
            startingPositionY: fixture.InitialState.PositionY,
            startingLifeMaximum: fixture.InitialState.LifeMaximum,
            startingLevelId: fixture.InitialState.LevelId,
            startingCombatRules: rules,
            startingWorldItems: [new AuthoritativeWorldItem(
                fixture.InitialState.WorldItemEntityId,
                fixture.InitialState.LevelId,
                fixture.InitialState.PositionX + 1,
                fixture.InitialState.PositionY,
                fixture.InitialState.WorldItemSeed,
                fixture.InitialState.WorldItemPrice,
                worldGoldState)],
            startingInventory: inventory,
            startingRandomSeed: checked((uint)fixture.RngSeed));

        var result = ReplayFixtureExecutor.Execute(
            fixture,
            executor,
            new AuthoritativeCommandServer(executor));

        Assert.Equal(
            [CommandStatus.Accepted, CommandStatus.Accepted],
            result.Results.Select(command => command.Status));
        Assert.Equal(2, result.Checkpoints.Count);
        var player = Assert.Single(result.FinalSnapshot.Players);
        Assert.Equal(5000U, player.Gold);
        Assert.Equal(5000U, player.Inventory[0].Price);
        Assert.Null(player.HeldItem);
        var dropped = Assert.Single(result.FinalSnapshot.WorldItems);
        Assert.Equal(0x40000000U, dropped.EntityId);
        Assert.Equal(42U, dropped.ItemSeed);
        Assert.Equal(65U, dropped.Price);
        Assert.Equal(0U, result.FinalSnapshot.RandomState);
    }

    [Fact]
    public void MultiplayerDeathSuppressionFixtureKeepsGoldAndRngState()
    {
        var path = Path.Combine(
            AppContext.BaseDirectory,
            "Fixtures",
            "gameplay-multiplayer-death-suppression.json");
        var fixture = ReplayFixtureLoader.Load(File.ReadAllText(path));
        var initial = fixture.InitialState;
        var rules = new AuthoritativeCombatRules(10, 1, 100);
        var goldState = AuthoritativeItemState.Empty with {
            ItemType = rules.DeathGoldItemType,
            ItemIndex = rules.DeathGoldItemIndex,
            Value = checked((int)initial.Gold),
            IdentifiedValue = checked((int)initial.Gold),
            StatFlag = true,
        };
        var inventoryGrid = Enumerable.Repeat(-1, 40).ToArray();
        inventoryGrid[checked((int)initial.GoldStackCell)] = 0;
        var geometry = new AuthoritativeWorld();
        geometry.AddLevel(new AuthoritativeLevel(
            initial.LevelId,
            40,
            40,
            suppressMultiplayerDeathDrops:
                initial.SuppressMultiplayerDeathDrops));
        var executor = new StoreSimulationExecutor(
            new StoreCatalog(),
            initial.Gold,
            initial.Experience,
            initial.Life,
            initial.Mana,
            startingInventoryGrid: inventoryGrid,
            startingManaMaximum: initial.ManaMaximum,
            startingPositionX: initial.PositionX,
            startingPositionY: initial.PositionY,
            startingLifeMaximum: initial.LifeMaximum,
            startingLevelId: initial.LevelId,
            startingCombatTargets: [new AuthoritativeCombatTarget(
                initial.CombatTargetEntityId,
                initial.CombatTargetPositionX,
                initial.CombatTargetPositionY,
                initial.CombatTargetHitPoints,
                maxHitPoints: initial.CombatTargetMaxHitPoints,
                levelId: initial.CombatTargetLevelId,
                attackDamage: initial.CombatTargetAttackDamage,
                aggroRange: initial.CombatTargetAggroRange,
                activeForTicks: initial.CombatTargetActiveForTicks)],
            startingWorld: geometry,
            startingCombatRules: rules,
            startingInventory: [new OwnedStoreItem(
                0,
                0,
                initial.GoldStackSeed,
                initial.Gold,
                0,
                goldState)],
            startingRandomSeed: checked((uint)fixture.RngSeed),
            gameMode: fixture.GameMode);

        var result = ReplayFixtureExecutor.Execute(
            fixture,
            executor,
            new AuthoritativeCommandServer(executor));

        Assert.Equal(DiabloGameMode.Multiplayer, fixture.GameMode);
        Assert.True(initial.SuppressMultiplayerDeathDrops);
        Assert.Equal(CommandStatus.Rejected, Assert.Single(result.Results).Status);
        var player = Assert.Single(result.FinalSnapshot.Players);
        Assert.Equal(PlayerCombatMode.Death, player.CombatMode);
        Assert.Equal(101U, player.Gold);
        Assert.Equal(101U, Assert.Single(player.Inventory).Price);
        Assert.Empty(result.FinalSnapshot.WorldItems);
        Assert.Equal(1U, result.FinalSnapshot.RandomState);
        Assert.Equal(255, Assert.Single(result.FinalSnapshot.Monsters).ActiveForTicks);
        Assert.True(
            fixture.Checkpoints.Select(checkpoint => checkpoint.StateSha256)
                .SequenceEqual(result.Checkpoints.Select(checkpoint => checkpoint.ActualStateSha256)),
            string.Join(
                Environment.NewLine,
                result.Checkpoints.Select(checkpoint =>
                    $"tick {checkpoint.Tick}: {checkpoint.ActualStateSha256}")));
    }

    [Fact]
    public void GameplayObjectQuestFixtureExecutesAuthoritativeWorldTransitions()
    {
        var path = Path.Combine(AppContext.BaseDirectory, "Fixtures", "gameplay-object-quest.json");
        var fixture = ReplayFixtureLoader.Load(File.ReadAllText(path));
        var executor = new StoreSimulationExecutor(
            new StoreCatalog(),
            fixture.InitialState.Gold,
            fixture.InitialState.Experience,
            fixture.InitialState.Life,
            fixture.InitialState.Mana,
            startingPositionX: fixture.InitialState.PositionX,
            startingPositionY: fixture.InitialState.PositionY,
            startingLevelId: fixture.InitialState.LevelId,
            startingObjects: [new AuthoritativeWorldObject(
                fixture.InitialState.ObjectEntityId,
                fixture.InitialState.ObjectId,
                fixture.InitialState.LevelId,
                fixture.InitialState.ObjectPositionX,
                fixture.InitialState.ObjectPositionY,
                questId: fixture.InitialState.ObjectQuestId,
                isShrine: fixture.InitialState.ObjectIsShrine) {
                PresentationKind = AuthoritativeObjectPresentationKind.Quest,
            }],
            startingQuests: [new AuthoritativeQuestState(
                fixture.InitialState.QuestId,
                fixture.InitialState.LevelId,
                fixture.InitialState.QuestRequiredProgress)],
            startingRandomSeed: checked((uint)fixture.RngSeed));

        var result = ReplayFixtureExecutor.Execute(fixture, executor, new AuthoritativeCommandServer(executor));

        Assert.Equal([CommandStatus.Accepted, CommandStatus.Rejected], result.Results.Select(command => command.Status));
        var @object = Assert.Single(result.FinalSnapshot.Objects);
        Assert.True(@object.Activated);
        Assert.True(@object.IsShrine);
        var quest = Assert.Single(result.FinalSnapshot.Quests);
        Assert.Equal(1U, quest.Progress);
        Assert.True(quest.Completed);
    }

    [Fact]
    public void GameplayQuestSelectionFixtureRejectsUnavailableQuestTransitions()
    {
        var path = Path.Combine(AppContext.BaseDirectory, "Fixtures", "gameplay-quest-selection.json");
        var fixture = ReplayFixtureLoader.Load(File.ReadAllText(path));
        Assert.NotNull(fixture.QuestSelection);
        var selection = fixture.QuestSelection!;
        var selectedQuestIds = selection.SelectUnavailableQuestIds();
        Assert.Contains(fixture.InitialState.QuestId, selectedQuestIds);
        var quest = new AuthoritativeQuestState(
            fixture.InitialState.QuestId,
            fixture.InitialState.LevelId,
            fixture.InitialState.QuestRequiredProgress);
        var poolCatalog = new AuthoritativeQuestPoolCatalog(
            selection.Pools.SelectMany(pool => pool.QuestIds.Select(questId =>
                new AuthoritativeQuestPoolEntry(pool.PoolId, questId))));
        AuthoritativeQuestCatalog.ApplySinglePlayerPoolSelection([quest], poolCatalog, selection.Seed);
        Assert.True(quest.Unavailable);

        var executor = new StoreSimulationExecutor(
            new StoreCatalog(),
            fixture.InitialState.Gold,
            fixture.InitialState.Experience,
            fixture.InitialState.Life,
            fixture.InitialState.Mana,
            startingLifeMaximum: fixture.InitialState.LifeMaximum,
            startingLevelId: fixture.InitialState.LevelId,
            startingQuests: [quest],
            startingRandomSeed: checked((uint)fixture.RngSeed));
        var result = ReplayFixtureExecutor.Execute(
            fixture,
            executor,
            new AuthoritativeCommandServer(executor));

        Assert.Equal([CommandStatus.Rejected, CommandStatus.Rejected], result.Results.Select(command => command.Status));
        Assert.True(Assert.Single(result.FinalSnapshot.Quests).Unavailable);
        Assert.Equal(1U, result.FinalSnapshot.RandomState);
        Assert.Equal(
            fixture.Checkpoints.Select(checkpoint => checkpoint.StateSha256),
            result.Checkpoints.Select(checkpoint => checkpoint.ActualStateSha256));
    }

    [Fact]
    public void GameplayAutonomousRegenerationSoakMatchesNativeCheckpoints()
    {
        var path = Path.Combine(AppContext.BaseDirectory, "Fixtures", "gameplay-autonomous-regen-soak.json");
        var fixture = ReplayFixtureLoader.Load(File.ReadAllText(path));
        var target = new AuthoritativeCombatTarget(
            fixture.InitialState.CombatTargetEntityId,
            fixture.InitialState.CombatTargetPositionX,
            fixture.InitialState.CombatTargetPositionY,
            fixture.InitialState.CombatTargetHitPoints,
            maxHitPoints: fixture.InitialState.CombatTargetMaxHitPoints,
            levelId: fixture.InitialState.CombatTargetLevelId,
            monsterLevel: fixture.InitialState.CombatTargetMonsterLevel);
        var executor = new StoreSimulationExecutor(
            new StoreCatalog(),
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
            startingRandomSeed: checked((uint)fixture.RngSeed));

        var result = ReplayFixtureExecutor.Execute(
            fixture,
            executor,
            new AuthoritativeCommandServer(executor));

        Assert.Equal(CommandStatus.Accepted, Assert.Single(result.Results).Status);
        Assert.Equal(1000UL, result.Checkpoints[^1].Tick);
        Assert.Equal(
            fixture.Checkpoints.Select(checkpoint => checkpoint.StateSha256),
            result.Checkpoints.Select(checkpoint => checkpoint.ActualStateSha256));
        Assert.Equal(fixture.Checkpoints[^1].StateSha256, result.FinalSnapshot.StateSha256);
        Assert.Equal(305419896U, result.FinalSnapshot.RandomState);
    }

    [Fact]
    public void GameplayFallenStandAnimationMatchesNativeCheckpoint()
    {
        var fixture = LoadReplayFixture("gameplay-fallen-stand-animation.json");
        var target = new AuthoritativeCombatTarget(
            fixture.InitialState.CombatTargetEntityId,
            fixture.InitialState.CombatTargetPositionX,
            fixture.InitialState.CombatTargetPositionY,
            fixture.InitialState.CombatTargetHitPoints,
            maxHitPoints: fixture.InitialState.CombatTargetMaxHitPoints,
            levelId: fixture.InitialState.CombatTargetLevelId,
            monsterId: fixture.InitialState.CombatTargetMonsterId,
            nativeAi: fixture.InitialState.CombatTargetNativeAi,
            initialStandAnimationFrame: fixture.InitialState.CombatTargetFallenStandAnimationFrame,
            initialStandAnimationTick: fixture.InitialState.CombatTargetFallenStandAnimationTick);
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
        Assert.Equal(CommandStatus.Accepted, Assert.Single(result.Results).Status);
        Assert.Equal(0, monster.FallenStandAnimationFrame);
        Assert.Equal(1, monster.FallenStandAnimationTick);
        Assert.Equal(
            fixture.Checkpoints.Select(checkpoint => checkpoint.StateSha256),
            result.Checkpoints.Select(checkpoint => checkpoint.ActualStateSha256));
    }

    [Fact]
    public void HellfireBoneSpiritMonkBlocksWithoutEquipment()
    {
        var path = Path.Combine(
            AppContext.BaseDirectory,
            "Fixtures",
            "gameplay-bone-spirit-hellfire-monk-block.json");
        var fixture = ReplayFixtureLoader.Load(File.ReadAllText(path));
        var spells = LoadBaseSpells(fixture);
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
            startingLevelId: initial.LevelId,
            startingPlayerClasses: classes,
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
        Assert.Equal(CommandStatus.Accepted, Assert.Single(result.Results).Status);
        Assert.Equal(2000, victim.Life);
        Assert.Equal(10UL, result.FinalSnapshot.Tick);
        Assert.Empty(result.FinalSnapshot.Projectiles);
        Assert.Equal(
            fixture.Checkpoints.Select(checkpoint => checkpoint.StateSha256),
            result.Checkpoints.Select(checkpoint => checkpoint.ActualStateSha256));
    }

    [Fact]
    public void GameplayFallenRallyAdmissionMatchesNativeCheckpoint()
    {
        var fixture = LoadReplayFixture("gameplay-fallen-rally.json");
        var target = new AuthoritativeCombatTarget(
            fixture.InitialState.CombatTargetEntityId,
            fixture.InitialState.CombatTargetPositionX,
            fixture.InitialState.CombatTargetPositionY,
            fixture.InitialState.CombatTargetHitPoints,
            maxHitPoints: fixture.InitialState.CombatTargetMaxHitPoints,
            levelId: fixture.InitialState.CombatTargetLevelId,
            monsterId: fixture.InitialState.CombatTargetMonsterId,
            nativeAi: fixture.InitialState.CombatTargetNativeAi,
            intelligence: fixture.InitialState.CombatTargetIntelligence,
            initialStandAnimationFrame: fixture.InitialState.CombatTargetFallenStandAnimationFrame,
            initialStandAnimationTick: fixture.InitialState.CombatTargetFallenStandAnimationTick,
            fallenRallyTicks: fixture.InitialState.CombatTargetFallenRallyTicks);
        var executor = new StoreSimulationExecutor(
            new StoreCatalog(),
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
        Assert.Equal(CommandStatus.Accepted, Assert.Single(result.Results).Status);
        Assert.Equal(22, monster.HitPoints);
        Assert.Equal(105, monster.FallenRallyTicks);
        Assert.Equal(0, monster.FallenStandAnimationFrame);
        Assert.Equal(0, monster.FallenStandAnimationTick);
        Assert.Equal(
            fixture.Checkpoints.Select(checkpoint => checkpoint.StateSha256),
            result.Checkpoints.Select(checkpoint => checkpoint.ActualStateSha256));
    }

    [Fact]
    public void GameplayFallenFearRandomWalkMatchesNativeCheckpoint()
    {
        var fixture = LoadReplayFixture("gameplay-fallen-fear.json");
        var initial = fixture.InitialState;
        var target = new AuthoritativeCombatTarget(
            initial.CombatTargetEntityId,
            initial.CombatTargetPositionX,
            initial.CombatTargetPositionY,
            initial.CombatTargetHitPoints,
            maxHitPoints: initial.CombatTargetMaxHitPoints,
            levelId: initial.CombatTargetLevelId,
            monsterId: initial.CombatTargetMonsterId,
            monsterLevel: initial.CombatTargetMonsterLevel,
            nativeAi: initial.CombatTargetNativeAi,
            fallenFearTicks: initial.CombatTargetFallenFearTicks,
            fallenFearDirection: initial.CombatTargetFallenFearDirection);
        var executor = new StoreSimulationExecutor(
            new StoreCatalog(),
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

        var monster = Assert.Single(result.FinalSnapshot.Monsters);
        Assert.Equal(CommandStatus.Accepted, Assert.Single(result.Results).Status);
        Assert.Equal(0, monster.FallenFearTicks);
        Assert.True(monster.Moving);
        Assert.Equal((5, 2), (monster.FuturePositionX, monster.FuturePositionY));
        Assert.Equal(7, monster.FallenFearDirection);
        Assert.Equal(
            fixture.Checkpoints.Select(checkpoint => checkpoint.StateSha256),
            result.Checkpoints.Select(checkpoint => checkpoint.ActualStateSha256));
    }

    [Fact]
    public void GameplayFallenFearMultiplayerStreamMatchesNativeCheckpoint()
    {
        var fixture = LoadReplayFixture("gameplay-fallen-fear-multiplayer.json");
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
            monsterLevel: initial.CombatTargetMonsterLevel,
            nativeAi: initial.CombatTargetNativeAi,
            monsterItemSeed: initial.CombatTargetMonsterItemSeed,
            monsterAiSeed: initial.CombatTargetMonsterAiSeed,
            fallenFearTicks: initial.CombatTargetFallenFearTicks,
            fallenFearDirection: initial.CombatTargetFallenFearDirection);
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
        var secondaryState = executor.GetPlayerState(secondary.Player);
        var expectedAi = new DiabloRandom(initial.CombatTargetMonsterAiSeed);
        var expectedAiSeed = unchecked((uint)expectedAi.AdvanceRndSeed());
        Assert.Equal(CommandStatus.Accepted, Assert.Single(result.Results).Status);
        Assert.Equal(expectedAiSeed, monster.MonsterAiSeed);
        Assert.Equal(0, monster.FallenFearTicks);
        Assert.True(monster.Moving);
        Assert.Equal((5, 2), (monster.FuturePositionX, monster.FuturePositionY));
        Assert.Equal(7, monster.Direction);
        Assert.Equal((2, 2), (secondaryState.PositionX, secondaryState.PositionY));
        Assert.Equal(
            fixture.Checkpoints.Select(checkpoint => checkpoint.StateSha256),
            result.Checkpoints.Select(checkpoint => checkpoint.ActualStateSha256));
    }

    [Theory]
    [InlineData("\"combat_target_fallen_fear_ticks\": 1", "\"combat_target_fallen_fear_ticks\": 1025")]
    [InlineData("\"combat_target_fallen_fear_direction\": 7", "\"combat_target_fallen_fear_direction\": 8")]
    public void InvalidFallenFearStateIsRejected(string valid, string invalid)
    {
        var path = Path.Combine(
            AppContext.BaseDirectory,
            "Fixtures",
            "gameplay-fallen-fear.json");
        var json = File.ReadAllText(path).Replace(valid, invalid, StringComparison.Ordinal);

        var exception = Assert.Throws<InvalidDataException>(() => ReplayFixtureLoader.Load(json));

        Assert.Equal("Replay fixture contains invalid combat-target occupancy state.", exception.Message);
    }

    [Fact]
    public void GameplayFallenRallyPursuitMatchesNativeCheckpoint()
    {
        var fixture = LoadReplayFixture("gameplay-fallen-rally-pursuit.json");
        var target = new AuthoritativeCombatTarget(
            fixture.InitialState.CombatTargetEntityId,
            fixture.InitialState.CombatTargetPositionX,
            fixture.InitialState.CombatTargetPositionY,
            fixture.InitialState.CombatTargetHitPoints,
            maxHitPoints: fixture.InitialState.CombatTargetMaxHitPoints,
            levelId: fixture.InitialState.CombatTargetLevelId,
            aggroRange: fixture.InitialState.CombatTargetAggroRange,
            monsterId: fixture.InitialState.CombatTargetMonsterId,
            nativeAi: fixture.InitialState.CombatTargetNativeAi,
            fallenRallyTicks: fixture.InitialState.CombatTargetFallenRallyTicks);
        var executor = new StoreSimulationExecutor(
            new StoreCatalog(),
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
        Assert.Equal(1, monster.FallenStandAnimationTick);
        Assert.Equal(1, monster.FallenRallyTicks);
        Assert.True(monster.Moving);
        Assert.Equal((1, 0), (monster.FuturePositionX, monster.FuturePositionY));
        Assert.Equal(7, monster.Direction);
        Assert.Equal(
            fixture.Checkpoints.Select(checkpoint => checkpoint.StateSha256),
            result.Checkpoints.Select(checkpoint => checkpoint.ActualStateSha256));
    }

    [Fact]
    public void GameplayFallenRallyMultiplayerTargetSelectionMatchesNativeCheckpoint()
    {
        var fixture = LoadReplayFixture("gameplay-fallen-rally-multiplayer-target.json");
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
            monsterId: initial.CombatTargetMonsterId,
            nativeAi: initial.CombatTargetNativeAi,
            monsterItemSeed: initial.CombatTargetMonsterItemSeed,
            monsterAiSeed: initial.CombatTargetMonsterAiSeed,
            fallenRallyTicks: initial.CombatTargetFallenRallyTicks);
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
        var secondaryState = executor.GetPlayerState(secondary.Player);

        Assert.Equal(CommandStatus.Accepted, Assert.Single(result.Results).Status);
        Assert.Equal((5, 0), (primary.PositionX, primary.PositionY));
        Assert.Equal((2, 2), (secondaryState.PositionX, secondaryState.PositionY));
        Assert.Equal(1, monster.FallenRallyTicks);
        Assert.True(monster.Moving);
        Assert.Equal((1, 1), (monster.FuturePositionX, monster.FuturePositionY));
        Assert.Equal(
            fixture.Checkpoints.Select(checkpoint => checkpoint.StateSha256),
            result.Checkpoints.Select(checkpoint => checkpoint.ActualStateSha256));
    }

    [Fact]
    public void GameplayFallenRallyPropagatesToNearbyCompanion()
    {
        var fixture = LoadReplayFixture("gameplay-fallen-rally-companion.json");
        var initial = fixture.InitialState;
        var leader = new AuthoritativeCombatTarget(
            initial.CombatTargetEntityId,
            initial.CombatTargetPositionX,
            initial.CombatTargetPositionY,
            initial.CombatTargetHitPoints,
            maxHitPoints: initial.CombatTargetMaxHitPoints,
            levelId: initial.CombatTargetLevelId,
            monsterId: initial.CombatTargetMonsterId,
            nativeAi: initial.CombatTargetNativeAi,
            intelligence: initial.CombatTargetIntelligence,
            initialStandAnimationFrame: initial.CombatTargetFallenStandAnimationFrame,
            initialStandAnimationTick: initial.CombatTargetFallenStandAnimationTick,
            fallenRallyTicks: initial.CombatTargetFallenRallyTicks);
        var companionState = Assert.IsType<ReplayCombatCompanion>(initial.CombatTargetCompanion);
        var companion = new AuthoritativeCombatTarget(
            companionState.EntityId,
            companionState.PositionX,
            companionState.PositionY,
            companionState.HitPoints,
            maxHitPoints: companionState.MaxHitPoints,
            levelId: companionState.LevelId,
            monsterId: companionState.MonsterId,
            nativeAi: companionState.NativeAi,
            intelligence: companionState.Intelligence,
            initialStandAnimationFrame: companionState.FallenStandAnimationFrame,
            initialStandAnimationTick: companionState.FallenStandAnimationTick,
            fallenRallyTicks: companionState.FallenRallyTicks);
        var executor = new StoreSimulationExecutor(
            new StoreCatalog(),
            initial.Gold,
            initial.Experience,
            initial.Life,
            initial.Mana,
            startingLifeMaximum: initial.LifeMaximum,
            startingPositionX: initial.PositionX,
            startingPositionY: initial.PositionY,
            startingLevelId: initial.LevelId,
            startingCombatTargets: [leader, companion],
            startingRandomSeed: checked((uint)fixture.RngSeed),
            gameMode: fixture.GameMode);

        var result = ReplayFixtureExecutor.Execute(
            fixture,
            executor,
            new AuthoritativeCommandServer(executor));

        var monsters = result.FinalSnapshot.Monsters.OrderBy(monster => monster.EntityId).ToArray();
        Assert.Equal(CommandStatus.Rejected, Assert.Single(result.Results).Status);
        Assert.Equal(2, monsters.Length);
        Assert.Equal(22, monsters[0].HitPoints);
        Assert.Equal(105, monsters[0].FallenRallyTicks);
        Assert.Equal(1, monsters[1].FallenStandAnimationTick);
        Assert.Equal(104, monsters[1].FallenRallyTicks);
        Assert.Equal(
            fixture.Checkpoints.Select(checkpoint => checkpoint.StateSha256),
            result.Checkpoints.Select(checkpoint => checkpoint.ActualStateSha256));
    }

    [Theory]
    [InlineData("\"combat_target_entity_id\": 9", "\"combat_target_entity_id\": 0", "Replay fixture contains invalid combat-target occupancy state.")]
    [InlineData("\"combat_target_companion_entity_id\": 10", "\"combat_target_companion_entity_id\": 9", "Replay fixture contains invalid combat-target companion state.")]
    [InlineData("\"combat_target_companion_native_ai\": \"Fallen\"", "\"combat_target_companion_native_ai\": \"GoatMelee\"", "Replay fixture contains invalid combat-target companion state.")]
    [InlineData("\"combat_target_companion_level_id\": 1", "\"combat_target_companion_level_id\": 2", "Replay fixture contains invalid combat-target companion state.")]
    [InlineData("\"combat_target_companion_max_hit_points\": 30", "\"combat_target_companion_max_hit_points\": 29", "Replay fixture contains invalid combat-target companion state.")]
    [InlineData("\"combat_target_companion_native_ai\": \"Fallen\"", "\"combat_target_companion_native_ai\": \"Fallen\",\n            \"combat_target_companion_intelligence\": 256", "Replay fixture contains invalid combat-target companion state.")]
    [InlineData("\"combat_target_companion_native_ai\": \"Fallen\"", "\"combat_target_companion_native_ai\": \"Fallen\",\n            \"combat_target_companion_fallen_stand_animation_frame\": 128", "Replay fixture contains invalid combat-target companion state.")]
    [InlineData("\"combat_target_companion_native_ai\": \"Fallen\"", "\"combat_target_companion_native_ai\": \"Fallen\",\n            \"combat_target_companion_fallen_rally_ticks\": 4097", "Replay fixture contains invalid combat-target companion state.")]
    public void InvalidFallenRallyCompanionStateIsRejected(
        string valid,
        string invalid,
        string expectedMessage)
    {
        var path = Path.Combine(
            AppContext.BaseDirectory,
            "Fixtures",
            "gameplay-fallen-rally-companion.json");
        var json = File.ReadAllText(path).Replace(valid, invalid, StringComparison.Ordinal);

        var exception = Assert.Throws<InvalidDataException>(() => ReplayFixtureLoader.Load(json));

        Assert.Equal(expectedMessage, exception.Message);
    }

    [Fact]
    public void GameplayMultiplayerAutonomousTickMatchesNativeParticipantHashes()
    {
        var path = Path.Combine(AppContext.BaseDirectory, "Fixtures", "gameplay-multiplayer-autonomous-tick.json");
        var fixture = ReplayFixtureLoader.Load(File.ReadAllText(path));
        Assert.Equal("B", fixture.Commands[0].Player);
        Assert.Equal(string.Empty, fixture.Commands[1].Player);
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
        var executor = new StoreSimulationExecutor(
            new StoreCatalog(),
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
            startingRandomSeed: checked((uint)fixture.RngSeed),
            gameMode: fixture.GameMode);

        var result = ReplayFixtureExecutor.Execute(
            fixture,
            executor,
            new AuthoritativeCommandServer(executor));

        Assert.Equal(DiabloGameMode.Multiplayer, fixture.GameMode);
        Assert.Equal(2, result.Results.Count);
        Assert.All(result.Results, command => Assert.Equal(CommandStatus.Accepted, command.Status));
        Assert.Equal([1U, 8U], result.FinalSnapshot.Players.Select(player => player.EntityId));
        Assert.Equal(73, result.FinalSnapshot.Players[0].Life);
        Assert.Equal(80, result.FinalSnapshot.Players[1].Life);
        Assert.Equal(6, result.FinalSnapshot.Players[1].PositionX);
        Assert.Equal(6, result.FinalSnapshot.Players[1].PositionY);
        Assert.Equal(10UL, result.FinalSnapshot.Tick);
        Assert.Equal(
            fixture.Checkpoints.Select(checkpoint => checkpoint.StateSha256),
            result.Checkpoints.Select(checkpoint => checkpoint.ActualStateSha256));
    }

}
