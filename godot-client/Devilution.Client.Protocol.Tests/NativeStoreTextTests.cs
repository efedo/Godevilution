using Devilution.Client.PresentationAssets;
using Devilution.Protocol.V1;
using Xunit;

namespace Devilution.Client.Protocol.Tests;

/** The Classic store text of game/stores/stores.cpp: rows, strings, scrolling, selection and confirmations. */
public sealed class NativeStoreTextTests
{
    private static ItemStateSnapshot Sword(uint id, int strength = 0) => new() {
        StableItemId = id, CreateInfo = id, BaseName = $"Sword {id}", ItemType = 1, ItemClass = 1, StatFlag = true,
        MinDamage = 2, MaxDamage = 10, Durability = 20, MaxDurability = 32, MinimumStrength = strength,
        InventoryWidth = 1, InventoryHeight = 3, PrefixPower = -1, SuffixPower = -1,
    };

    private static NativeStoreItem Offer(uint slot, uint price) => new(Sword(100 + slot), price, slot);

    private static NativeStoreData Smith(int items, long gold = 10_000, bool ready = true, Func<ItemStateSnapshot, bool>? place = null)
        => new() {
            Towner = 0, StoreId = 1, StoreReady = ready, Gold = gold, RoomForGold = 5000,
            Vendor = Enumerable.Range(0, items).Select(i => Offer((uint)i, (uint)(100 + i))).ToList(),
            Sell = [new NativeStoreItem(Sword(7), 25, Item: new PlayerItemReference { Location = PlayerItemLocation.Inventory, Slot = 0 })],
            CanPlace = place ?? (_ => true),
        };

    private static NativeStoreText OpenSmith(NativeStoreData data)
    {
        var store = new NativeStoreText();
        store.Open(0, data);
        return store;
    }

    [Fact]
    public void SmithMenuUsesTheNativeRowsColoursAndFirstSelectableLine()
    {
        var store = OpenSmith(Smith(3));

        Assert.Equal(NativeTalk.Smith, store.Active);
        Assert.False(store.IsTextFullSize);
        Assert.Equal("Welcome to the", store.Lines[1].Text);
        Assert.Equal("Blacksmith's shop", store.Lines[3].Text);
        Assert.Equal("Would you like to:", store.Lines[7].Text);
        Assert.True(store.Lines[5].IsDivider);
        Assert.Equal("Talk to Griswold", store.Lines[10].Text);
        Assert.Equal(NativeUiFlags.ColorBlue | NativeUiFlags.AlignCenter, store.Lines[10].Flags);
        Assert.Equal(["Buy basic items", "Buy premium items", "Sell items", "Repair items", "Leave the shop"],
            new[] { 12, 14, 16, 18, 20 }.Select(line => store.Lines[line].Text));
        Assert.Equal(10, store.CurrentLine);
        // PrintSString places the narrow box text at 32 + 320 with a 255 pixel width.
        Assert.Equal(new NativeUiRect(352, 32 + 10 * 12, 255, 0), store.RowRect(10));
    }

    [Theory]
    [InlineData(1, "Healer's home", 12, "Talk to Pepin")]
    [InlineData(3, "Rising Sun", 12, "Talk to Ogden")]
    [InlineData(4, "The Town Elder", 12, "Talk to Cain")]
    [InlineData(5, "Farnham the Drunk", 12, "Talk to Farnham")]
    [InlineData(6, "Witch's shack", 12, "Talk to Adria")]
    [InlineData(7, "Gillian", 12, "Talk to Gillian")]
    [InlineData(8, "Wirt the Peg-legged boy", 12, "Talk to Wirt")]
    public void EveryTownerOpensItsNativeMenu(int towner, string title, int talkLine, string talk)
    {
        var store = new NativeStoreText();
        store.Open(towner, new NativeStoreData { Towner = towner });

        Assert.Contains(store.Lines, line => line.Text == title);
        Assert.Equal(talk, store.Lines[talkLine].Text);
        Assert.Equal(talkLine, store.CurrentLine);
    }

    [Fact]
    public void WirtWithAnItemOffersALookForFiftyGold()
    {
        var store = new NativeStoreText();
        store.Open(8, new NativeStoreData { Towner = 8, StoreId = 3, StoreReady = true, Gold = 5000, Boy = Offer(0, 1500) });

        Assert.Equal("Talk to Wirt", store.Lines[8].Text);
        Assert.Equal("but it will cost 50 gold", store.Lines[14].Text);
        store.CurrentLine = 18;
        Assert.Equal(NativeStoreEffectKind.ViewBoyItem, store.StoreEnter()?.Kind);
        Assert.Equal(NativeTalk.BoyBuy, store.Active);
        Assert.Equal("I have this item for sale:", store.Lines[1].Text);
        Assert.Equal(1500, store.Lines[10].Value);
        Assert.Equal("Leave", store.Lines[NativeStoreText.BackButtonLine].Text);
        Assert.Equal(10, store.CurrentLine);
        Assert.Null(store.StoreEnter());
        Assert.Equal(NativeTalk.Confirm, store.Active);
        Assert.Equal("Do we have a deal?", store.Lines[15].Text);
    }

    [Fact]
    public void AWithheldItemOpensOnlyOnceTheHostTakesTheFee()
    {
        var withheld = new NativeStoreData { Towner = 8, StoreId = 3, StoreReady = true, Gold = 5000, BoyWithheld = true };
        var store = new NativeStoreText();
        store.Open(8, withheld);
        Assert.Equal("but it will cost 50 gold", store.Lines[14].Text);
        store.CurrentLine = 18;
        Assert.Equal(NativeStoreEffectKind.ViewBoyItem, store.StoreEnter()?.Kind);
        Assert.Equal(NativeTalk.Boy, store.Active);
        Assert.True(store.BoyLookPending);
        store.SetData(new NativeStoreData { Towner = 8, StoreId = 3, StoreReady = true, Gold = 4950, Boy = Offer(0, 1500) });
        store.BoyLookAnswered(paid: true);
        Assert.Equal(NativeTalk.BoyBuy, store.Active);
        Assert.Equal(1500, store.Lines[10].Value);

        // A refused fee shows the native not-enough-gold page and returns to row 18.
        var refused = new NativeStoreText();
        refused.Open(8, withheld);
        refused.CurrentLine = 18;
        refused.StoreEnter();
        refused.BoyLookAnswered(paid: false);
        Assert.Equal(NativeTalk.NoMoney, refused.Active);
        Assert.Null(refused.StoreEnter());
        Assert.Equal((NativeTalk.Boy, 18), (refused.Active, refused.CurrentLine));
        // A late answer after the page changed does nothing.
        refused.BoyLookAnswered(paid: true);
        Assert.Equal(NativeTalk.Boy, refused.Active);

        // No answer (timeout or lost connection) returns to Wirt's menu, never to the not-enough-gold page.
        var unanswered = new NativeStoreText();
        unanswered.Open(8, withheld);
        unanswered.CurrentLine = 18;
        unanswered.StoreEnter();
        unanswered.BoyLookUnanswered();
        Assert.False(unanswered.BoyLookPending);
        Assert.Equal(NativeTalk.Boy, unanswered.Active);
        Assert.Equal("but it will cost 50 gold", unanswered.Lines[14].Text);
        unanswered.BoyLookAnswered(paid: false);
        Assert.Equal(NativeTalk.Boy, unanswered.Active);
    }

    [Fact]
    public void WirtWithoutFiftyGoldShowsTheNativeNoMoneyPageAndChargesNothing()
    {
        var store = new NativeStoreText();
        store.Open(8, new NativeStoreData { Towner = 8, StoreId = 3, StoreReady = true, Gold = 49, Boy = Offer(0, 1500) });
        store.CurrentLine = 18;
        Assert.Null(store.StoreEnter());
        Assert.Equal(NativeTalk.NoMoney, store.Active);
        Assert.Equal("You do not have enough gold", store.Lines[14].Text);
        Assert.Null(store.StoreEnter());
        Assert.Equal(NativeTalk.Boy, store.Active);
        Assert.Equal(18, store.CurrentLine);
    }

    [Fact]
    public void PremiumItemsListBuyAndConfirmAsPremiumPurchases()
    {
        var data = Smith(1);
        var store = OpenSmith(new NativeStoreData {
            Towner = 0, StoreId = 1, StoreReady = true, Gold = 10_000, RoomForGold = 5000, Vendor = data.Vendor,
            Premium = Enumerable.Range(0, 6).Select(i => Offer((uint)i, (uint)(1000 + i)) with { OfferId = $"offer{i}" }).ToList(),
        });
        store.CurrentLine = 14;
        Assert.Null(store.StoreEnter());
        Assert.Equal(NativeTalk.SmithPremiumBuy, store.Active);
        Assert.Equal("I have these premium items for sale:", store.Lines[1].Text);
        Assert.Equal(1000, store.Lines[5].Value);
        Assert.Null(store.StoreEnter());
        Assert.Equal(NativeTalk.Confirm, store.Active);
        Assert.Equal("Are you sure you want to buy this item?", store.Lines[15].Text);
        store.CurrentLine = 18;
        var effect = store.StoreEnter();
        Assert.Equal(NativeStoreEffectKind.PurchasePremium, effect?.Kind);
        Assert.Equal((0U, "offer0"), (effect!.Value.Item!.StoreSlot!.Value, effect.Value.Item.OfferId));
        Assert.Equal(NativeTalk.SmithPremiumBuy, store.Active);
        Assert.Null(store.StoreESC());
        Assert.Equal((NativeTalk.Smith, 14), (store.Active, store.CurrentLine));
    }

    [Fact]
    public void BuyListShowsFourItemsWithPriceAndStatLinesAndScrolls()
    {
        var store = OpenSmith(Smith(6));
        store.CurrentLine = 12;
        Assert.Null(store.StoreEnter());

        Assert.Equal(NativeTalk.SmithBuy, store.Active);
        Assert.True(store.IsTextFullSize);
        Assert.True(store.HasScrollbar);
        Assert.True(store.RenderGold);
        Assert.Equal("I have these items for sale:", store.Lines[1].Text);
        Assert.Equal(new[] { 5, 9, 13, 17 }.Select(line => $"Sword {100 + (line - 5) / 4}"),
            new[] { 5, 9, 13, 17 }.Select(line => store.Lines[line].Text));
        Assert.Equal(100, store.Lines[5].Value);
        Assert.Equal("Damage: 2-10  Dur: 20/32", store.Lines[6].Text);
        Assert.Equal(40, store.Lines[6].X);
        Assert.Equal("Back", store.Lines[NativeStoreText.BackButtonLine].Text);
        Assert.False(store.Lines[NativeStoreText.BackButtonLine].IsSelectable);
        Assert.Equal(2, store.NumTextLines);
        // The row width loses 9 pixels to the scrollbar inside lines 4 to 20.
        Assert.Equal(new NativeUiRect(52, 92, 575 - 9 - 40, 0), store.RowRect(5));

        store.StoreDown();
        store.StoreDown();
        store.StoreDown();
        Assert.Equal(17, store.CurrentLine);
        store.StoreDown();
        Assert.Equal(1, store.ScrollPos);
        store.Refresh(Smith(6));
        Assert.Equal("Sword 101", store.Lines[5].Text);
        store.StoreNext();
        Assert.Equal(2, store.ScrollPos);
        store.StorePrior();
        Assert.Equal(5, store.CurrentLine);
        store.StorePrior();
        Assert.Equal(0, store.ScrollPos);
    }

    [Fact]
    public void BuyConfirmationSendsThePurchaseAndReturnsToTheList()
    {
        var store = OpenSmith(Smith(6));
        store.CurrentLine = 12;
        store.StoreEnter();
        store.StoreDown();
        Assert.Null(store.StoreEnter());

        Assert.Equal(NativeTalk.Confirm, store.Active);
        Assert.Equal("Sword 101", store.Lines[8].Text);
        Assert.Equal(101, store.Lines[8].Value);
        Assert.Equal("Are you sure you want to buy this item?", store.Lines[15].Text);
        Assert.Equal(["Yes", "No"], new[] { 18, 20 }.Select(line => store.Lines[line].Text));
        Assert.Equal(18, store.CurrentLine);
        var effect = store.StoreEnter();
        Assert.Equal(NativeStoreEffectKind.Purchase, effect?.Kind);
        Assert.Equal(1u, effect?.Item?.StoreSlot);
        Assert.Equal(NativeTalk.SmithBuy, store.Active);
    }

    [Fact]
    public void ConfirmNoRestoresTheSelectionAndScroll()
    {
        var store = OpenSmith(Smith(8));
        store.CurrentLine = 12;
        store.StoreEnter();
        store.StoreNext();
        store.StoreNext();
        Assert.Equal(4, store.ScrollPos);
        store.StoreEnter();
        store.StoreDown();
        Assert.Equal(20, store.CurrentLine);
        store.StoreEnter();

        Assert.Equal(NativeTalk.SmithBuy, store.Active);
        Assert.Equal(17, store.CurrentLine);
        Assert.Equal(4, store.ScrollPos);
    }

    [Fact]
    public void BuyRefusesWithoutGoldOrRoom()
    {
        var poor = OpenSmith(Smith(2, gold: 50));
        poor.CurrentLine = 12;
        poor.StoreEnter();
        poor.StoreEnter();
        Assert.Equal(NativeTalk.NoMoney, poor.Active);
        Assert.Equal("You do not have enough gold", poor.Lines[14].Text);
        poor.StoreEnter();
        Assert.Equal(NativeTalk.SmithBuy, poor.Active);
        Assert.Equal(5, poor.CurrentLine);

        var full = OpenSmith(Smith(2, place: _ => false));
        full.CurrentLine = 12;
        full.StoreEnter();
        full.StoreEnter();
        Assert.Equal(NativeTalk.NoRoom, full.Active);
        Assert.Equal("You do not have enough room in inventory", full.Lines[14].Text);
    }

    [Fact]
    public void SubPagesWaitForTheHostStoreAndEscapeReturnsToTheirMenuLine()
    {
        var store = OpenSmith(Smith(2, ready: false));
        store.CurrentLine = 16;
        var effect = store.StoreEnter();
        Assert.Equal(NativeStoreEffectKind.OpenStore, effect?.Kind);
        Assert.Equal(NativeTalk.SmithSell, effect?.Then);
        Assert.Equal(NativeTalk.Smith, store.Active);

        store.SetData(Smith(2));
        store.StartStore(NativeTalk.SmithSell);
        Assert.Equal("Which item is for sale?", store.Lines[1].Text);
        Assert.Null(store.StoreESC());
        Assert.Equal(NativeTalk.Smith, store.Active);
        Assert.Equal(16, store.CurrentLine);
        Assert.Equal(NativeStoreEffectKind.Close, store.StoreESC()?.Kind);
        Assert.False(store.IsOpen);
    }

    [Fact]
    public void EmptyListsShowTheNativeMessageAndASelectableBack()
    {
        var store = OpenSmith(Smith(1));
        store.StartStore(NativeTalk.SmithRepair);

        Assert.Equal("You have nothing to repair.", store.Lines[1].Text);
        Assert.False(store.HasScrollbar);
        Assert.True(store.Lines[NativeStoreText.BackButtonLine].IsSelectable);
        Assert.Equal(NativeStoreText.BackButtonLine, store.CurrentLine);
        store.StoreEnter();
        Assert.Equal(NativeTalk.Smith, store.Active);
        Assert.Equal(18, store.CurrentLine);
    }

    [Fact]
    public void SellConfirmationSendsTheSaleOfTheSelectedItem()
    {
        var store = OpenSmith(Smith(1));
        store.StartStore(NativeTalk.SmithSell);
        store.StoreEnter();

        Assert.Equal("Are you sure you want to sell this item?", store.Lines[15].Text);
        var effect = store.StoreEnter();
        Assert.Equal(NativeStoreEffectKind.Sell, effect?.Kind);
        Assert.Equal(PlayerItemLocation.Inventory, effect?.Item?.Item?.Location);
    }

    [Fact]
    public void ClicksSelectRowsSnapToItemNamesAndCloseOutsideTheBox()
    {
        var store = OpenSmith(Smith(6));
        Assert.Equal(NativeStoreClick.Outside, store.CheckStoreBtn(100, 100));
        Assert.Equal(NativeStoreClick.None, store.CheckStoreBtn(400, 32 + 2 * 12));
        Assert.Equal(NativeStoreClick.Enter, store.CheckStoreBtn(400, 32 + 14 * 12 + 3));
        Assert.Equal(14, store.CurrentLine);

        store.CurrentLine = 12;
        store.StoreEnter();
        // A click on an item's stat line selects the item name two rows above.
        Assert.Equal(NativeStoreClick.Enter, store.CheckStoreBtn(200, 32 + 11 * 12 + 1));
        Assert.Equal(9, store.CurrentLine);
        Assert.Equal(NativeStoreClick.ScrollDown, store.CheckStoreBtn(605, 32 + 20 * 12 + 1));
        Assert.Equal(NativeStoreClick.ScrollUp, store.CheckStoreBtn(605, 32 + 4 * 12 + 1));
        // The mouse-only Back row of a scrolling list still enters.
        Assert.Equal(NativeStoreClick.Enter, store.CheckStoreBtn(200, 32 + 23 * 12));
        Assert.Equal(NativeStoreText.BackButtonLine, store.CurrentLine);
    }

    [Fact]
    public void SliderThumbFollowsTheSelectedItem()
    {
        var store = OpenSmith(Smith(9));
        store.CurrentLine = 12;
        store.StoreEnter();
        Assert.Equal(0, store.SliderThumbOffset());
        store.StoreNext();
        store.StoreNext();
        store.StoreNext();
        Assert.Equal(17, store.CurrentLine);
        Assert.Equal(1000 * (5 + 3) / 8 * 168 / 1000, store.SliderThumbOffset());
    }

    [Fact]
    public void TalkPageListsGossipAndQuestTopicsAtTheNativeLines()
    {
        var gossip = new NativeTownSpeech(1, "gossip", "text", true);
        var topic = new NativeTownSpeech(2, "quest", "text", true);
        var store = new NativeStoreText();
        store.Open(0, new NativeStoreData { Towner = 0, Gossip = gossip, QuestTopics = [topic], QuestTopicTitles = ["The Butcher"] });
        store.CurrentLine = 10;
        store.StoreEnter();

        Assert.Equal(NativeTalk.Gossip, store.Active);
        Assert.Equal("Talk to Griswold", store.Lines[2].Text);
        Assert.Equal((14, 2), NativeStoreText.TalkLayout(1));
        Assert.Equal("Gossip", store.Lines[12].Text);
        Assert.Equal("The Butcher", store.Lines[14].Text);
        Assert.Equal("Back", store.Lines[22].Text);
        store.CurrentLine = 14;
        Assert.Equal(topic, store.StoreEnter()?.Speech);
        store.CurrentLine = 12;
        Assert.Equal(gossip, store.StoreEnter()?.Speech);
        Assert.Null(store.StoreESC());
        Assert.Equal(NativeTalk.Smith, store.Active);
        Assert.Equal(10, store.CurrentLine);
        Assert.Equal((10, 1), NativeStoreText.TalkLayout(8));
    }

    [Fact]
    public void ItemLinesFollowPrintStoreItem()
    {
        var staff = new ItemStateSnapshot {
            ItemType = 10, ItemClass = 1, MiscId = NativeInfoBox.MiscStaff, Charges = 3, MaxCharges = 40, MinDamage = 2, MaxDamage = 4,
            MaxDurability = NativeInfoBox.DurIndestructible, MinimumMagic = 20, PrefixPower = -1, SuffixPower = -1,
        };
        Assert.Equal(["Charges: 3/40", "Damage: 2-4  Indestructible,  Required: 20 Mag"], NativeStoreText.ItemLines(staff));

        var ring = new ItemStateSnapshot { ItemType = 12, ItemClass = 3, MinimumStrength = 0, PrefixPower = -1, SuffixPower = -1 };
        Assert.Equal(["Indestructible"], NativeStoreText.ItemLines(ring));
        var potion = new ItemStateSnapshot { ItemType = 0, ItemClass = 3 };
        Assert.Equal([""], NativeStoreText.ItemLines(potion));
    }

    [Fact]
    public void SaleGoldMustFitTheItemCellsOrTheFreeGoldRoom()
    {
        var small = new NativeStoreItem(new ItemStateSnapshot { InventoryWidth = 1, InventoryHeight = 1 }, 6000);
        Assert.False(NativeStoreText.StoreGoldFit(small, 0));
        Assert.True(NativeStoreText.StoreGoldFit(small, 1000));
        Assert.True(NativeStoreText.StoreGoldFit(small with { Price = 5000 }, 0));
    }

    [Fact]
    public void PremiumWithoutItemsKeepsTheSmithMenuAndRestoreManaClosesTheStoreForTheHost()
    {
        // StartSmithPremiumBuy with nothing for sale (an older host) stays on the Smith menu's premium row.
        var smith = OpenSmith(Smith(1));
        smith.CurrentLine = 14;
        Assert.Null(smith.StoreEnter());
        Assert.Equal((NativeTalk.Smith, 14), (smith.Active, smith.CurrentLine));
        var pending = OpenSmith(Smith(1, ready: false));
        pending.CurrentLine = 14;
        var open = pending.StoreEnter();
        Assert.Equal((NativeStoreEffectKind.OpenStore, NativeTalk.SmithPremiumBuy), (open?.Kind, open!.Value.Then));

        var witch = new NativeStoreText();
        witch.Open(6, new NativeStoreData { Towner = 6 });
        witch.CurrentLine = 20;
        Assert.Equal(NativeStoreEffectKind.RefillMana, witch.StoreEnter()?.Kind);
        Assert.False(witch.IsOpen);

        var barmaid = new NativeStoreText();
        barmaid.Open(7, new NativeStoreData { Towner = 7 });
        barmaid.CurrentLine = 14;
        Assert.Equal(NativeStoreEffectKind.OpenStash, barmaid.StoreEnter()?.Kind);
    }

    [Fact]
    public void KeyboardSelectionWrapsThroughSelectableLines()
    {
        var store = OpenSmith(Smith(1));
        store.StoreUp();
        Assert.Equal(20, store.CurrentLine);
        store.StoreDown();
        Assert.Equal(10, store.CurrentLine);
        store.StoreDown();
        Assert.Equal(12, store.CurrentLine);
    }
}
