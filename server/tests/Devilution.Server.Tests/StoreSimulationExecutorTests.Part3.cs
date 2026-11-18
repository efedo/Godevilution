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
    public void DropItemCommandMovesAStableInventoryItemToTheAuthoritativeWorld()
    {
        var item = new OwnedStoreItem(
            0,
            0,
            42,
            65,
            1,
            AuthoritativeItemState.Empty with {
                ItemType = 1,
                ItemIndex = 1,
                Value = 65,
                IdentifiedValue = 65,
                StableItemId = 7001,
            });
        var executor = new StoreSimulationExecutor(
            CreateCatalog(),
            startingGold: 0,
            startingPositionX: 0,
            startingPositionY: 0,
            startingInventory: [item],
            startingInventoryGrid: [0, ..Enumerable.Repeat(-1, 39)]);
        var server = new AuthoritativeCommandServer(executor);

        var result = server.Process("player-a", new Command {
            ClientSequence = 1,
            RequestedTick = 1,
            DropItemRequested = new DropItemRequested {
                Item = new PlayerItemReference {
                    Location = PlayerItemLocation.Inventory,
                    Slot = 0,
                    StableItemId = 7001,
                },
                TargetX = 1,
                TargetY = 0,
            },
        }, 1);

        Assert.Equal(CommandStatus.Accepted, result.Status);
        var snapshot = executor.CreateSnapshot("player-a", 7, 1);
        Assert.Empty(Assert.Single(snapshot.Players).Inventory);
        var dropped = Assert.Single(snapshot.WorldItems);
        Assert.Equal(7001U, dropped.State.StableItemId);
        Assert.Equal((1, 0), (dropped.PositionX, dropped.PositionY));
    }

    [Fact]
    public void ObjectInteractionAndQuestProgressAreAuthoritative()
    {
        var executor = new StoreSimulationExecutor(
            CreateCatalog(),
            startingGold: 0,
            startingPositionX: 1,
            startingPositionY: 1,
            startingObjects: [new AuthoritativeWorldObject(20, 4, 0, 2, 1, questId: 30)],
            startingQuests: [new AuthoritativeQuestState(30, 0, 2)]);
        var server = new AuthoritativeCommandServer(executor);

        Assert.Equal(CommandStatus.Accepted, server.Process("player-a", new Command {
            ClientSequence = 1,
            RequestedTick = 1,
            OperateObjectRequested = new OperateObjectRequested { ObjectEntityId = 20 },
        }, 1).Status);
        var objectActivatedSnapshot = executor.CreateSnapshot("player-a", 7, 1);
        Assert.Equal(1U, Assert.Single(objectActivatedSnapshot.Quests).Progress);
        Assert.Equal(CommandRejectReason.InvalidTarget, server.Process("player-a", new Command {
            ClientSequence = 2,
            RequestedTick = 2,
            OperateObjectRequested = new OperateObjectRequested { ObjectEntityId = 20 },
        }, 2).RejectReason);
        Assert.Equal(CommandStatus.Accepted, server.Process("player-a", new Command {
            ClientSequence = 3,
            RequestedTick = 3,
            AdvanceQuestRequested = new AdvanceQuestRequested { QuestId = 30 },
        }, 3).Status);
        Assert.Equal(CommandRejectReason.InvalidTarget, server.Process("player-a", new Command {
            ClientSequence = 4,
            RequestedTick = 4,
            AdvanceQuestRequested = new AdvanceQuestRequested { QuestId = 30 },
        }, 4).RejectReason);

        var snapshot = executor.CreateSnapshot("player-a", 7, 4);
        var objectSnapshot = Assert.Single(snapshot.Objects);
        Assert.True(objectSnapshot.Activated);
        Assert.Equal(30U, objectSnapshot.QuestId);
        var quest = Assert.Single(snapshot.Quests);
        Assert.Equal(2U, quest.Progress);
        Assert.True(quest.Completed);
    }

    [Fact]
    public void TurnInQuestProtocolCommandReachesAuthoritativeTownerBoundary()
    {
        var items = new AuthoritativeItemCatalog([
            new AuthoritativeItemDefinition(7, 0, 0, 0, 0, 0, 0, 0, 0, 1, 1, true),
            new AuthoritativeItemDefinition(24, 0, 0, 0, 0, 0, 0, 0, 0, 1, 1, true) {
                NativeItemIndex = 23,
                MiscId = 44,
            },
        ]);
        var quest = new AuthoritativeQuestState(
            3011,
            10,
            1,
            active: true,
            turnInTownerId: 0,
            turnInLevelId: 0,
            turnInPositionX: 2,
            turnInPositionY: 1,
            turnInItemId: 7,
            turnInRequiredVariable2: 1);
        var inventoryItem = new OwnedStoreItem(
            0,
            0,
            99,
            0,
            0,
            AuthoritativeItemState.Empty with {
                StableItemId = 7,
                ItemIndex = 7,
                InventoryWidth = 1,
                InventoryHeight = 1,
            });
        var executor = new StoreSimulationExecutor(
            CreateCatalog(),
            startingGold: 0,
            startingPositionX: 1,
            startingPositionY: 1,
            startingInventory: [inventoryItem],
            startingItems: items,
            startingQuests: [quest]);
        var server = new AuthoritativeCommandServer(executor);

        var result = server.Process("player-a", new Command {
            ClientSequence = 1,
            RequestedTick = 1,
            TurnInQuestRequested = new TurnInQuestRequested {
                QuestId = 3011,
                TownerId = 0,
            },
        }, 1);

        Assert.Equal(CommandStatus.Accepted, result.Status);
        var snapshot = executor.CreateSnapshot("player-a", 7, 1);
        var projectedQuest = Assert.Single(snapshot.Quests);
        Assert.Equal(1, projectedQuest.Variable2);
        Assert.Single(executor.GetPlayerState("player-a").Inventory);
    }

    [Fact]
    public void QuestDialogueCommandActivatesOnlyTheMatchingUniqueEncounter()
    {
        var executor = new StoreSimulationExecutor(
            new StoreCatalog(),
            startingGold: 0,
            startingPositionX: 0,
            startingPositionY: 0,
            startingCombatTargets: [new AuthoritativeCombatTarget(
                20,
                1,
                0,
                100,
                unique: true,
                uniqueIdentity: "Gharbad")],
            startingQuests: [new AuthoritativeQuestState(
                3003,
                0,
                1,
                active: false,
                messageId: 77,
                completionUniqueIdentity: "Gharbad")]);
        var server = new AuthoritativeCommandServer(executor);

        var result = server.Process("player-a", new Command {
            ClientSequence = 1,
            RequestedTick = 1,
            TalkToQuestRequested = new TalkToQuestRequested {
                QuestId = 3003,
                TargetEntityId = 20,
            },
        }, 1);

        Assert.Equal(CommandStatus.Accepted, result.Status);
        var events = executor.DrainEvents("player-a", 7, 1);
        var dialogue = Assert.Single(events!.Events).Dialogue;
        Assert.Equal(3003U, dialogue.QuestId);
        Assert.Equal(20U, dialogue.TargetEntityId);
        Assert.Equal(77, dialogue.MessageId);
        Assert.False(Assert.Single(executor.CreateSnapshot("player-a", 7, 1).Quests).Initial);
    }

    [Fact]
    public void DefeatingAMonsterSpawnsItsConfiguredDrop()
    {
        var target = new AuthoritativeCombatTarget(9, 1, 0, 1, dropItemEntityId: 1009, dropItemSeed: 6001, dropItemPrice: 25);
        var executor = new StoreSimulationExecutor(
            new StoreCatalog(),
            startingGold: 0,
            startingLife: 40,
            startingPositionX: 0,
            startingPositionY: 0,
            startingCombatTargets: [target]);

        var result = executor.Execute("player-a", new Command { AttackRequested = new AttackRequested { TargetEntityId = 9 } }, 1);

        Assert.True(result.Succeeded);
        var item = Assert.Single(executor.CreateSnapshot("player-a", 7, 1).WorldItems);
        Assert.Equal(1009U, item.EntityId);
        Assert.Equal(6001U, item.ItemSeed);
    }

    [Fact]
    public void AdjacentAttackDamagesTargetsAndAwardsExperienceOnDefeat()
    {
        var target = new AuthoritativeCombatTarget(9, 1, 0, hitPoints: 11, armorClass: 2);
        var executor = new StoreSimulationExecutor(
            CreateCatalog(),
            startingGold: 100,
            startingPositionX: 0,
            startingPositionY: 0,
            startingCharacterLevel: 1,
            startingCombatTargets: [target]);
        var server = new AuthoritativeCommandServer(executor);

        var first = server.Process("player-a", new Command {
            ClientSequence = 1,
            RequestedTick = 1,
            AttackRequested = new AttackRequested { TargetEntityId = 9 },
        }, 1);
        Assert.Equal(CommandStatus.Accepted, first.Status);
        Assert.Equal(3, target.HitPoints);
        Assert.Equal(0U, executor.GetPlayerState("player-a").Experience);
        var hitEvents = executor.DrainEvents("player-a", 7, 1);
        Assert.NotNull(hitEvents);
        Assert.Equal(8, Assert.Single(hitEvents.Events).Damage.Amount);

        var second = server.Process("player-a", new Command {
            ClientSequence = 2,
            RequestedTick = 2,
            AttackRequested = new AttackRequested { TargetEntityId = 9 },
        }, 2);
        Assert.Equal(CommandStatus.Accepted, second.Status);
        Assert.Equal(0, target.HitPoints);
        Assert.Equal(100U, executor.GetPlayerState("player-a").Experience);
        var defeatEvents = executor.DrainEvents("player-a", 7, 2);
        Assert.NotNull(defeatEvents);
        Assert.Equal(2, defeatEvents.Events.Count);
        Assert.Equal(100U, defeatEvents.Events.Single(gameEvent => gameEvent.Experience is not null).Experience.Amount);

        var snapshot = executor.CreateSnapshot("player-a", 7, 2);
        Assert.Empty(snapshot.Monsters);
        var corpse = Assert.Single(snapshot.Corpses);
        Assert.Equal(9U, corpse.EntityId);

        var distant = new AuthoritativeCombatTarget(10, 4, 4, 10);
        var distantExecutor = new StoreSimulationExecutor(CreateCatalog(), 100, startingCombatTargets: [distant]);
        var distantResult = new AuthoritativeCommandServer(distantExecutor).Process("player-a", new Command {
            ClientSequence = 1,
            RequestedTick = 1,
            AttackRequested = new AttackRequested { TargetEntityId = 10 },
        }, 1);
        Assert.Equal(CommandRejectReason.InvalidTarget, distantResult.RejectReason);
    }

    [Fact]
    public void CellTargetedAttackResolvesAgainstTheAdjacentDirectionalOccupant()
    {
        var target = new AuthoritativeCombatTarget(9, 1, 0, hitPoints: 11, armorClass: 2);
        var executor = new StoreSimulationExecutor(
            CreateCatalog(),
            startingGold: 100,
            startingPositionX: 0,
            startingPositionY: 0,
            startingCombatTargets: [target]);

        var result = executor.Execute("player-a", new Command {
            AttackRequested = new AttackRequested {
                TargetCell = true,
                TargetX = 1,
                TargetY = 0,
            },
        }, 1);

        Assert.True(result.Succeeded);
        Assert.Equal(3, target.HitPoints);
        Assert.Equal(8, Assert.Single(executor.DrainEvents("player-a", 7, 1)!.Events).Damage.Amount);
    }

    [Fact]
    public void EmptyCellTargetedAttackIsAcceptedWithoutACombatEvent()
    {
        var target = new AuthoritativeCombatTarget(9, 2, 0, hitPoints: 11, armorClass: 2);
        var executor = new StoreSimulationExecutor(
            CreateCatalog(),
            startingGold: 100,
            startingPositionX: 0,
            startingPositionY: 0,
            startingCombatTargets: [target]);

        var result = executor.Execute("player-a", new Command {
            AttackRequested = new AttackRequested {
                TargetCell = true,
                TargetX = 1,
                TargetY = 0,
            },
        }, 1);

        Assert.True(result.Succeeded);
        Assert.Equal(11, target.HitPoints);
        Assert.Null(executor.DrainEvents("player-a", 7, 1));
    }

    [Fact]
    public void DiabloDefeatPublishesVictoryEventAndSnapshotState()
    {
        var executor = new StoreSimulationExecutor(
            CreateCatalog(),
            startingGold: 100,
            startingPositionX: 0,
            startingPositionY: 0,
            difficulty: DiabloDifficulty.Hell,
            startingCombatRules: new AuthoritativeCombatRules(1000, 1, 100),
            startingCombatTargets: [new AuthoritativeCombatTarget(
                9,
                1,
                0,
                1,
                monsterId: 112,
                diablo: true)]);
        var server = new AuthoritativeCommandServer(executor);

        var result = server.Process("player-a", new Command {
            ClientSequence = 1,
            RequestedTick = 1,
            AttackRequested = new AttackRequested { TargetEntityId = 9 },
        }, 1);

        Assert.Equal(CommandStatus.Accepted, result.Status);
        var events = executor.DrainEvents("player-a", 7, 1);
        var victory = Assert.Single(
            events!.Events,
            gameEvent => gameEvent.Victory is not null).Victory;
        Assert.Equal(7U, victory.PlayerEntityId);
        Assert.Equal(9U, victory.BossEntityId);
        Assert.Equal(3U, victory.DiabloKillLevel);
        var victorySnapshot = executor.CreateSnapshot("player-a", 7, 1);
        Assert.True(victorySnapshot.VictoryTriggered);
        Assert.Equal(GameDifficulty.Hell, victorySnapshot.Difficulty);

        var followUp = server.Process("player-a", new Command {
            ClientSequence = 2,
            RequestedTick = 2,
            MoveRequested = new MoveRequested { DirectionX = 1, DirectionY = 0 },
        }, 2);
        Assert.Equal(CommandStatus.Rejected, followUp.Status);
        Assert.Equal(CommandRejectReason.NotAllowed, followUp.RejectReason);
    }

    [Fact]
    public void MovementRejectsBlockedCellsWithoutChangingPosition()
    {
        var executor = new StoreSimulationExecutor(
            CreateCatalog(),
            startingGold: 100,
            startingPositionX: 1,
            startingPositionY: 1,
            worldWidth: 4,
            worldHeight: 4,
            startingBlockedCells: [1 * 4 + 2]);
        var result = new AuthoritativeCommandServer(executor).Process("player-a", new Command {
            ClientSequence = 1,
            RequestedTick = 1,
            MoveRequested = new MoveRequested { DirectionX = 1, DirectionY = 0 },
        }, 1);

        Assert.Equal(CommandRejectReason.InvalidTarget, result.RejectReason);
        var state = executor.GetPlayerState("player-a");
        Assert.Equal(1, state.PositionX);
        Assert.Equal(1, state.PositionY);
    }

    [Fact]
    public void PortalRequiresSourceCellAndProjectsDestinationLevel()
    {
        var portal = new AuthoritativePortal(5, 2, 1, 1, 7, 3, 4);
        var executor = new StoreSimulationExecutor(
            CreateCatalog(),
            startingGold: 100,
            startingPositionX: 1,
            startingPositionY: 1,
            startingLevelId: 2,
            startingPortals: [portal]);
        var server = new AuthoritativeCommandServer(executor);

        var result = server.Process("player-a", new Command {
            ClientSequence = 1,
            RequestedTick = 1,
            UsePortalRequested = new UsePortalRequested { PortalId = 5 },
        }, 1);
        var snapshot = executor.CreateSnapshot("player-a", 7, 1);
        var player = Assert.Single(snapshot.Players);

        Assert.Equal(CommandStatus.Accepted, result.Status);
        Assert.Equal(7U, player.LevelId);
        Assert.Equal(3, player.PositionX);
        Assert.Equal(4, player.PositionY);

        var invalidExecutor = new StoreSimulationExecutor(
            CreateCatalog(),
            startingGold: 100,
            startingPositionX: 1,
            startingPositionY: 1,
            startingLevelId: 1,
            startingPortals: [portal]);
        var invalid = new AuthoritativeCommandServer(invalidExecutor).Process("player-b", new Command {
            ClientSequence = 1,
            RequestedTick = 1,
            UsePortalRequested = new UsePortalRequested { PortalId = 5 },
        }, 1);
        Assert.Equal(CommandRejectReason.InvalidTarget, invalid.RejectReason);
    }

    [Fact]
    public void MovementUsesLevelSpecificAuthoritativeWorldGeometry()
    {
        var world = new AuthoritativeWorld();
        world.AddLevel(new AuthoritativeLevel(2, 4, 4, [1 * 4 + 2]));
        var executor = new StoreSimulationExecutor(
            CreateCatalog(),
            startingGold: 100,
            startingPositionX: 1,
            startingPositionY: 1,
            startingLevelId: 2,
            startingWorld: world);

        var result = new AuthoritativeCommandServer(executor).Process("player-a", new Command {
            ClientSequence = 1,
            RequestedTick = 1,
            MoveRequested = new MoveRequested { DirectionX = 1, DirectionY = 0 },
        }, 1);

        Assert.Equal(CommandRejectReason.InvalidTarget, result.RejectReason);
    }

    [Fact]
    public void LiveSnapshotsProjectAuthoritativeLevelGeometry()
    {
        var world = new AuthoritativeWorld();
        world.AddLevel(new AuthoritativeLevel(
            2,
            4,
            4,
            blockedCells: [6],
            missileBlockedCells: [5],
            nativeTransparency: [10, 11, 12, 13, 14, 15, 16, 17, 18, 19, 20, 21, 22, 23, 24, 25],
            nativePieceLayer: [0, 7, 0, 0, 0, 0, 0, 0, 0, 0, 0, 0, 0, 0, 0, 0],
            nativePieceProperties: new Dictionary<ushort, AuthoritativeDunTileFlags> {
                [7] = AuthoritativeDunTileFlags.BlockLight,
            }));
        var executor = new StoreSimulationExecutor(
            CreateCatalog(),
            startingGold: 100,
            startingLevelId: 2,
            startingWorld: world);
        var server = new AuthoritativeCommandServer(executor);
        server.Process("player-a", new Command {
            ClientSequence = 1,
            RequestedTick = 1,
            MoveRequested = new MoveRequested { DirectionX = 1, DirectionY = 0 },
        }, 1);

        var snapshot = executor.CreateSnapshot("player-a", 1, 1);
        var geometry = Assert.Single(snapshot.LevelGeometry);

        Assert.Equal(2U, geometry.LevelId);
        Assert.Equal(4, geometry.Width);
        Assert.Equal(4, geometry.Height);
        Assert.Equal([6], geometry.BlockedCells);
        Assert.Equal([5], geometry.MissileBlockedCells);
        Assert.Equal([1, 6], geometry.NativeVisionBlockedCells);
        Assert.Equal([10U, 11U, 12U, 13U, 14U, 15U, 16U, 17U, 18U, 19U, 20U, 21U, 22U, 23U, 24U, 25U], geometry.NativeTransparency);
        Assert.Equal(SnapshotStateHasher.Compute(snapshot), snapshot.StateSha256);

        var saveDocument = System.Text.Json.JsonSerializer.Deserialize<AuthoritativeSaveDocument>(
            executor.ExportPlayerSave("player-a"));
        var savedSnapshot = Snapshot.Parser.ParseFrom(
            Convert.FromBase64String(saveDocument!.SnapshotBase64));
        Assert.Empty(savedSnapshot.LevelGeometry);
    }

    [Fact]
    public void MovementRejectsOccupiedMonsterCells()
    {
        var executor = new StoreSimulationExecutor(
            CreateCatalog(),
            startingGold: 100,
            startingCombatTargets: [new AuthoritativeCombatTarget(9, 1, 0, 10)]);
        var result = new AuthoritativeCommandServer(executor).Process("player-a", new Command {
            ClientSequence = 1,
            RequestedTick = 1,
            MoveRequested = new MoveRequested { DirectionX = 1, DirectionY = 0 },
        }, 1);

        Assert.Equal(CommandRejectReason.InvalidTarget, result.RejectReason);
        Assert.Equal(0, executor.GetPlayerState("player-a").PositionX);
    }

    [Fact]
    public void MovementRejectsAnotherAuthoritativePlayerCell()
    {
        var executor = new StoreSimulationExecutor(CreateCatalog(), startingGold: 100, startingPositionX: 0, startingPositionY: 0);
        executor.CreateSnapshot("player-a", 7, 0);
        executor.CreateSnapshot("player-b", 8, 0);
        var otherPlayerMove = new AuthoritativeCommandServer(executor).Process("player-b", new Command {
            ClientSequence = 1,
            RequestedTick = 1,
            MoveRequested = new MoveRequested { DirectionX = 1, DirectionY = 0 },
        }, 1);
        Assert.Equal(CommandStatus.Accepted, otherPlayerMove.Status);

        var result = new AuthoritativeCommandServer(executor).Process("player-a", new Command {
            ClientSequence = 1,
            RequestedTick = 2,
            MoveRequested = new MoveRequested { DirectionX = 1, DirectionY = 0 },
        }, 2);

        Assert.Equal(CommandRejectReason.InvalidTarget, result.RejectReason);
    }

    [Fact]
    public void AutonomousMonsterTickMovesAndAttacksDeterministically()
    {
        var executor = new StoreSimulationExecutor(
            CreateCatalog(),
            startingGold: 0,
            startingLife: 20,
            startingLifeMaximum: 20,
            startingPositionX: 0,
            startingPositionY: 0,
            startingCombatTargets: [new AuthoritativeCombatTarget(9, 2, 0, 10, levelId: 0, monsterId: 1, attackDamage: 3, aggroRange: 5)],
            worldWidth: 5,
            worldHeight: 5);
        executor.CreateSnapshot("player-a", 7, 0);
        var server = new AuthoritativeCommandServer(executor);

        var firstTick = server.Process("player-a", new Command {
            ClientSequence = 1,
            RequestedTick = 1,
            MoveRequested = new MoveRequested { DirectionX = 0, DirectionY = 0 },
        }, 1);
        Assert.Equal(CommandStatus.Rejected, firstTick.Status);
        var movingMonster = Assert.Single(
            executor.CreateSnapshot("player-a", 7, 1).Monsters);
        Assert.Equal(2, movingMonster.PositionX);
        Assert.True(movingMonster.Moving);
        Assert.Equal(1, movingMonster.FuturePositionX);

        var secondTick = server.Process("player-a", new Command {
            ClientSequence = 2,
            RequestedTick = 2,
            MoveRequested = new MoveRequested { DirectionX = 0, DirectionY = 0 },
        }, 2);
        Assert.Equal(CommandStatus.Rejected, secondTick.Status);
        Assert.Equal(17, executor.GetPlayerState("player-a").Life);
        var events = executor.DrainEvents("player-a", 7, 2);
        Assert.NotNull(events);
        var damage = Assert.Single(events.Events).Damage;
        Assert.Equal(9U, damage.SourceEntityId);
        Assert.Equal(7U, damage.TargetEntityId);
        Assert.Equal(3, damage.Amount);
    }

    [Fact]
    public void AutonomousMonsterSimulationCatchesUpEveryAuthoritativeTick()
    {
        var executor = new StoreSimulationExecutor(
            CreateCatalog(),
            startingGold: 0,
            startingLife: 20,
            startingLifeMaximum: 20,
            startingPositionX: 0,
            startingPositionY: 0,
            startingCombatTargets: [new AuthoritativeCombatTarget(9, 3, 0, 10, levelId: 0, monsterId: 1, attackDamage: 2, aggroRange: 5)],
            worldWidth: 5,
            worldHeight: 5);
        executor.CreateSnapshot("player-a", 7, 0);

        executor.AdvanceTo(3);

        var monster = Assert.Single(executor.CreateSnapshot("player-a", 7, 3).Monsters);
        Assert.Equal(1, monster.PositionX);
        Assert.Equal(18, executor.GetPlayerState("player-a").Life);
    }

    [Fact]
    public void AutonomousSimulationAdvancesMultipleActorsInStableEntityOrder()
    {
        var executor = new StoreSimulationExecutor(
            CreateCatalog(),
            startingGold: 0,
            startingLife: 30,
            startingLifeMaximum: 30,
            startingPositionX: 0,
            startingPositionY: 0,
            startingCombatTargets: [
                new AuthoritativeCombatTarget(11, 3, 0, 10, levelId: 0, monsterId: 1, attackDamage: 1, aggroRange: 6),
                new AuthoritativeCombatTarget(9, 4, 1, 10, levelId: 0, monsterId: 1, attackDamage: 1, aggroRange: 6),
            ],
            worldWidth: 6,
            worldHeight: 6);
        executor.CreateSnapshot("player-a", 7, 0);

        executor.AdvanceTo(2);

        var monsters = executor.CreateSnapshot("player-a", 7, 2).Monsters.OrderBy(monster => monster.EntityId).ToArray();
        Assert.Equal(2, monsters.Length);
        Assert.Equal(9U, monsters[0].EntityId);
        Assert.Equal(11U, monsters[1].EntityId);
        Assert.NotEqual((4, 1), (monsters[0].PositionX, monsters[0].PositionY));
        Assert.NotEqual((3, 0), (monsters[1].PositionX, monsters[1].PositionY));
        Assert.Equal(30, executor.GetPlayerState("player-a").Life);
    }

    [Fact]
    public void AutonomousMultipleMonsterSaveRestoreContinuesInStableEntityOrder()
    {
        var targets = new[] {
            new AuthoritativeCombatTarget(
                11,
                3,
                0,
                10,
                levelId: 0,
                monsterId: 1,
                attackDamage: 1,
                aggroRange: 6),
            new AuthoritativeCombatTarget(
                9,
                4,
                1,
                10,
                levelId: 0,
                monsterId: 1,
                attackDamage: 1,
                aggroRange: 6),
        };
        var source = new StoreSimulationExecutor(
            CreateCatalog(),
            startingGold: 0,
            startingLife: 30,
            startingLifeMaximum: 30,
            startingCombatTargets: targets,
            worldWidth: 6,
            worldHeight: 6,
            startingRandomSeed: 0x12345678);
        source.CreateSnapshot("player-a", 7, 0);
        source.AdvanceTo(2);
        var expectedAtSave = source.CreateSnapshot("player-a", 7, 2);

        var replacement = new StoreSimulationExecutor(CreateCatalog(), startingGold: 0);
        replacement.ImportPlayerSave("player-a", source.ExportPlayerSave("player-a"));
        var restoredAtSave = replacement.CreateSnapshot("player-a", 7, 2);

        Assert.Equal(expectedAtSave.Tick, restoredAtSave.Tick);
        Assert.Equal(expectedAtSave.Tick, replacement.GetSessionStateTick("player-a"));
        Assert.Equal(expectedAtSave.StateSha256, restoredAtSave.StateSha256);
        Assert.Equal(
            expectedAtSave.Monsters.Select(monster => (
                monster.EntityId,
                monster.PositionX,
                monster.PositionY,
                monster.HitPointsQ6)),
            restoredAtSave.Monsters.Select(monster => (
                monster.EntityId,
                monster.PositionX,
                monster.PositionY,
                monster.HitPointsQ6)));

        source.AdvanceTo(3);
        replacement.AdvanceTo(3);
        var expectedAfterResume = source.CreateSnapshot("player-a", 7, 3);
        var restoredAfterResume = replacement.CreateSnapshot("player-a", 7, 3);
        Assert.Equal(expectedAfterResume.StateSha256, restoredAfterResume.StateSha256);
        Assert.Equal(
            expectedAfterResume.Monsters.Select(monster => monster.EntityId),
            restoredAfterResume.Monsters.Select(monster => monster.EntityId));
    }

    [Fact]
    public void AutonomousMonsterAttackCanMissFromExternalCombatRules()
    {
        var executor = new StoreSimulationExecutor(
            CreateCatalog(),
            startingGold: 0,
            startingLife: 20,
            startingLifeMaximum: 20,
            startingCombatTargets: [new AuthoritativeCombatTarget(9, 1, 0, 10, levelId: 0, monsterId: 1, attackDamage: 3, aggroRange: 5)],
            startingCombatRules: new AuthoritativeCombatRules(10, 1, 100, hitChancePercent: 0),
            worldWidth: 5,
            worldHeight: 5);
        executor.CreateSnapshot("player-a", 7, 0);

        executor.AdvanceTo(1);

        Assert.Equal(20, executor.GetPlayerState("player-a").Life);
    }

    [Fact]
    public void DamageSpellCannotPassThroughAuthoritativeGeometry()
    {
        var world = new AuthoritativeWorld();
        world.AddLevel(new AuthoritativeLevel(1, 5, 3, [1 * 5 + 2]));
        var executor = new StoreSimulationExecutor(
            CreateCatalog(),
            startingGold: 0,
            startingMana: 10,
            startingManaMaximum: 10,
            startingPositionX: 0,
            startingPositionY: 1,
            startingLevelId: 1,
            startingWorld: world,
            startingCombatTargets: [new AuthoritativeCombatTarget(9, 4, 1, 10, levelId: 1, monsterId: 1)],
            startingSpells: new AuthoritativeSpellCatalog([
                new AuthoritativeSpellDefinition(4, 2, 0, 0, 0, 0) { DamageAmount = 6, Range = 5 },
            ]),
            startingMemorizedSpells: [new MemorizedSpellState(4, 1)]);

        var result = new AuthoritativeCommandServer(executor).Process("player-a", new Command {
            ClientSequence = 1,
            RequestedTick = 1,
            CastRequested = new CastRequested {
                SpellId = 4,
                TargetEntityId = 9,
                Source = CastSourceKind.MemorizedSpell,
            },
        }, 1);

        Assert.Equal(CommandStatus.Rejected, result.Status);
        Assert.Equal(CommandRejectReason.InvalidTarget, result.RejectReason);
        Assert.Equal(10, Assert.Single(executor.CreateSnapshot("player-a", 7, 1).Monsters).HitPoints);
    }

    [Fact]
    public void HasteStatusIsAuthoritativeAndExpiresByAppliedTick()
    {
        var executor = new StoreSimulationExecutor(
            CreateCatalog(),
            startingGold: 100,
            startingMana: 10,
            startingManaMaximum: 10,
            startingMemorizedSpells: [new MemorizedSpellState(2, 1)]);
        var server = new AuthoritativeCommandServer(executor);
        var result = server.Process("player-a", new Command {
            ClientSequence = 1,
            RequestedTick = 1,
            CastRequested = new CastRequested {
                SpellId = 2,
                Source = CastSourceKind.MemorizedSpell,
            },
        }, 1);

        Assert.Equal(CommandStatus.Accepted, result.Status);
        Assert.Equal(7, executor.GetPlayerState("player-a").Mana);
        var active = executor.CreateSnapshot("player-a", 7, 1).Players[0];
        var effect = Assert.Single(active.StatusEffects);
        Assert.Equal(1U, effect.EffectId);
        Assert.Equal(10U, effect.RemainingTicks);

        var expired = executor.CreateSnapshot("player-a", 7, 11).Players[0];
        Assert.Empty(expired.StatusEffects);
    }

    [Fact]
    public void AuthoritativeSaveRoundTripsPlayerStateAndRejectsMalformedState()
    {
        var worldItemState = AuthoritativeItemState.Empty with { ItemType = 1, ItemIndex = 2, Value = 75 };
        var executor = new StoreSimulationExecutor(
            CreateCatalog(),
            startingGold: 100,
            startingExperience: 25,
            startingLife: 40,
            startingLifeMaximum: 60,
            startingMana: 8,
            startingManaMaximum: 10,
            startingPositionX: 2,
            startingPositionY: 3,
            worldWidth: 4,
            worldHeight: 4,
            startingCombatTargets: [new AuthoritativeCombatTarget(9, 1, 1, 12, armorClass: 2, maxHitPoints: 20, monsterId: 4, attackDamage: 4, aggroRange: 6, fireResistance: 25)],
            startingWorldItems: [new AuthoritativeWorldItem(20, 0, 2, 2, 42, 75, worldItemState)],
            startingObjects: [new AuthoritativeWorldObject(30, 4, 0, 0, 1, activated: true, questId: 40)],
            startingQuests: [
                new AuthoritativeQuestState(40, 0, 2, progress: 1),
                new AuthoritativeQuestState(41, 0, 2, unavailable: true),
                new AuthoritativeQuestState(42, 0, 2, active: false, logged: true),
                new AuthoritativeQuestState(43, 0, 2, variable1: 2, variable2: 7, messageId: 123),
            ]);
        var state = executor.GetPlayerState("player-a");
        var save = executor.ExportPlayerSave("player-a");

        var replacement = new StoreSimulationExecutor(
            CreateCatalog(),
            startingGold: 0,
            startingLife: 40,
            startingLifeMaximum: 60,
            startingMana: 0,
            startingManaMaximum: 10,
            worldWidth: 4,
            worldHeight: 4);
        replacement.ImportPlayerSave("player-a", save);
        var restored = replacement.GetPlayerState("player-a");

        Assert.Equal(state.Gold, restored.Gold);
        Assert.Equal(state.Experience, restored.Experience);
        Assert.Equal(state.PositionX, restored.PositionX);
        Assert.Equal(state.PositionY, restored.PositionY);
        var restoredSnapshot = replacement.CreateSnapshot("player-a", restored.EntityId, 0);
        var restoredMonster = Assert.Single(restoredSnapshot.Monsters);
        Assert.Equal(12, restoredMonster.HitPoints);
        Assert.Equal(1, restoredMonster.PositionX);
        Assert.Equal(4, restoredMonster.AttackDamage);
        Assert.Equal(6, restoredMonster.AggroRange);
        Assert.Equal(25, restoredMonster.FireResistance);
        var restoredWorldItem = Assert.Single(restoredSnapshot.WorldItems);
        Assert.Equal(42U, restoredWorldItem.ItemSeed);
        Assert.Equal(75U, restoredWorldItem.Price);
        Assert.True(Assert.Single(restoredSnapshot.Objects).Activated);
        Assert.Equal(40U, Assert.Single(restoredSnapshot.Objects).QuestId);
        Assert.Equal(1U, restoredSnapshot.Quests.Single(quest => quest.QuestId == 40).Progress);
        Assert.True(restoredSnapshot.Quests.Single(quest => quest.QuestId == 41).Unavailable);
        Assert.True(restoredSnapshot.Quests.Single(quest => quest.QuestId == 42).Initial);
        Assert.True(restoredSnapshot.Quests.Single(quest => quest.QuestId == 42).Logged);
        var nativeQuest = restoredSnapshot.Quests.Single(quest => quest.QuestId == 43);
        Assert.Equal((2, 7, 123), (nativeQuest.Variable1, nativeQuest.Variable2, nativeQuest.MessageId));
        Assert.Throws<InvalidDataException>(() => replacement.ImportPlayerSave("player-a", "{\"FormatVersion\":99}"));
    }

    [Fact]
    public void ImportingAPlayerSaveDiscardsEventsQueuedBeforeTheRestore()
    {
        var executor = new StoreSimulationExecutor(
            CreateCatalog(),
            startingGold: 100,
            startingMana: 10,
            startingManaMaximum: 10,
            startingCombatTargets: [new AuthoritativeCombatTarget(9, 1, 0, 20, armorClass: 2)],
            startingSpells: new AuthoritativeSpellCatalog([
                new AuthoritativeSpellDefinition(7, 4, 0, 0, 0, 0) {
                    DamageAmount = 12,
                    Range = 1,
                },
            ]),
            startingMemorizedSpells: [new MemorizedSpellState(7, 1)]);
        var commandServer = new AuthoritativeCommandServer(executor);

        Assert.Equal(CommandStatus.Accepted, commandServer.Process("player-a", new Command {
            ClientSequence = 1,
            RequestedTick = 1,
            CastRequested = new CastRequested {
                SpellId = 7,
                TargetEntityId = 9,
                Source = CastSourceKind.MemorizedSpell,
            },
        }, 1).Status);
        var save = executor.ExportPlayerSave("player-a");
        // Queue another event immediately before restoring the earlier save.
        Assert.Equal(CommandStatus.Accepted, commandServer.Process("player-a", new Command {
            ClientSequence = 2,
            RequestedTick = 4,
            CastRequested = new CastRequested {
                SpellId = 7,
                TargetEntityId = 9,
                Source = CastSourceKind.MemorizedSpell,
            },
        }, 4).Status);
        executor.ImportPlayerSave("player-a", save);

        Assert.Null(executor.DrainEvents("player-a", 7, 1));
    }

    [Fact]
    public void AuthoritativeSaveRestoresRemainingActiveStoreStock()
    {
        var source = new StoreSimulationExecutor(
            CreateCatalog(new StoreItem(0, 42, 10)),
            startingGold: 100);
        var server = new AuthoritativeCommandServer(source);
        Assert.Equal(CommandStatus.Accepted, server.Process("player-a", OpenStore(1), 0).Status);
        Assert.Equal(CommandStatus.Accepted, server.Process("player-a", Purchase(source, 2, 0), 1).Status);

        var replacementCatalog = CreateCatalog(new StoreItem(0, 42, 10));
        var replacement = new StoreSimulationExecutor(replacementCatalog, startingGold: 0);
        replacement.ImportPlayerSave("player-a", source.ExportPlayerSave("player-a"));

        Assert.Empty(replacementCatalog.GetItems(1));
        Assert.Empty(replacement.CreateSnapshot("player-a", 7, 0).ActiveStore.Items);
    }

    [Fact]
    public void AuthoritativeSessionSavesRestoreMultipleParticipantsWithCanonicalHash()
    {
        var source = new StoreSimulationExecutor(
            CreateCatalog(),
            startingGold: 0,
            startingLife: 100,
            startingLifeMaximum: 100,
            startingLevelId: 1);
        source.InitializeParticipant(
            "player-b",
            DiabloPlayerTemplate.CreateDefault(0, 100, 0, 1));
        _ = source.CreateSnapshot("player-a", 1, 0);
        _ = source.CreateSnapshot("player-b", 2, 0);
        source.AdvanceTo(5);
        var expected = source.CreateSnapshot("player-a", 1, 5);
        var playerASave = source.ExportSessionState("player-a");
        var playerBSave = source.ExportSessionState("player-b");

        var replacement = new StoreSimulationExecutor(
            CreateCatalog(),
            startingGold: 0,
            startingLife: 100,
            startingLifeMaximum: 100,
            startingLevelId: 1);
        replacement.ImportSessionState("player-a", playerASave);
        replacement.ImportSessionState("player-b", playerBSave);

        var restored = replacement.CreateSnapshot("player-a", 1, 5);
        Assert.Equal(expected.StateSha256, restored.StateSha256);
        Assert.Equal([1U, 2U], restored.Players.Select(player => player.EntityId));
    }

    [Fact]
    public void AuthoritativeSaveRoundTripRetainsMultiLevelWorldEntities()
    {
        var world = new AuthoritativeWorld();
        world.AddLevel(new AuthoritativeLevel(1, 5, 5, []));
        world.AddLevel(new AuthoritativeLevel(2, 5, 5, []));
        var executor = new StoreSimulationExecutor(
            CreateCatalog(),
            startingGold: 0,
            startingLife: 40,
            startingLevelId: 1,
            startingWorld: world,
            startingCombatTargets: [new AuthoritativeCombatTarget(9, 2, 2, 10, levelId: 2, monsterId: 1)],
            startingWorldItems: [new AuthoritativeWorldItem(20, 2, 3, 3, 42, 75, AuthoritativeItemState.Empty)],
            startingObjects: [new AuthoritativeWorldObject(30, 4, 2, 1, 1)]);

        var save = executor.ExportPlayerSave("player-a");
        var replacement = new StoreSimulationExecutor(CreateCatalog(), startingGold: 0, startingLife: 40, startingLevelId: 1, startingWorld: world);
        replacement.ImportPlayerSave("player-a", save);

        var restored = replacement.CreateSnapshot("player-a", 1, 0);
        Assert.Single(restored.Monsters);
        Assert.Single(restored.WorldItems);
        Assert.Single(restored.Objects);
        Assert.Contains(restored.Monsters, monster => monster.EntityId == 9 && monster.LevelId == 2);
        Assert.Contains(restored.WorldItems, item => item.EntityId == 20 && item.LevelId == 2);
        Assert.Contains(restored.Objects, @object => @object.EntityId == 30 && @object.LevelId == 2);
    }

    [Fact]
    public void AuthoritativeSaveRoundTripRetainsProjectilesAndObjectEffects()
    {
        var executor = new StoreSimulationExecutor(
            CreateCatalog(),
            startingGold: 0,
            startingLife: 20,
            startingLifeMaximum: 40,
            startingMana: 10,
            startingManaMaximum: 10,
            startingAttributes: PlayerAttributesState.Zero with {
                Magic = new PlayerAttributeState(35, 35),
            },
            startingCombatTargets: [new AuthoritativeCombatTarget(9, 2, 0, 20)],
            startingObjects: [new AuthoritativeWorldObject(
                30,
                4,
                0,
                1,
                0,
                effectKind: AuthoritativeObjectEffectKind.Heal,
                effectAmount: 5,
                missilePassable: true)],
            startingSpells: new AuthoritativeSpellCatalog([
                new AuthoritativeSpellDefinition(30, 6, 0, 0, 0, 0) {
                    Range = 4,
                    DamageType = AuthoritativeDamageType.Lightning,
                    ProjectileSpeed = 8,
                    ProjectileLifetime = 256,
                    ProjectileCount = 4,
                    ProjectileCountLevelDivisor = 2,
                    ProjectileBehavior = AuthoritativeProjectileBehavior.ChargedBolt,
                    RandomMagicDamageDivisor = 4,
                    ResistantDamageDivisor = 4,
                    ProjectileImpactLifetime = 8,
                },
            ]),
            startingMemorizedSpells: [new MemorizedSpellState(30, 1)],
            startingRandomSeed: 0x12345678);
        var server = new AuthoritativeCommandServer(executor);
        Assert.Equal(CommandStatus.Accepted, server.Process("player-a", new Command {
            ClientSequence = 1,
            RequestedTick = 1,
            CastRequested = new CastRequested {
                SpellId = 30,
                TargetEntityId = 9,
                Source = CastSourceKind.MemorizedSpell,
            },
        }, 1).Status);

        var replacement = new StoreSimulationExecutor(CreateCatalog(), startingGold: 0, startingLife: 20, startingLifeMaximum: 40, startingMana: 0, startingManaMaximum: 10);
        replacement.ImportPlayerSave("player-a", executor.ExportPlayerSave("player-a"));
        var restored = replacement.CreateSnapshot("player-a", 0, 0);

        Assert.Equal(4, restored.Projectiles.Count);
        Assert.Equal(0x858FBDECU, restored.RandomState);
        Assert.All(restored.Projectiles, projectile => {
            Assert.Equal((int)AuthoritativeProjectileBehavior.ChargedBolt, projectile.Behavior);
            Assert.Equal(8, projectile.Speed);
            Assert.Equal(8, projectile.ImpactLifetime);
            Assert.Equal(4, projectile.ResistantDamageDivisor);
        });
        var restoredObject = Assert.Single(restored.Objects);
        Assert.Equal((int)AuthoritativeObjectEffectKind.Heal, restoredObject.EffectKind);
        Assert.Equal(5, restoredObject.EffectAmount);
        Assert.True(restoredObject.MissilePassable);
    }

    [Fact]
    public void AuthoritativeSaveRejectsDuplicateItemsAndInvalidInventoryFootprints()
    {
        var catalog = CreateCatalog(new StoreItem(0, 42, 10));
        var source = new StoreSimulationExecutor(catalog, startingGold: 100);
        var server = new AuthoritativeCommandServer(source);
        Assert.Equal(CommandStatus.Accepted, server.Process("player-a", OpenStore(1), 0).Status);
        Assert.Equal(CommandStatus.Accepted, server.Process("player-a", Purchase(source, 2, 0), 1).Status);

        var document = System.Text.Json.JsonSerializer.Deserialize<AuthoritativeSaveDocument>(source.ExportPlayerSave("player-a"))!;
        var snapshot = Snapshot.Parser.ParseFrom(Convert.FromBase64String(document.SnapshotBase64));
        var player = Assert.Single(snapshot.Players);
        player.InventoryGrid.Add(0);
        player.Inventory[0].State.InventoryWidth = 2;
        var invalidFootprint = document with { SnapshotBase64 = Convert.ToBase64String(snapshot.ToByteArray()) };

        var destination = new StoreSimulationExecutor(CreateCatalog(), startingGold: 0);
        Assert.Throws<InvalidDataException>(() => destination.ImportPlayerSave("player-a", System.Text.Json.JsonSerializer.Serialize(invalidFootprint)));

        var duplicateSnapshot = Snapshot.Parser.ParseFrom(Convert.FromBase64String(document.SnapshotBase64));
        duplicateSnapshot.Players[0].Equipment.Add(new EquippedItemSnapshot {
            Slot = 0,
            ItemSeed = duplicateSnapshot.Players[0].Inventory[0].ItemSeed,
            State = duplicateSnapshot.Players[0].Inventory[0].State,
        });
        var duplicateItem = document with { SnapshotBase64 = Convert.ToBase64String(duplicateSnapshot.ToByteArray()) };
        Assert.Throws<InvalidDataException>(() => destination.ImportPlayerSave("player-a", System.Text.Json.JsonSerializer.Serialize(duplicateItem)));
    }

    [Fact]
    public void AuthoritativeSaveRejectsNegativeAttributeState()
    {
        var source = new StoreSimulationExecutor(CreateCatalog(), startingGold: 0);
        var document = System.Text.Json.JsonSerializer.Deserialize<AuthoritativeSaveDocument>(
            source.ExportPlayerSave("player-a"))!;
        var snapshot = Snapshot.Parser.ParseFrom(Convert.FromBase64String(document.SnapshotBase64));
        var player = Assert.Single(snapshot.Players);
        player.Attributes.Strength.Base = -1;
        var invalidAttributes = document with {
            SnapshotBase64 = Convert.ToBase64String(snapshot.ToByteArray()),
        };

        var destination = new StoreSimulationExecutor(CreateCatalog(), startingGold: 0);
        Assert.Throws<InvalidDataException>(() => destination.ImportPlayerSave(
            "player-a",
            System.Text.Json.JsonSerializer.Serialize(invalidAttributes)));
    }

    [Fact]
    public void AuthoritativeSaveRejectsUnrepresentablePlayerResources()
    {
        var source = new StoreSimulationExecutor(CreateCatalog(), startingGold: 0);
        var document = System.Text.Json.JsonSerializer.Deserialize<AuthoritativeSaveDocument>(
            source.ExportPlayerSave("player-a"))!;
        var destination = new StoreSimulationExecutor(CreateCatalog(), startingGold: 0);

        void AssertRejected(Action<PlayerSnapshot> mutate)
        {
            var snapshot = Snapshot.Parser.ParseFrom(Convert.FromBase64String(document.SnapshotBase64));
            mutate(Assert.Single(snapshot.Players));
            var invalidResources = document with {
                SnapshotBase64 = Convert.ToBase64String(snapshot.ToByteArray()),
            };
            Assert.Throws<InvalidDataException>(() => destination.ImportPlayerSave(
                "player-a",
                System.Text.Json.JsonSerializer.Serialize(invalidResources)));
        }

        AssertRejected(player => player.Gold = (uint)int.MaxValue + 1U);
        AssertRejected(player => player.StashGold = (uint)int.MaxValue + 1U);
        AssertRejected(player => player.StatPoints = (uint)int.MaxValue + 1U);
    }

    [Fact]
    public void AuthoritativeSaveRejectsOverlappingStashFootprints()
    {
        var itemState = AuthoritativeItemState.Empty with {
            ItemType = 1,
            ItemIndex = 20,
            StableItemId = 920,
            InventoryWidth = 2,
            InventoryHeight = 1,
        };
        var source = new StoreSimulationExecutor(
            CreateCatalog(),
            startingGold: 0,
            startingStash: [
                new StashStoreItem(0, 0, 0, 0, 501, 1, 0, itemState),
                new StashStoreItem(0, 1, 0, 1, 502, 1, 0, itemState with {
                    StableItemId = 921,
                    ItemIndex = 21,
                }),
            ]);
        var destination = new StoreSimulationExecutor(CreateCatalog(), startingGold: 0);
        var sourceServer = new AuthoritativeCommandServer(source);
        Assert.Equal(CommandStatus.Accepted, sourceServer.Process("player-a", new Command {
            ClientSequence = 1,
            RequestedTick = 0,
            SetFriendlyModeRequested = new SetFriendlyModeRequested { FriendlyMode = true },
        }, 0).Status);

        Assert.Throws<InvalidDataException>(() => destination.ImportPlayerSave(
            "player-a",
            source.ExportPlayerSave("player-a")));
    }

    [Fact]
    public void AuthoritativeWorldRejectsImpossibleStartingPlacement()
    {
        var world = new AuthoritativeWorld();
        world.AddLevel(new AuthoritativeLevel(1, 2, 2, [0]));

        Assert.Throws<InvalidDataException>(() => new StoreSimulationExecutor(
            CreateCatalog(),
            startingGold: 0,
            startingLevelId: 1,
            startingWorld: world));
    }

    [Fact]
    public void AuthoritativeWorldRejectsOverlappingLiveEntities()
    {
        Assert.Throws<InvalidDataException>(() => new StoreSimulationExecutor(
            CreateCatalog(),
            startingGold: 0,
            startingCombatTargets: [new AuthoritativeCombatTarget(9, 0, 0, 10)],
            startingWorldItems: [new AuthoritativeWorldItem(20, 0, 0, 0, 42, 10, AuthoritativeItemState.Empty)]));
    }

    [Fact]
    public void AuthoritativeSaveStoreWritesAndReplacesOnlySafeSessionPaths()
    {
        var root = Path.Combine(Path.GetTempPath(), "devilution-save-tests", Guid.NewGuid().ToString("N"));
        try {
            var store = new AuthoritativeSaveStore(root);
            store.Save("player-a", "first");
            store.Save("player-a", "second");

            Assert.Equal("second", store.Load("player-a"));
            Assert.Empty(Directory.GetFiles(root, "*.tmp"));
            Assert.True(store.Delete("player-a"));
            Assert.Null(store.Load("player-a"));
            Assert.Throws<ArgumentException>(() => store.Save("../escape", "invalid"));
        } finally {
            if (Directory.Exists(root))
                Directory.Delete(root, recursive: true);
        }
    }

    private static StoreCatalog CreateCatalog(params StoreItem[] items)
    {
        var catalog = new StoreCatalog();
        catalog.AddStore(1, items);
        return catalog;
    }

    private static Command OpenStore(ulong clientSequence, uint storeId = 1)
    {
        return new Command {
            ClientSequence = clientSequence,
            RequestedTick = 10,
            OpenStoreRequested = new OpenStoreRequested { StoreId = storeId },
        };
    }

    private static Command Purchase(StoreSimulationExecutor executor, ulong clientSequence, uint slot, StoreItem? offer = null)
    {
        return new Command {
            ClientSequence = clientSequence,
            RequestedTick = 12,
            PurchaseRequested = new PurchaseRequested { StoreId = 1, StoreSlot = slot,
                OfferId = offer?.OfferId ?? executor.CreateSnapshot("player-a", executor.GetPlayerState("player-a").EntityId,
                    executor.GetSessionStateTick("player-a")).ActiveStore?.Items.FirstOrDefault(item => item.StoreSlot == slot)?.OfferId ?? string.Empty,
            },
        };
    }

    private static Command CloseStore(ulong clientSequence, ulong requestedTick)
    {
        return new Command {
            ClientSequence = clientSequence,
            RequestedTick = requestedTick,
            CloseStoreRequested = new CloseStoreRequested(),
        };
    }
}
