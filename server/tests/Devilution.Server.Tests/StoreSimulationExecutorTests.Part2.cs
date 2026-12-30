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
    public void AutoEquipCommandDispatchesAnExplicitEquipmentSlot()
    {
        var sourceState = AuthoritativeItemState.Empty with {
            StableItemId = 913,
            EquipLocation = 5,
            StatFlag = true,
        };
        var displacedState = AuthoritativeItemState.Empty with {
            StableItemId = 914,
            EquipLocation = 5,
            StatFlag = true,
        };
        var grid = Enumerable.Repeat(-1, 40).ToArray();
        grid[0] = 0;
        var executor = new StoreSimulationExecutor(
            CreateCatalog(),
            startingGold: 100,
            startingInventoryGrid: grid,
            startingInventory: [new OwnedStoreItem(0, 0, 55, 0, 0, sourceState)],
            startingEquipment: [new EquippedStoreItem(2, 56, displacedState)]);
        var server = new AuthoritativeCommandServer(executor);

        var result = server.Process("player-a", new Command {
            ClientSequence = 1,
            RequestedTick = 1,
            AutoEquipItemRequested = new AutoEquipItemRequested {
                Item = new PlayerItemReference {
                    Location = PlayerItemLocation.Inventory,
                    Slot = 0,
                    StableItemId = 913,
                },
                EquipmentSlot = 2,
            },
        }, 1);

        Assert.Equal(CommandStatus.Accepted, result.Status);
        var state = executor.GetPlayerState("player-a");
        Assert.Equal(55U, Assert.Single(state.Equipment, item => item.Slot == 2).ItemSeed);
        Assert.Equal(56U, Assert.Single(state.Inventory).ItemSeed);
        Assert.Equal(0, state.InventoryGrid[30]);
    }

    [Fact]
    public void InventoryPlacementHonorsMultiCellItemFootprints()
    {
        var itemState = AuthoritativeItemState.Empty with {
            StableItemId = 700,
            ItemType = 1,
            InventoryWidth = 2,
            InventoryHeight = 2,
        };
        var executor = new StoreSimulationExecutor(
            CreateCatalog(new StoreItem(0, 42, 10, itemState)),
            startingGold: 100,
            startingInventoryGrid: Enumerable.Repeat(-1, 40).ToArray());
        var server = new AuthoritativeCommandServer(executor);
        server.Process("player-a", OpenStore(1), 10);
        server.Process("player-a", Purchase(executor, 2, 0), 12);

        var move = new Command {
            ClientSequence = 3,
            RequestedTick = 13,
            MoveInventoryItemRequested = new MoveInventoryItemRequested {
                InventoryIndex = 0,
                TargetCell = 8,
                Item = new PlayerItemReference {
                    Location = PlayerItemLocation.Inventory,
                    Slot = 0,
                    StableItemId = 700,
                },
            },
        };
        Assert.Equal(CommandStatus.Accepted, server.Process("player-a", move, 13).Status);
        var grid = executor.GetPlayerState("player-a").InventoryGrid;
        Assert.Equal(0, grid[8]);
        Assert.Equal(0, grid[9]);
        Assert.Equal(0, grid[18]);
        Assert.Equal(0, grid[19]);
    }

    [Fact]
    public void InventoryPlacementSupportsValidatedExternalFootprintsBeyondNativeOrdering()
    {
        var itemState = AuthoritativeItemState.Empty with {
            ItemType = 1,
            ItemIndex = 1,
            InventoryWidth = 1,
            InventoryHeight = 4,
        };
        var executor = new StoreSimulationExecutor(
            CreateCatalog(new StoreItem(0, 42, 10, itemState)),
            startingGold: 100,
            startingInventoryGrid: Enumerable.Repeat(-1, 40).ToArray());
        var server = new AuthoritativeCommandServer(executor);
        server.Process("player-a", OpenStore(1), 10);

        Assert.Equal(CommandStatus.Accepted, server.Process("player-a", Purchase(executor, 2, 0), 12).Status);
        var grid = executor.GetPlayerState("player-a").InventoryGrid;
        Assert.Equal(0, grid[0]);
        Assert.Equal(0, grid[10]);
        Assert.Equal(0, grid[20]);
        Assert.Equal(0, grid[30]);
        Assert.Single(executor.CreateSnapshot("player-a", 7, 12).Players[0].Inventory);
    }

    [Fact]
    public void MultiCellPlacementRejectsEdgeAndCollisionTargets()
    {
        var large = AuthoritativeItemState.Empty with { ItemType = 1, InventoryWidth = 2, InventoryHeight = 1 };
        var small = AuthoritativeItemState.Empty with { ItemType = 2 };
        var executor = new StoreSimulationExecutor(
            CreateCatalog(new StoreItem(0, 42, 10, large), new StoreItem(1, 43, 10, small)),
            startingGold: 100,
            startingInventoryGrid: Enumerable.Repeat(-1, 40).ToArray());
        var server = new AuthoritativeCommandServer(executor);
        server.Process("player-a", OpenStore(1), 10);
        Assert.Equal(CommandStatus.Accepted, server.Process("player-a", Purchase(executor, 2, 0), 12).Status);
        Assert.Equal(CommandStatus.Accepted, server.Process("player-a", Purchase(executor, 3, 1), 12).Status);
        Assert.Equal(CommandStatus.Accepted, server.Process("player-a", new Command {
            ClientSequence = 4,
            RequestedTick = 14,
            MoveInventoryItemRequested = new MoveInventoryItemRequested { InventoryIndex = 0, TargetCell = 8 },
        }, 14).Status);

        Assert.Equal(CommandStatus.Rejected, server.Process("player-a", new Command {
            ClientSequence = 5,
            RequestedTick = 15,
            MoveInventoryItemRequested = new MoveInventoryItemRequested { InventoryIndex = 0, TargetCell = 9 },
        }, 15).Status);
        Assert.Equal(CommandStatus.Rejected, server.Process("player-a", new Command {
            ClientSequence = 6,
            RequestedTick = 16,
            MoveInventoryItemRequested = new MoveInventoryItemRequested { InventoryIndex = 1, TargetCell = 9 },
        }, 16).Status);
    }

    [Fact]
    public void MultiCellInventoryItemsSwapOnlyWhenBothFootprintsFit()
    {
        var large = AuthoritativeItemState.Empty with { ItemType = 1, InventoryWidth = 2, InventoryHeight = 1 };
        var small = AuthoritativeItemState.Empty with { ItemType = 2 };
        var executor = new StoreSimulationExecutor(
            CreateCatalog(new StoreItem(0, 42, 10, large), new StoreItem(1, 43, 10, small)),
            startingGold: 100,
            startingInventoryGrid: Enumerable.Repeat(-1, 40).ToArray());
        var server = new AuthoritativeCommandServer(executor);
        server.Process("player-a", OpenStore(1), 10);
        server.Process("player-a", Purchase(executor, 2, 0), 12);
        server.Process("player-a", Purchase(executor, 3, 1), 12);
        Assert.Equal(CommandStatus.Accepted, server.Process("player-a", new Command {
            ClientSequence = 4,
            RequestedTick = 14,
            MoveInventoryItemRequested = new MoveInventoryItemRequested { InventoryIndex = 0, TargetCell = 8 },
        }, 14).Status);
        Assert.Equal(CommandStatus.Accepted, server.Process("player-a", new Command {
            ClientSequence = 5,
            RequestedTick = 15,
            MoveInventoryItemRequested = new MoveInventoryItemRequested { InventoryIndex = 1, TargetCell = 20 },
        }, 15).Status);

        var swap = new Command {
            ClientSequence = 6,
            RequestedTick = 16,
            MoveItemRequested = new MoveItemRequested {
                Item = new PlayerItemReference { Location = PlayerItemLocation.Inventory, Slot = 1 },
                Destination = new PlayerItemReference { Location = PlayerItemLocation.Inventory, Slot = 8 },
            },
        };
        Assert.Equal(CommandStatus.Accepted, server.Process("player-a", swap, 16).Status);
        var state = executor.GetPlayerState("player-a");
        Assert.Equal(0, state.InventoryGrid[8]);
        Assert.Equal(-1, state.InventoryGrid[9]);
        Assert.Equal(1, state.InventoryGrid[20]);
        Assert.Equal(1, state.InventoryGrid[21]);
    }

    [Fact]
    public void MovementIsValidatedAndIncludedInTheAuthoritativeSnapshot()
    {
        var executor = new StoreSimulationExecutor(
            CreateCatalog(),
            startingGold: 100,
            startingPositionX: 1,
            startingPositionY: 1,
            startingLife: 40,
            startingLifeMaximum: 60,
            startingCharacterLevel: 3);
        var server = new AuthoritativeCommandServer(executor);

        Assert.Equal(CommandStatus.Accepted, server.Process("player-a", new Command {
            ClientSequence = 1,
            RequestedTick = 5,
            MoveRequested = new MoveRequested { DirectionX = 1, DirectionY = -1 },
        }, 5).Status);
        var snapshot = executor.CreateSnapshot("player-a", 7, 5);
        var player = Assert.Single(snapshot.Players);
        Assert.Equal(2, player.PositionX);
        Assert.Equal(0, player.PositionY);
        Assert.Equal(60, player.LifeMaximum);
        Assert.Equal(3U, player.CharacterLevel);

        var invalidDirection = server.Process("player-a", new Command {
            ClientSequence = 2,
            RequestedTick = 6,
            MoveRequested = new MoveRequested(),
        }, 6);
        Assert.Equal(CommandRejectReason.Malformed, invalidDirection.RejectReason);
        var outOfBounds = server.Process("player-a", new Command {
            ClientSequence = 3,
            RequestedTick = 7,
            MoveRequested = new MoveRequested { DirectionX = -1, DirectionY = -1 },
        }, 7);
        Assert.Equal(CommandRejectReason.InvalidTarget, outOfBounds.RejectReason);
    }

    [Fact]
    public void TargetedMovementUsesTheAuthoritativeDeterministicFirstStep()
    {
        var executor = new StoreSimulationExecutor(
            CreateCatalog(),
            startingGold: 100,
            startingPositionX: 1,
            startingPositionY: 1,
            startingLife: 40,
            startingLifeMaximum: 60,
            startingCharacterLevel: 3);
        var result = new AuthoritativeCommandServer(executor).Process("player-a", new Command {
            ClientSequence = 1,
            RequestedTick = 5,
            MoveRequested = new MoveRequested {
                TargetCell = true,
                TargetX = 4,
                TargetY = 1,
            },
        }, 5);

        Assert.Equal(CommandStatus.Accepted, result.Status);
        var player = Assert.Single(executor.CreateSnapshot("player-a", 7, 5).Players);
        Assert.Equal((2, 1), (player.PositionX, player.PositionY));
    }

    [Fact]
    public void TargetedMovementRejectsAnOutOfBoundsCell()
    {
        var executor = new StoreSimulationExecutor(
            CreateCatalog(),
            startingGold: 0,
            startingPositionX: 1,
            startingPositionY: 1);
        var result = new AuthoritativeCommandServer(executor).Process("player-a", new Command {
            ClientSequence = 1,
            RequestedTick = 5,
            MoveRequested = new MoveRequested {
                TargetCell = true,
                TargetX = -1,
                TargetY = 1,
            },
        }, 5);

        Assert.Equal(CommandRejectReason.InvalidTarget, result.RejectReason);
    }

    [Fact]
    public void HealingCastConsumesManaAndCannotExceedLifeMaximum()
    {
        var executor = new StoreSimulationExecutor(
            CreateCatalog(),
            startingGold: 100,
            startingLife: 10,
            startingLifeMaximum: 25,
            startingMana: 10,
            startingManaMaximum: 10,
            startingMemorizedSpells: [new MemorizedSpellState(1, 1)]);
        var server = new AuthoritativeCommandServer(executor);
        var result = server.Process("player-a", new Command {
            ClientSequence = 1,
            RequestedTick = 1,
            CastRequested = new CastRequested {
                SpellId = 1,
                Source = CastSourceKind.MemorizedSpell,
            },
        }, 1);

        Assert.Equal(CommandStatus.Accepted, result.Status);
        var state = executor.GetPlayerState("player-a");
        Assert.Equal(25, state.Life);
        Assert.Equal(5, state.Mana);

        var full = server.Process("player-a", new Command {
            ClientSequence = 2,
            RequestedTick = 2,
            CastRequested = new CastRequested {
                SpellId = 1,
                Source = CastSourceKind.MemorizedSpell,
            },
        }, 2);
        Assert.Equal(CommandRejectReason.NotAllowed, full.RejectReason);
    }

    [Fact]
    public void ProtocolCastSourcesConsumeTheExactChargedOrConsumableItem()
    {
        var staff = AuthoritativeItemState.Empty with {
            MiscId = 23,
            SpellId = 1,
            Charges = 2,
            MaxCharges = 2,
        };
        var scroll = AuthoritativeItemState.Empty with { MiscId = 21, SpellId = 1 };
        var executor = new StoreSimulationExecutor(
            CreateCatalog(),
            startingGold: 100,
            startingLife: 10,
            startingLifeMaximum: 40,
            startingMana: 0,
            startingManaMaximum: 10,
            startingEquipment: [new EquippedStoreItem(4, 71, staff)],
            startingBelt: [new BeltStoreItem(2, 72, scroll)]);
        var server = new AuthoritativeCommandServer(executor);

        var charged = server.Process("charged-player", new Command {
            ClientSequence = 1,
            RequestedTick = 1,
            CastRequested = new CastRequested {
                SpellId = 1,
                Source = CastSourceKind.ChargedItem,
                SourceItem = new PlayerItemReference {
                    Location = PlayerItemLocation.Equipment,
                    Slot = 4,
                },
            },
        }, 1);
        var consumable = server.Process("scroll-player", new Command {
            ClientSequence = 1,
            RequestedTick = 1,
            CastRequested = new CastRequested {
                SpellId = 1,
                Source = CastSourceKind.ConsumableItem,
                SourceItem = new PlayerItemReference {
                    Location = PlayerItemLocation.Belt,
                    Slot = 2,
                },
            },
        }, 1);

        Assert.Equal(CommandStatus.Accepted, charged.Status);
        Assert.Equal(1, Assert.Single(
            executor.GetPlayerState("charged-player").Equipment).State.Charges);
        Assert.Equal(CommandStatus.Accepted, consumable.Status);
        Assert.Empty(executor.GetPlayerState("scroll-player").Belt);
        Assert.Equal(0, executor.GetPlayerState("scroll-player").Mana);
    }

    [Fact]
    public void ProtocolCastSourceRejectsMalformedOrUnownedClaims()
    {
        var executor = new StoreSimulationExecutor(
            CreateCatalog(),
            startingGold: 100,
            startingLife: 10,
            startingLifeMaximum: 40,
            startingMana: 10,
            startingManaMaximum: 10);
        var server = new AuthoritativeCommandServer(executor);

        var itemOnAbility = server.Process("player-a", new Command {
            ClientSequence = 1,
            RequestedTick = 1,
            CastRequested = new CastRequested {
                SpellId = 1,
                Source = CastSourceKind.Ability,
                SourceItem = new PlayerItemReference {
                    Location = PlayerItemLocation.Equipment,
                    Slot = 4,
                },
            },
        }, 1);
        var unknownSource = server.Process("player-a", new Command {
            ClientSequence = 2,
            RequestedTick = 2,
            CastRequested = new CastRequested {
                SpellId = 1,
                Source = (CastSourceKind)99,
            },
        }, 2);
        var unowned = server.Process("player-a", new Command {
            ClientSequence = 3,
            RequestedTick = 3,
            CastRequested = new CastRequested {
                SpellId = 1,
                Source = CastSourceKind.MemorizedSpell,
            },
        }, 3);

        Assert.Equal(CommandRejectReason.Malformed, itemOnAbility.RejectReason);
        Assert.Equal(CommandRejectReason.Malformed, unknownSource.RejectReason);
        Assert.Equal(CommandRejectReason.NotAllowed, unowned.RejectReason);
        Assert.Equal(10, executor.GetPlayerState("player-a").Mana);
        Assert.Equal(10, executor.GetPlayerState("player-a").Life);
    }

    [Fact]
    public void DataDrivenDamageSpellUsesTargetRangeArmorAndEvents()
    {
        var executor = new StoreSimulationExecutor(
            CreateCatalog(),
            startingGold: 100,
            startingMana: 10,
            startingManaMaximum: 10,
            startingCombatTargets: [new AuthoritativeCombatTarget(9, 1, 0, 20, armorClass: 2)],
            startingSpells: new AuthoritativeSpellCatalog([
                new AuthoritativeSpellDefinition(7, 4, 0, 0, 0, 0) { DamageAmount = 12, Range = 1 },
            ]),
            startingMemorizedSpells: [new MemorizedSpellState(7, 1)]);
        var server = new AuthoritativeCommandServer(executor);

        var result = server.Process("player-a", new Command {
            ClientSequence = 1,
            RequestedTick = 1,
            CastRequested = new CastRequested {
                SpellId = 7,
                TargetEntityId = 9,
                Source = CastSourceKind.MemorizedSpell,
            },
        }, 1);

        Assert.Equal(CommandStatus.Accepted, result.Status);
        Assert.Equal(10, Assert.Single(executor.DrainEvents("player-a", 7, 1)!.Events).Damage.Amount);
        Assert.Equal(6, executor.GetPlayerState("player-a").Mana);
    }

    [Fact]
    public void ProjectileSpellResolvesOnAnAuthoritativeFutureTick()
    {
        var executor = new StoreSimulationExecutor(
            CreateCatalog(),
            startingGold: 100,
            startingMana: 10,
            startingManaMaximum: 10,
            startingCombatTargets: [new AuthoritativeCombatTarget(9, 2, 0, 20)],
            startingSpells: new AuthoritativeSpellCatalog([
                new AuthoritativeSpellDefinition(7, 4, 0, 0, 0, 0) {
                    DamageAmount = 12,
                    Range = 4,
                    ProjectileSpeed = 1,
                    ProjectileLifetime = 8,
                },
            ]),
            startingMemorizedSpells: [new MemorizedSpellState(7, 1)]);
        var server = new AuthoritativeCommandServer(executor);

        Assert.Equal(CommandStatus.Accepted, server.Process("player-a", new Command {
            ClientSequence = 1,
            RequestedTick = 1,
            CastRequested = new CastRequested {
                SpellId = 7,
                TargetEntityId = 9,
                Source = CastSourceKind.MemorizedSpell,
            },
        }, 1).Status);
        Assert.Equal(20, executor.CreateSnapshot("player-a", 1, 1).Monsters.Single().HitPoints);
        Assert.Single(executor.CreateSnapshot("player-a", 1, 1).Projectiles);

        executor.AdvanceTo(3);
        Assert.Equal(8, executor.CreateSnapshot("player-a", 1, 3).Monsters.Single().HitPoints);
        Assert.Empty(executor.CreateSnapshot("player-a", 1, 3).Projectiles);
        Assert.Equal(12, Assert.Single(executor.DrainEvents("player-a", 1, 3)!.Events).Damage.Amount);
    }

    [Fact]
    public void HorkSpawnExpiryPersistsTheMaterializedMonsterAcrossSaveRestore()
    {
        var world = new AuthoritativeWorld();
        world.AddLevel(new AuthoritativeLevel(1, 40, 40));
        var monsterTypes = new AuthoritativeMonsterTypeCatalog([
            new AuthoritativeMonsterTypeDefinition(
                117,
                117,
                "Hork Spawn",
                0,
                100,
                1,
                1,
                1,
                0,
                0,
                0,
                0,
                0,
                false,
                false,
                false) {
                NativeAi = "HorkDemon",
                AggroRange = 6,
            },
        ]);
        var spawnPlanner = new AuthoritativeMonsterSpawnPlanner(
            world,
            monsterTypes,
            new AuthoritativeLevelGenerationCatalog([
                new AuthoritativeLevelGenerationRule(0, 100, 100, 100, 0),
            ]));
        var horkSpawn = new AuthoritativeProjectile(
            0x80000000,
            9,
            1,
            117,
            1,
            1,
            1,
            5,
            1,
            0,
            AuthoritativeDamageType.Physical,
            0,
            1) {
            Behavior = AuthoritativeProjectileBehavior.HorkSpawn,
            Speed = 8,
            ImpactLifetime = 1,
        };
        var executor = new StoreSimulationExecutor(
            CreateCatalog(),
            startingGold: 0,
            startingLife: 100,
            startingLifeMaximum: 100,
            startingPositionX: 5,
            startingPositionY: 1,
            startingLevelId: 1,
            startingCombatTargets: [new AuthoritativeCombatTarget(
                9,
                1,
                1,
                120,
                levelId: 1,
                monsterId: 119)],
            startingWorld: world,
            startingProjectiles: [horkSpawn],
            startingMonsterSpawnPlanner: spawnPlanner);

        executor.AdvanceTo(1);
        var spawned = Assert.Single(
            executor.CreateSnapshot("player-a", 1, 1).Monsters,
            monster => monster.EntityId != 9);
        Assert.Equal(117U, spawned.MonsterId);
        Assert.Equal((1, 2), (spawned.PositionX, spawned.PositionY));
        Assert.Empty(executor.CreateSnapshot("player-a", 1, 1).Projectiles);

        var replacement = new StoreSimulationExecutor(CreateCatalog(), startingGold: 0);
        replacement.ImportPlayerSave("player-a", executor.ExportPlayerSave("player-a"));
        var restored = Assert.Single(
            replacement.CreateSnapshot("player-a", 1, 1).Monsters,
            monster => monster.EntityId != 9);
        Assert.Equal(spawned.EntityId, restored.EntityId);
        Assert.Equal(spawned.MonsterId, restored.MonsterId);
        Assert.Equal(spawned.HitPointsQ6, restored.HitPointsQ6);
        Assert.Equal((spawned.PositionX, spawned.PositionY), (restored.PositionX, restored.PositionY));
    }

    [Fact]
    public void ChargedBoltPublishesAndPersistsExactQ6MonsterDamage()
    {
        var target = new AuthoritativeCombatTarget(
            9,
            1,
            1,
            10,
            lightningResistance: 25,
            monsterLevel: 1);
        var executor = new StoreSimulationExecutor(
            CreateCatalog(),
            startingGold: 0,
            startingLife: 40,
            startingMana: 0,
            startingManaMaximum: 0,
            startingAttributes: PlayerAttributesState.Zero with {
                Magic = new PlayerAttributeState(35, 35),
            },
            startingCombatTargets: [target],
            startingSpells: new AuthoritativeSpellCatalog([
                new AuthoritativeSpellDefinition(30, 6, 0, 0, 0, 0) {
                    Range = 4,
                    DamageType = AuthoritativeDamageType.Lightning,
                    ProjectileSpeed = 8,
                    ProjectileLifetime = 256,
                    ProjectileCount = 1,
                    ProjectileBehavior = AuthoritativeProjectileBehavior.ChargedBolt,
                    RandomMagicDamageDivisor = 4,
                    ResistantDamageDivisor = 4,
                    ProjectileImpactLifetime = 8,
                },
            ]),
            startingAbilitySpellId: 30,
            startingRandomSeed: 0x12345678);
        var server = new AuthoritativeCommandServer(executor);

        Assert.Equal(CommandStatus.Accepted, server.Process("player-a", new Command {
            ClientSequence = 1,
            RequestedTick = 1,
            CastRequested = new CastRequested {
                SpellId = 30,
                TargetX = 4,
                TargetY = 0,
                Source = CastSourceKind.Ability,
            },
        }, 1).Status);
        executor.AdvanceTo(5);

        var damage = Assert.Single(executor.DrainEvents("player-a", 7, 5)!.Events).Damage;
        Assert.Equal(1, damage.Amount);
        Assert.Equal(112, damage.AmountQ6);
        var damaged = Assert.Single(executor.CreateSnapshot("player-a", 7, 5).Monsters);
        Assert.Equal(9, damaged.HitPoints);
        Assert.Equal(528, damaged.HitPointsQ6);

        var replacement = new StoreSimulationExecutor(
            CreateCatalog(),
            startingGold: 0,
            startingLife: 40);
        replacement.ImportPlayerSave("player-a", executor.ExportPlayerSave("player-a"));
        var restored = Assert.Single(replacement.CreateSnapshot("player-a", 7, 5).Monsters);
        Assert.Equal(528, restored.HitPointsQ6);
    }

    [Fact]
    public void FriendlyModeCommandPersistsExplicitHostileStateInSnapshots()
    {
        var executor = new StoreSimulationExecutor(
            CreateCatalog(),
            startingGold: 0,
            startingLife: 640,
            startingLifeMaximum: 640);
        var server = new AuthoritativeCommandServer(executor);

        var first = server.Process("player-a", new Command {
            ClientSequence = 1,
            RequestedTick = 1,
            SetFriendlyModeRequested = new SetFriendlyModeRequested {
                FriendlyMode = false,
            },
        }, 1);
        var duplicate = server.Process("player-a", new Command {
            ClientSequence = 1,
            RequestedTick = 1,
            SetFriendlyModeRequested = new SetFriendlyModeRequested {
                FriendlyMode = false,
            },
        }, 1);

        Assert.Equal(CommandStatus.Accepted, first.Status);
        Assert.Equal(CommandStatus.Duplicate, duplicate.Status);
        Assert.False(executor.GetPlayerState("player-a").FriendlyMode);
        Assert.True(Assert.Single(
            executor.CreateSnapshot("player-a", 7, 1).Players).HostileMode);
    }

    [Fact]
    public void DataDrivenObjectEffectUpdatesPlayerAndEmitsEvent()
    {
        var executor = new StoreSimulationExecutor(
            CreateCatalog(),
            startingGold: 100,
            startingLife: 10,
            startingLifeMaximum: 30,
            startingObjects: [new AuthoritativeWorldObject(20, 4, 0, 1, 0, effectKind: AuthoritativeObjectEffectKind.Heal, effectAmount: 12)]);
        var result = new AuthoritativeCommandServer(executor).Process("player-a", new Command {
            ClientSequence = 1,
            RequestedTick = 1,
            OperateObjectRequested = new OperateObjectRequested { ObjectEntityId = 20 },
        }, 1);

        Assert.Equal(CommandStatus.Accepted, result.Status);
        Assert.Equal(22, executor.GetPlayerState("player-a").Life);
        Assert.True(executor.CreateSnapshot("player-a", 1, 1).Objects.Single().Activated);
        var healing = Assert.Single(executor.DrainEvents("player-a", 1, 1)!.Events).Healing;
        Assert.Equal(12, healing.Amount);
        Assert.Equal(12, healing.AmountQ6);
    }

    [Fact]
    public void CathedralMapObjectInteractionConsumesServerOwnedMapAndCompletesQuest()
    {
        var items = new AuthoritativeItemCatalog([
            new AuthoritativeItemDefinition(
                43,
                0,
                0,
                0,
                0,
                0,
                0,
                0,
                0,
                1,
                1,
                false) {
                NativeItemIndex = 22,
                Name = "Cathedral Map",
                IdentifiedName = "Cathedral Map",
            },
            new AuthoritativeItemDefinition(
                24,
                0,
                0,
                0,
                0,
                0,
                0,
                0,
                0,
                1,
                1,
                false) {
                NativeItemIndex = 23,
                MiscId = 44,
                Name = "Ear",
                IdentifiedName = "Ear",
            },
        ]);
        var map = new OwnedStoreItem(
            0,
            0,
            99,
            0,
            0,
            AuthoritativeItemState.Empty with {
                StableItemId = 43,
                ItemIndex = 22,
                InventoryWidth = 1,
                InventoryHeight = 1,
            });
        var quest = new AuthoritativeQuestState(
            3017,
            17,
            1,
            active: true,
            logged: true,
            completionVariable1: 7,
            completionVariable2: 3,
            completionActivateQuestId: 3018);
        var followOnQuest = new AuthoritativeQuestState(3018, 17, 1, active: false);
        var executor = new StoreSimulationExecutor(
            CreateCatalog(),
            startingGold: 0,
            startingInventory: [map],
            startingItems: items,
            startingObjects: [new AuthoritativeWorldObject(
                40,
                6004,
                0,
                1,
                0,
                questId: 3017,
                effectKind: AuthoritativeObjectEffectKind.QuestItemCompletion,
                effectAmount: 43)],
            startingQuests: [quest, followOnQuest]);
        var server = new AuthoritativeCommandServer(executor);

        var result = server.Process("player-a", new Command {
            ClientSequence = 1,
            RequestedTick = 1,
            OperateObjectRequested = new OperateObjectRequested { ObjectEntityId = 40 },
        }, 1);

        Assert.Equal(CommandStatus.Accepted, result.Status);
        Assert.Empty(executor.GetPlayerState("player-a").Inventory);
        Assert.True(executor.CreateSnapshot("player-a", 7, 1).Objects.Single().Activated);
        var snapshotQuests = executor.CreateSnapshot("player-a", 7, 1).Quests;
        Assert.True(snapshotQuests.Single(quest => quest.QuestId == 3017).Completed);
    }

    [Fact]
    public void HiveObjectInteractionConsumesServerOwnedRuneBombAndCompletesQuest()
    {
        var items = new AuthoritativeItemCatalog([
            new AuthoritativeItemDefinition(
                2101,
                0,
                0,
                0,
                0,
                0,
                0,
                0,
                0,
                1,
                1,
                false) {
                NativeItemIndex = 39,
                Name = "Rune Bomb",
                IdentifiedName = "Rune Bomb",
            },
            new AuthoritativeItemDefinition(
                24,
                0,
                0,
                0,
                0,
                0,
                0,
                0,
                0,
                1,
                1,
                false) {
                NativeItemIndex = 23,
                MiscId = 44,
                Name = "Ear",
                IdentifiedName = "Ear",
            },
        ]);
        var bomb = new OwnedStoreItem(
            0,
            0,
            99,
            0,
            0,
            AuthoritativeItemState.Empty with {
                StableItemId = 2101,
                ItemIndex = 39,
                InventoryWidth = 1,
                InventoryHeight = 1,
            });
        var quest = new AuthoritativeQuestState(3018, 9, 1, active: false);
        var hiveObject = new AuthoritativeWorldObject(
            40,
            6005,
            0,
            79,
            61,
            questId: 3018,
            effectKind: AuthoritativeObjectEffectKind.QuestItemCompletion,
            effectAmount: 2101);
        var world = new AuthoritativeWorld();
        world.AddLevel(new AuthoritativeLevel(0, 100, 100));
        world.AddLevel(new AuthoritativeLevel(17, 100, 100));
        world.AddWarpTarget(new AuthoritativeWarpTarget(
            3,
            0,
            80,
            62,
            17,
            20,
            20,
            requiredQuestId: 3018,
            requiredQuestCompleted: true));
        var executor = new StoreSimulationExecutor(
            CreateCatalog(),
            startingGold: 0,
            startingPositionX: 79,
            startingPositionY: 62,
            startingWorld: world,
            startingInventory: [bomb],
            startingItems: items,
            startingObjects: [hiveObject],
            startingQuests: [quest]);
        var result = new AuthoritativeCommandServer(executor).Process("player-a", new Command {
            ClientSequence = 1,
            RequestedTick = 1,
            OperateObjectRequested = new OperateObjectRequested { ObjectEntityId = 40 },
        }, 1);

        Assert.Equal(CommandStatus.Accepted, result.Status);
        Assert.Empty(executor.GetPlayerState("player-a").Inventory);
        Assert.True(executor.CreateSnapshot("player-a", 1, 1).Objects.Single().Activated);
        Assert.True(executor.CreateSnapshot("player-a", 1, 1).Quests.Single().Completed);

        var warpResult = new AuthoritativeCommandServer(executor).Process("player-a", new Command {
            ClientSequence = 2,
            RequestedTick = 2,
            MoveRequested = new MoveRequested {
                DirectionX = 1,
                DirectionY = 0,
            },
        }, 2);

        Assert.Equal(CommandStatus.Accepted, warpResult.Status);
        var player = Assert.Single(executor.CreateSnapshot("player-a", 1, 2).Players);
        Assert.Equal((17U, 20, 20), (player.LevelId, player.PositionX, player.PositionY));
    }

    [Fact]
    public void TrapDisarmProtocolIntentClearsServerOwnedArmedObject()
    {
        var executor = new StoreSimulationExecutor(
            CreateCatalog(),
            startingGold: 0,
            startingLife: 640,
            startingLifeMaximum: 640,
            startingAbilitySpellId: 28,
            startingObjects: [new AuthoritativeWorldObject(
                20,
                4,
                0,
                1,
                0,
                trapArmed: true)],
            trapDisarmAbilitySpellId: 28);

        var result = new AuthoritativeCommandServer(executor).Process("player-a", new Command {
            ClientSequence = 1,
            RequestedTick = 1,
            DisarmTrapRequested = new DisarmTrapRequested { ObjectEntityId = 20 },
        }, 1);

        Assert.Equal(CommandStatus.Accepted, result.Status);
        Assert.False(executor.CreateSnapshot("player-a", 1, 1).Objects.Single().TrapArmed);
    }

    [Fact]
    public void NativeHealingEventPreservesLegacyAmountAndExplicitQ6Amount()
    {
        var executor = new StoreSimulationExecutor(
            CreateCatalog(),
            startingGold: 0,
            startingLife: 1000,
            startingMana: 3000,
            startingManaMaximum: 3000,
            startingLifeMaximum: 5000,
            startingCharacterLevel: 5,
            startingSpells: new AuthoritativeSpellCatalog([
                new AuthoritativeSpellDefinition(2, 5, 1, 0, 0, 0) {
                    Range = 1,
                    ProjectileBehavior = AuthoritativeProjectileBehavior.Healing,
                    ManaAdjustment = 3,
                    CharacterLevelManaCost = 2,
                    MinimumManaCost = 1,
                    ManaCostScale = 64,
                    RandomHealingRange = 10,
                    CharacterLevelRandomHealingRange = 4,
                    CharacterLevelHealing = 1,
                    SpellLevelRandomHealingRange = 6,
                    SpellLevelHealing = 1,
                    HealingScale = 64,
                },
            ]),
            startingMemorizedSpells: [new MemorizedSpellState(2, 3)],
            startingRandomSeed: 0x12345678);
        var result = new AuthoritativeCommandServer(executor).Process("player-a", new Command {
            ClientSequence = 1,
            RequestedTick = 1,
            CastRequested = new CastRequested {
                SpellId = 2,
                TargetX = 37,
                TargetY = -5,
                Source = CastSourceKind.MemorizedSpell,
            },
        }, 1);

        Assert.Equal(CommandStatus.Accepted, result.Status);
        Assert.Equal(3496, executor.GetPlayerState("player-a").Life);
        var healing = Assert.Single(executor.DrainEvents("player-a", 7, 1)!.Events).Healing;
        Assert.Equal(2496, healing.Amount);
        Assert.Equal(2496, healing.AmountQ6);
    }

    [Fact]
    public void DamageSpellMayResolveAnAuthoritativeTargetByCell()
    {
        var executor = new StoreSimulationExecutor(
            CreateCatalog(),
            startingGold: 100,
            startingMana: 10,
            startingManaMaximum: 10,
            startingCombatTargets: [new AuthoritativeCombatTarget(9, 1, 1, 20)],
            startingSpells: new AuthoritativeSpellCatalog([
                new AuthoritativeSpellDefinition(7, 4, 0, 0, 0, 0) { DamageAmount = 12, Range = 2 },
            ]),
            startingMemorizedSpells: [new MemorizedSpellState(7, 1)]);

        var result = new AuthoritativeCommandServer(executor).Process("player-a", new Command {
            ClientSequence = 1,
            RequestedTick = 1,
            CastRequested = new CastRequested {
                SpellId = 7,
                TargetX = 1,
                TargetY = 1,
                Source = CastSourceKind.MemorizedSpell,
            },
        }, 1);

        Assert.Equal(CommandStatus.Accepted, result.Status);
        Assert.Equal(12, Assert.Single(executor.DrainEvents("player-a", 7, 1)!.Events).Damage.Amount);
    }

    [Fact]
    public void AreaDamageUsesTypedResistanceAndStableTargetOrdering()
    {
        var executor = new StoreSimulationExecutor(
            CreateCatalog(),
            startingGold: 100,
            startingMana: 10,
            startingManaMaximum: 10,
            startingCombatTargets: [
                new AuthoritativeCombatTarget(9, 2, 0, 20, fireResistance: 50),
                new AuthoritativeCombatTarget(10, 2, 1, 20),
                new AuthoritativeCombatTarget(11, 4, 0, 20),
            ],
            startingSpells: new AuthoritativeSpellCatalog([
                new AuthoritativeSpellDefinition(7, 4, 0, 0, 0, 0) {
                    DamageAmount = 10,
                    Range = 4,
                    AreaRadius = 1,
                    DamageType = AuthoritativeDamageType.Fire,
                },
            ]),
            startingMemorizedSpells: [new MemorizedSpellState(7, 1)]);
        var server = new AuthoritativeCommandServer(executor);

        var result = server.Process("player-a", new Command {
            ClientSequence = 1,
            RequestedTick = 1,
            CastRequested = new CastRequested {
                SpellId = 7,
                TargetX = 2,
                TargetY = 0,
                Source = CastSourceKind.MemorizedSpell,
            },
        }, 1);

        Assert.Equal(CommandStatus.Accepted, result.Status);
        var snapshot = executor.CreateSnapshot("player-a", 1, 1);
        Assert.Equal(15, snapshot.Monsters.Single(monster => monster.EntityId == 9).HitPoints);
        Assert.Equal(10, snapshot.Monsters.Single(monster => monster.EntityId == 10).HitPoints);
        Assert.Equal(20, snapshot.Monsters.Single(monster => monster.EntityId == 11).HitPoints);
        var events = executor.DrainEvents("player-a", 7, 1)!.Events;
        Assert.Equal([9U, 10U], events.Select(@event => @event.Damage.TargetEntityId));
        Assert.Equal([5, 10], events.Select(@event => @event.Damage.Amount));
    }

    [Fact]
    public void PickupTransfersAnAuthoritativeWorldItemIntoTheInventory()
    {
        var itemState = AuthoritativeItemState.Empty with {
            ItemType = 1,
            Value = 75,
            InventoryWidth = 1,
            InventoryHeight = 1,
        };
        var executor = new StoreSimulationExecutor(
            CreateCatalog(),
            startingGold: 100,
            startingInventoryGrid: Enumerable.Repeat(-1, 40).ToArray(),
            startingWorldItems: [new AuthoritativeWorldItem(20, 0, 1, 0, 42, 75, itemState)]);
        executor.InitializeParticipant("player-a", new Devilution.Server.Host.AuthoritativeParticipantSelection(null) { EntityId = 7 });
        var server = new AuthoritativeCommandServer(executor);

        var result = server.Process("player-a", new Command {
            ClientSequence = 1,
            RequestedTick = 1,
            PickupWorldItemRequested = new PickupWorldItemRequested { ItemEntityId = 20 },
        }, 1);

        Assert.Equal(CommandStatus.Accepted, result.Status);
        var player = executor.GetPlayerState("player-a");
        var item = Assert.Single(player.Inventory);
        Assert.Equal(42U, item.ItemSeed);
        Assert.Equal(0, player.InventoryGrid[30]); // Native FindSlotForItem starts at the bottom row.
        var snapshot = executor.CreateSnapshot("player-a", 7, 1);
        Assert.Empty(snapshot.WorldItems);
        var events = executor.DrainEvents("player-a", snapshot.Players[0].EntityId, 1);
        Assert.NotNull(events);
        var cue = Assert.Single(events.AudioEvents);
        Assert.Equal("sfx/GrabItem", cue.SoundId);
        Assert.Equal(7U, cue.RecipientEntityId);
    }

    [Fact]
    public void PickupPlacesAnInventoryOverflowItemOnTheAuthoritativeCursor()
    {
        var fillerState = AuthoritativeItemState.Empty with {
            ItemType = 1,
            InventoryWidth = 1,
            InventoryHeight = 1,
        };
        var inventory = Enumerable.Range(0, 40)
            .Select(index => new OwnedStoreItem(
                0,
                0,
                checked(100U + (uint)index),
                0,
                0,
                fillerState))
            .ToArray();
        var itemState = fillerState with { StableItemId = 900 };
        var executor = new StoreSimulationExecutor(
            CreateCatalog(),
            startingGold: 0,
            startingInventoryGrid: Enumerable.Range(0, 40).ToArray(),
            startingInventory: inventory,
            startingWorldItems: [new AuthoritativeWorldItem(20, 0, 1, 0, 42, 75, itemState)]);

        var result = new AuthoritativeCommandServer(executor).Process("player-a", new Command {
            ClientSequence = 1,
            RequestedTick = 1,
            PickupWorldItemRequested = new PickupWorldItemRequested { ItemEntityId = 20 },
        }, 1);

        Assert.Equal(CommandStatus.Accepted, result.Status);
        var player = executor.GetPlayerState("player-a");
        Assert.Equal(40, player.Inventory.Count);
        Assert.NotNull(player.HeldItem);
        Assert.Equal(42U, player.HeldItem!.ItemSeed);
        Assert.Empty(executor.CreateSnapshot("player-a", 7, 1).WorldItems);
    }

    [Fact]
    public void PickupReplacesAnAuthoritativeCursorItemByDroppingItAtThePlayerTile()
    {
        var fillerState = AuthoritativeItemState.Empty with {
            ItemType = 1,
            InventoryWidth = 1,
            InventoryHeight = 1,
        };
        var inventory = Enumerable.Range(0, 40)
            .Select(index => new OwnedStoreItem(
                0,
                0,
                checked(100U + (uint)index),
                0,
                0,
                fillerState))
            .ToArray();
        var held = new OwnedStoreItem(
            0,
            0,
            77,
            65,
            0,
            fillerState);
        var itemState = fillerState with {
            StableItemId = 901,
        };
        var executor = new StoreSimulationExecutor(
            CreateCatalog(),
            startingGold: 0,
            startingInventoryGrid: Enumerable.Range(0, 40).ToArray(),
            startingInventory: inventory,
            startingHeldItem: held,
            startingWorldItems: [new AuthoritativeWorldItem(20, 0, 1, 0, 42, 75, itemState)]);

        var result = new AuthoritativeCommandServer(executor).Process("player-a", new Command {
            ClientSequence = 1,
            RequestedTick = 1,
            PickupWorldItemRequested = new PickupWorldItemRequested { ItemEntityId = 20 },
        }, 1);

        Assert.Equal(CommandStatus.Accepted, result.Status);
        var snapshot = executor.CreateSnapshot("player-a", 7, 1);
        var projectedPlayer = Assert.Single(snapshot.Players);
        Assert.NotNull(projectedPlayer.HeldItem);
        Assert.Equal(42U, projectedPlayer.HeldItem!.ItemSeed);
        var dropped = Assert.Single(snapshot.WorldItems);
        Assert.Equal(77U, dropped.ItemSeed);
        Assert.Equal((0, 0), (dropped.PositionX, dropped.PositionY));
    }

    [Fact]
    public void PickupAppliesServerOwnedMagicRockQuestTransition()
    {
        var items = new AuthoritativeItemCatalog([
            new AuthoritativeItemDefinition(
                2135,
                0,
                0,
                0,
                0,
                0,
                0,
                0,
                0,
                1,
                1,
                false) {
                NativeItemIndex = 9,
                Name = "Magic Rock",
                IdentifiedName = "Magic Rock",
                NativeCursorGraphic = 64,
            },
            new AuthoritativeItemDefinition(
                2138,
                0,
                0,
                0,
                0,
                0,
                0,
                0,
                0,
                1,
                1,
                false) {
                NativeItemIndex = 18,
                Name = "Anvil of Fury",
                IdentifiedName = "Anvil of Fury",
                NativeCursorGraphic = 64,
            },
            new AuthoritativeItemDefinition(
                24,
                0,
                0,
                0,
                0,
                0,
                0,
                0,
                0,
                1,
                1,
                false) {
                NativeItemIndex = 23,
                MiscId = 44,
                Name = "Ear",
                IdentifiedName = "Ear",
                NativeCursorGraphic = 64,
            },
        ]);
        var itemQuestEffects = new AuthoritativeItemQuestEffectCatalog([
            new AuthoritativeItemQuestEffectDefinition(
                2135,
                3001,
                AuthoritativeItemQuestEffectKind.ActivateQuest,
                1),
            new AuthoritativeItemQuestEffectDefinition(
                2138,
                3011,
                AuthoritativeItemQuestEffectKind.ActivateQuest,
                1),
        ]);
        var quest = new AuthoritativeQuestState(3001, 1, 3, active: false);
        var anvilQuest = new AuthoritativeQuestState(3011, 10, 1, active: false);
        var itemState = AuthoritativeItemState.Empty with {
            StableItemId = 2135,
            ItemIndex = 9,
            InventoryWidth = 1,
            InventoryHeight = 1,
        };
        var executor = new StoreSimulationExecutor(
            CreateCatalog(),
            startingGold: 0,
            startingInventoryGrid: Enumerable.Repeat(-1, 40).ToArray(),
            startingItems: items,
            startingItemQuestEffects: itemQuestEffects,
            startingQuests: [quest, anvilQuest],
            startingWorldItems: [
                new AuthoritativeWorldItem(20, 0, 1, 0, 99, 0, itemState),
                new AuthoritativeWorldItem(
                    21,
                    0,
                    1,
                    1,
                    100,
                    0,
                    itemState with {
                        StableItemId = 2138,
                        ItemIndex = 18,
                    }),
            ]);
        var result = new AuthoritativeCommandServer(executor).Process("player-a", new Command {
            ClientSequence = 1,
            RequestedTick = 1,
            PickupWorldItemRequested = new PickupWorldItemRequested { ItemEntityId = 20 },
        }, 1);

        Assert.Equal(CommandStatus.Accepted, result.Status);
        var player = executor.GetPlayerState("player-a");
        var firstItem = Assert.Single(player.Inventory);
        Assert.Equal(2135U, firstItem.State.StableItemId);
        var snapshotQuest = Assert.Single(
            executor.CreateSnapshot("player-a", 7, 1).Quests,
            questSnapshot => questSnapshot.QuestId == 3001);
        Assert.False(snapshotQuest.Initial);
        Assert.True(snapshotQuest.Logged);
        Assert.Equal(1, snapshotQuest.Variable1);

        var anvilResult = new AuthoritativeCommandServer(executor).Process("player-a", new Command {
            ClientSequence = 2,
            RequestedTick = 2,
            PickupWorldItemRequested = new PickupWorldItemRequested { ItemEntityId = 21 },
        }, 2);

        Assert.Equal(CommandStatus.Accepted, anvilResult.Status);
        var updatedPlayer = executor.GetPlayerState("player-a");
        Assert.Collection(
            updatedPlayer.Inventory,
            first => Assert.Equal(2135U, first.State.StableItemId),
            second => Assert.Equal(2138U, second.State.StableItemId));
        var anvilSnapshot = Assert.Single(
            executor.CreateSnapshot("player-a", 7, 1).Quests,
            questSnapshot => questSnapshot.QuestId == 3011);
        Assert.False(anvilSnapshot.Initial);
        Assert.True(anvilSnapshot.Logged);
        Assert.Equal(1, anvilSnapshot.Variable1);
    }

    [Fact]
    public void PickupCompletesActiveOpticAmuletQuestTransition()
    {
        var items = new AuthoritativeItemCatalog([
            new AuthoritativeItemDefinition(
                114,
                0,
                0,
                0,
                0,
                0,
                0,
                0,
                0,
                1,
                1,
                false) {
                NativeItemIndex = 12,
                Name = "Optic Amulet",
                IdentifiedName = "Optic Amulet",
                NativeCursorGraphic = 64,
            },
            new AuthoritativeItemDefinition(
                24,
                0,
                0,
                0,
                0,
                0,
                0,
                0,
                0,
                1,
                1,
                false) {
                NativeItemIndex = 23,
                MiscId = 44,
                Name = "Ear",
                IdentifiedName = "Ear",
                NativeCursorGraphic = 64,
            },
        ]);
        var itemQuestEffects = new AuthoritativeItemQuestEffectCatalog([
            new AuthoritativeItemQuestEffectDefinition(
                114,
                3009,
                AuthoritativeItemQuestEffectKind.CompleteQuest,
                0),
        ]);
        var quest = new AuthoritativeQuestState(3009, 8, 1, active: true);
        var itemState = AuthoritativeItemState.Empty with {
            StableItemId = 114,
            ItemIndex = 12,
            InventoryWidth = 1,
            InventoryHeight = 1,
        };
        var executor = new StoreSimulationExecutor(
            CreateCatalog(),
            startingGold: 0,
            startingInventoryGrid: Enumerable.Repeat(-1, 40).ToArray(),
            startingItems: items,
            startingItemQuestEffects: itemQuestEffects,
            startingQuests: [quest],
            startingWorldItems: [new AuthoritativeWorldItem(20, 0, 1, 0, 99, 0, itemState)]);
        var result = new AuthoritativeCommandServer(executor).Process("player-a", new Command {
            ClientSequence = 1,
            RequestedTick = 1,
            PickupWorldItemRequested = new PickupWorldItemRequested { ItemEntityId = 20 },
        }, 1);

        Assert.Equal(CommandStatus.Accepted, result.Status);
        var player = executor.GetPlayerState("player-a");
        var item = Assert.Single(player.Inventory);
        Assert.Equal(114U, item.State.StableItemId);
        var snapshotQuest = Assert.Single(
            executor.CreateSnapshot("player-a", 7, 1).Quests,
            questSnapshot => questSnapshot.QuestId == 3009);
        Assert.True(snapshotQuest.Completed);
        Assert.False(snapshotQuest.Initial);
        Assert.True(snapshotQuest.Logged);
    }

    [Fact]
    public void PickupAppliesConditionalBlackMushroomQuestTransition()
    {
        var items = new AuthoritativeItemCatalog([
            new AuthoritativeItemDefinition(
                2139,
                0,
                0,
                0,
                0,
                0,
                0,
                0,
                0,
                1,
                1,
                false) {
                NativeItemIndex = 19,
                Name = "Black Mushroom",
                IdentifiedName = "Black Mushroom",
                NativeCursorGraphic = 64,
            },
            new AuthoritativeItemDefinition(
                24,
                0,
                0,
                0,
                0,
                0,
                0,
                0,
                0,
                1,
                1,
                false) {
                NativeItemIndex = 23,
                MiscId = 44,
                Name = "Ear",
                IdentifiedName = "Ear",
                NativeCursorGraphic = 64,
            },
        ]);
        var itemQuestEffects = new AuthoritativeItemQuestEffectCatalog([
            new AuthoritativeItemQuestEffectDefinition(
                2139,
                3002,
                AuthoritativeItemQuestEffectKind.SetVariable1,
                4,
                RequiredVariable1: 3),
        ]);
        var quest = new AuthoritativeQuestState(
            3002,
            9,
            1,
            active: true,
            variable1: 3);
        var itemState = AuthoritativeItemState.Empty with {
            StableItemId = 2139,
            ItemIndex = 19,
            InventoryWidth = 1,
            InventoryHeight = 1,
        };
        var executor = new StoreSimulationExecutor(
            CreateCatalog(),
            startingGold: 0,
            startingInventoryGrid: Enumerable.Repeat(-1, 40).ToArray(),
            startingItems: items,
            startingItemQuestEffects: itemQuestEffects,
            startingQuests: [quest],
            startingWorldItems: [new AuthoritativeWorldItem(20, 0, 1, 0, 99, 0, itemState)]);
        var result = new AuthoritativeCommandServer(executor).Process("player-a", new Command {
            ClientSequence = 1,
            RequestedTick = 1,
            PickupWorldItemRequested = new PickupWorldItemRequested { ItemEntityId = 20 },
        }, 1);

        Assert.Equal(CommandStatus.Accepted, result.Status);
        var snapshotQuest = Assert.Single(
            executor.CreateSnapshot("player-a", 7, 1).Quests,
            questSnapshot => questSnapshot.QuestId == 3002);
        Assert.Equal(4, snapshotQuest.Variable1);
    }

    [Fact]
    public void DropHeldItemCommandReturnsServerOwnedCursorStateToWorld()
    {
        var heldItem = new OwnedStoreItem(
            0,
            0,
            42,
            65,
            1,
            AuthoritativeItemState.Empty with {
                ItemType = 11,
                ItemIndex = 0,
                Value = 65,
                IdentifiedValue = 65,
                StatFlag = true,
            });
        var executor = new StoreSimulationExecutor(
            CreateCatalog(),
            startingGold: 0,
            startingInventoryGrid: Enumerable.Repeat(-1, 40).ToArray(),
            startingHeldItem: heldItem);
        var server = new AuthoritativeCommandServer(executor);

        var result = server.Process("player-a", new Command {
            ClientSequence = 1,
            RequestedTick = 1,
            DropHeldItemRequested = new DropHeldItemRequested {
                TargetX = 1,
                TargetY = 0,
            },
        }, 1);

        Assert.Equal(CommandStatus.Accepted, result.Status);
        var snapshot = executor.CreateSnapshot("player-a", 7, 1);
        Assert.Null(Assert.Single(snapshot.Players).HeldItem);
        var dropped = Assert.Single(snapshot.WorldItems);
        Assert.Equal(42U, dropped.ItemSeed);
        Assert.Equal(65U, dropped.Price);
        Assert.Equal((1, 0), (dropped.PositionX, dropped.PositionY));
    }

}
