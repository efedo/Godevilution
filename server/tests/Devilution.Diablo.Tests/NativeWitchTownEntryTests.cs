using Devilution.Diablo;
using Devilution.Engine;
using Devilution.Tests;
using Xunit;

namespace Devilution.Diablo.Tests;

public sealed class NativeWitchTownEntryTests
{
    [Theory]
    [InlineData("stairs", false)] [InlineData("stairs", true)]
    [InlineData("warp", false)] [InlineData("warp", true)]
    [InlineData("portal", false)] [InlineData("portal", true)]
    [InlineData("restart", false)] [InlineData("restart", true)]
    [InlineData("town-restart", false)] [InlineData("town-restart", true)]
    public void EveryAcceptedTownEntrySpawnsWitchExactlyOnce(string entry, bool multiplayer)
    {
        var mode = multiplayer ? DiabloGameMode.Multiplayer : DiabloGameMode.SinglePlayer;
        var depth = entry == "warp" ? 5 : 1;
        var f = new NativeShrineTestFixture(depth, 0, mode: mode, productionItemBindings: true, nativeMovement: true);
        f.World.World!.AddLevel(new AuthoritativeLevel(0, 112, 112));
        f.World.RefreshProjectedGeometry();
        var catalog = new StoreCatalog();
        catalog.AddStore(2, [], AuthoritativeStoreRole.Witch);
        var random = new DiabloRandom(2588);
        var shop = new DiabloStoreCommandProcessor(catalog, random: random, items: f.Items, spells: f.Spells);
        shop.ConfigureNativeWitch(() => f.World.NativeItemRuntime, mode);
        var world = new DiabloWorldCommandProcessor(f.World, f.Simulation.PlayerAnimations, true, random: random);
        world.SetNativeStoreTransitionInvalidator(shop.InvalidateNativeStoreAfterCrossLevelTransition);
        var hero = new AuthoritativePlayerState(10000, 0, 3200, 0, 6400,
            new(new(50, 50), new(40, 40), new(45, 45), new(60, 60)), [], [], [], 79, 20, 6400, 1, 0, 0) { EntityId = 1 };
        Assert.True(shop.Execute(hero, new DiabloOpenStoreIntent(2), 0).Succeeded);
        Assert.True(shop.Execute(hero, new DiabloPurchaseIntent(2, 3), 0).Succeeded);
        Assert.DoesNotContain(catalog.GetItems(2, 1), item => item.StoreSlot == 3);
        Assert.True(shop.Execute(hero, new DiabloCloseStoreIntent(), 0).Succeeded);
        hero.MarkLevelVisited(8);
        hero.CharacterLevel = 20;
        hero.LevelId = entry == "town-restart" ? 0U : (uint)depth;
        hero.PositionX = 50; hero.PositionY = 51;
        var level = multiplayer ? 12 : 10;
        var expected = AuthoritativeCathedralThemeItemGenerator.SpawnWitch(random.State, level,
            f.ItemProfile.ItemCatalog, mode, new(MaximumManaBase: hero.BaseManaMaximum, MaximumLifeBase: hero.BaseLifeMaximum));

        DiabloWorldIntentResult result;
        if (entry is "restart" or "town-restart") {
            hero.Life = 0; hero.CombatMode = DiabloPlayerCombatMode.Death;
            result = world.Execute(hero, new DiabloRestartTownIntent(), 1, [hero]);
        } else if (entry == "portal") {
            f.World.Portals.Add(5, new(5, (uint)depth, 50, 51, 0, 79, 20) {
                OwnerEntityId = hero.EntityId, Bidirectional = true, RemainingTicks = 1,
            });
            result = world.Execute(hero, new DiabloUsePortalIntent(5), 1, [hero]);
        } else {
            f.World.World!.AddWarpTarget(new AuthoritativeWarpTarget(1001, (uint)depth, 50, 51, 0, 79, 20) {
                UnlocksTownWarp = entry == "warp" ? AuthoritativeTownWarpUnlocks.Catacombs : AuthoritativeTownWarpUnlocks.None,
            });
            result = world.ExecuteLevelTrigger(hero, 1, [hero]);
        }

        Assert.True(result.Succeeded, result.Failure?.ToString());
        Assert.Equal(0U, hero.LevelId);
        Assert.Equal(expected.FinalRandomState, random.State);
        Assert.Equal(level, catalog.CaptureAll().Single().PersonalStocks!.Single().GenerationLevel);
        var runtime = f.World.NativeItemRuntime!;
        var offers = expected.Items.Select((raw, index) => {
            var item = runtime.ProjectNativeItem(index, 0, raw.Seed, (uint)raw.IdentifiedValue, raw,
                runtime.GetContentBinding(raw.ItemIndex), f.ItemProfile.ContentInventoryDimensions);
            return new StoreItem((uint)index, item.ItemSeed, item.Price, item.State);
        }).ToArray();
        Assert.Equal(offers, catalog.GetItems(2, 1));
        // Configure/open/capture after the entry must not consume a second stock stream.
        shop.EnsureNativeWitchStock(hero);
        Assert.True(shop.Execute(hero, new DiabloOpenStoreIntent(2), 2).Succeeded);
        _ = shop.CaptureStoreItems(hero, 2);
        Assert.Equal(expected.FinalRandomState, random.State);
        Assert.Equal(offers, catalog.GetItems(2, 1));
    }

    [Fact]
    public void RefusedRestartDoesNotRefreshWitch()
    {
        var f = new NativeShrineTestFixture(1, 0, productionItemBindings: true, nativeMovement: true);
        var random = new DiabloRandom(2588);
        var catalog = new StoreCatalog(); catalog.AddStore(2, [], AuthoritativeStoreRole.Witch);
        var shop = new DiabloStoreCommandProcessor(catalog, random: random);
        shop.ConfigureNativeWitch(() => f.World.NativeItemRuntime, DiabloGameMode.SinglePlayer);
        var world = new DiabloWorldCommandProcessor(f.World, f.Simulation.PlayerAnimations, true, random: random);
        world.SetNativeStoreTransitionInvalidator(shop.InvalidateNativeStoreAfterCrossLevelTransition);
        var hero = new AuthoritativePlayerState(0, 0, 0, 0, 100,
            new(new(1, 1), new(1, 1), new(1, 1), new(1, 1)), [], [], [], 0, 0, 100, 1, 0, 0) { EntityId = 1 };
        var before = random.State;
        Assert.False(world.Execute(hero, new DiabloRestartTownIntent(), 1, [hero]).Succeeded);
        Assert.Equal(before, random.State);
        Assert.Null(catalog.CaptureAll().Single().PersonalStocks);
    }
}
