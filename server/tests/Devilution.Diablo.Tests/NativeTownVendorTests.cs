using Devilution.Diablo;
using Devilution.Engine;
using Devilution.Tests;
using Xunit;

namespace Devilution.Diablo.Tests;

/** Wirt (items.cpp SpawnBoy, stores.cpp BoyEnter/BoyBuyEnter) and Griswold's premium items (SpawnPremium, SmithBuyPItem). */
public sealed class NativeTownVendorTests
{
    private const uint Smith = 1, Witch = 2, Wirt = 3;
    // items.cpp itemLevelAdd.
    private static readonly int[] LevelAdd = [-1, -1, 0, 0, 1, 2];

    private static (NativeShrineTestFixture Fixture, StoreCatalog Catalog, DiabloStoreCommandProcessor Processor, DiabloRandom Random) Create(
        DiabloGameMode mode = DiabloGameMode.SinglePlayer)
    {
        var f = new NativeShrineTestFixture(1, 0, productionItemBindings: true);
        var stock = new StoreCatalog();
        stock.AddStore(Smith, [new(0, 42, 75)], AuthoritativeStoreRole.Smith);
        stock.AddStore(Witch, [new(0, 100, 120)], AuthoritativeStoreRole.Witch);
        stock.AddStore(Wirt, [new(0, 200, 200)], AuthoritativeStoreRole.Wirt);
        var random = new DiabloRandom(2588);
        var pricing = StoreServicePricing.Default.WithNativeStaffCosts(f.ItemProfile);
        var processor = new DiabloStoreCommandProcessor(stock, new DiabloStoreRules(pricing, f.Items, nativeRecharge: true),
            random: random, items: f.Items, spells: f.Spells);
        processor.ConfigureNativeWitch(() => f.World.NativeItemRuntime, mode);
        return (f, stock, processor, random);
    }

    private static AuthoritativePlayerState Hero(uint level = 1, uint gold = 100000) => new(gold, 0, 3200, 0, 6400,
        new(new(250, 250), new(250, 250), new(250, 250), new(250, 250)), [], [], [], 79, 20, 6400, 1, 0, 0) {
        EntityId = 1, CharacterLevel = level,
    };

    private static int CreateLevel(uint createInfo) => (int)(createInfo & 0x3F);

    private static AuthoritativeCathedralNativeItemDefinition Base(NativeShrineTestFixture f, int index)
        => f.ItemProfile.ItemCatalog.Items.Single(item => item.NativeItemIndex == index);

    [Theory]
    [InlineData(1, DiabloGameMode.SinglePlayer)] [InlineData(10, DiabloGameMode.SinglePlayer)]
    [InlineData(25, DiabloGameMode.SinglePlayer)] [InlineData(50, DiabloGameMode.SinglePlayer)]
    [InlineData(10, DiabloGameMode.Multiplayer)] [InlineData(40, DiabloGameMode.Multiplayer)]
    public void SpawnBoyFollowsNativeRules(int level, DiabloGameMode mode)
    {
        var f = new NativeShrineTestFixture(1, 0, productionItemBindings: true);
        var catalog = f.ItemProfile.ItemCatalog;
        foreach (var seed in new uint[] { 1, 2588, 77777, 4000000000 }) {
            var boy = AuthoritativeCathedralThemeItemGenerator.SpawnBoy(seed, level, false, 0, catalog, mode)!;
            var item = boy.Item;
            Assert.Equal(level / 2, boy.ItemLevel);
            Assert.Equal(level | 0x1000, item.CreateInfo);
            Assert.True(item.Identified);
            Assert.InRange(item.IdentifiedValue, 0, 90000);
            Assert.DoesNotContain(item.ItemType, new[] { 0, 10, 11 });
            if (mode == DiabloGameMode.Multiplayer) Assert.DoesNotContain(item.ItemType, new[] { 12, 13 });
            Assert.InRange(Base(f, item.ItemIndex).MinimumMonsterLevel, 0, level);
            Assert.Equal(boy, AuthoritativeCathedralThemeItemGenerator.SpawnBoy(seed, level, false, 0, catalog, mode));
            Assert.NotEqual(seed, boy.FinalRandomState);
        }
    }

    [Fact]
    public void SpawnBoyKeepsAnOfferUntilHalfTheCharacterLevelPassesItsLevel()
    {
        var catalog = new NativeShrineTestFixture(1, 0, productionItemBindings: true).ItemProfile.ItemCatalog;
        Assert.Null(AuthoritativeCathedralThemeItemGenerator.SpawnBoy(5, 10, true, 5, catalog, DiabloGameMode.SinglePlayer));
        Assert.Null(AuthoritativeCathedralThemeItemGenerator.SpawnBoy(5, 11, true, 5, catalog, DiabloGameMode.SinglePlayer));
        Assert.NotNull(AuthoritativeCathedralThemeItemGenerator.SpawnBoy(5, 12, true, 5, catalog, DiabloGameMode.SinglePlayer));
        // A bought offer leaves no item, so the next Town entry always spawns one.
        Assert.NotNull(AuthoritativeCathedralThemeItemGenerator.SpawnBoy(5, 10, false, 5, catalog, DiabloGameMode.SinglePlayer));
    }

    [Theory]
    [InlineData(DiabloGameMode.SinglePlayer)] [InlineData(DiabloGameMode.Multiplayer)]
    public void SpawnPremiumFillsSixSlotsAtTheNativeLevelsAndShiftsOnLevelUp(DiabloGameMode mode)
    {
        var f = new NativeShrineTestFixture(1, 0, productionItemBindings: true);
        var catalog = f.ItemProfile.ItemCatalog;
        var initial = AuthoritativeCathedralThemeItemGenerator.SpawnPremium(2588U, 1,
            Array.Empty<AuthoritativeCathedralInitialItemState>(), 1, raw => raw, catalog, mode);
        Assert.Equal(1, initial.ItemLevel);
        Assert.Equal(new[] { 1, 1, 1, 1, 2, 3 }, initial.Items.Select(item => CreateLevel(item.CreateInfo)));
        foreach (var item in initial.Items) {
            var level = CreateLevel(item.CreateInfo);
            Assert.True((item.CreateInfo & 0x800) != 0 && item.Identified);
            Assert.InRange(item.IdentifiedValue, 0, 140000);
            Assert.DoesNotContain(item.ItemType, new[] { 0, 10, 11 });
            if (mode == DiabloGameMode.Multiplayer) Assert.DoesNotContain(item.ItemType, new[] { 12, 13 });
            Assert.InRange(Base(f, item.ItemIndex).MinimumMonsterLevel, level / 4, level);
        }
        var raised = AuthoritativeCathedralThemeItemGenerator.SpawnPremium(initial.FinalRandomState, 3,
            initial.Items, 1, raw => raw, catalog, mode);
        Assert.Equal(3, raised.ItemLevel);
        // Two level-ups: slots 2-4 move to 0-2 and 5 to 4 each time; 3 and 5 are new.
        Assert.Equal(initial.Items[4], raised.Items[0]);
        Assert.Equal(initial.Items[5], raised.Items[2]);
        Assert.Equal(new[] { 2, 3, 4, 5 }, new[] { 1, 3, 4, 5 }.Select(slot => CreateLevel(raised.Items[slot].CreateInfo)));
        // The fill and the level-ups use one stream, as SetupTownStores does.
        var direct = AuthoritativeCathedralThemeItemGenerator.SpawnPremium(2588U, 3,
            Array.Empty<AuthoritativeCathedralInitialItemState>(), 1, raw => raw, catalog, mode);
        Assert.Equal(raised.Items, direct.Items);
        Assert.Equal(raised.FinalRandomState, direct.FinalRandomState);
        var kept = AuthoritativeCathedralThemeItemGenerator.SpawnPremium(9U, 3, raised.Items, 3, raw => raw, catalog, mode);
        Assert.Equal(raised.Items, kept.Items);
        Assert.Equal(9U, kept.FinalRandomState);
    }

    [Theory]
    [InlineData(0, 1)] [InlineData(2, 10)] [InlineData(5, 10)] [InlineData(5, 30)] [InlineData(0, 50)]
    public void ReplacePremiumRespawnsTheSlotAtTheCharacterLevel(int slot, int characterLevel)
    {
        var catalog = new NativeShrineTestFixture(1, 0, productionItemBindings: true).ItemProfile.ItemCatalog;
        var (item, _) = AuthoritativeCathedralThemeItemGenerator.ReplacePremium(31U, slot, characterLevel, catalog,
            DiabloGameMode.SinglePlayer);
        Assert.Equal(Math.Clamp(characterLevel + LevelAdd[slot], 1, 30), CreateLevel(item.CreateInfo));
    }

    [Fact]
    public void WirtChargesFiftyToLookSellsAtHalfAgainItsValueAndRestocksOnTownEntry()
    {
        var (_, catalog, p, random) = Create();
        var hero = Hero(level: 12);
        Assert.True(p.Execute(hero, new DiabloOpenStoreIntent(Wirt), 1).Succeeded);
        var offer = Assert.Single(p.CaptureStoreItems(hero, Wirt));
        var value = (uint)offer.State.IdentifiedValue;
        Assert.Equal(value + value / 2, offer.Price);
        Assert.Equal(12U | 0x1000, offer.State.CreateInfo);
        Assert.Equal(6, catalog.CaptureAll().Single(row => row.StoreId == Wirt).PersonalStocks!.Single().GenerationLevel);

        var gold = hero.Gold;
        Assert.True(p.Execute(hero, new DiabloViewStoreItemIntent(Wirt), 2).Succeeded);
        Assert.Equal(gold - 50, hero.Gold);
        Assert.Equal(DiabloRuleFailure.NotAllowed, p.Execute(hero, new DiabloViewStoreItemIntent(Smith), 3).Failure);

        var state = random.State;
        Assert.True(p.Execute(hero, new DiabloPurchaseIntent(Wirt, 0) { ExpectedOfferId = offer.OfferId }, 4).Succeeded);
        Assert.Equal(gold - 50 - offer.Price, hero.Gold);
        Assert.Equal(offer.ItemSeed, Assert.Single(hero.Inventory).ItemSeed);
        Assert.Equal(state, random.State);
        Assert.Empty(p.CaptureStoreItems(hero, Wirt));
        Assert.Equal(DiabloRuleFailure.InvalidTarget, p.Execute(hero, new DiabloViewStoreItemIntent(Wirt), 5).Failure);

        // Native SpawnBoy runs only on Town entry: reopening keeps him empty.
        Assert.True(p.Execute(hero, new DiabloCloseStoreIntent(), 6).Succeeded);
        Assert.True(p.Execute(hero, new DiabloOpenStoreIntent(Wirt), 7).Succeeded);
        Assert.Empty(p.CaptureStoreItems(hero, Wirt));
        p.InvalidateNativeStoreAfterCrossLevelTransition(hero, 1, 0);
        Assert.NotEqual(offer, Assert.Single(p.CaptureStoreItems(hero, Wirt)));
    }

    [Fact]
    public void WirtRefusesALookTheHeroCannotAfford()
    {
        var (_, _, p, _) = Create();
        var hero = Hero(gold: 49);
        Assert.True(p.Execute(hero, new DiabloOpenStoreIntent(Wirt), 1).Succeeded);
        Assert.Equal(DiabloRuleFailure.InsufficientResources, p.Execute(hero, new DiabloViewStoreItemIntent(Wirt), 2).Failure);
        Assert.Equal(49U, hero.Gold);
        Assert.True(p.WithholdsBoyItem(hero, Wirt));
    }

    [Fact]
    public void WirtsItemIsWithheldAndUnbuyableUntilThisVisitsLookIsPaidOnce()
    {
        var (_, catalog, p, _) = Create();
        var hero = Hero(level: 12);
        Assert.True(p.Execute(hero, new DiabloOpenStoreIntent(Wirt), 1).Succeeded);
        var offer = Assert.Single(p.CaptureStoreItems(hero, Wirt));
        Assert.True(p.WithholdsBoyItem(hero, Wirt));
        Assert.False(p.WithholdsBoyItem(hero, Smith));
        string State() => $"{hero.Gold}|{hero.Inventory.Count}|{catalog.GetItems(Wirt, hero.EntityId).Count}";

        // An unpaid purchase changes nothing.
        var before = State();
        Assert.Equal(DiabloRuleFailure.NotAllowed,
            p.Execute(hero, new DiabloPurchaseIntent(Wirt, 0) { ExpectedOfferId = offer.OfferId }, 2).Failure);
        Assert.Equal(before, State());

        // One look per visit: a repeat in the same visit is free.
        var gold = hero.Gold;
        Assert.True(p.Execute(hero, new DiabloViewStoreItemIntent(Wirt), 3).Succeeded);
        Assert.True(p.Execute(hero, new DiabloViewStoreItemIntent(Wirt), 4).Succeeded);
        Assert.Equal(gold - 50, hero.Gold);
        Assert.False(p.WithholdsBoyItem(hero, Wirt));

        // Closing ends the visit; the next look is charged again, as native BoyEnter is.
        Assert.True(p.Execute(hero, new DiabloCloseStoreIntent(), 5).Succeeded);
        Assert.True(p.Execute(hero, new DiabloOpenStoreIntent(Wirt), 6).Succeeded);
        Assert.True(p.WithholdsBoyItem(hero, Wirt));
        Assert.Equal(DiabloRuleFailure.NotAllowed,
            p.Execute(hero, new DiabloPurchaseIntent(Wirt, 0) { ExpectedOfferId = offer.OfferId }, 7).Failure);
        Assert.True(p.Execute(hero, new DiabloViewStoreItemIntent(Wirt), 8).Succeeded);
        Assert.Equal(gold - 100, hero.Gold);

        // Death and leaving Town reset the open store, which ends the paid visit.
        hero.ActiveStoreId = null;
        Assert.True(p.Execute(hero, new DiabloOpenStoreIntent(Wirt), 9).Succeeded);
        Assert.True(p.WithholdsBoyItem(hero, Wirt));
    }

    [Fact]
    public void AResumedHeroHasNotPaidForTheLook()
    {
        var (_, catalog, p, _) = Create();
        var hero = Hero(level: 12);
        Assert.True(p.Execute(hero, new DiabloOpenStoreIntent(Wirt), 1).Succeeded);
        Assert.True(p.Execute(hero, new DiabloViewStoreItemIntent(Wirt), 2).Succeeded);
        Assert.False(p.WithholdsBoyItem(hero, Wirt));
        // A cohort restore (disconnect and resume) rebuilds the stock, which ends the old session, and loads the
        // hero with the store still open but no runtime state; the restore then rebinds the session.
        catalog.RestoreAll(catalog.CaptureAll());
        Assert.Null(hero.ActiveStoreId);
        hero.ActiveStoreId = Wirt;
        p.BindStoreSession(hero);
        Assert.Equal(Wirt, hero.ActiveStoreId);
        Assert.True(p.WithholdsBoyItem(hero, Wirt));
        var gold = hero.Gold;
        Assert.True(p.Execute(hero, new DiabloViewStoreItemIntent(Wirt), 3).Succeeded);
        Assert.Equal(gold - 50, hero.Gold);
    }

    [Fact]
    public void OlderReplayRulesNeitherWithholdNorChargeForWirt()
    {
        var (_, _, p, _) = Create();
        p.UseNativeTownVendorStock = false;
        var hero = Hero();
        Assert.True(p.Execute(hero, new DiabloOpenStoreIntent(Wirt), 1).Succeeded);
        Assert.False(p.WithholdsBoyItem(hero, Wirt));
        Assert.True(p.Execute(hero, new DiabloPurchaseIntent(Wirt, 0), 2).Succeeded);
    }

    [Fact]
    public void OlderReplayRulesKeepTheAuthoredWirtStockNoPremiumAndTheRandomStream()
    {
        var (_, catalog, p, random) = Create();
        p.UseNativeTownVendorStock = false;
        var hero = Hero();
        Assert.True(p.Execute(hero, new DiabloOpenStoreIntent(Wirt), 1).Succeeded);
        Assert.Equal(200U, Assert.Single(p.CaptureStoreItems(hero, Wirt)).Price);
        Assert.Equal(DiabloRuleFailure.NotAllowed, p.Execute(hero, new DiabloViewStoreItemIntent(Wirt), 2).Failure);
        Assert.True(p.Execute(hero, new DiabloOpenStoreIntent(Smith), 3).Succeeded);
        Assert.Empty(p.CapturePremiumItems(hero, Smith));
        Assert.All(catalog.CaptureAll().Where(row => row.StoreId != Witch), row => {
            Assert.Null(row.PersonalStocks);
            Assert.Null(row.PremiumStocks);
        });
        // Only the Witch's stock drew from the stream, as before.
        var witchOnly = Create();
        witchOnly.Processor.UseNativeTownVendorStock = false;
        Assert.True(witchOnly.Processor.Execute(Hero(), new DiabloOpenStoreIntent(Witch), 1).Succeeded);
        Assert.Equal(witchOnly.Random.State, random.State);
    }

    [Fact]
    public void PremiumPurchasePaysTheValueUnidentifiesNormalItemsAndRespawnsTheSlot()
    {
        var (_, catalog, p, random) = Create();
        var hero = Hero(level: 10);
        Assert.True(p.Execute(hero, new DiabloOpenStoreIntent(Smith), 1).Succeeded);
        var premium = p.CapturePremiumItems(hero, Smith);
        Assert.Equal(new uint[] { 0, 1, 2, 3, 4, 5 }, premium.Select(item => item.StoreSlot));
        Assert.All(premium, item => Assert.Equal((uint)item.State.IdentifiedValue, item.Price));
        Assert.Equal(10, catalog.CaptureAll().Single(row => row.StoreId == Smith).PremiumStocks!.Single().GenerationLevel);
        var basic = p.CaptureStoreItems(hero, Smith);

        var bought = premium[2];
        var gold = hero.Gold;
        var before = random.State;
        Assert.True(p.Execute(hero, new DiabloPurchaseIntent(Smith, 2) { Premium = true, ExpectedOfferId = bought.OfferId }, 2).Succeeded);
        Assert.Equal(gold - bought.Price, hero.Gold);
        var owned = Assert.Single(hero.Inventory);
        Assert.Equal(bought.ItemSeed, owned.ItemSeed);
        Assert.Equal(bought.State.Magical != 0, owned.State.Identified);
        Assert.NotEqual(before, random.State);
        var after = p.CapturePremiumItems(hero, Smith);
        Assert.NotEqual(bought, after[2]);
        Assert.Equal(10 + LevelAdd[2], CreateLevel(after[2].State.CreateInfo));
        Assert.Equal(premium.Where(item => item.StoreSlot != 2), after.Where(item => item.StoreSlot != 2));
        Assert.Equal(basic, p.CaptureStoreItems(hero, Smith));
        Assert.Equal(Smith, hero.ActiveStoreId);

        // The old offer is gone, an unaffordable item is refused, and both leave the stock unchanged.
        Assert.Equal(DiabloRuleFailure.NotAllowed, p.Execute(hero,
            new DiabloPurchaseIntent(Smith, 2) { Premium = true, ExpectedOfferId = bought.OfferId }, 3).Failure);
        hero.Gold = after[3].Price - 1;
        Assert.Equal(DiabloRuleFailure.InsufficientResources, p.Execute(hero,
            new DiabloPurchaseIntent(Smith, 3) { Premium = true }, 4).Failure);
        Assert.Equal(after, p.CapturePremiumItems(hero, Smith));
        Assert.Equal(DiabloRuleFailure.NotAllowed, p.Execute(hero,
            new DiabloPurchaseIntent(Wirt, 0) { Premium = true }, 5).Failure);
    }

    [Fact]
    public void PremiumStockAdvancesOnlyWhenTheHeroReturnsAtAHigherLevel()
    {
        var (_, catalog, p, _) = Create();
        var hero = Hero(level: 2);
        p.EnsureNativeTownStores(hero);
        var first = p.CapturePremiumItems(hero, Smith);
        p.InvalidateNativeStoreAfterCrossLevelTransition(hero, 1, 0);
        Assert.Equal(first, p.CapturePremiumItems(hero, Smith));
        var leveled = Hero(level: 3);
        p.InvalidateNativeStoreAfterCrossLevelTransition(leveled, 1, 0);
        var next = p.CapturePremiumItems(leveled, Smith);
        Assert.Equal(first[4] with { StoreSlot = 2 }, next[2]);
        Assert.Equal(first[5] with { StoreSlot = 4 }, next[4]);
        Assert.Equal(3, catalog.CaptureAll().Single(row => row.StoreId == Smith).PremiumStocks!.Single().GenerationLevel);
    }

    [Fact]
    public void VendorStockRoundTripsOlderCatalogsLoadAndCorruptStockIsRefused()
    {
        var (_, catalog, p, _) = Create();
        var hero = Hero(level: 8);
        p.EnsureNativeTownStores(hero);
        var checkpoint = catalog.CaptureAll();
        var restored = new StoreCatalog();
        restored.AddStore(Smith, [], AuthoritativeStoreRole.Smith);
        restored.AddStore(Witch, [], AuthoritativeStoreRole.Witch);
        restored.AddStore(Wirt, [], AuthoritativeStoreRole.Wirt);
        restored.RestoreAll(checkpoint);
        Assert.Equal(checkpoint, restored.CaptureAll(), new CatalogComparer());
        restored.RestoreAll(checkpoint.Select(row => row with { PersonalStocks = null, PremiumStocks = null }).ToArray());
        Assert.All(restored.CaptureAll(), row => Assert.Null(row.PremiumStocks));

        var smith = checkpoint.Single(row => row.StoreId == Smith);
        var premium = smith.PremiumStocks!.Single();
        var wirt = checkpoint.Single(row => row.StoreId == Wirt);
        var boy = wirt.PersonalStocks!.Single();
        foreach (var corrupt in new[] {
            checkpoint.Select(row => row == smith ? row with { PremiumStocks = [premium with { Items = premium.Items.Take(5).ToArray() }] } : row),
            checkpoint.Select(row => row == smith ? row with { PremiumStocks = [premium with { GenerationLevel = 0 }] } : row),
            checkpoint.Select(row => row == smith ? row with { PremiumStocks = [premium with { Items = premium.Items
                .Select(item => item with { Price = item.Price + 1 }).ToArray() }] } : row),
            checkpoint.Select(row => row == wirt ? row with { PremiumStocks = [premium] } : row),
            // A slot below its native create level (premiumItemLevel + itemLevelAdd).
            checkpoint.Select(row => row == smith ? row with { PremiumStocks = [premium with { Items = premium.Items
                .Select(item => item.StoreSlot == 5 ? item with { State = item.State with { CreateInfo = (item.State.CreateInfo & ~0x3FU) | 1 } } : item)
                .ToArray() }] } : row),
            checkpoint.Select(row => row == wirt ? row with { PersonalStocks = [boy with { GenerationLevel = 26 }] } : row),
            checkpoint.Select(row => row == wirt ? row with { PersonalStocks = [boy with { Items = boy.Items
                .Select(item => item with { Price = (uint)item.State.IdentifiedValue }).ToArray() }] } : row),
        }) {
            Assert.Throws<InvalidDataException>(() => restored.RestoreAll(corrupt.ToArray()));
        }

        // Multiplayer premium stock never holds rings or amulets (PremiumItemOk).
        var jewelry = checkpoint.Select(row => row == smith ? row with { PremiumStocks = [premium with { Items = premium.Items
            .Select(item => item.StoreSlot == 0 ? item with { State = item.State with { ItemType = 12 } } : item).ToArray() }] } : row).ToArray();
        restored.RestoreAll(jewelry);
        // A catalog restored before the processor configures its vendors is checked when the mode becomes known.
        Assert.Throws<InvalidDataException>(() => restored.NativeVendorGameMode = DiabloGameMode.Multiplayer);
        Assert.Throws<InvalidDataException>(() => new DiabloStoreCommandProcessor(restored, new DiabloStoreRules(
            StoreServicePricing.Default, items: Create().Fixture.Items)).ConfigureNativeWitch(() => null, DiabloGameMode.Multiplayer));
        Assert.Null(restored.NativeVendorGameMode);
        var configured = new StoreCatalog { NativeVendorGameMode = DiabloGameMode.Multiplayer };
        configured.AddStore(Smith, [], AuthoritativeStoreRole.Smith);
        configured.AddStore(Witch, [], AuthoritativeStoreRole.Witch);
        configured.AddStore(Wirt, [], AuthoritativeStoreRole.Wirt);
        Assert.Throws<InvalidDataException>(() => configured.RestoreAll(jewelry));
    }

    private sealed class CatalogComparer : IEqualityComparer<DiabloStoreCatalogState>
    {
        public bool Equals(DiabloStoreCatalogState? x, DiabloStoreCatalogState? y)
            => x is not null && y is not null && x.StoreId == y.StoreId && x.Role == y.Role
                && x.Items!.SequenceEqual(y.Items!)
                && Same(x.PersonalStocks, y.PersonalStocks) && Same(x.PremiumStocks, y.PremiumStocks);

        private static bool Same(IReadOnlyList<DiabloPersonalStoreState>? x, IReadOnlyList<DiabloPersonalStoreState>? y)
            => x is null ? y is null : y is not null && x.Count == y.Count && x.Zip(y).All(pair => pair.First.PlayerEntityId
                == pair.Second.PlayerEntityId && pair.First.GenerationLevel == pair.Second.GenerationLevel
                && pair.First.Items.SequenceEqual(pair.Second.Items));

        public int GetHashCode(DiabloStoreCatalogState obj) => (int)obj.StoreId;
    }
}
