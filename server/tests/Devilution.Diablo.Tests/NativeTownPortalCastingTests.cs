using Devilution.Engine;
using Devilution.Tests;
using Xunit;

namespace Devilution.Diablo.Tests;

/** missiles.cpp AddTownPortal/ProcessTownPortal and players.cpp syncInitialPosition/ConsumeScroll. */
public sealed class NativeTownPortalCastingTests
{
    [Theory]
    [InlineData(9U)] [InlineData(12U)] [InlineData(13U)] [InlineData(16U)]
    public void ScrollCastWaitsForTheNativeFrameConsumesOnceAndKeepsItsPortalOpen(uint level)
    {
        var f = Create(level);
        Assert.True(f.Combat.Execute(f.Player, new DiabloCastIntent(39, 0, 52, 50, DiabloCastSourceKind.ConsumableItem,
            new(DiabloPlayerItemLocation.Inventory, 0, 2127)), 10, [f.Player]).Succeeded);
        var action = f.Player.CurrentAction!;
        Assert.Equal(DiabloPlayerCombatMode.Spell, f.Player.CombatMode);
        Assert.Single(f.Player.Inventory); Assert.Empty(f.World.Portals);
        f.Combat.AdvanceTick(action.EffectTick - 1, [f.Player]);
        Assert.Empty(f.World.Portals); Assert.Single(f.Player.Inventory);
        f.Combat.AdvanceTick(action.EffectTick, [f.Player]);
        var portal = Assert.Single(f.World.Portals.Values);
        Assert.Empty(f.Player.Inventory); Assert.Equal(0, f.Player.Mana);
        Assert.Equal((level, 52, 50), (portal.SourceLevelId, portal.SourcePositionX, portal.SourcePositionY));
        f.World.AdvancePortals(action.EffectTick + 1000);
        Assert.Equal(1U, portal.RemainingTicks);
    }

    [Theory]
    [InlineData(4U, false)]
    [InlineData(5U, true)]
    public void RecordedShrinePortalWarpsOnStandWithoutAnotherCommand(uint replayVersion, bool automatic)
    {
        var f = new NativeShrineTestFixture(7, 0, nativeMovement: true);
        f.World.AddLevel(new(0, 112, 112));
        var hero = DiabloPlayerTemplate.CreateDefault(0, 11648, 0, 7).CreatePlayer();
        (hero.EntityId, hero.PositionX, hero.PositionY, hero.Life, hero.CharacterLevel) = (1U, 55, 55, 9261, 18U);
        hero.CombatMode = DiabloPlayerCombatMode.GotHit;
        hero.CombatModeEndTick = 20319;
        var portal = new AuthoritativePortal(536870912, 7, 55, 55, 0, 57, 40) {
            OwnerEntityId = 1, Bidirectional = true, RemainingTicks = 1,
        };
        f.World.Portals.Add(portal.PortalId, portal);
        var combat = new DiabloCombatCommandProcessor(f.World, f.Spells, new(10, 1, 100), playerClasses: f.Classes,
            playerAnimations: f.Simulation.PlayerAnimations, worldCommands: f.Rules,
            useNativePlayerActionTiming: true) { SoundRandomReplayVersion = replayVersion };
        combat.AdvanceTick(20318, [hero]);
        Assert.Equal(7U, hero.LevelId);
        combat.AdvanceTick(20319, [hero]);
        if (automatic) {
            Assert.Equal((0U, 58, 41), (hero.LevelId, hero.PositionX, hero.PositionY));
            var action = Assert.IsType<AuthoritativePlayerActionState>(hero.CurrentAction);
            Assert.Equal(DiabloPlayerActionKind.LevelTransition, action.Kind);
            Assert.Equal(portal.PortalId, action.TargetEntityId);
        } else {
            Assert.Equal(7U, hero.LevelId);
            Assert.True(f.Rules.Execute(hero, new DiabloUsePortalIntent(portal.PortalId), 20319, [hero]).Succeeded);
        }
        Assert.Equal(1U, portal.RemainingTicks);
        Assert.Equal(9261, hero.Life);
    }

    [Theory]
    [InlineData(5U, false)] [InlineData(5U, true)]
    [InlineData(6U, false)] [InlineData(6U, true)]
    public void StandingPortalEntryPrecedesALaterMissileThatCanForceBlock(uint replayVersion, bool clocked)
    {
        var f = new NativeShrineTestFixture(7, 0, nativeMovement: true);
        f.World.AddLevel(new(0, 112, 112));
        var hero = Hero(7);
        (hero.PositionX, hero.PositionY) = (55, 55);
        hero.Attributes = PlayerAttributesState.Zero with { Dexterity = new(100, 100) };
        hero.Equipment.Add(new(5, 1, AuthoritativeItemState.Empty with { ItemType = 5, StatFlag = true }));
        Assert.True(f.Rules.ExecuteTownPortal(hero, 55, 55, 1, [hero]).Succeeded);
        var portal = Assert.Single(f.World.Portals.Values);
        var (x, y) = (portal.SourcePositionX, portal.SourcePositionY);
        (hero.PositionX, hero.PositionY) = (x, y);

        var source = new AuthoritativeCombatTarget(900, x - 1, y, 100, levelId: 7, minDamage: 8, maxDamage: 8, toHit: 255);
        var velocity = DeterministicGridVelocity.CalculateNative(x - 1, y, x, y, 32);
        var arrow = new AuthoritativeProjectile(0x80000000, source.EntityId, hero.EntityId, 0, 7, x - 1, y, x, y, 0,
            AuthoritativeDamageType.Physical, 0, 256, allowZeroSpellId: true) {
            Behavior = AuthoritativeProjectileBehavior.MonsterArrow, NativeMissileId = "Arrow", Speed = 32,
            VelocityX = velocity.X, VelocityY = velocity.Y,
            NativeMonsterMissile = AuthoritativeNativeMonsterMissileState.Create(AuthoritativeNativeMonsterMissileKind.Arrow, source),
        };
        f.World.Projectiles.Add(arrow.EntityId, arrow);
        var combat = new DiabloCombatCommandProcessor(f.World, f.Spells, new(10, 1, 100), new DeterministicLegacyRandom(0),
            playerClasses: f.Classes, playerAnimations: f.Simulation.PlayerAnimations, worldCommands: f.Rules,
            useNativePlayerActionTiming: true) { SoundRandomReplayVersion = replayVersion };

        if (clocked) combat.AdvanceTickWithCommands(2, [hero], _ => []);
        else combat.AdvanceTick(2, [hero]);
        if (replayVersion == 5) {
            Assert.Equal(7U, hero.LevelId);
            Assert.Equal(DiabloPlayerCombatMode.Block, hero.CombatMode);
        } else {
            Assert.Equal(0U, hero.LevelId);
            Assert.Equal(DiabloPlayerCombatMode.NewLevel, hero.CombatMode);
            Assert.Equal(portal.PortalId, hero.CurrentAction?.TargetEntityId);
        }
        Assert.Equal(hero.LifeMaximum, hero.Life);
    }

    [Fact]
    public void NativePlacementAllowsAMonsterButRejectsNonsolidObjectAndLiveMissileMarkers()
    {
        var f = Create(13); var hero = f.Player;
        f.World.CombatTargets.Add(900, new(900, 52, 50, 100, levelId: 13));
        Assert.True(f.Rules.ExecuteTownPortal(hero, 52, 50, 1, [hero]).Succeeded);
        Assert.Equal((52, 50), (Assert.Single(f.World.Portals.Values).SourcePositionX, Assert.Single(f.World.Portals.Values).SourcePositionY));
        f.World.Portals.Clear();
        f.World.Objects.Add(901, new(901, 9, 13, 52, 50, nativeObjectId: 9));
        Assert.True(f.Rules.ExecuteTownPortal(hero, 52, 50, 2, [hero]).Succeeded);
        Assert.NotEqual((52, 50), (Assert.Single(f.World.Portals.Values).SourcePositionX, Assert.Single(f.World.Portals.Values).SourcePositionY));
        f.World.Objects.Clear(); f.World.Portals.Clear();
        f.World.Projectiles.Add(902, new(902, 900, hero.EntityId, 1, 13, 52, 50, 52, 50, 1, AuthoritativeDamageType.Magic, 0, 50));
        Assert.True(f.Rules.ExecuteTownPortal(hero, 52, 50, 3, [hero]).Succeeded);
        Assert.NotEqual((52, 50), (Assert.Single(f.World.Portals.Values).SourcePositionX, Assert.Single(f.World.Portals.Values).SourcePositionY));
    }

    [Theory]
    [InlineData(1U, 1U, false)] [InlineData(2U, 2U, false)]
    [InlineData(3U, 3U, false)] [InlineData(4U, 4U, false)]
    [InlineData(2U, 1U, false)] [InlineData(1U, 1U, true)]
    public void NativeDungeonToTownArrivalSearchStartsSoutheastOfThePortal(uint travelerId, uint ownerId, bool blockedArrival)
    {
        // portal.cpp GetPortalLvlPos shifts every Town slot before players.cpp syncInitialPosition searches.
        var f = new NativeShrineTestFixture(13, 0, nativeMovement: true);
        f.World.AddLevel(new(0, 112, 112));
        var hero = Hero(13); hero.EntityId = travelerId; hero.PositionX = 60; hero.PositionY = 60;
        var townX = AuthoritativePortalRules.GetTownPositionX(ownerId);
        var portal = new AuthoritativePortal(999, 13, 60, 60, 0, townX, 40) {
            OwnerEntityId = ownerId, Bidirectional = true, RemainingTicks = 1,
        };
        f.World.Portals.Add(portal.PortalId, portal);
        var blocker = Hero(0); blocker.EntityId = 900; blocker.PositionX = townX + 1; blocker.PositionY = 41;
        var result = f.Rules.Execute(hero, new DiabloUsePortalIntent(portal.PortalId), 10,
            blockedArrival ? [hero, blocker] : [hero]);
        Assert.True(result.Succeeded, result.Failure?.ToString());
        Assert.Equal((0U, townX + (blockedArrival ? 2 : 1), 41), (hero.LevelId, hero.PositionX, hero.PositionY));
        Assert.Equal((hero.PositionX, hero.PositionY), (hero.FuturePositionX, hero.FuturePositionY));
        Assert.Same(portal, Assert.Single(f.World.Portals.Values));
        Assert.Equal((townX, 40), (portal.DestinationPositionX, portal.DestinationPositionY));
    }

    [Theory]
    [InlineData(false)] [InlineData(true)]
    public void NativeOwnerReturnFindsTheNativeFirstFreeEntryCellWhenAMonsterOccupiedItsPortal(bool dying)
    {
        var f = new NativeShrineTestFixture(13, 0, nativeMovement: true);
        var hero = Hero(0); hero.PositionX = 10; hero.PositionY = 10;
        f.World.Portals.Add(999, new(999, 13, 60, 60, 0, 10, 10) { OwnerEntityId = hero.EntityId, Bidirectional = true, RemainingTicks = 1 });
        var monster = new AuthoritativeCombatTarget(900, 60, 60, 100, levelId: 13, deathAnimationTicks: 10);
        f.World.CombatTargets.Add(900, monster);
        if (dying) monster.DefeatForDialogue();
        var result = f.Rules.Execute(hero, new DiabloUsePortalIntent(999), 10, [hero]);
        Assert.True(result.Succeeded, result.Failure?.ToString());
        Assert.Equal((13U, dying ? 60 : 61, 60), (hero.LevelId, hero.PositionX, hero.PositionY));
        Assert.Empty(f.World.Portals);
    }

    [Fact]
    public void AnActualProjectileHitInterruptsTheCastBeforeConsumptionAndTheScrollCanBeRetried()
    {
        var f = Create(13); var hero = f.Player;
        Assert.True(f.Combat.Execute(hero, new DiabloCastIntent(39, 0, 52, 50, DiabloCastSourceKind.ConsumableItem,
            new(DiabloPlayerItemLocation.Inventory, 0, 2127)), 10, [hero]).Succeeded);
        var source = new AuthoritativeCombatTarget(900, 48, 50, 100, levelId: 13, minDamage: 8, maxDamage: 8, toHit: 255);
        var velocity = DeterministicGridVelocity.CalculateNative(49, 50, 52, 50, 32);
        f.World.Projectiles.Add(903, new(903, source.EntityId, hero.EntityId, 0, 13, 49, 50, 52, 50, 0,
            AuthoritativeDamageType.Physical, 0, 256, allowZeroSpellId: true) {
                Behavior = AuthoritativeProjectileBehavior.MonsterArrow, NativeMissileId = "Arrow", Speed = 32,
                VelocityX = velocity.X, VelocityY = velocity.Y,
                NativeMonsterMissile = AuthoritativeNativeMonsterMissileState.Create(AuthoritativeNativeMonsterMissileKind.Arrow, source),
            });
        var effect = hero.CurrentAction!.EffectTick;
        for (ulong tick = 11; tick < effect && hero.CombatMode != DiabloPlayerCombatMode.GotHit; tick++) f.Combat.AdvanceTick(tick, [hero]);
        Assert.Equal(DiabloPlayerCombatMode.GotHit, hero.CombatMode); Assert.Null(hero.CurrentAction);
        f.Combat.AdvanceTick(30, [hero]);
        Assert.Empty(f.World.Portals); Assert.Single(hero.Inventory);
        Assert.True(f.Combat.Execute(hero, new DiabloCastIntent(39, 0, 52, 50, DiabloCastSourceKind.ConsumableItem,
            new(DiabloPlayerItemLocation.Inventory, 0, 2127)), 31, [hero]).Succeeded);
        f.Combat.AdvanceTick(hero.CurrentAction!.EffectTick, [hero]);
        Assert.Single(f.World.Portals); Assert.Empty(hero.Inventory);
    }

    [Fact]
    public void HealingDuringTheCastMayCompactTheInventoryWithoutLosingTheAdmittedScroll()
    {
        var f = Create(14); var hero = f.Player;
        var items = NativeShrineTestFixture.CreateProductionItemContent(true).Items;
        var potion = items.Generate(2181, 1);
        hero.Inventory.Insert(0, new(0, 0, 1, 150, 0, potion));
        hero.InventoryGrid[0] = 0; hero.InventoryGrid[1] = 1;
        hero.Life = 6400;
        Assert.True(f.Combat.Execute(hero, new DiabloCastIntent(39, 0, 52, 50, DiabloCastSourceKind.ConsumableItem,
            new(DiabloPlayerItemLocation.Inventory, 1, 2127)), 10, [hero]).Succeeded);
        var action = hero.CurrentAction!;
        var store = new DiabloStoreCommandProcessor(new StoreCatalog(), items: items);
        Assert.True(store.Execute(hero, new DiabloUseConsumableIntent(new(DiabloPlayerItemLocation.Inventory, 0, 2181)), 11).Succeeded);
        Assert.Equal(hero.LifeMaximum, hero.Life); Assert.Same(action, hero.CurrentAction);
        Assert.Equal(2127U, Assert.Single(hero.Inventory).State.StableItemId);
        f.Combat.AdvanceTick(action.EffectTick, [hero]);
        Assert.Single(f.World.Portals); Assert.Empty(hero.Inventory);
    }

    [Fact]
    public void InitialScrollAdmissionStillRejectsAStaleSlotWithoutSpendingAnything()
    {
        var f = Create(14);
        var result = f.Combat.Execute(f.Player, new DiabloCastIntent(39, 0, 52, 50, DiabloCastSourceKind.ConsumableItem,
            new(DiabloPlayerItemLocation.Inventory, 1, 2127)), 10, [f.Player]);
        Assert.False(result.Succeeded); Assert.Null(f.Player.CurrentAction);
        Assert.Empty(f.World.Portals); Assert.Single(f.Player.Inventory);
    }

    [Fact]
    public void NativePlacementAvoidsTheEightCellsAroundLevelTriggers()
    {
        var geometry = new AuthoritativeWorld();
        geometry.AddLevel(new(13, 112, 112)); geometry.AddLevel(new(14, 112, 112));
        geometry.AddWarpTarget(new(1, 13, 52, 50, 14, 20, 20));
        var world = new DiabloWorldState(geometry);
        var f = Create(13);
        var classes = AuthoritativePlayerClassCatalog.LoadTsv("classes.tsv", CatacombsAiNativeOracle.ReadShipped("classes.tsv"));
        var animations = AuthoritativePlayerAnimationCatalog.LoadTsv("class_animations.tsv", CatacombsAiNativeOracle.ReadShipped("class_animations.tsv"), classes);
        var rules = new DiabloWorldCommandProcessor(world, animations, useNativePlayerActionTiming: true);
        Assert.True(rules.ExecuteTownPortal(f.Player, 52, 50, 1, [f.Player]).Succeeded);
        var portal = Assert.Single(world.Portals.Values);
        Assert.Equal(2, Math.Max(Math.Abs(portal.SourcePositionX - 52), Math.Abs(portal.SourcePositionY - 50)));
    }

    private static (DiabloWorldState World, DiabloWorldCommandProcessor Rules, DiabloCombatCommandProcessor Combat, AuthoritativePlayerState Player) Create(uint level)
    {
        var classes = AuthoritativePlayerClassCatalog.LoadTsv("classes.tsv", CatacombsAiNativeOracle.ReadShipped("classes.tsv"));
        var animations = AuthoritativePlayerAnimationCatalog.LoadTsv("class_animations.tsv", CatacombsAiNativeOracle.ReadShipped("class_animations.tsv"), classes);
        var spells = new AuthoritativeSpellCatalog([new AuthoritativeSpellDefinition(39, 35, 0, 0, 0, 0) {
            Range = 112, DamageType = AuthoritativeDamageType.Magic, ProjectileBehavior = AuthoritativeProjectileBehavior.TownPortal, TownPortalSearchRadius = 5, TownPortalLifetime = 100,
        }]);
        var world = new DiabloWorldState(fallbackWidth: 112, fallbackHeight: 112);
        var rules = new DiabloWorldCommandProcessor(world, animations, useNativePlayerActionTiming: true);
        var combat = new DiabloCombatCommandProcessor(world, spells, new(10, 1, 100), playerClasses: classes,
            playerAnimations: animations, worldCommands: rules, useNativePlayerActionTiming: true);
        return (world, rules, combat, Hero(level));
    }
    private static AuthoritativePlayerState Hero(uint level)
    {
        var scroll = AuthoritativeItemState.Empty with { StableItemId = 2127, ItemType = 0, ItemIndex = 27, MiscId = 21,
            SpellId = 39, SpellSourceKind = DiabloItemSpellSourceKind.ConsumableItem, StatFlag = true };
        return new(0, 0, 12800, 0, 0, new(new(90, 90), new(10, 10), new(60, 60), new(80, 80)),
            [], [0, .. Enumerable.Repeat(-1, 39)], [], 50, 50, 12800, 1, level, 0, inventory: [new(0, 0, 7, 200, 0, scroll)]) { EntityId = 1 };
    }
}
