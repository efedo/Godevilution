using Devilution.Diablo;
using Devilution.Engine;
using Devilution.Tests;
using Xunit;

namespace Devilution.Diablo.Tests;

public sealed partial class NativeWitchStoreTests
{
    private static (NativeShrineTestFixture Fixture, StoreCatalog Catalog, DiabloStoreCommandProcessor Processor, AuthoritativePlayerState Player, DiabloRandom Random) Create()
    {
        var f = new NativeShrineTestFixture(1, 0, productionItemBindings: true);
        var stock = new StoreCatalog();
        stock.AddStore(2, [new(0, 100, 120)], AuthoritativeStoreRole.Witch);
        var random = new DiabloRandom(2588);
        var pricing = StoreServicePricing.Default.WithNativeStaffCosts(f.ItemProfile);
        var processor = new DiabloStoreCommandProcessor(stock, new DiabloStoreRules(pricing, f.Items, nativeRecharge: true),
            random: random, items: f.Items, spells: f.Spells);
        processor.ConfigureNativeWitch(() => f.World.NativeItemRuntime, DiabloGameMode.SinglePlayer);
        var player = new AuthoritativePlayerState(10000, 0, 3200, 0, 6400,
            new(new(50, 50), new(40, 40), new(45, 45), new(60, 60)), [], [], [], 79, 20, 6400, 1, 0, 0) { EntityId = 1 };
        return (f, stock, processor, player, random);
    }

    [Theory]
    [InlineData(2U)] [InlineData(10U)]
    public void WitchShopAndLegacyServiceAliasSellNativeStockAndOfferPaidRecharge(uint store)
    {
        var (f, catalog, processor, player, random) = Create();
        Assert.True(processor.Execute(player, new DiabloOpenStoreIntent(store), 1).Succeeded);
        var offers = processor.CaptureStoreItems(player, store);
        Assert.InRange(offers.Count, 10, 17);
        Assert.Equal(new[] {25, 30, 27}, offers.Take(3).Select(item => item.State.ItemIndex));
        Assert.Equal(new uint[] {50, 150, 200}, offers.Take(3).Select(item => item.Price));
        Assert.All(offers, item => Assert.True(item.State.ItemType is 0 or 10));
        Assert.True(processor.CaptureStoreServices(player).Recharge);
        Assert.True(processor.CaptureStoreServices(player).RefillMana);
        var seed = random.State;
        var expected = new DiabloRandom(seed);
        for (var n = 0; n < 2; n++) {
            var boughtSeed = unchecked((uint)expected.AdvanceRndSeed());
            Assert.True(processor.Execute(player, new DiabloPurchaseIntent(store, 0), (ulong)n + 2).Succeeded);
            Assert.Equal(boughtSeed, player.Belt[n].ItemSeed);
            Assert.Equal(6U, player.Belt[n].State.CreateInfo);
        }
        Assert.Equal(expected.State, random.State);
        Assert.Equal(offers, processor.CaptureStoreItems(player, store));
        Assert.True(processor.Execute(player, new DiabloPurchaseIntent(store, 3), 4).Succeeded);
        Assert.DoesNotContain(processor.CaptureStoreItems(player, store), item => item.StoreSlot == 3);
        Assert.Equal(DiabloRuleFailure.InvalidTarget, processor.Execute(player, new DiabloPurchaseIntent(store, 3), 5).Failure);
        Assert.NotEmpty(catalog.CaptureAll().Single().PersonalStocks!);
    }

    [Fact]
    public void ReopeningRetainsStockTownReturnRefreshesItAndPeersHaveIndependentOffers()
    {
        var (_, catalog, p, hero, random) = Create();
        Assert.True(p.Execute(hero, new DiabloOpenStoreIntent(2), 1).Succeeded);
        var initial = p.CaptureStoreItems(hero, 2); var after = random.State;
        Assert.True(p.Execute(hero, new DiabloCloseStoreIntent(), 2).Succeeded);
        Assert.True(p.Execute(hero, new DiabloOpenStoreIntent(2), 3).Succeeded);
        Assert.Equal(after, random.State); Assert.Equal(initial, p.CaptureStoreItems(hero, 2));
        hero.MarkLevelVisited(8);
        p.InvalidateNativeStoreAfterCrossLevelTransition(hero, 8, 0);
        Assert.NotEqual(after, random.State);
        Assert.Equal(10, catalog.CaptureAll().Single().PersonalStocks!.Single().GenerationLevel);
        var renewed = p.CaptureStoreItems(hero, 2);
        hero.EntityId = 2;
        p.EnsureNativeWitchStock(hero);
        Assert.Equal(2, catalog.CaptureAll().Single().PersonalStocks!.Count);
        hero.EntityId = 1;
        Assert.Equal(renewed, p.CaptureStoreItems(hero, 2));
    }

    [Fact]
    public void PersonalStockRoundTripRetainsFinitePurchaseAndOlderSessionsWithoutItLoad()
    {
        var (_, catalog, processor, player, _) = Create();
        Assert.True(processor.Execute(player, new DiabloOpenStoreIntent(2), 1).Succeeded);
        Assert.True(processor.Execute(player, new DiabloPurchaseIntent(2, 3), 2).Succeeded);
        var checkpoint = catalog.CaptureAll();
        var restored = new StoreCatalog(); restored.AddStore(2, [], AuthoritativeStoreRole.Witch);
        restored.RestoreAll(checkpoint);
        Assert.Equal(catalog.GetItems(2, 1), restored.GetItems(2, 1));
        Assert.DoesNotContain(restored.GetItems(2, 1), item => item.StoreSlot == 3);
        restored.RestoreAll(checkpoint.Select(row => row with { PersonalStocks = null }).ToArray());
        Assert.Null(restored.CaptureAll().Single().PersonalStocks);
    }

    [Fact]
    public void PaidRechargeUsesNativeSpellCostWithoutReducingMaximumChargesAndRejectsInvalidSources()
    {
        var (f, _, processor, hero, _) = Create();
        Assert.True(processor.Execute(hero, new DiabloOpenStoreIntent(2), 1).Succeeded);
        var definition = f.Items.Definitions.First(item => item.ItemType == 10);
        var nativeSpell = f.ItemProfile.ItemCatalog.Spells.First(spell => spell.StaffCost > 0);
        var stableSpell = f.Spells.Definitions.Single(spell => spell.NativeSpellId == nativeSpell.NativeSpellId);
        var staff = f.Items.Generate(definition.ItemId, 77) with { ItemType = 10, MiscId = 23,
            SpellSourceKind = DiabloItemSpellSourceKind.ChargedItem, SpellId = (int)stableSpell.SpellId,
            Value = 200, IdentifiedValue = 9999, Charges = 3, MaxCharges = 10 };
        hero.Inventory.Add(new(2, 3, 77, 9999, 0, staff));
        var reference = new DiabloPlayerItemReference(DiabloPlayerItemLocation.Inventory, 0, staff.StableItemId);
        var quote = processor.CaptureStoreQuotes(hero)!.Items.Single().Recharge!;
        var price = (uint)((200 + nativeSpell.StaffCost) * 7 / 20);
        Assert.Equal(price, quote.Price);
        var gold = hero.Gold;
        Assert.True(processor.Execute(hero, new DiabloRechargeItemIntent(reference, 0), 2).Succeeded);
        Assert.Equal(gold - price, hero.Gold); Assert.Equal(10, hero.Inventory[0].State.Charges);
        Assert.Equal(10, hero.Inventory[0].State.MaxCharges);
        Assert.Equal(DiabloRuleFailure.NotAllowed, processor.Execute(hero, new DiabloRechargeItemIntent(reference, 0), 3).Failure);
        hero.Inventory[0] = hero.Inventory[0] with { State = staff };
        hero.Gold = price - 1;
        Assert.Equal(DiabloRuleFailure.InsufficientResources, processor.Execute(hero, new DiabloRechargeItemIntent(reference, 0), 4).Failure);
        Assert.Equal(staff, hero.Inventory[0].State);
        hero.Belt.Add(new(0, 78, staff));
        Assert.Equal(DiabloRuleFailure.InvalidTarget, processor.Execute(hero, new DiabloRechargeItemIntent(
            new(DiabloPlayerItemLocation.Belt, 0, staff.StableItemId), 0), 5).Failure);
    }

    [Fact]
    public void WitchBuysMiscAndStavesButRefusesWeaponsAndQuestItems()
    {
        var (f, _, processor, hero, _) = Create();
        Assert.True(processor.Execute(hero, new DiabloOpenStoreIntent(2), 1).Succeeded);
        var mana = processor.CaptureStoreItems(hero, 2)[0].State;
        hero.Inventory.Add(new(2, 0, 77, 50, 0, mana));
        var before = hero.Gold;
        Assert.True(processor.Execute(hero, new DiabloSellItemIntent(null, 0), 2).Succeeded);
        Assert.Equal(before + 12, hero.Gold);
        var weapon = f.Items.Definitions.First(item => item.ItemType == 1);
        hero.Inventory.Add(new(0, 0, 88, 0, 0, f.Items.Generate(weapon.ItemId, 88)));
        Assert.Equal(DiabloRuleFailure.NotAllowed, processor.Execute(hero, new DiabloSellItemIntent(null, 0), 3).Failure);
        hero.Equipment.Add(new(4, 55, mana));
        Assert.Equal(DiabloRuleFailure.NotAllowed, processor.Execute(hero, new DiabloSellItemIntent(
            new(DiabloPlayerItemLocation.Equipment, 4, mana.StableItemId), 0), 4).Failure);
    }

    [Theory]
    [InlineData(0U)] [InlineData(1U)] [InlineData(2U)] [InlineData(15U)]
    public void BooksUseTheLearnedSpellRequirementWithoutMutatingStock(uint known)
    {
        var (f, catalog, processor, hero, _) = Create();
        Assert.True(processor.Execute(hero, new DiabloOpenStoreIntent(2), 1).Succeeded);
        var native = f.ItemProfile.ItemCatalog.Spells.First(spell => spell.BookLevel > 0 && spell.MinimumMagic > 0);
        var spell = f.Spells.Definitions.Single(spell => spell.NativeSpellId == native.NativeSpellId);
        var saved = catalog.CaptureAll().Single().PersonalStocks!.Single();
        var book = saved.Items[3] with { State = saved.Items[3].State with { MiscId = 24,
            SpellId = (int)spell.SpellId, MinimumMagic = 1 } };
        catalog.SetPersonalStock(2, saved with { Items = saved.Items.Take(3).Append(book).ToArray() });
        hero.MemorizedSpells.Add(new(spell.SpellId, known));
        var expected = native.MinimumMagic;
        for (var i = 0U; i < known; i++) {
            expected += 20 * expected / 100;
            if (expected + 20 * expected / 100 > 255) { expected = 255; break; }
        }
        var visible = processor.CaptureStoreItems(hero, 2).Single(item => item.StoreSlot == book.StoreSlot);
        Assert.Equal(expected, visible.State.MinimumMagic);
        Assert.Equal(1, catalog.GetItems(2, hero.EntityId).Last().State.MinimumMagic);
    }

    [Fact]
    public void ZeroRoundedNativeRechargePriceIsAllowedWhileAuthoredRepairRulesStayUnchanged()
    {
        var staff = AuthoritativeItemState.Empty with { ItemType = 10, MiscId = 23, Value = 1,
            IdentifiedValue = 1, Charges = 254, MaxCharges = 255 };
        Assert.Null(new DiabloStoreRules(nativeRecharge: true).ValidateRecharge(staff, 0));
        Assert.Equal(DiabloRuleFailure.NotAllowed, new DiabloStoreRules().ValidateRecharge(staff, 0));
    }

    [Fact]
    public void InvalidRetainedWitchStockIsRefusedAtomically()
    {
        var (_, catalog, processor, hero, _) = Create();
        Assert.True(processor.Execute(hero, new DiabloOpenStoreIntent(2), 1).Succeeded);
        var rows = catalog.CaptureAll(); var store = rows.Single(); var personal = store.PersonalStocks!.Single();
        foreach (var corrupt in new[] {
            personal with { GenerationLevel = 5 }, personal with { PlayerEntityId = 0 },
            personal with { Items = personal.Items.Skip(1).ToArray() },
            personal with { Items = personal.Items.Select(item => item.StoreSlot == 3
                ? item with { State = null! } : item).ToArray() },
            personal with { Items = personal.Items.Select(item => item.StoreSlot == 3
                ? item with { State = item.State with { ItemType = 1 } } : item).ToArray() },
        }) {
            Assert.Throws<InvalidDataException>(() => catalog.RestoreAll([store with { PersonalStocks = [corrupt] }]));
            Assert.Equal(personal.Items, catalog.GetItems(2, hero.EntityId));
        }
    }

    [Theory]
    [InlineData(0U)] [InlineData(1U)] [InlineData(2U)]
    public void FixedStockRemainsDroppableThroughTheExistingNativePool(uint slot)
    {
        var (f, _, processor, hero, _) = Create();
        Assert.True(processor.Execute(hero, new DiabloOpenStoreIntent(2), 1).Succeeded);
        Assert.True(processor.Execute(hero, new DiabloPurchaseIntent(2, slot), 2).Succeeded);
        var item = Assert.Single(hero.Belt);
        var runtime = f.World.NativeItemRuntime!;
        var world = new AuthoritativeWorldItem(123, 1, 51, 51, item.ItemSeed, (uint)item.State.Value,
            item.State with { PositionX = 51, PositionY = 51 });
        var projection = runtime.ProjectWorldItem(world);
        Assert.True(runtime.Add(world, projection, out var poolSlot));
        Assert.Equal(item.State.ItemIndex, runtime.GetProjection(1, 123)!.Raw.ItemIndex);
        var checkpoint = runtime.CaptureCheckpoint();
        var fresh = new NativeShrineTestFixture(1, 0, restoredItems: checkpoint, productionItemBindings: true);
        Assert.Equal(world.ItemSeed, fresh.World.NativeItemRuntime!.GetProjection(1, 123)!.ItemSeed);
        Assert.Equal(poolSlot, fresh.World.NativeItemRuntime.GetProjection(1, 123)!.Slot);
    }

    [Fact]
    public void NativeWitchRestrictionsDoNotChangeAnAuthoredGenericService()
    {
        var (f, catalog, processor, hero, _) = Create();
        catalog.AddStore(99, [], AuthoritativeStoreRole.Generic);
        Assert.True(processor.Execute(hero, new DiabloOpenStoreIntent(99), 1).Succeeded);
        var definition = f.Items.Definitions.First(item => item.ItemType == 10);
        var staff = f.Items.Generate(definition.ItemId, 88) with { ItemType = 10, MiscId = 23,
            SpellSourceKind = DiabloItemSpellSourceKind.ChargedItem, Value = 200, Charges = 1, MaxCharges = 10 };
        hero.Belt.Add(new(0, 88, staff));
        var reference = new DiabloPlayerItemReference(DiabloPlayerItemLocation.Belt, 0, staff.StableItemId);
        Assert.Null(processor.CaptureStoreQuotes(hero)!.Items.Single().Recharge!.RejectReason);
        Assert.True(processor.Execute(hero, new DiabloRechargeItemIntent(reference, 0), 2).Succeeded);
        Assert.Equal(10, hero.Belt.Single().State.Charges);
    }

    [Theory]
    [InlineData(false)] [InlineData(true)]
    public void EveryWitchLevelProjectsThroughAnOlderShallowFloorProfile(bool multiplayer)
    {
        var mode = multiplayer ? DiabloGameMode.Multiplayer : DiabloGameMode.SinglePlayer;
        var fixture = new NativeShrineTestFixture(1, 0, productionItemBindings: true, mode: mode);
        var runtime = fixture.World.NativeItemRuntime!;
        foreach (var level in Enumerable.Range(6, 11)) {
            foreach (var seed in new uint[] {0, 1, 2588, 743271966, 0x80000000, uint.MaxValue}) {
                var generated = AuthoritativeCathedralThemeItemGenerator.SpawnWitch(seed, level,
                    fixture.ItemProfile.ItemCatalog, mode);
                foreach (var (raw, index) in generated.Items.Select((raw, index) => (raw, index))) {
                    var binding = runtime.GetContentBinding(raw.ItemIndex);
                    var projected = runtime.ProjectNativeItem(index, 0, raw.Seed, (uint)raw.IdentifiedValue, raw,
                        binding, fixture.ItemProfile.ContentInventoryDimensions);
                    Assert.Equal(raw.ItemIndex, projected.State.ItemIndex);
                    Assert.True(fixture.Items.TryGet(projected.State.StableItemId, out _));
                }
            }
        }
    }

    [Theory]
    [InlineData(1, 0U, false, 6)] [InlineData(1, 8U, false, 10)] [InlineData(1, 16U, false, 16)]
    [InlineData(1, 16U, true, 6)] [InlineData(20, 0U, true, 12)] [InlineData(50, 0U, true, 16)]
    public void SetupTownStoreLevelFollowsNativeVisitedAndCharacterLevels(int character, uint depth, bool multiplayer, int expected)
        => Assert.Equal(expected, AuthoritativeCathedralThemeItemGenerator.WitchStoreLevel(character, [depth],
            multiplayer ? DiabloGameMode.Multiplayer : DiabloGameMode.SinglePlayer));
}
