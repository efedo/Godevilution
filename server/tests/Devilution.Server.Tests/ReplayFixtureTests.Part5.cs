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
    public void GameplayMultiplayerSecondaryItemDropProjectsNativeParticipantState()
    {
        var path = Path.Combine(
            AppContext.BaseDirectory,
            "Fixtures",
            "gameplay-multiplayer-secondary-item-drop.json");
        var fixture = ReplayFixtureLoader.Load(File.ReadAllText(path));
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
            startingRandomSeed: checked((uint)fixture.RngSeed),
            gameMode: fixture.GameMode);

        var result = ReplayFixtureExecutor.Execute(
            fixture,
            executor,
            new AuthoritativeCommandServer(executor));

        var secondary = Assert.Single(
            result.FinalSnapshot.Players,
            player => player.EntityId == fixture.InitialState.SecondaryPlayer!.EntityId);
        Assert.Empty(secondary.Inventory);
        var worldItem = Assert.Single(result.FinalSnapshot.WorldItems);
        Assert.Equal(9001U, worldItem.ItemSeed);
        Assert.Equal(9901U, worldItem.State.StableItemId);
        Assert.Equal(4, worldItem.PositionX);
        Assert.Equal(5, worldItem.PositionY);
        Assert.Equal(
            fixture.Checkpoints.Select(checkpoint => checkpoint.StateSha256),
            result.Checkpoints.Select(checkpoint => checkpoint.ActualStateSha256));
    }

    [Fact]
    public void WarpFixtureMatchesNativeLevelTransitionAndVisitedState()
    {
        var fixture = LoadReplayFixture("gameplay-warp-resolution.json");
        var initial = fixture.InitialState;
        var world = new AuthoritativeWorld();
        world.AddLevel(new AuthoritativeLevel(initial.LevelId, 5, 5));
        world.AddLevel(new AuthoritativeLevel(initial.WarpTargetLevelId, 5, 5));
        world.AddWarpTarget(new AuthoritativeWarpTarget(
            initial.WarpId,
            initial.WarpSourceLevelId,
            initial.WarpTriggerX,
            initial.WarpTriggerY,
            initial.WarpTargetLevelId,
            initial.WarpTargetX,
            initial.WarpTargetY));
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
            startingWorld: world,
            startingSpells: spells,
            startingMemorizedSpells: initial.MemorizedSpells
                .Select(spell => new MemorizedSpellState(spell.SpellId, spell.Level))
                .ToArray(),
            startingRandomSeed: checked((uint)fixture.RngSeed));

        var result = ReplayFixtureExecutor.Execute(
            fixture,
            executor,
            new AuthoritativeCommandServer(executor));

        Assert.Equal([CommandStatus.Accepted], result.Results.Select(command => command.Status));
        var player = Assert.Single(result.FinalSnapshot.Players);
        Assert.Equal(initial.WarpTargetLevelId, player.LevelId);
        Assert.Equal((initial.WarpTargetX, initial.WarpTargetY), (player.PositionX, player.PositionY));
        Assert.Equal(initial.Mana - 35 * 64, player.Mana);
        Assert.Equal(
            [initial.LevelId, initial.WarpTargetLevelId],
            player.VisitedLevelIds);
        Assert.Equal(
            fixture.Checkpoints.Select(checkpoint => checkpoint.StateSha256),
            result.Checkpoints.Select(checkpoint => checkpoint.ActualStateSha256));
    }

    [Fact]
    public void GolemFixtureMatchesNativeSummonState()
    {
        var fixture = LoadReplayFixture("gameplay-golem-resolution.json");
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
            startingPositionX: initial.PositionX,
            startingPositionY: initial.PositionY,
            startingLevelId: initial.LevelId,
            startingCharacterLevel: initial.CharacterLevel,
            startingSpells: spells,
            startingMemorizedSpells: initial.MemorizedSpells
                .Select(spell => new MemorizedSpellState(spell.SpellId, spell.Level))
                .ToArray(),
            startingRandomSeed: checked((uint)fixture.RngSeed));

        var result = ReplayFixtureExecutor.Execute(
            fixture,
            executor,
            new AuthoritativeCommandServer(executor));

        Assert.Equal([CommandStatus.Accepted], result.Results.Select(command => command.Status));
        var player = Assert.Single(result.FinalSnapshot.Players);
        var golem = Assert.Single(result.FinalSnapshot.Monsters);
        Assert.Equal(initial.Mana - 94 * 64, player.Mana);
        Assert.Equal(0x80000000U, golem.EntityId);
        Assert.Equal(initial.LevelId, golem.LevelId);
        Assert.Equal(12, golem.PositionX);
        Assert.Equal(10, golem.PositionY);
        Assert.Equal(13354, golem.HitPoints);
        Assert.Equal(13354, golem.MaxHitPoints);
        Assert.Equal(854612, golem.HitPointsQ6);
        Assert.Equal(854612, golem.MaxHitPointsQ6);
        Assert.Equal(25, golem.ArmorClass);
        Assert.Equal(4, golem.MonsterLevel);
        Assert.Equal(20, golem.AttackDamage);
        Assert.Equal(12, golem.MinDamage);
        Assert.Equal(20, golem.MaxDamage);
        Assert.Equal(12, golem.MinDamageSpecial);
        Assert.Equal(20, golem.MaxDamageSpecial);
        Assert.Equal(1443805422U, golem.MonsterItemSeed);
        Assert.Equal(1058065735U, golem.MonsterAiSeed);
        Assert.True(golem.IsPlayerMinion);
        Assert.Equal(1U, golem.OwnerPlayerId);
        Assert.Equal(12, golem.DeathAnimationTicks);
        Assert.Equal(0, golem.DeathTicksRemaining);
        Assert.Equal("Golem", golem.NativeAi);
        Assert.Equal(
            fixture.Checkpoints.Select(checkpoint => checkpoint.StateSha256),
            result.Checkpoints.Select(checkpoint => checkpoint.ActualStateSha256));
    }

    [Fact]
    public void SecondaryGolemFixtureMatchesNativeSummonOwnerAndResources()
    {
        var fixture = LoadReplayFixture("gameplay-golem-secondary-summon.json");
        var initial = fixture.InitialState;
        var secondary = Assert.IsType<ReplaySecondaryPlayer>(initial.SecondaryPlayer);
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
            startingLevelId: initial.LevelId,
            startingAttributes: PlayerAttributesState.Zero with {
                Magic = new PlayerAttributeState(initial.Magic, initial.Magic),
            },
            startingSpells: LoadBaseSpells(fixture),
            startingWorld: world,
            startingCombatRules: CreateReplayCombatRules(fixture),
            startingRandomSeed: checked((uint)fixture.RngSeed),
            gameMode: DiabloGameMode.Multiplayer);

        var result = ReplayFixtureExecutor.Execute(
            fixture,
            executor,
            new AuthoritativeCommandServer(executor));
        var primary = Assert.Single(result.FinalSnapshot.Players, player => player.EntityId == 1);
        var secondaryState = executor.GetPlayerState(secondary.Player);
        var golem = Assert.Single(result.FinalSnapshot.Monsters);

        Assert.Equal(CommandStatus.Accepted, Assert.Single(result.Results).Status);
        Assert.Equal(0UL, result.FinalSnapshot.Tick);
        Assert.Equal(fixture.Checkpoints.Select(checkpoint => checkpoint.StateSha256),
            result.Checkpoints.Select(checkpoint => checkpoint.ActualStateSha256));
        Assert.Equal(initial.Mana, primary.Mana);
        Assert.Equal(6752, secondaryState.Mana);
        Assert.Equal(16000, secondaryState.ManaMaximum);
        Assert.Equal((DiabloPlayerDirection)7, secondaryState.FacingDirection);
        Assert.Equal(0x80000000U, golem.EntityId);
        Assert.Equal(secondary.EntityId, golem.OwnerPlayerId);
        Assert.True(golem.IsPlayerMinion);
        Assert.Equal(initial.LevelId, golem.LevelId);
        Assert.Equal((13, 10), (golem.PositionX, golem.PositionY));
        Assert.Equal(10707, golem.HitPoints);
        Assert.Equal(10707, golem.MaxHitPoints);
        Assert.Equal(685226, golem.HitPointsQ6);
        Assert.Equal(685226, golem.MaxHitPointsQ6);
        Assert.Equal(25, golem.ArmorClass);
        Assert.Equal(12, golem.MonsterLevel);
        Assert.Equal(24, golem.AttackDamage);
        Assert.Equal(16, golem.MinDamage);
        Assert.Equal(24, golem.MaxDamage);
        Assert.Equal(16, golem.MinDamageSpecial);
        Assert.Equal(24, golem.MaxDamageSpecial);
        Assert.Equal(1443805422U, golem.MonsterItemSeed);
        Assert.Equal(1058065735U, golem.MonsterAiSeed);
        Assert.Equal(12, golem.DeathAnimationTicks);
        Assert.Equal("Golem", golem.NativeAi);
        Assert.Equal(1058065735U, result.FinalSnapshot.RandomState);
    }

    [Fact]
    public void JesterFireboltFixtureMatchesNativeDispatchState()
    {
        var fixture = LoadReplayFixture("gameplay-jester-firebolt-resolution.json");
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
            startingPositionX: initial.PositionX,
            startingPositionY: initial.PositionY,
            startingLevelId: initial.LevelId,
            startingCharacterLevel: initial.CharacterLevel,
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

        Assert.Equal([CommandStatus.Accepted], result.Results.Select(command => command.Status));
        var player = Assert.Single(result.FinalSnapshot.Players);
        var projectile = Assert.Single(result.FinalSnapshot.Projectiles);
        Assert.Equal(912, player.Mana);
        Assert.Equal(1U, projectile.SpellId);
        Assert.Equal((int)AuthoritativeProjectileBehavior.Firebolt, (int)projectile.Behavior);
        Assert.Equal(0, (int)projectile.PositionX);
        Assert.Equal(0, (int)projectile.PositionY);
        Assert.Equal(4, (int)projectile.TargetX);
        Assert.Equal(0, (int)projectile.TargetY);
        Assert.Equal(13, (int)projectile.Damage);
        Assert.Equal(256U, (uint)projectile.RemainingTicks);
        Assert.Equal(22695478U, result.FinalSnapshot.RandomState);
        Assert.Equal(
            fixture.Checkpoints.Select(checkpoint => checkpoint.StateSha256),
            result.Checkpoints.Select(checkpoint => checkpoint.ActualStateSha256));
    }

    [Fact]
    public void TownPortalFixtureMatchesNativeDynamicPortalState()
    {
        var fixture = LoadReplayFixture("gameplay-town-portal-resolution.json");
        var initial = fixture.InitialState;
        var spells = LoadBaseSpells(fixture);
        var world = new AuthoritativeWorld();
        world.AddLevel(new AuthoritativeLevel(0, 80, 80));
        world.AddLevel(new AuthoritativeLevel(initial.LevelId, 80, 80));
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
            startingSpells: spells,
            startingMemorizedSpells: initial.MemorizedSpells
                .Select(spell => new MemorizedSpellState(spell.SpellId, spell.Level))
                .ToArray(),
            startingRandomSeed: checked((uint)fixture.RngSeed));

        var result = ReplayFixtureExecutor.Execute(
            fixture,
            executor,
            new AuthoritativeCommandServer(executor));

        Assert.Equal([CommandStatus.Accepted], result.Results.Select(command => command.Status));
        var player = Assert.Single(result.FinalSnapshot.Players);
        var portal = Assert.Single(result.FinalSnapshot.Portals);
        Assert.Equal(1952, player.Mana);
        Assert.Equal(0x20000000U, portal.PortalId);
        Assert.Equal(initial.LevelId, portal.SourceLevelId);
        Assert.Equal(4, portal.SourcePositionX);
        Assert.Equal(2, portal.SourcePositionY);
        Assert.Equal(0U, portal.DestinationLevelId);
        Assert.Equal(57, portal.DestinationPositionX);
        Assert.Equal(40, portal.DestinationPositionY);
        Assert.Equal(100U, portal.RemainingTicks);
        Assert.Equal(1U, portal.OwnerEntityId);
        Assert.True(portal.Bidirectional);
        Assert.Equal(
            fixture.Checkpoints.Select(checkpoint => checkpoint.StateSha256),
            result.Checkpoints.Select(checkpoint => checkpoint.ActualStateSha256));
    }

    [Fact]
    public void TelekinesisWorldItemFixtureMatchesNativePickupAndManaCost()
    {
        var fixture = LoadReplayFixture("gameplay-telekinesis-world-item.json");
        var initial = fixture.InitialState;
        var spells = LoadBaseSpells(fixture);
        var world = new AuthoritativeWorld();
        world.AddLevel(new AuthoritativeLevel(initial.LevelId, 40, 40));
        var itemState = AuthoritativeItemState.Empty with {
            ItemType = 1,
            ItemIndex = 1,
            StableItemId = 9916,
            Value = checked((int)initial.WorldItemPrice),
            IdentifiedValue = checked((int)initial.WorldItemPrice),
            StatFlag = true,
        };
        var executor = new StoreSimulationExecutor(
            new StoreCatalog(),
            initial.Gold,
            initial.Experience,
            initial.Life,
            initial.Mana,
            startingLifeMaximum: initial.Life,
            startingManaMaximum: initial.ManaMaximum,
            startingPositionX: initial.PositionX,
            startingPositionY: initial.PositionY,
            startingLevelId: initial.LevelId,
            startingInventoryGrid: Enumerable.Repeat(-1, 40).ToArray(),
            startingWorld: world,
            startingWorldItems: [new AuthoritativeWorldItem(
                initial.WorldItemEntityId,
                initial.LevelId,
                initial.PositionX + 1,
                initial.PositionY,
                initial.WorldItemSeed,
                initial.WorldItemPrice,
                itemState)],
            startingSpells: spells,
            startingMemorizedSpells: initial.MemorizedSpells
                .Select(spell => new MemorizedSpellState(spell.SpellId, spell.Level))
                .ToArray(),
            startingRandomSeed: checked((uint)fixture.RngSeed));

        var result = ReplayFixtureExecutor.Execute(
            fixture,
            executor,
            new AuthoritativeCommandServer(executor));

        Assert.Equal(CommandStatus.Accepted, Assert.Single(result.Results).Status);
        var player = Assert.Single(result.FinalSnapshot.Players);
        Assert.Equal(1168, player.Mana);
        Assert.Empty(result.FinalSnapshot.WorldItems);
        Assert.Equal(initial.WorldItemSeed, Assert.Single(player.Inventory).ItemSeed);
        Assert.Equal(
            fixture.Checkpoints.Select(checkpoint => checkpoint.StateSha256),
            result.Checkpoints.Select(checkpoint => checkpoint.ActualStateSha256));
    }

    [Fact]
    public void TelekinesisObjectFixtureMatchesNativeActivationAndManaCost()
    {
        var fixture = LoadReplayFixture("gameplay-telekinesis-object.json");
        var initial = fixture.InitialState;
        var spells = LoadBaseSpells(fixture);
        var world = new AuthoritativeWorld();
        world.AddLevel(new AuthoritativeLevel(initial.LevelId, 40, 40));
        var executor = new StoreSimulationExecutor(
            new StoreCatalog(),
            initial.Gold,
            initial.Experience,
            initial.Life,
            initial.Mana,
            startingLifeMaximum: initial.Life,
            startingManaMaximum: initial.ManaMaximum,
            startingPositionX: initial.PositionX,
            startingPositionY: initial.PositionY,
            startingLevelId: initial.LevelId,
            startingWorld: world,
            startingObjects: [new AuthoritativeWorldObject(
                initial.ObjectEntityId,
                initial.ObjectId,
                initial.LevelId,
                initial.ObjectPositionX,
                initial.ObjectPositionY,
                questId: initial.ObjectQuestId,
                effectKind: (AuthoritativeObjectEffectKind)initial.ObjectEffectKind,
                effectAmount: initial.ObjectEffectAmount)],
            startingSpells: spells,
            startingMemorizedSpells: initial.MemorizedSpells
                .Select(spell => new MemorizedSpellState(spell.SpellId, spell.Level))
                .ToArray(),
            startingRandomSeed: checked((uint)fixture.RngSeed));

        var result = ReplayFixtureExecutor.Execute(
            fixture,
            executor,
            new AuthoritativeCommandServer(executor));

        Assert.Equal(CommandStatus.Accepted, Assert.Single(result.Results).Status);
        Assert.True(Assert.Single(result.FinalSnapshot.Objects).Activated);
        Assert.Equal(25U, Assert.Single(result.FinalSnapshot.Players).Experience);
        Assert.Equal(1168, Assert.Single(result.FinalSnapshot.Players).Mana);
        Assert.Equal(
            fixture.Checkpoints.Select(checkpoint => checkpoint.StateSha256),
            result.Checkpoints.Select(checkpoint => checkpoint.ActualStateSha256));
    }

    [Fact]
    public void TelekinesisMonsterFixtureMatchesNativeKnockbackAndManaCost()
    {
        var fixture = LoadReplayFixture("gameplay-telekinesis-monster-knockback.json");
        var initial = fixture.InitialState;
        var spells = LoadBaseSpells(fixture);
        var target = new AuthoritativeCombatTarget(
            initial.CombatTargetEntityId,
            initial.CombatTargetPositionX,
            initial.CombatTargetPositionY,
            initial.CombatTargetHitPoints,
            maxHitPoints: initial.CombatTargetMaxHitPoints,
            levelId: initial.CombatTargetLevelId,
            aggroRange: initial.CombatTargetAggroRange,
            futurePositionX: initial.CombatTargetFuturePositionX,
            futurePositionY: initial.CombatTargetFuturePositionY);
        var executor = new StoreSimulationExecutor(
            new StoreCatalog(),
            initial.Gold,
            initial.Experience,
            initial.Life,
            initial.Mana,
            startingLifeMaximum: initial.Life,
            startingManaMaximum: initial.ManaMaximum,
            startingPositionX: initial.PositionX,
            startingPositionY: initial.PositionY,
            startingLevelId: initial.LevelId,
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

        Assert.Equal(CommandStatus.Accepted, Assert.Single(result.Results).Status);
        var monster = Assert.Single(result.FinalSnapshot.Monsters);
        Assert.Equal((2, 0), (monster.PositionX, monster.PositionY));
        Assert.False(monster.Moving);
        Assert.Equal(1168, Assert.Single(result.FinalSnapshot.Players).Mana);
        Assert.Equal(
            fixture.Checkpoints.Select(checkpoint => checkpoint.StateSha256),
            result.Checkpoints.Select(checkpoint => checkpoint.ActualStateSha256));
    }

    [Fact]
    public void TelekinesisInvalidTargetFixturePreservesWorldItemAndMana()
    {
        var fixture = LoadReplayFixture("gameplay-telekinesis-invalid-target.json");
        var initial = fixture.InitialState;
        var spells = LoadBaseSpells(fixture);
        var world = new AuthoritativeWorld();
        world.AddLevel(new AuthoritativeLevel(initial.LevelId, 40, 40));
        var itemState = AuthoritativeItemState.Empty with {
            ItemType = 1,
            ItemIndex = 1,
            StableItemId = 9916,
            StatFlag = true,
        };
        var executor = new StoreSimulationExecutor(
            new StoreCatalog(),
            initial.Gold,
            initial.Experience,
            initial.Life,
            initial.Mana,
            startingLifeMaximum: initial.Life,
            startingManaMaximum: initial.ManaMaximum,
            startingPositionX: initial.PositionX,
            startingPositionY: initial.PositionY,
            startingLevelId: initial.LevelId,
            startingInventoryGrid: Enumerable.Repeat(-1, 40).ToArray(),
            startingWorld: world,
            startingWorldItems: [new AuthoritativeWorldItem(
                initial.WorldItemEntityId,
                initial.LevelId,
                initial.PositionX + 1,
                initial.PositionY,
                initial.WorldItemSeed,
                initial.WorldItemPrice,
                itemState)],
            startingSpells: spells,
            startingMemorizedSpells: initial.MemorizedSpells
                .Select(spell => new MemorizedSpellState(spell.SpellId, spell.Level))
                .ToArray(),
            startingRandomSeed: checked((uint)fixture.RngSeed));

        var result = ReplayFixtureExecutor.Execute(
            fixture,
            executor,
            new AuthoritativeCommandServer(executor));

        var command = Assert.Single(result.Results);
        Assert.Equal(CommandStatus.Rejected, command.Status);
        Assert.Equal(CommandRejectReason.InvalidTarget, command.RejectReason);
        Assert.Equal(initial.Mana, Assert.Single(result.FinalSnapshot.Players).Mana);
        Assert.Single(result.FinalSnapshot.WorldItems);
        Assert.Equal(
            fixture.Checkpoints.Select(checkpoint => checkpoint.StateSha256),
            result.Checkpoints.Select(checkpoint => checkpoint.ActualStateSha256));
    }

    [Fact]
    public void TelekinesisInsufficientManaFixturePreservesWorldItemAndMana()
    {
        var fixture = LoadReplayFixture("gameplay-telekinesis-insufficient-mana.json");
        var initial = fixture.InitialState;
        var spells = LoadBaseSpells(fixture);
        var world = new AuthoritativeWorld();
        world.AddLevel(new AuthoritativeLevel(initial.LevelId, 40, 40));
        var itemState = AuthoritativeItemState.Empty with {
            ItemType = 1,
            ItemIndex = 1,
            StableItemId = 9916,
            StatFlag = true,
        };
        var executor = new StoreSimulationExecutor(
            new StoreCatalog(),
            initial.Gold,
            initial.Experience,
            initial.Life,
            initial.Mana,
            startingLifeMaximum: initial.Life,
            startingManaMaximum: initial.ManaMaximum,
            startingPositionX: initial.PositionX,
            startingPositionY: initial.PositionY,
            startingLevelId: initial.LevelId,
            startingInventoryGrid: Enumerable.Repeat(-1, 40).ToArray(),
            startingWorld: world,
            startingWorldItems: [new AuthoritativeWorldItem(
                initial.WorldItemEntityId,
                initial.LevelId,
                initial.PositionX + 1,
                initial.PositionY,
                initial.WorldItemSeed,
                initial.WorldItemPrice,
                itemState)],
            startingSpells: spells,
            startingMemorizedSpells: initial.MemorizedSpells
                .Select(spell => new MemorizedSpellState(spell.SpellId, spell.Level))
                .ToArray(),
            startingRandomSeed: checked((uint)fixture.RngSeed));

        var result = ReplayFixtureExecutor.Execute(
            fixture,
            executor,
            new AuthoritativeCommandServer(executor));

        var command = Assert.Single(result.Results);
        Assert.Equal(CommandStatus.Rejected, command.Status);
        Assert.Equal(CommandRejectReason.InsufficientResources, command.RejectReason);
        Assert.Equal(initial.Mana, Assert.Single(result.FinalSnapshot.Players).Mana);
        Assert.Single(result.FinalSnapshot.WorldItems);
        Assert.Equal(
            fixture.Checkpoints.Select(checkpoint => checkpoint.StateSha256),
            result.Checkpoints.Select(checkpoint => checkpoint.ActualStateSha256));
    }

    [Fact]
    public void TelekinesisUnmemorizedFixtureRejectsWithoutChangingWorldState()
    {
        var fixture = LoadReplayFixture("gameplay-telekinesis-unmemorized.json");
        var initial = fixture.InitialState;
        var spells = LoadBaseSpells(fixture);
        var world = new AuthoritativeWorld();
        world.AddLevel(new AuthoritativeLevel(initial.LevelId, 40, 40));
        var itemState = AuthoritativeItemState.Empty with {
            ItemType = 1,
            ItemIndex = 1,
            StableItemId = 9916,
            StatFlag = true,
        };
        var executor = new StoreSimulationExecutor(
            new StoreCatalog(),
            initial.Gold,
            initial.Experience,
            initial.Life,
            initial.Mana,
            startingLifeMaximum: initial.Life,
            startingManaMaximum: initial.ManaMaximum,
            startingPositionX: initial.PositionX,
            startingPositionY: initial.PositionY,
            startingLevelId: initial.LevelId,
            startingInventoryGrid: Enumerable.Repeat(-1, 40).ToArray(),
            startingWorld: world,
            startingWorldItems: [new AuthoritativeWorldItem(
                initial.WorldItemEntityId,
                initial.LevelId,
                initial.PositionX + 1,
                initial.PositionY,
                initial.WorldItemSeed,
                initial.WorldItemPrice,
                itemState)],
            startingSpells: spells,
            startingRandomSeed: checked((uint)fixture.RngSeed));

        var result = ReplayFixtureExecutor.Execute(
            fixture,
            executor,
            new AuthoritativeCommandServer(executor));

        var command = Assert.Single(result.Results);
        Assert.Equal(CommandStatus.Rejected, command.Status);
        Assert.Equal(CommandRejectReason.NotAllowed, command.RejectReason);
        Assert.Equal(initial.Mana, Assert.Single(result.FinalSnapshot.Players).Mana);
        Assert.Empty(result.FinalSnapshot.Players.Single().Inventory);
        Assert.Single(result.FinalSnapshot.WorldItems);
        Assert.Equal(
            fixture.Checkpoints.Select(checkpoint => checkpoint.StateSha256),
            result.Checkpoints.Select(checkpoint => checkpoint.ActualStateSha256));
    }

    [Fact]
    public void CounselorDelayFixtureMatchesNativeState()
    {
        var fixture = LoadReplayFixture("gameplay-counselor-delay.json");
        var executor = CreateCounselorExecutor(fixture);
        var result = ReplayFixtureExecutor.Execute(
            fixture,
            executor,
            new AuthoritativeCommandServer(executor));

        Assert.Equal(CommandStatus.Accepted, Assert.Single(result.Results).Status);
        var monster = Assert.Single(result.FinalSnapshot.Monsters);
        Assert.Equal((1, 0), (monster.PositionX, monster.PositionY));
        Assert.False(monster.Moving);
        Assert.Equal(8, monster.CounselorDelayTicks);
        Assert.Equal(0, monster.CounselorRetreatTicks);
        Assert.Equal(
            fixture.Checkpoints.Select(checkpoint => checkpoint.StateSha256),
            result.Checkpoints.Select(checkpoint => checkpoint.ActualStateSha256));
    }

    [Fact]
    public void CounselorRetreatFixtureMatchesNativeMovementAndCountdown()
    {
        var fixture = LoadReplayFixture("gameplay-counselor-retreat.json");
        var executor = CreateCounselorExecutor(fixture);
        var result = ReplayFixtureExecutor.Execute(
            fixture,
            executor,
            new AuthoritativeCommandServer(executor));

        Assert.Equal(CommandStatus.Accepted, Assert.Single(result.Results).Status);
        var monster = Assert.Single(result.FinalSnapshot.Monsters);
        Assert.Equal((3, 0), (monster.PositionX, monster.PositionY));
        Assert.True(monster.Moving);
        Assert.Equal((4, 0), (monster.FuturePositionX, monster.FuturePositionY));
        Assert.Equal(1, monster.CounselorRetreatTicks);
        Assert.Equal(0, monster.CounselorDelayTicks);
        Assert.Equal(
            fixture.Checkpoints.Select(checkpoint => checkpoint.StateSha256),
            result.Checkpoints.Select(checkpoint => checkpoint.ActualStateSha256));
    }

    [Fact]
    public void CounselorMultiplayerTargetSelectionMatchesNative()
    {
        var fixture = LoadReplayFixture("gameplay-counselor-multiplayer-target.json");
        var executor = CreateCounselorExecutor(fixture);
        var result = ReplayFixtureExecutor.Execute(
            fixture,
            executor,
            new AuthoritativeCommandServer(executor));
        var monster = Assert.Single(result.FinalSnapshot.Monsters);
        var primary = Assert.Single(result.FinalSnapshot.Players, player => player.EntityId == 1);
        var secondary = Assert.Single(result.FinalSnapshot.Players, player => player.EntityId == 8);

        Assert.Equal(CommandStatus.Accepted, Assert.Single(result.Results).Status);
        Assert.Equal(100, primary.Life);
        Assert.Equal((8, 0), (primary.PositionX, primary.PositionY));
        Assert.Equal(100, secondary.Life);
        Assert.Equal((1, 0), (secondary.PositionX, secondary.PositionY));
        Assert.Equal((0, 0), (monster.PositionX, monster.PositionY));
        Assert.False(monster.Moving);
        Assert.Equal(8, monster.CounselorDelayTicks);
        Assert.Equal(0, monster.CounselorRetreatTicks);
        Assert.Equal(
            fixture.Checkpoints.Select(checkpoint => checkpoint.StateSha256),
            result.Checkpoints.Select(checkpoint => checkpoint.ActualStateSha256));
    }

    [Fact]
    public void CounselorAutonomousMultiplayerSeededDelayMatchesNativeAiStream()
    {
        var fixture = LoadReplayFixture("gameplay-counselor-autonomous-multiplayer.json");
        var executor = CreateCounselorExecutor(fixture, useSeededState: true);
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
        Assert.Equal((0, 0), (monster.PositionX, monster.PositionY));
        Assert.False(monster.Moving);
        Assert.Equal(10, monster.CounselorDelayTicks);
        Assert.Equal(0, monster.CounselorRetreatTicks);
        Assert.Equal(
            fixture.Checkpoints.Select(checkpoint => checkpoint.StateSha256),
            result.Checkpoints.Select(checkpoint => checkpoint.ActualStateSha256));
    }

    [Fact]
    public void ZharMultiplayerTargetSelectionMatchesNativeCounselorAlias()
    {
        var fixture = LoadReplayFixture("gameplay-zhar-multiplayer-target.json");
        var executor = CreateCounselorExecutor(fixture);
        var result = ReplayFixtureExecutor.Execute(
            fixture,
            executor,
            new AuthoritativeCommandServer(executor));
        var monster = Assert.Single(result.FinalSnapshot.Monsters);
        var primary = Assert.Single(result.FinalSnapshot.Players, player => player.EntityId == 1);
        var secondary = Assert.Single(result.FinalSnapshot.Players, player => player.EntityId == 8);

        Assert.Equal(CommandStatus.Accepted, Assert.Single(result.Results).Status);
        Assert.Equal(100, primary.Life);
        Assert.Equal((8, 0), (primary.PositionX, primary.PositionY));
        Assert.Equal(100, secondary.Life);
        Assert.Equal((1, 0), (secondary.PositionX, secondary.PositionY));
        Assert.Equal((0, 0), (monster.PositionX, monster.PositionY));
        Assert.False(monster.Moving);
        Assert.Equal(8, monster.CounselorDelayTicks);
        Assert.Equal(0, monster.CounselorRetreatTicks);
        Assert.Equal(
            fixture.Checkpoints.Select(checkpoint => checkpoint.StateSha256),
            result.Checkpoints.Select(checkpoint => checkpoint.ActualStateSha256));
    }

    [Fact]
    public void LazarusMultiplayerTargetSelectionMatchesNativeCounselorAlias()
    {
        var fixture = LoadReplayFixture("gameplay-lazarus-multiplayer-target.json");
        var executor = CreateCounselorExecutor(fixture);
        var result = ReplayFixtureExecutor.Execute(
            fixture,
            executor,
            new AuthoritativeCommandServer(executor));
        var monster = Assert.Single(result.FinalSnapshot.Monsters);
        var primary = Assert.Single(result.FinalSnapshot.Players, player => player.EntityId == 1);
        var secondary = Assert.Single(result.FinalSnapshot.Players, player => player.EntityId == 8);

        Assert.Equal(CommandStatus.Accepted, Assert.Single(result.Results).Status);
        Assert.Equal(100, primary.Life);
        Assert.Equal((8, 0), (primary.PositionX, primary.PositionY));
        Assert.Equal(100, secondary.Life);
        Assert.Equal((1, 0), (secondary.PositionX, secondary.PositionY));
        Assert.Equal((0, 0), (monster.PositionX, monster.PositionY));
        Assert.False(monster.Moving);
        Assert.Equal(8, monster.CounselorDelayTicks);
        Assert.Equal(0, monster.CounselorRetreatTicks);
        Assert.Equal(
            fixture.Checkpoints.Select(checkpoint => checkpoint.StateSha256),
            result.Checkpoints.Select(checkpoint => checkpoint.ActualStateSha256));
    }

    [Fact]
    public void LachdananRemainsNonCombatDuringReplay()
    {
        var fixture = LoadReplayFixture("gameplay-lachdanan-non-combat.json");
        var executor = CreateCounselorExecutor(fixture);
        var result = ReplayFixtureExecutor.Execute(
            fixture,
            executor,
            new AuthoritativeCommandServer(executor));
        var monster = Assert.Single(result.FinalSnapshot.Monsters);

        Assert.Equal(CommandStatus.Accepted, Assert.Single(result.Results).Status);
        Assert.Equal("Lachdanan", monster.NativeAi);
        Assert.Equal((0, 0), (monster.PositionX, monster.PositionY));
        Assert.False(monster.Moving);
        Assert.Equal(20, monster.HitPoints);
        Assert.Equal(
            fixture.Checkpoints.Select(checkpoint => checkpoint.StateSha256),
            result.Checkpoints.Select(checkpoint => checkpoint.ActualStateSha256));
    }

    [Fact]
    public void FireManRemainsNonCombatDuringReplay()
    {
        var fixture = LoadReplayFixture("gameplay-fireman-non-combat.json");
        var executor = CreateCounselorExecutor(fixture);
        var result = ReplayFixtureExecutor.Execute(
            fixture,
            executor,
            new AuthoritativeCommandServer(executor));
        var monster = Assert.Single(result.FinalSnapshot.Monsters);

        Assert.Equal(CommandStatus.Accepted, Assert.Single(result.Results).Status);
        Assert.Equal("FireMan", monster.NativeAi);
        Assert.Equal((0, 0), (monster.PositionX, monster.PositionY));
        Assert.False(monster.Moving);
        Assert.Equal(20, monster.HitPoints);
        Assert.Equal(
            fixture.Checkpoints.Select(checkpoint => checkpoint.StateSha256),
            result.Checkpoints.Select(checkpoint => checkpoint.ActualStateSha256));
    }

    [Fact]
    public void GameplayMultiplayerSecondaryItemPickupMatchesNativeParticipantHash()
    {
        var path = Path.Combine(
            AppContext.BaseDirectory,
            "Fixtures",
            "gameplay-multiplayer-secondary-item-pickup.json");
        var fixture = ReplayFixtureLoader.Load(File.ReadAllText(path));
        var itemState = AuthoritativeItemState.Empty with {
            ItemType = 1,
            ItemIndex = 1,
            StableItemId = 9910,
            Value = checked((int)fixture.InitialState.WorldItemPrice),
            IdentifiedValue = checked((int)fixture.InitialState.WorldItemPrice),
            StatFlag = true,
        };
        var secondary = fixture.InitialState.SecondaryPlayer!;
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
            startingWorldItems: [new AuthoritativeWorldItem(
                fixture.InitialState.WorldItemEntityId,
                fixture.InitialState.LevelId,
                secondary.PositionX - 1,
                secondary.PositionY,
                fixture.InitialState.WorldItemSeed,
                fixture.InitialState.WorldItemPrice,
                itemState)],
            startingRandomSeed: checked((uint)fixture.RngSeed),
            gameMode: fixture.GameMode);

        var result = ReplayFixtureExecutor.Execute(
            fixture,
            executor,
            new AuthoritativeCommandServer(executor));

        Assert.Equal(2, result.Results.Count);
        Assert.Equal(CommandStatus.Accepted, result.Results[0].Status);
        Assert.Equal(CommandStatus.Rejected, result.Results[1].Status);
        Assert.Equal(CommandRejectReason.InvalidTarget, result.Results[1].RejectReason);
        var player = Assert.Single(
            result.FinalSnapshot.Players,
            candidate => candidate.EntityId == secondary.EntityId);
        var item = Assert.Single(player.Inventory);
        Assert.Equal(fixture.InitialState.WorldItemSeed, item.ItemSeed);
        Assert.Equal(9910U, item.State.StableItemId);
        Assert.Equal(1U, item.PurchasedAtTick);
        Assert.Empty(result.FinalSnapshot.WorldItems);
        Assert.Equal(
            fixture.Checkpoints.Select(checkpoint => checkpoint.StateSha256),
            result.Checkpoints.Select(checkpoint => checkpoint.ActualStateSha256));
    }

    [Fact]
    public void GameplayMultiplayerSecondaryItemPickupWithExistingItemMatchesNativeParticipantHash()
    {
        var path = Path.Combine(
            AppContext.BaseDirectory,
            "Fixtures",
            "gameplay-multiplayer-secondary-item-pickup-with-existing-item.json");
        var fixture = ReplayFixtureLoader.Load(File.ReadAllText(path));
        var itemState = AuthoritativeItemState.Empty with {
            ItemType = 1,
            ItemIndex = 1,
            StableItemId = 9911,
            Value = checked((int)fixture.InitialState.WorldItemPrice),
            IdentifiedValue = checked((int)fixture.InitialState.WorldItemPrice),
            StatFlag = true,
        };
        var secondary = fixture.InitialState.SecondaryPlayer!;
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
            startingWorldItems: [new AuthoritativeWorldItem(
                fixture.InitialState.WorldItemEntityId,
                fixture.InitialState.LevelId,
                secondary.PositionX - 1,
                secondary.PositionY,
                fixture.InitialState.WorldItemSeed,
                fixture.InitialState.WorldItemPrice,
                itemState)],
            startingRandomSeed: checked((uint)fixture.RngSeed),
            gameMode: fixture.GameMode);

        var result = ReplayFixtureExecutor.Execute(
            fixture,
            executor,
            new AuthoritativeCommandServer(executor));

        var player = Assert.Single(
            result.FinalSnapshot.Players,
            candidate => candidate.EntityId == secondary.EntityId);
        Assert.Equal(2, player.Inventory.Count);
        Assert.Equal(9003U, player.Inventory[0].ItemSeed);
        Assert.Equal(fixture.InitialState.WorldItemSeed, player.Inventory[1].ItemSeed);
        Assert.Equal(1U, player.Inventory[1].PurchasedAtTick);
        Assert.Empty(result.FinalSnapshot.WorldItems);
        Assert.Equal(
            fixture.Checkpoints.Select(checkpoint => checkpoint.StateSha256),
            result.Checkpoints.Select(checkpoint => checkpoint.ActualStateSha256));
    }

    [Fact]
    public void GameplayMultiplayerSecondaryItemPickupOverflowMatchesNativeParticipantHash()
    {
        var path = Path.Combine(
            AppContext.BaseDirectory,
            "Fixtures",
            "gameplay-multiplayer-secondary-item-pickup-overflow.json");
        var fixture = ReplayFixtureLoader.Load(File.ReadAllText(path));
        var itemState = AuthoritativeItemState.Empty with {
            ItemType = 1,
            ItemIndex = 1,
            StableItemId = 9912,
            Value = checked((int)fixture.InitialState.WorldItemPrice),
            IdentifiedValue = checked((int)fixture.InitialState.WorldItemPrice),
            StatFlag = true,
        };
        var secondary = fixture.InitialState.SecondaryPlayer!;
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
            startingWorldItems: [new AuthoritativeWorldItem(
                fixture.InitialState.WorldItemEntityId,
                fixture.InitialState.LevelId,
                secondary.PositionX - 1,
                secondary.PositionY,
                fixture.InitialState.WorldItemSeed,
                fixture.InitialState.WorldItemPrice,
                itemState)],
            startingRandomSeed: checked((uint)fixture.RngSeed),
            gameMode: fixture.GameMode);

        var result = ReplayFixtureExecutor.Execute(
            fixture,
            executor,
            new AuthoritativeCommandServer(executor));

        Assert.Equal(2, result.Results.Count);
        Assert.All(result.Results, command => Assert.Equal(CommandStatus.Accepted, command.Status));
        var player = Assert.Single(
            result.FinalSnapshot.Players,
            candidate => candidate.EntityId == secondary.EntityId);
        Assert.Equal(40, player.Inventory.Count);
        Assert.Null(player.HeldItem);
        var worldItem = Assert.Single(result.FinalSnapshot.WorldItems);
        Assert.Equal(0x40000000U, worldItem.EntityId);
        Assert.Equal(fixture.InitialState.WorldItemSeed, worldItem.ItemSeed);
        Assert.Equal((5, 6), (worldItem.PositionX, worldItem.PositionY));
        Assert.Equal(
            fixture.Checkpoints.Select(checkpoint => checkpoint.StateSha256),
            result.Checkpoints.Select(checkpoint => checkpoint.ActualStateSha256));
    }

    [Fact]
    public void GameplayMultiplayerSecondaryHeldItemPickupReplacesCursorAtPickupOrigin()
    {
        var path = Path.Combine(
            AppContext.BaseDirectory,
            "Fixtures",
            "gameplay-multiplayer-secondary-held-item-pickup-replacement.json");
        var fixture = ReplayFixtureLoader.Load(File.ReadAllText(path));
        var itemState = AuthoritativeItemState.Empty with {
            ItemType = 1,
            ItemIndex = 1,
            StableItemId = 9920,
            StatFlag = true,
        };
        var secondary = fixture.InitialState.SecondaryPlayer!;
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
            startingWorldItems: [new AuthoritativeWorldItem(
                fixture.InitialState.WorldItemEntityId,
                fixture.InitialState.LevelId,
                secondary.PositionX - 1,
                secondary.PositionY,
                fixture.InitialState.WorldItemSeed,
                fixture.InitialState.WorldItemPrice,
                itemState)],
            startingRandomSeed: checked((uint)fixture.RngSeed),
            gameMode: fixture.GameMode);

        var result = ReplayFixtureExecutor.Execute(
            fixture,
            executor,
            new AuthoritativeCommandServer(executor));

        var player = Assert.Single(
            result.FinalSnapshot.Players,
            candidate => candidate.EntityId == secondary.EntityId);
        var inventoryItem = Assert.Single(player.Inventory);
        var worldItem = Assert.Single(result.FinalSnapshot.WorldItems);
        Assert.Equal(CommandStatus.Accepted, Assert.Single(result.Results).Status);
        Assert.Null(player.HeldItem);
        Assert.Equal(fixture.InitialState.WorldItemSeed, inventoryItem.ItemSeed);
        Assert.Equal(9920U, inventoryItem.State.StableItemId);
        Assert.Equal(1U, inventoryItem.PurchasedAtTick);
        Assert.Equal(0x40000000U, worldItem.EntityId);
        Assert.Equal(9010U, worldItem.ItemSeed);
        Assert.Equal(9921U, worldItem.State.StableItemId);
        Assert.Equal(secondary.PositionX, worldItem.PositionX);
        Assert.Equal(secondary.PositionY, worldItem.PositionY);
        Assert.Equal(fixture.Checkpoints[0].StateSha256, result.Checkpoints[0].ActualStateSha256);
    }

    [Fact]
    public void GameplayMultiplayerSecondaryHeldItemPickupOnOccupiedTileIsRejected()
    {
        var path = Path.Combine(
            AppContext.BaseDirectory,
            "Fixtures",
            "gameplay-multiplayer-secondary-held-item-pickup-rejection.json");
        var fixture = ReplayFixtureLoader.Load(File.ReadAllText(path));
        var itemState = AuthoritativeItemState.Empty with {
            ItemType = 1,
            ItemIndex = 1,
            StableItemId = 9920,
            StatFlag = true,
        };
        var secondary = fixture.InitialState.SecondaryPlayer!;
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
            startingWorldItems: [new AuthoritativeWorldItem(
                fixture.InitialState.WorldItemEntityId,
                fixture.InitialState.LevelId,
                secondary.PositionX,
                secondary.PositionY + 1,
                fixture.InitialState.WorldItemSeed,
                fixture.InitialState.WorldItemPrice,
                itemState)],
            startingRandomSeed: checked((uint)fixture.RngSeed),
            gameMode: fixture.GameMode);

        var result = ReplayFixtureExecutor.Execute(
            fixture,
            executor,
            new AuthoritativeCommandServer(executor));

        var player = Assert.Single(
            result.FinalSnapshot.Players,
            candidate => candidate.EntityId == secondary.EntityId);
        var worldItem = Assert.Single(result.FinalSnapshot.WorldItems);
        Assert.Equal(2, result.Results.Count);
        Assert.Equal(CommandStatus.Accepted, result.Results[0].Status);
        Assert.Equal(CommandStatus.Rejected, result.Results[1].Status);
        Assert.Equal(CommandRejectReason.NotAllowed, result.Results[1].RejectReason);
        Assert.Equal(9010U, player.HeldItem?.ItemSeed);
        Assert.Equal(9921U, player.HeldItem?.State.StableItemId);
        Assert.Equal(fixture.InitialState.WorldItemSeed, worldItem.ItemSeed);
        Assert.Equal(9920U, worldItem.State.StableItemId);
        Assert.Equal(secondary.PositionX, player.PositionX);
        Assert.Equal(secondary.PositionY + 1, player.PositionY);
        Assert.Equal(
            fixture.Checkpoints.Select(checkpoint => checkpoint.StateSha256),
            result.Checkpoints.Select(checkpoint => checkpoint.ActualStateSha256));
    }

    [Fact]
    public void GameplayMultiplayerSecondaryGoldPickupMatchesNativeParticipantHash()
    {
        var path = Path.Combine(
            AppContext.BaseDirectory,
            "Fixtures",
            "gameplay-multiplayer-secondary-gold-pickup.json");
        var fixture = ReplayFixtureLoader.Load(File.ReadAllText(path));
        var itemState = AuthoritativeItemState.Empty with {
            ItemType = 11,
            ItemIndex = 0,
            StableItemId = 9913,
            Value = checked((int)fixture.InitialState.WorldItemPrice),
            IdentifiedValue = checked((int)fixture.InitialState.WorldItemPrice),
            StatFlag = true,
        };
        var secondary = fixture.InitialState.SecondaryPlayer!;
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
            startingWorldItems: [new AuthoritativeWorldItem(
                fixture.InitialState.WorldItemEntityId,
                fixture.InitialState.LevelId,
                secondary.PositionX - 1,
                secondary.PositionY,
                fixture.InitialState.WorldItemSeed,
                fixture.InitialState.WorldItemPrice,
                itemState)],
            startingRandomSeed: checked((uint)fixture.RngSeed),
            gameMode: fixture.GameMode);

        var result = ReplayFixtureExecutor.Execute(
            fixture,
            executor,
            new AuthoritativeCommandServer(executor));

        var player = Assert.Single(
            result.FinalSnapshot.Players,
            candidate => candidate.EntityId == secondary.EntityId);
        Assert.Equal(
            secondary.Gold + fixture.InitialState.WorldItemPrice,
            player.Gold);
        Assert.Empty(player.Inventory);
        Assert.Null(player.HeldItem);
        Assert.Empty(result.FinalSnapshot.WorldItems);
        Assert.Equal(
            fixture.Checkpoints.Select(checkpoint => checkpoint.StateSha256),
            result.Checkpoints.Select(checkpoint => checkpoint.ActualStateSha256));
    }

    [Fact]
    public void GameplayMultiplayerSecondaryGoldPickupRejectsMalformedStack()
    {
        var path = Path.Combine(
            AppContext.BaseDirectory,
            "Fixtures",
            "gameplay-multiplayer-secondary-gold-pickup-malformed.json");
        var fixture = ReplayFixtureLoader.Load(File.ReadAllText(path));
        var itemState = AuthoritativeItemState.Empty with {
            ItemType = 11,
            ItemIndex = 0,
            StableItemId = 9914,
            Value = checked((int)fixture.InitialState.WorldItemPrice),
            IdentifiedValue = checked((int)fixture.InitialState.WorldItemPrice - 1),
            StatFlag = true,
        };
        var secondary = fixture.InitialState.SecondaryPlayer!;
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
            startingWorldItems: [new AuthoritativeWorldItem(
                fixture.InitialState.WorldItemEntityId,
                fixture.InitialState.LevelId,
                secondary.PositionX - 1,
                secondary.PositionY,
                fixture.InitialState.WorldItemSeed,
                fixture.InitialState.WorldItemPrice,
                itemState)],
            startingRandomSeed: checked((uint)fixture.RngSeed),
            gameMode: fixture.GameMode);

        var result = ReplayFixtureExecutor.Execute(
            fixture,
            executor,
            new AuthoritativeCommandServer(executor));

        var player = Assert.Single(
            result.FinalSnapshot.Players,
            candidate => candidate.EntityId == secondary.EntityId);
        Assert.Equal(CommandStatus.Rejected, Assert.Single(result.Results).Status);
        Assert.Equal(CommandRejectReason.Malformed, result.Results[0].RejectReason);
        Assert.Equal(0U, player.Gold);
        Assert.Empty(player.Inventory);
        Assert.Null(player.HeldItem);
        Assert.Single(result.FinalSnapshot.WorldItems);
    }

    [Fact]
    public void GameplayMultiplayerSecondaryGoldPickupRejectsWalletOverflow()
    {
        var path = Path.Combine(
            AppContext.BaseDirectory,
            "Fixtures",
            "gameplay-multiplayer-secondary-gold-pickup-overflow.json");
        var fixture = ReplayFixtureLoader.Load(File.ReadAllText(path));
        var itemState = AuthoritativeItemState.Empty with {
            ItemType = 11,
            ItemIndex = 0,
            StableItemId = 9915,
            Value = checked((int)fixture.InitialState.WorldItemPrice),
            IdentifiedValue = checked((int)fixture.InitialState.WorldItemPrice),
            StatFlag = true,
        };
        var secondary = fixture.InitialState.SecondaryPlayer!;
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
            startingWorldItems: [new AuthoritativeWorldItem(
                fixture.InitialState.WorldItemEntityId,
                fixture.InitialState.LevelId,
                secondary.PositionX - 1,
                secondary.PositionY,
                fixture.InitialState.WorldItemSeed,
                fixture.InitialState.WorldItemPrice,
                itemState)],
            startingRandomSeed: checked((uint)fixture.RngSeed),
            gameMode: fixture.GameMode);

        var result = ReplayFixtureExecutor.Execute(
            fixture,
            executor,
            new AuthoritativeCommandServer(executor));

        var player = Assert.Single(
            result.FinalSnapshot.Players,
            candidate => candidate.EntityId == secondary.EntityId);
        Assert.Equal(CommandStatus.Rejected, Assert.Single(result.Results).Status);
        Assert.Equal(CommandRejectReason.Malformed, result.Results[0].RejectReason);
        Assert.Equal(secondary.Gold, player.Gold);
        Assert.Empty(player.Inventory);
        Assert.Null(player.HeldItem);
        Assert.Single(result.FinalSnapshot.WorldItems);
    }

    [Fact]
    public void GameplayMultiplayerSecondaryAttackMatchesNativeParticipantHash()
    {
        var path = Path.Combine(
            AppContext.BaseDirectory,
            "Fixtures",
            "gameplay-multiplayer-secondary-attack.json");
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

        Assert.Equal(CommandStatus.Accepted, Assert.Single(result.Results).Status);
        Assert.Equal(10, Assert.Single(result.FinalSnapshot.Monsters).HitPoints);
        Assert.Equal(640, Assert.Single(result.FinalSnapshot.Monsters).HitPointsQ6);
        Assert.Equal([1U, 8U], result.FinalSnapshot.Players.Select(player => player.EntityId));
        Assert.Equal(1UL, result.FinalSnapshot.Tick);
        Assert.Equal(
            fixture.Checkpoints.Select(checkpoint => checkpoint.StateSha256),
            result.Checkpoints.Select(checkpoint => checkpoint.ActualStateSha256));
    }

    [Fact]
    public void GameplayMonsterArrowResolutionMatchesNativeLifecycle()
    {
        var path = Path.Combine(
            AppContext.BaseDirectory,
            "Fixtures",
            "gameplay-monster-arrow-resolution.json");
        var fixture = ReplayFixtureLoader.Load(File.ReadAllText(path));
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
            startingRandomSeed: checked((uint)fixture.RngSeed));

        var result = ReplayFixtureExecutor.Execute(
            fixture,
            executor,
            new AuthoritativeCommandServer(executor));
        var player = Assert.Single(result.FinalSnapshot.Players);

        Assert.Equal(CommandStatus.Accepted, Assert.Single(result.Results).Status);
        Assert.Equal(96, player.Life);
        Assert.Empty(result.FinalSnapshot.Projectiles);
        Assert.Equal(3UL, result.FinalSnapshot.Tick);
        Assert.Equal(
            fixture.Checkpoints.Select(checkpoint => checkpoint.StateSha256),
            result.Checkpoints.Select(checkpoint => checkpoint.ActualStateSha256));
    }

    [Fact]
    public void HellfireBoneSpiritSecondaryWarriorBlocksAtClassChance()
    {
        var path = Path.Combine(
            AppContext.BaseDirectory,
            "Fixtures",
            "gameplay-bone-spirit-hellfire-secondary-warrior-block-chance.json");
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

}
