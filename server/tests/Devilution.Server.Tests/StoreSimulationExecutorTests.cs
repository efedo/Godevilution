using Devilution.Protocol.V1;
using Devilution.Server.Commands;
using Devilution.Server.Gameplay;
using Devilution.Server.Snapshots;
using Devilution.Server.Stores;
using Google.Protobuf;
using Xunit;

namespace Devilution.Server.Tests;

public sealed partial class StoreSimulationExecutorTests
{
    [Fact]
    public void AllocateAttributeSpendsServerOwnedPointsAndProjectsResources()
    {
        var attributes = new PlayerAttributesState(
            new PlayerAttributeState(10, 10),
            new PlayerAttributeState(10, 10),
            new PlayerAttributeState(10, 10),
            new PlayerAttributeState(10, 10));
        var executor = new StoreSimulationExecutor(
            CreateCatalog(),
            startingGold: 0,
            startingAttributes: attributes,
            startingStatPoints: 3);
        var server = new AuthoritativeCommandServer(executor);

        var command = new Command {
            ClientSequence = 1,
            RequestedTick = 1,
            AllocateAttributeRequested = new AllocateAttributeRequested {
                Attribute = PlayerAttribute.Vitality,
                Amount = 2,
            },
        };
        var result = server.Process("player-a", command, currentTick: 1);
        var state = executor.GetPlayerState("player-a");

        Assert.Equal(CommandStatus.Accepted, result.Status);
        Assert.Equal(1U, state.StatPoints);
        Assert.Equal(12, state.Attributes.Vitality.Base);
        Assert.Equal(12, state.Attributes.Vitality.Current);
    }

    [Fact]
    public void AllocateAttributeRejectsOverspendingWithoutMutation()
    {
        var executor = new StoreSimulationExecutor(CreateCatalog(), startingGold: 0, startingStatPoints: 1);
        var server = new AuthoritativeCommandServer(executor);

        var command = new Command {
            ClientSequence = 1,
            RequestedTick = 1,
            AllocateAttributeRequested = new AllocateAttributeRequested {
                Attribute = PlayerAttribute.Strength,
                Amount = 2,
            },
        };
        var result = server.Process("player-a", command, currentTick: 1);
        var state = executor.GetPlayerState("player-a");

        Assert.Equal(CommandStatus.Rejected, result.Status);
        Assert.Equal(CommandRejectReason.InsufficientResources, result.RejectReason);
        Assert.Equal(1U, state.StatPoints);
    }

    [Fact]
    public void PurchaseDeductsGoldAndConsumesStockOnceAcrossRetries()
    {
        var catalog = CreateCatalog(new StoreItem(0, 42, 75));
        var executor = new StoreSimulationExecutor(catalog, startingGold: 100);
        var server = new AuthoritativeCommandServer(executor);

        var open = server.Process("player-a", OpenStore(1), currentTick: 10);
        var purchase = server.Process("player-a", Purchase(executor, 2, 0), currentTick: 12);
        var duplicate = server.Process("player-a", Purchase(executor, 2, 0), currentTick: 13);
        var state = executor.GetPlayerState("player-a");

        Assert.Equal(CommandStatus.Accepted, open.Status);
        Assert.Equal(CommandStatus.Accepted, purchase.Status);
        Assert.Equal(CommandStatus.Duplicate, duplicate.Status);
        Assert.Equal(25U, state.Gold);
        var purchasedItem = Assert.Single(state.Inventory);
        Assert.Equal(42U, purchasedItem.ItemSeed);
        Assert.False(catalog.TryGetItem(1, 0, out _));
    }

    [Fact]
    public void PurchaseFillsWalletOnlyCompatibilityInventoryGrid()
    {
        var itemState = AuthoritativeItemState.Empty with {
            ItemType = 1,
            ItemIndex = 1,
        };
        var catalog = CreateCatalog(new StoreItem(0, 42, 10, itemState));
        var executor = new StoreSimulationExecutor(
            catalog,
            startingGold: 100,
            startingInventoryGrid: Enumerable.Repeat(-1, 40).ToArray());
        var server = new AuthoritativeCommandServer(executor);
        server.Process("player-a", OpenStore(1), currentTick: 10);

        var result = server.Process("player-a", Purchase(executor, 2, 0), currentTick: 12);
        var state = executor.GetPlayerState("player-a");

        Assert.Equal(CommandStatus.Accepted, result.Status);
        Assert.Equal(0, state.InventoryGrid[30]);
        var snapshot = executor.CreateSnapshot("player-a", entityId: 7, tick: 12);
        Assert.Equal([0], snapshot.Players[0].InventoryGrid.Skip(30).Take(1));
    }

    [Fact]
    public void CloseStoreClearsAuthoritativeStoreSnapshot()
    {
        var executor = new StoreSimulationExecutor(CreateCatalog(), startingGold: 100);
        var server = new AuthoritativeCommandServer(executor);

        Assert.Equal(CommandStatus.Accepted, server.Process("player-a", OpenStore(1), 10).Status);
        Assert.Equal(1U, executor.GetPlayerState("player-a").ActiveStoreId);

        var close = server.Process("player-a", CloseStore(2, 12), 12);
        var repeated = server.Process("player-a", CloseStore(3, 13), 13);

        Assert.Equal(CommandStatus.Accepted, close.Status);
        Assert.Equal(CommandStatus.Accepted, repeated.Status);
        Assert.Null(executor.GetPlayerState("player-a").ActiveStoreId);
    }

    [Fact]
    public void InsufficientGoldLeavesWalletAndStockUnchanged()
    {
        var catalog = CreateCatalog(new StoreItem(0, 42, 75));
        var executor = new StoreSimulationExecutor(catalog, startingGold: 50);
        var server = new AuthoritativeCommandServer(executor);
        server.Process("player-a", OpenStore(1), currentTick: 10);

        var result = server.Process("player-a", Purchase(executor, 2, 0), currentTick: 12);
        var duplicate = server.Process("player-a", Purchase(executor, 2, 0), currentTick: 13);
        var state = executor.GetPlayerState("player-a");

        Assert.Equal(CommandStatus.Rejected, result.Status);
        Assert.Equal(CommandRejectReason.InsufficientResources, result.RejectReason);
        Assert.Equal(CommandStatus.Duplicate, duplicate.Status);
        Assert.Equal(50U, state.Gold);
        Assert.Empty(state.Inventory);
        Assert.True(catalog.TryGetItem(1, 0, out _));
    }

    [Fact]
    public void PurchaseRequiresTheMatchingOpenStore()
    {
        var catalog = CreateCatalog(new StoreItem(0, 42, 75));
        var executor = new StoreSimulationExecutor(catalog, startingGold: 100);
        var server = new AuthoritativeCommandServer(executor);

        var result = server.Process("player-a", Purchase(executor, 1, 0), currentTick: 10);

        Assert.Equal(CommandStatus.Rejected, result.Status);
        Assert.Equal(CommandRejectReason.NotAllowed, result.RejectReason);
        Assert.Empty(executor.GetPlayerState("player-a").Inventory);
    }

    [Fact]
    public void StockIsSharedAcrossSessions()
    {
        var catalog = CreateCatalog(new StoreItem(0, 42, 75));
        var executor = new StoreSimulationExecutor(catalog, startingGold: 100);
        var server = new AuthoritativeCommandServer(executor);
        server.Process("player-a", OpenStore(1), currentTick: 10);
        server.Process("player-b", OpenStore(3), currentTick: 10);
        var firstPurchase = server.Process("player-a", Purchase(executor, 2, 0), currentTick: 12);
        var secondPurchase = server.Process("player-b", Purchase(executor, 4, 0), currentTick: 12);

        Assert.Equal(CommandStatus.Accepted, firstPurchase.Status);
        Assert.Equal(CommandStatus.Rejected, secondPurchase.Status);
        Assert.Equal(CommandRejectReason.InvalidTarget, secondPurchase.RejectReason);
        Assert.Single(executor.GetPlayerState("player-a").Inventory);
        Assert.Empty(executor.GetPlayerState("player-b").Inventory);
    }

    [Fact]
    public void UnknownStoreAndUnknownSlotAreRejected()
    {
        var catalog = CreateCatalog(new StoreItem(0, 42, 75));
        var executor = new StoreSimulationExecutor(catalog, startingGold: 100);
        var server = new AuthoritativeCommandServer(executor);

        var unknownStore = server.Process("player-a", OpenStore(1, 999), currentTick: 10);
        server.Process("player-a", OpenStore(2, 1), currentTick: 11);
        var unknownSlot = server.Process("player-a", Purchase(executor, 3, 99), currentTick: 12);

        Assert.Equal(CommandRejectReason.InvalidTarget, unknownStore.RejectReason);
        Assert.Equal(CommandRejectReason.InvalidTarget, unknownSlot.RejectReason);
    }

    [Fact]
    public void SnapshotContainsAuthoritativeWalletStoreAndInventory()
    {
        var itemState = new AuthoritativeItemState(
            123,
            1,
            4,
            -2,
            false,
            true,
            1,
            2,
            3,
            100,
            80,
            1,
            3,
            4,
            7,
            5,
            6,
            9,
            2,
            4,
            10,
            20);
        var catalog = CreateCatalog(new StoreItem(0, 42, 75, itemState));
        var executor = new StoreSimulationExecutor(catalog, startingGold: 100);
        var server = new AuthoritativeCommandServer(executor);
        server.Process("player-a", OpenStore(1), currentTick: 10);
        server.Process("player-a", Purchase(executor, 2, 0), currentTick: 12);

        var snapshot = executor.CreateSnapshot("player-a", entityId: 7, tick: 12);
        var player = Assert.Single(snapshot.Players);
        var item = Assert.Single(player.Inventory);

        Assert.Equal(12UL, snapshot.Tick);
        Assert.Equal(7U, player.EntityId);
        Assert.Equal(25U, player.Gold);
        Assert.Equal(1U, player.ActiveStoreId);
        Assert.Equal("f44870bf6d2003b08092b991adc473c757b0548b6744fb48831cd70027baf877", snapshot.StateSha256);
        Assert.Equal(SnapshotStateHasher.Compute(snapshot), snapshot.StateSha256);
        Assert.Equal(1U, item.StoreId);
        Assert.Equal(0U, item.StoreSlot);
        Assert.Equal(42U, item.ItemSeed);
        Assert.Equal(75U, item.Price);
        Assert.Equal(12UL, item.PurchasedAtTick);
        Assert.Equal(123U, item.State.CreateInfo);
        Assert.Equal(1, item.State.ItemType);
        Assert.Equal(4, item.State.PositionX);
        Assert.Equal(-2, item.State.PositionY);
        Assert.True(item.State.Identified);
        Assert.Equal(100, item.State.Value);
        Assert.Equal(3, item.State.MaxDamage);
        Assert.Equal(7U, item.State.Flags);
        Assert.Equal(20, item.State.MaxDurability);
    }

    [Fact]
    public void MultiplayerSnapshotsPutTheReceiverFirstAndHashEveryParticipantCanonically()
    {
        var executor = new StoreSimulationExecutor(
            CreateCatalog(),
            startingGold: 100,
            startingLife: 640,
            startingLifeMaximum: 800);
        executor.CreateSnapshot("player-b", entityId: 8, tick: 0);
        executor.CreateSnapshot("player-a", entityId: 7, tick: 0);

        var playerA = executor.CreateSnapshot("player-a", entityId: 7, tick: 0);
        var playerB = executor.CreateSnapshot("player-b", entityId: 8, tick: 0);

        Assert.Equal([7U, 8U], playerA.Players.Select(player => player.EntityId));
        Assert.Equal([8U, 7U], playerB.Players.Select(player => player.EntityId));
        Assert.Equal(playerA.StateSha256, playerB.StateSha256);
        Assert.Equal(SnapshotStateHasher.Compute(playerA), playerA.StateSha256);
        Assert.Equal(SnapshotStateHasher.Compute(playerB), playerB.StateSha256);
    }

    [Fact]
    public void SnapshotIncludesConfiguredBaselinePlayerResources()
    {
        var attributes = new PlayerAttributesState(
            new PlayerAttributeState(10, 12),
            new PlayerAttributeState(8, 9),
            new PlayerAttributeState(15, 16),
            new PlayerAttributeState(20, 21));
        var executor = new StoreSimulationExecutor(
            new StoreCatalog(),
            startingGold: 100,
            startingExperience: 200,
            startingLife: 640,
            startingMana: 32,
            startingAttributes: attributes,
            startingEquipment: [new EquippedStoreItem(0, 77)],
            startingInventory: [
                new OwnedStoreItem(0, 0, 71, 0, 0),
                new OwnedStoreItem(0, 1, 72, 0, 0),
                new OwnedStoreItem(0, 2, 73, 0, 0),
            ],
            startingInventoryGrid: [0, 1, 2, ..Enumerable.Repeat(-1, 37)]);

        var state = executor.GetPlayerState("player-a");
        var snapshot = executor.CreateSnapshot("player-a", entityId: 7, tick: 0);
        var player = Assert.Single(snapshot.Players);

        Assert.Equal(200U, state.Experience);
        Assert.Equal(640, state.Life);
        Assert.Equal(32, state.Mana);
        Assert.Equal(200U, player.Experience);
        Assert.Equal(640, player.Life);
        Assert.Equal(32, player.Mana);
        Assert.Equal(12, player.Attributes.Strength.Current);
        Assert.Equal(9, player.Attributes.Magic.Current);
        Assert.Equal(16, player.Attributes.Dexterity.Current);
        Assert.Equal(21, player.Attributes.Vitality.Current);
        Assert.Equal(77U, Assert.Single(player.Equipment).ItemSeed);
        Assert.Equal([0, 1, 2], player.InventoryGrid.Take(3));

        var changed = new Snapshot {
            Players = {
                new PlayerSnapshot {
                    EntityId = player.EntityId,
                    Experience = player.Experience + 1,
                    Life = player.Life,
                    Mana = player.Mana,
                    Gold = player.Gold,
                },
            },
        };
        Assert.NotEqual(snapshot.StateSha256, SnapshotStateHasher.Compute(changed));
    }

    [Fact]
    public void SnapshotProjectsNativeEquipmentLightRadius()
    {
        var executor = new StoreSimulationExecutor(
            new StoreCatalog(),
            startingGold: 0,
            startingEquipment: [new EquippedStoreItem(
                4,
                77,
                AuthoritativeItemState.Empty with {
                    StatFlag = true,
                    PlusLight = 4,
                })]);

        var player = Assert.Single(executor.CreateSnapshot("player-a", 7, 0).Players);

        Assert.Equal(14, player.LightRadius);
    }

    [Fact]
    public void ModuleOwnedStoreTransactionsSupportIdentificationRepairRechargeMoveAndSale()
    {
        var itemState = new AuthoritativeItemState(
            1,
            10,
            0,
            0,
            false,
            false,
            1,
            0,
            1,
            100,
            100,
            1,
            2,
            5,
            0,
            0,
            0,
            1,
            1,
            3,
            10,
            20);
        var catalog = CreateCatalog(new StoreItem(0, 42, 75, itemState));
        var executor = new StoreSimulationExecutor(catalog, startingGold: 1000, startingInventoryGrid: [-1, -1]);
        var server = new AuthoritativeCommandServer(executor);

        Assert.Equal(CommandStatus.Accepted, server.Process("player-a", OpenStore(1), 0).Status);
        var purchase = Purchase(executor, 2, 0, new StoreItem(0, 42, 75, itemState));
        purchase.RequestedTick = 1;
        Assert.Equal(CommandStatus.Accepted, server.Process("player-a", purchase, 1).Status);
        Assert.Equal(CommandStatus.Accepted, server.Process("player-a", new Command {
            ClientSequence = 3,
            RequestedTick = 2,
            IdentifyItemRequested = new IdentifyItemRequested { InventoryIndex = 0 },
        }, 2).Status);
        Assert.Equal(CommandStatus.Accepted, server.Process("player-a", new Command {
            ClientSequence = 4,
            RequestedTick = 3,
            RepairItemRequested = new RepairItemRequested { InventoryIndex = 0 },
        }, 3).Status);
        Assert.Equal(CommandStatus.Accepted, server.Process("player-a", new Command {
            ClientSequence = 5,
            RequestedTick = 4,
            RechargeItemRequested = new RechargeItemRequested { InventoryIndex = 0 },
        }, 4).Status);
        Assert.Equal(CommandStatus.Accepted, server.Process("player-a", new Command {
            ClientSequence = 6,
            RequestedTick = 5,
            MoveInventoryItemRequested = new MoveInventoryItemRequested { InventoryIndex = 0, TargetCell = 1 },
        }, 5).Status);

        var state = executor.GetPlayerState("player-a");
        var item = Assert.Single(state.Inventory);
        Assert.Equal(0, state.InventoryGrid[1]);
        Assert.True(item.State.Identified);
        Assert.Equal(item.State.MaxDurability, item.State.Durability);
        Assert.Equal(item.State.MaxCharges, item.State.Charges);

        var sale = server.Process("player-a", new Command {
            ClientSequence = 7,
            RequestedTick = 6,
            SellItemRequested = new SellItemRequested { InventoryIndex = 0 },
        }, 6);

        Assert.Equal(CommandStatus.Accepted, sale.Status);
        Assert.Empty(executor.GetPlayerState("player-a").Inventory);
        Assert.Equal(810U, executor.GetPlayerState("player-a").Gold);
    }

    [Fact]
    public void ProtocolIdentifyAbilityUsesAuthoritativeClassSkillWithoutVendorState()
    {
        const uint identifySpellId = 5;
        var item = new OwnedStoreItem(
            0,
            0,
            42,
            100,
            0,
            AuthoritativeItemState.Empty with {
                Magical = 1,
                Value = 100,
                IdentifiedValue = 250,
            });
        var executor = new StoreSimulationExecutor(
            CreateCatalog(),
            startingGold: 0,
            startingInventory: [item],
            startingAbilitySpellId: identifySpellId,
            identifyAbilitySpellId: identifySpellId);
        var server = new AuthoritativeCommandServer(executor);

        var result = server.Process("player-a", new Command {
            ClientSequence = 1,
            IdentifyItemRequested = new IdentifyItemRequested {
                Item = new PlayerItemReference {
                    Location = PlayerItemLocation.Inventory,
                    Slot = 0,
                },
                Source = ItemServiceSourceKind.ClassAbility,
            },
        }, 0);

        Assert.Equal(CommandStatus.Accepted, result.Status);
        var player = executor.GetPlayerState("player-a");
        Assert.True(Assert.Single(player.Inventory).State.Identified);
        Assert.Equal(0U, player.Gold);
        Assert.Null(player.ActiveStoreId);
    }

    [Fact]
    public void ProtocolIdentifyScrollCarriesAndConsumesTheAuthoritativeSourceReference()
    {
        var target = new OwnedStoreItem(0, 0, 42, 100, 0,
            AuthoritativeItemState.Empty with { Magical = 1 });
        var scroll = new OwnedStoreItem(0, 0, 43, 100, 0,
            AuthoritativeItemState.Empty with {
                ItemActionKind = DiabloItemActionKind.Identify,
            });
        var executor = new StoreSimulationExecutor(
            CreateCatalog(),
            startingGold: 0,
            startingInventory: [target, scroll]);
        var server = new AuthoritativeCommandServer(executor);

        var result = server.Process("player-a", new Command {
            ClientSequence = 1,
            IdentifyItemRequested = new IdentifyItemRequested {
                Item = new PlayerItemReference {
                    Location = PlayerItemLocation.Inventory,
                    Slot = 0,
                },
                Source = ItemServiceSourceKind.ConsumableItem,
                SourceItem = new PlayerItemReference {
                    Location = PlayerItemLocation.Inventory,
                    Slot = 1,
                },
            },
        }, 0);

        Assert.Equal(CommandStatus.Accepted, result.Status);
        var player = executor.GetPlayerState("player-a");
        var remaining = Assert.Single(player.Inventory);
        Assert.True(remaining.State.Identified);
        Assert.Equal(42U, remaining.ItemSeed);
        Assert.Equal(0U, player.Gold);
    }

    [Fact]
    public void ProtocolReadBookUsesAuthoritativeSpellLearningAndItemConsumption()
    {
        var book = new OwnedStoreItem(0, 0, 42, 100, 0,
            AuthoritativeItemState.Empty with {
                ItemActionKind = DiabloItemActionKind.ReadBook,
                MiscId = 25,
                SpellId = 1,
                MinimumMagic = 15,
            });
        var executor = new StoreSimulationExecutor(
            CreateCatalog(),
            startingGold: 0,
            startingMana: 100,
            startingManaMaximum: 640,
            startingAttributes: new PlayerAttributesState(
                new PlayerAttributeState(0, 0),
                new PlayerAttributeState(0, 20),
                new PlayerAttributeState(0, 0),
                new PlayerAttributeState(0, 0)),
            startingInventory: [book],
            startingSpells: new AuthoritativeSpellCatalog([
                new AuthoritativeSpellDefinition(1, 6, 0, 0, 0, 0) {
                    ManaCostScale = 64,
                },
            ]));
        var server = new AuthoritativeCommandServer(executor);

        var result = server.Process("player-a", new Command {
            ClientSequence = 1,
            ReadBookRequested = new ReadBookRequested {
                Item = new PlayerItemReference {
                    Location = PlayerItemLocation.Inventory,
                    Slot = 0,
                },
            },
        }, 0);

        Assert.Equal(CommandStatus.Accepted, result.Status);
        var player = executor.GetPlayerState("player-a");
        Assert.Empty(player.Inventory);
        Assert.Equal(new MemorizedSpellState(1, 1), Assert.Single(player.MemorizedSpells));
        Assert.Equal(484, player.Mana);
    }

    [Fact]
    public void ProtocolUseConsumableUsesAuthoritativeResourceEffectAndConsumesItem()
    {
        var potion = new OwnedStoreItem(0, 0, 42, 100, 0,
            AuthoritativeItemState.Empty with {
                ItemActionKind = DiabloItemActionKind.RestoreFullLifeAndMana,
                StatFlag = true,
            });
        var executor = new StoreSimulationExecutor(
            CreateCatalog(),
            startingGold: 0,
            startingLife: 64,
            startingLifeMaximum: 640,
            startingMana: 64,
            startingManaMaximum: 640,
            startingInventory: [potion]);
        var server = new AuthoritativeCommandServer(executor);

        var result = server.Process("player-a", new Command {
            ClientSequence = 1,
            UseConsumableRequested = new UseConsumableRequested {
                Item = new PlayerItemReference {
                    Location = PlayerItemLocation.Inventory,
                    Slot = 0,
                },
            },
        }, 0);

        Assert.Equal(CommandStatus.Accepted, result.Status);
        var player = executor.GetPlayerState("player-a");
        Assert.Empty(player.Inventory);
        Assert.Equal(640, player.Life);
        Assert.Equal(640, player.Mana);
    }

    [Fact]
    public void ProtocolUseConsumableAppliesAuthoritativeElixirAttributeEffect()
    {
        var elixir = new OwnedStoreItem(0, 0, 43, 100, 0,
            AuthoritativeItemState.Empty with {
                ItemActionKind = DiabloItemActionKind.IncreaseDexterity,
            });
        var executor = new StoreSimulationExecutor(
            CreateCatalog(),
            startingGold: 0,
            startingLife: 640,
            startingLifeMaximum: 640,
            startingAttributes: new PlayerAttributesState(
                new PlayerAttributeState(0, 0),
                new PlayerAttributeState(0, 0),
                new PlayerAttributeState(20, 20),
                new PlayerAttributeState(0, 0)),
            startingInventory: [elixir]);
        var server = new AuthoritativeCommandServer(executor);

        var result = server.Process("player-a", new Command {
            ClientSequence = 1,
            UseConsumableRequested = new UseConsumableRequested {
                Item = new PlayerItemReference {
                    Location = PlayerItemLocation.Inventory,
                    Slot = 0,
                },
            },
        }, 0);

        Assert.Equal(CommandStatus.Accepted, result.Status);
        var player = executor.GetPlayerState("player-a");
        Assert.Empty(player.Inventory);
        Assert.Equal(21, player.Attributes.Dexterity.Base);
        Assert.Equal(21, player.Attributes.Dexterity.Current);
    }

    [Fact]
    public void ProtocolUseConsumableAppliesSpectralElixirToAllAttributesAndResources()
    {
        var elixir = new OwnedStoreItem(0, 0, 47, 100, 0,
            AuthoritativeItemState.Empty with {
                ItemActionKind = DiabloItemActionKind.IncreaseAllAttributes,
            });
        var executor = new StoreSimulationExecutor(
            CreateCatalog(),
            startingGold: 0,
            startingLife: 100,
            startingLifeMaximum: 640,
            startingMana: 100,
            startingManaMaximum: 640,
            startingAttributes: new PlayerAttributesState(
                new PlayerAttributeState(30, 30),
                new PlayerAttributeState(10, 10),
                new PlayerAttributeState(20, 20),
                new PlayerAttributeState(25, 25)),
            startingPlayerClass: new AuthoritativePlayerClassDefinition(
                1,
                "spectral-test",
                "Spectral Test",
                DiabloPlayerClassAvailability.Hellfire,
                true,
                DiabloPlayerClassFlags.None,
                30,
                10,
                20,
                25,
                750,
                750,
                750,
                750,
                0,
                50,
                50,
                50,
                0,
                0,
                0,
                0,
                64,
                64,
                0,
                0),
            startingInventory: [elixir]);
        var server = new AuthoritativeCommandServer(executor);

        var result = server.Process("player-a", new Command {
            ClientSequence = 1,
            UseConsumableRequested = new UseConsumableRequested {
                Item = new PlayerItemReference {
                    Location = PlayerItemLocation.Inventory,
                    Slot = 0,
                },
            },
        }, 0);

        Assert.Equal(CommandStatus.Accepted, result.Status);
        var player = executor.GetPlayerState("player-a");
        Assert.Empty(player.Inventory);
        Assert.Equal(33, player.Attributes.Strength.Base);
        Assert.Equal(13, player.Attributes.Magic.Base);
        Assert.Equal(23, player.Attributes.Dexterity.Base);
        Assert.Equal(28, player.Attributes.Vitality.Base);
        Assert.True(player.LifeMaximum > 640);
        Assert.True(player.ManaMaximum > 640);
        Assert.True(player.Life > 100);
        Assert.True(player.Mana > 100);
    }

    [Fact]
    public void ProtocolUseConsumableAppliesOilToTheReferencedTarget()
    {
        var oil = new OwnedStoreItem(0, 0, 44, 100, 0,
            AuthoritativeItemState.Empty with {
                ItemActionKind = DiabloItemActionKind.ApplySharpnessOil,
                ItemClass = 3,
                StableItemId = 44,
            });
        var weapon = new OwnedStoreItem(0, 0, 45, 100, 0,
            AuthoritativeItemState.Empty with {
                ItemClass = 1,
                MinDamage = 5,
                MaxDamage = 10,
                StableItemId = 45,
            });
        var executor = new StoreSimulationExecutor(
            CreateCatalog(),
            startingGold: 0,
            startingLife: 640,
            startingLifeMaximum: 640,
            startingInventory: [oil, weapon]);
        var server = new AuthoritativeCommandServer(executor);

        var result = server.Process("player-a", new Command {
            ClientSequence = 1,
            UseConsumableRequested = new UseConsumableRequested {
                Item = new PlayerItemReference {
                    Location = PlayerItemLocation.Inventory,
                    Slot = 0,
                    StableItemId = 44,
                },
                TargetItem = new PlayerItemReference {
                    Location = PlayerItemLocation.Inventory,
                    Slot = 1,
                    StableItemId = 45,
                },
            },
        }, 0);

        Assert.Equal(CommandStatus.Accepted, result.Status);
        var player = executor.GetPlayerState("player-a");
        var applied = Assert.Single(player.Inventory);
        Assert.Equal(45U, applied.ItemSeed);
        Assert.Equal(11, applied.State.MaxDamage);
    }

    [Fact]
    public void ProtocolRepairAbilityUsesAuthoritativeClassSkillAndNativeRandomRule()
    {
        const uint repairSpellId = 26;
        var item = new OwnedStoreItem(
            0,
            0,
            42,
            100,
            0,
            AuthoritativeItemState.Empty with {
                Durability = 1,
                MaxDurability = 20,
            });
        var executor = new StoreSimulationExecutor(
            CreateCatalog(),
            startingGold: 0,
            startingCharacterLevel: 10,
            startingInventory: [item],
            startingAbilitySpellId: repairSpellId,
            repairAbilitySpellId: repairSpellId);
        var server = new AuthoritativeCommandServer(executor);

        var result = server.Process("player-a", new Command {
            ClientSequence = 1,
            RepairItemRequested = new RepairItemRequested {
                Item = new PlayerItemReference {
                    Location = PlayerItemLocation.Inventory,
                    Slot = 0,
                },
                Source = ItemServiceSourceKind.ClassAbility,
            },
        }, 0);

        Assert.Equal(CommandStatus.Accepted, result.Status);
        var player = executor.GetPlayerState("player-a");
        var repaired = Assert.Single(player.Inventory);
        Assert.Equal(18, repaired.State.Durability);
        Assert.Equal(18, repaired.State.MaxDurability);
        Assert.Equal(0U, player.Gold);
        Assert.Null(player.ActiveStoreId);
    }

    [Fact]
    public void ProtocolRechargeAbilityUsesAuthoritativeClassSkillAndNativeRandomRule()
    {
        const uint rechargeSpellId = 27;
        var item = new OwnedStoreItem(
            0,
            0,
            42,
            100,
            0,
            AuthoritativeItemState.Empty with {
                ItemType = 10,
                SpellId = 30,
                Charges = 1,
                MaxCharges = 10,
            });
        var spells = new AuthoritativeSpellCatalog([
            new AuthoritativeSpellDefinition(30, 6, 0, 0, 0, 0) { StaffLevel = 1 },
        ]);
        var executor = new StoreSimulationExecutor(
            CreateCatalog(),
            startingGold: 0,
            startingCharacterLevel: 10,
            startingInventory: [item],
            startingAbilitySpellId: rechargeSpellId,
            startingSpells: spells,
            rechargeAbilitySpellId: rechargeSpellId);
        var server = new AuthoritativeCommandServer(executor);

        var result = server.Process("player-a", new Command {
            ClientSequence = 1,
            RechargeItemRequested = new RechargeItemRequested {
                Item = new PlayerItemReference {
                    Location = PlayerItemLocation.Inventory,
                    Slot = 0,
                },
                Source = ItemServiceSourceKind.ClassAbility,
            },
        }, 0);

        Assert.Equal(CommandStatus.Accepted, result.Status);
        var player = executor.GetPlayerState("player-a");
        var recharged = Assert.Single(player.Inventory);
        Assert.Equal(5, recharged.State.Charges);
        Assert.Equal(5, recharged.State.MaxCharges);
        Assert.Equal(0U, player.Gold);
        Assert.Null(player.ActiveStoreId);
    }

    [Fact]
    public void ProtocolRepairRejectsUnknownItemServiceSource()
    {
        var executor = new StoreSimulationExecutor(CreateCatalog(), startingGold: 0);
        var server = new AuthoritativeCommandServer(executor);

        var result = server.Process("player-a", new Command {
            ClientSequence = 1,
            RepairItemRequested = new RepairItemRequested {
                Source = (ItemServiceSourceKind)99,
            },
        }, 0);

        Assert.Equal(CommandStatus.Rejected, result.Status);
        Assert.Equal(CommandRejectReason.Malformed, result.RejectReason);
    }

    [Fact]
    public void ProtocolRechargeRejectsUnknownItemServiceSource()
    {
        var executor = new StoreSimulationExecutor(CreateCatalog(), startingGold: 0);
        var server = new AuthoritativeCommandServer(executor);

        var result = server.Process("player-a", new Command {
            ClientSequence = 1,
            RechargeItemRequested = new RechargeItemRequested {
                Source = (ItemServiceSourceKind)99,
            },
        }, 0);

        Assert.Equal(CommandStatus.Rejected, result.Status);
        Assert.Equal(CommandRejectReason.Malformed, result.RejectReason);
    }

    [Fact]
    public void ProtocolIdentifyRejectsUnknownItemServiceSource()
    {
        var executor = new StoreSimulationExecutor(CreateCatalog(), startingGold: 0);
        var server = new AuthoritativeCommandServer(executor);

        var result = server.Process("player-a", new Command {
            ClientSequence = 1,
            IdentifyItemRequested = new IdentifyItemRequested {
                Source = (ItemServiceSourceKind)99,
            },
        }, 0);

        Assert.Equal(CommandStatus.Rejected, result.Status);
        Assert.Equal(CommandRejectReason.Malformed, result.RejectReason);
    }

    [Fact]
    public void ProtocolItemReferencesRejectNativeSlotOverflow()
    {
        var executor = new StoreSimulationExecutor(CreateCatalog(), startingGold: 0);
        var server = new AuthoritativeCommandServer(executor);

        var inventory = server.Process("player-a", new Command {
            ClientSequence = 1,
            RequestedTick = 1,
            SellItemRequested = new SellItemRequested {
                Item = new PlayerItemReference {
                    Location = PlayerItemLocation.Inventory,
                    Slot = 40,
                },
            },
        }, 0);
        var belt = server.Process("player-a", new Command {
            ClientSequence = 2,
            RequestedTick = 2,
            SellItemRequested = new SellItemRequested {
                Item = new PlayerItemReference {
                    Location = PlayerItemLocation.Belt,
                    Slot = 8,
                },
            },
        }, 1);
        var equipment = server.Process("player-a", new Command {
            ClientSequence = 3,
            RequestedTick = 3,
            SellItemRequested = new SellItemRequested {
                Item = new PlayerItemReference {
                    Location = PlayerItemLocation.Equipment,
                    Slot = 7,
                },
            },
        }, 2);
        var stash = server.Process("player-a", new Command {
            ClientSequence = 4,
            RequestedTick = 4,
            SellItemRequested = new SellItemRequested {
                Item = new PlayerItemReference {
                    Location = PlayerItemLocation.Stash,
                    Slot = 0,
                    Page = 100,
                },
            },
        }, 3);

        Assert.All(
            new[] { inventory, belt, equipment, stash },
            result => Assert.Equal(CommandRejectReason.Malformed, result.RejectReason));
    }

    [Fact]
    public void ServiceCommandsCanTargetBeltAndEquipmentSlots()
    {
        var executor = new StoreSimulationExecutor(
            CreateCatalog(),
            startingGold: 100,
            startingBelt: [new BeltStoreItem(
                2,
                101,
                AuthoritativeItemState.Empty with { ItemType = 1, ItemIndex = 1 })],
            startingEquipment: [new EquippedStoreItem(
                3,
                102,
                AuthoritativeItemState.Empty with { ItemType = 1, ItemIndex = 2 })]);
        var server = new AuthoritativeCommandServer(executor);
        Assert.Equal(CommandStatus.Accepted, server.Process("player-a", OpenStore(1), 0).Status);

        var beltSale = new Command {
            ClientSequence = 2,
            RequestedTick = 1,
            SellItemRequested = new SellItemRequested {
                Item = new PlayerItemReference { Location = PlayerItemLocation.Belt, Slot = 2 },
            },
        };
        var equipmentSale = new Command {
            ClientSequence = 3,
            RequestedTick = 2,
            SellItemRequested = new SellItemRequested {
                Item = new PlayerItemReference { Location = PlayerItemLocation.Equipment, Slot = 3 },
            },
        };

        Assert.Equal(CommandStatus.Accepted, server.Process("player-a", beltSale, 1).Status);
        Assert.Equal(CommandStatus.Accepted, server.Process("player-a", equipmentSale, 2).Status);
        var state = executor.GetPlayerState("player-a");
        Assert.Empty(state.Belt);
        Assert.Empty(state.Equipment);
        Assert.Equal(102U, state.Gold);
    }

    [Fact]
    public void ManaRefillUsesConfiguredMaximumAndDeductsDeterministicPrice()
    {
        var executor = new StoreSimulationExecutor(CreateCatalog(), startingGold: 100, startingMana: 32, startingManaMaximum: 640);
        var server = new AuthoritativeCommandServer(executor);
        Assert.Equal(CommandStatus.Accepted, server.Process("player-a", OpenStore(1, 10), 0).Status);

        var refill = new Command {
            ClientSequence = 2,
            RequestedTick = 10,
            RefillManaRequested = new RefillManaRequested(),
        };
        var result = server.Process("player-a", refill, 10);
        var state = executor.GetPlayerState("player-a");

        Assert.Equal(CommandStatus.Accepted, result.Status);
        Assert.Equal(640, state.Mana);
        Assert.Equal(90U, state.Gold);
        Assert.Equal(640, executor.CreateSnapshot("player-a", 1, 10).Players[0].ManaMaximum);

        var alreadyFull = server.Process("player-a", new Command {
            ClientSequence = 3,
            RequestedTick = 11,
            RefillManaRequested = new RefillManaRequested(),
        }, 11);
        Assert.Equal(CommandStatus.Rejected, alreadyFull.Status);
        Assert.Equal(CommandRejectReason.NotAllowed, alreadyFull.RejectReason);
    }

    [Fact]
    public void RemovingInventoryItemCompactsGridReferences()
    {
        var catalog = CreateCatalog(
            new StoreItem(
                0,
                42,
                10,
                AuthoritativeItemState.Empty with { ItemType = 1 }),
            new StoreItem(
                1,
                43,
                10,
                AuthoritativeItemState.Empty with {
                    ItemType = 1,
                    InventoryWidth = 2,
                    InventoryHeight = 1,
                }));
        var executor = new StoreSimulationExecutor(
            catalog,
            startingGold: 100,
            startingInventory: [
                new OwnedStoreItem(
                    0,
                    0,
                    42,
                    10,
                    0,
                    AuthoritativeItemState.Empty with { ItemType = 1 }),
                new OwnedStoreItem(
                    0,
                    1,
                    43,
                    10,
                    0,
                    AuthoritativeItemState.Empty with {
                        ItemType = 1,
                        InventoryWidth = 2,
                        InventoryHeight = 1,
                    }),
            ],
            startingInventoryGrid: [0, 1, 1, -1, ..Enumerable.Repeat(-1, 36)]);
        var server = new AuthoritativeCommandServer(executor);
        server.Process("player-a", OpenStore(1), 0);

        var sale = new Command {
            ClientSequence = 4,
            RequestedTick = 3,
            SellItemRequested = new SellItemRequested { InventoryIndex = 0 },
        };
        Assert.Equal(CommandStatus.Accepted, server.Process("player-a", sale, 3).Status);

        Assert.Equal(
            [-1, 0, 0, -1],
            executor.GetPlayerState("player-a").InventoryGrid.Take(4));
    }

    [Fact]
    public void ExplicitMoveTransfersInventoryAndBeltItemsAuthoritatively()
    {
        var executor = new StoreSimulationExecutor(CreateCatalog(new StoreItem(0, 42, 10)), startingGold: 100, startingInventoryGrid: [-1]);
        var server = new AuthoritativeCommandServer(executor);
        Assert.Equal(CommandStatus.Accepted, server.Process("player-a", OpenStore(1), 10).Status);
        Assert.Equal(CommandStatus.Accepted, server.Process("player-a", Purchase(executor, 2, 0, new StoreItem(0, 42, 10)), 12).Status);

        var toBelt = new Command {
            ClientSequence = 3,
            RequestedTick = 13,
            MoveItemRequested = new MoveItemRequested {
                Item = new PlayerItemReference { Location = PlayerItemLocation.Inventory, Slot = 0 },
                Destination = new PlayerItemReference { Location = PlayerItemLocation.Belt, Slot = 0 },
            },
        };
        Assert.Equal(CommandStatus.Accepted, server.Process("player-a", toBelt, 13).Status);
        Assert.Empty(executor.GetPlayerState("player-a").Inventory);
        Assert.Equal(42U, Assert.Single(executor.GetPlayerState("player-a").Belt).ItemSeed);

        var toInventory = new Command {
            ClientSequence = 4,
            RequestedTick = 14,
            MoveItemRequested = new MoveItemRequested {
                Item = new PlayerItemReference { Location = PlayerItemLocation.Belt, Slot = 0 },
                Destination = new PlayerItemReference { Location = PlayerItemLocation.Inventory, Slot = 0 },
            },
        };
        Assert.Equal(CommandStatus.Accepted, server.Process("player-a", toInventory, 14).Status);
        Assert.Equal(42U, Assert.Single(executor.GetPlayerState("player-a").Inventory).ItemSeed);
        Assert.Equal(new[] { 0 }, executor.GetPlayerState("player-a").InventoryGrid);
        Assert.Empty(executor.GetPlayerState("player-a").Belt);
    }

    [Fact]
    public void ExplicitMoveTransfersInventoryAndStashItemsThroughProtocol()
    {
        var inventoryState = AuthoritativeItemState.Empty with {
            StableItemId = 910,
            ItemType = 1,
            ItemIndex = 10,
            InventoryWidth = 1,
            InventoryHeight = 1,
        };
        var stashState = AuthoritativeItemState.Empty with {
            StableItemId = 911,
            ItemType = 1,
            ItemIndex = 11,
            InventoryWidth = 1,
            InventoryHeight = 1,
        };
        var executor = new StoreSimulationExecutor(
            CreateCatalog(),
            startingGold: 100,
            startingInventoryGrid: [0],
            startingInventory: [new OwnedStoreItem(0, 0, 42, 10, 0, inventoryState)],
            startingStash: [new StashStoreItem(6, 12, 3, 4, 99, 11, 7, stashState)],
            startingStashGold: 250);
        var server = new AuthoritativeCommandServer(executor);
        Assert.Equal(CommandStatus.Accepted, server.Process("player-a", new Command {
            ClientSequence = 1,
            RequestedTick = 0,
            OpenStashRequested = new OpenStashRequested(),
        }, 0).Status);

        var toStash = new Command {
            ClientSequence = 2,
            RequestedTick = 1,
            MoveItemRequested = new MoveItemRequested {
                Item = new PlayerItemReference {
                    Location = PlayerItemLocation.Inventory,
                    Slot = 0,
                    StableItemId = 910,
                },
                Destination = new PlayerItemReference {
                    Location = PlayerItemLocation.Stash,
                    Page = 6,
                    Slot = 20,
                    StableItemId = 910,
                },
            },
        };
        Assert.Equal(CommandStatus.Accepted, server.Process("player-a", toStash, 1).Status);
        var afterStash = executor.GetPlayerState("player-a");
        Assert.Empty(afterStash.Inventory);
        Assert.Equal(250U, afterStash.StashGold);
        Assert.Contains(afterStash.Stash, item =>
            item.Page == 6 && item.Cell == 20 && item.ItemSeed == 42);

        var toInventory = new Command {
            ClientSequence = 3,
            RequestedTick = 2,
            MoveItemRequested = new MoveItemRequested {
                Item = new PlayerItemReference {
                    Location = PlayerItemLocation.Stash,
                    Page = 6,
                    Slot = 20,
                    StableItemId = 910,
                },
                Destination = new PlayerItemReference {
                    Location = PlayerItemLocation.Inventory,
                    Slot = 0,
                    StableItemId = 910,
                },
            },
        };
        Assert.Equal(CommandStatus.Accepted, server.Process("player-a", toInventory, 2).Status);
        var restored = executor.GetPlayerState("player-a");
        Assert.Equal(42U, Assert.Single(restored.Inventory).ItemSeed);
        Assert.Equal(7UL, Assert.Single(restored.Stash).PurchasedAtTick);
        Assert.Contains(restored.Stash, item => item.ItemSeed == 99);
    }

    [Fact]
    public void ExplicitMoveSwapsInventoryAndEquipmentItemsAtomically()
    {
        var executor = new StoreSimulationExecutor(
            CreateCatalog(new StoreItem(0, 42, 10)),
            startingGold: 100,
            startingInventoryGrid: [-1],
            startingEquipment: [new EquippedStoreItem(3, 99)]);
        var server = new AuthoritativeCommandServer(executor);
        server.Process("player-a", OpenStore(1), 10);
        server.Process("player-a", Purchase(executor, 2, 0, new StoreItem(0, 42, 10)), 12);

        var swap = new Command {
            ClientSequence = 3,
            RequestedTick = 13,
            MoveItemRequested = new MoveItemRequested {
                Item = new PlayerItemReference { Location = PlayerItemLocation.Inventory, Slot = 0 },
                Destination = new PlayerItemReference { Location = PlayerItemLocation.Equipment, Slot = 3 },
            },
        };
        Assert.Equal(CommandStatus.Accepted, server.Process("player-a", swap, 13).Status);
        Assert.Equal(99U, Assert.Single(executor.GetPlayerState("player-a").Inventory).ItemSeed);
        Assert.Equal(42U, Assert.Single(executor.GetPlayerState("player-a").Equipment).ItemSeed);
        Assert.Equal(new[] { 0 }, executor.GetPlayerState("player-a").InventoryGrid);
    }

    [Fact]
    public void SortInventoryUsesNativeSizeOrderAndPlacementOrder()
    {
        var grid = Enumerable.Repeat(-1, 40).ToArray();
        grid[30] = 0;
        grid[0] = 1;
        grid[10] = 1;
        grid[2] = 2;
        grid[3] = 2;
        var inventory = new[] {
            new OwnedStoreItem(
                0,
                0,
                11,
                0,
                0,
                AuthoritativeItemState.Empty with {
                    StableItemId = 801,
                    ItemType = 1,
                    ItemIndex = 1,
                    InventoryWidth = 1,
                    InventoryHeight = 1,
                }),
            new OwnedStoreItem(
                0,
                1,
                22,
                0,
                0,
                AuthoritativeItemState.Empty with {
                    StableItemId = 802,
                    ItemType = 1,
                    ItemIndex = 2,
                    InventoryWidth = 1,
                    InventoryHeight = 2,
                }),
            new OwnedStoreItem(
                0,
                2,
                33,
                0,
                0,
                AuthoritativeItemState.Empty with {
                    StableItemId = 803,
                    ItemType = 1,
                    ItemIndex = 3,
                    InventoryWidth = 2,
                    InventoryHeight = 1,
                }),
        };
        var executor = new StoreSimulationExecutor(
            CreateCatalog(),
            startingGold: 0,
            startingInventoryGrid: grid,
            startingInventory: inventory);
        var server = new AuthoritativeCommandServer(executor);

        var result = server.Process("player-a", new Command {
            ClientSequence = 1,
            RequestedTick = 0,
            SortInventoryRequested = new SortInventoryRequested(),
        }, 0);

        Assert.Equal(CommandStatus.Accepted, result.Status);
        var state = executor.GetPlayerState("player-a");
        Assert.Equal(new uint[] { 22, 33, 11 }, state.Inventory.Select(item => item.ItemSeed));
        Assert.Equal(0, state.InventoryGrid[9]);
        Assert.Equal(0, state.InventoryGrid[19]);
        Assert.Equal(1, state.InventoryGrid[30]);
        Assert.Equal(1, state.InventoryGrid[31]);
        Assert.Equal(2, state.InventoryGrid[32]);
    }

    [Fact]
    public void SortInventoryRejectsAHeldCursorWithoutMutatingInventory()
    {
        var grid = Enumerable.Repeat(-1, 40).ToArray();
        grid[0] = 0;
        var item = new OwnedStoreItem(
            0,
            0,
            11,
            0,
            0,
            AuthoritativeItemState.Empty with {
                StableItemId = 804,
                ItemType = 1,
                ItemIndex = 1,
                InventoryWidth = 1,
                InventoryHeight = 1,
            });
        var executor = new StoreSimulationExecutor(
            CreateCatalog(),
            startingGold: 0,
            startingInventoryGrid: grid,
            startingInventory: [item],
            startingHeldItem: item with { ItemSeed = 99 });
        var server = new AuthoritativeCommandServer(executor);

        var result = server.Process("player-a", new Command {
            ClientSequence = 1,
            RequestedTick = 0,
            SortInventoryRequested = new SortInventoryRequested(),
        }, 0);

        Assert.Equal(CommandStatus.Rejected, result.Status);
        Assert.Equal(CommandRejectReason.NotAllowed, result.RejectReason);
        var state = executor.GetPlayerState("player-a");
        Assert.Same(item, Assert.Single(state.Inventory));
        Assert.Equal(0, state.InventoryGrid[0]);
        Assert.Equal(99U, state.HeldItem!.ItemSeed);
    }

    [Fact]
    public void StashGoldCommandsUseTheAuthoritativeSessionBoundary()
    {
        var executor = new StoreSimulationExecutor(
            CreateCatalog(),
            startingGold: 100,
            startingStashGold: 25);
        var server = new AuthoritativeCommandServer(executor);

        var closedDeposit = server.Process("player-a", new Command {
            ClientSequence = 1,
            RequestedTick = 1,
            DepositStashGoldRequested = new DepositStashGoldRequested { Amount = 10 },
        }, 1);
        Assert.Equal(CommandStatus.Rejected, closedDeposit.Status);
        Assert.Equal(CommandRejectReason.NotAllowed, closedDeposit.RejectReason);

        Assert.Equal(CommandStatus.Accepted, server.Process("player-a", new Command {
            ClientSequence = 2,
            RequestedTick = 2,
            OpenStashRequested = new OpenStashRequested(),
        }, 2).Status);
        Assert.Equal(CommandStatus.Accepted, server.Process("player-a", new Command {
            ClientSequence = 3,
            RequestedTick = 3,
            DepositStashGoldRequested = new DepositStashGoldRequested { Amount = 40 },
        }, 3).Status);
        Assert.Equal(CommandStatus.Accepted, server.Process("player-a", new Command {
            ClientSequence = 4,
            RequestedTick = 4,
            WithdrawStashGoldRequested = new WithdrawStashGoldRequested { Amount = 15 },
        }, 4).Status);

        var state = executor.GetPlayerState("player-a");
        Assert.Equal(75U, state.Gold);
        Assert.Equal(50U, state.StashGold);
        Assert.True(state.StashOpen);
    }

    [Fact]
    public void SplitGoldProjectsAServerOwnedHeldStackAndPreservesInventoryTotal()
    {
        var goldState = AuthoritativeItemState.Empty with {
            ItemType = 11,
            ItemIndex = 0,
            Value = 100,
            IdentifiedValue = 100,
            StatFlag = true,
            InventoryWidth = 1,
            InventoryHeight = 1,
        };
        var inventoryGrid = Enumerable.Repeat(-1, 40).ToArray();
        inventoryGrid[0] = 0;
        var executor = new StoreSimulationExecutor(
            CreateCatalog(),
            startingGold: 100,
            startingInventoryGrid: inventoryGrid,
            startingInventory: [new OwnedStoreItem(0, 0, 42, 100, 0, goldState)]);
        var server = new AuthoritativeCommandServer(executor);

        var result = server.Process("player-a", new Command {
            ClientSequence = 1,
            RequestedTick = 0,
            SplitGoldRequested = new SplitGoldRequested {
                Item = new PlayerItemReference {
                    Location = PlayerItemLocation.Inventory,
                    Slot = 0,
                },
                Amount = 40,
            },
        }, 0);

        var player = executor.GetPlayerState("player-a");
        Assert.Equal(CommandStatus.Accepted, result.Status);
        Assert.Equal(60U, player.Gold);
        Assert.Equal(60U, Assert.Single(player.Inventory).Price);
        Assert.NotNull(player.HeldItem);
        Assert.Equal(40U, player.HeldItem!.Price);
        Assert.Equal(100U, player.Gold + player.HeldItem!.Price);
        var snapshot = executor.CreateSnapshot("player-a", 1, 1);
        Assert.Equal(60U, Assert.Single(snapshot.Players).Gold);
        Assert.Equal(40U, Assert.Single(snapshot.Players).HeldItem.Price);
    }

    [Fact]
    public void SplitGoldRejectsASecondCursorStackWithoutMutatingTheSource()
    {
        var goldState = AuthoritativeItemState.Empty with {
            ItemType = 11,
            ItemIndex = 0,
            Value = 100,
            IdentifiedValue = 100,
            StatFlag = true,
        };
        var held = new OwnedStoreItem(0, 0, 43, 5, 0, goldState with { Value = 5, IdentifiedValue = 5 });
        var inventoryGrid = Enumerable.Repeat(-1, 40).ToArray();
        inventoryGrid[0] = 0;
        var executor = new StoreSimulationExecutor(
            CreateCatalog(),
            startingGold: 100,
            startingInventoryGrid: inventoryGrid,
            startingInventory: [new OwnedStoreItem(0, 0, 42, 100, 0, goldState)],
            startingHeldItem: held);
        var server = new AuthoritativeCommandServer(executor);

        var result = server.Process("player-a", new Command {
            ClientSequence = 1,
            RequestedTick = 0,
            SplitGoldRequested = new SplitGoldRequested {
                Item = new PlayerItemReference {
                    Location = PlayerItemLocation.Inventory,
                    Slot = 0,
                },
                Amount = 40,
            },
        }, 0);

        var player = executor.GetPlayerState("player-a");
        Assert.Equal(CommandStatus.Rejected, result.Status);
        Assert.Equal(CommandRejectReason.NotAllowed, result.RejectReason);
        Assert.Equal(100U, Assert.Single(player.Inventory).Price);
        Assert.NotNull(player.HeldItem);
        Assert.Equal(5U, player.HeldItem!.Price);
    }

    [Fact]
    public void AutoEquipCommandDispatchesAtomicEquipmentSwap()
    {
        var sourceState = AuthoritativeItemState.Empty with {
            StableItemId = 905,
            EquipLocation = 1,
            ItemClass = 1,
            StatFlag = true,
        };
        var displacedState = AuthoritativeItemState.Empty with {
            StableItemId = 906,
            EquipLocation = 1,
            ItemClass = 1,
            StatFlag = true,
        };
        var grid = Enumerable.Repeat(-1, 40).ToArray();
        grid[0] = 0;
        var executor = new StoreSimulationExecutor(
            CreateCatalog(),
            startingGold: 100,
            startingInventoryGrid: grid,
            startingInventory: [new OwnedStoreItem(0, 0, 42, 0, 0, sourceState)],
            startingEquipment: [new EquippedStoreItem(4, 43, displacedState)]);
        var server = new AuthoritativeCommandServer(executor);

        var result = server.Process("player-a", new Command {
            ClientSequence = 1,
            RequestedTick = 1,
            AutoEquipItemRequested = new AutoEquipItemRequested {
                Item = new PlayerItemReference {
                    Location = PlayerItemLocation.Inventory,
                    Slot = 0,
                    StableItemId = 905,
                },
            },
        }, 1);

        Assert.Equal(CommandStatus.Accepted, result.Status);
        var state = executor.GetPlayerState("player-a");
        Assert.Equal(42U, Assert.Single(state.Equipment).ItemSeed);
        Assert.Equal(43U, Assert.Single(state.Inventory).ItemSeed);
        Assert.Equal(0, state.InventoryGrid[30]);
    }

}
