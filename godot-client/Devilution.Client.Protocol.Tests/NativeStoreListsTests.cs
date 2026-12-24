using Devilution.Client.PresentationAssets;
using Devilution.Protocol.V1;
using Xunit;

namespace Devilution.Client.Protocol.Tests;

/** The store item lists of game/stores/stores.cpp: native order, caps, fallback prices, quotes and StoreAutoPlace. */
public sealed class NativeStoreListsTests
{
    private const int Head = 0, RingLeft = 1, RingRight = 2, Amulet = 3, HandLeft = 4, HandRight = 5, Chest = 6;

    private static ItemStateSnapshot Weapon(uint id) => new() {
        StableItemId = id, ItemType = 1, ItemClass = 1, ItemIndex = 46, EquipLocation = 1, StatFlag = true, Value = 100,
        Durability = 32, MaxDurability = 32, InventoryWidth = 1, InventoryHeight = 1,
    };

    private static ItemStateSnapshot Damaged(uint id, int durability = 20) => Set(Weapon(id), i => i.Durability = durability);

    private static ItemStateSnapshot Magic(uint id, bool identified) => Set(Weapon(id), i => {
        i.Magical = 1;
        i.Identified = identified;
    });

    private static ItemStateSnapshot Potion(uint id) => new() {
        StableItemId = id, ItemType = 0, ItemClass = 3, ItemIndex = 24, StatFlag = true, InventoryWidth = 1, InventoryHeight = 1,
    };

    private static ItemStateSnapshot Set(ItemStateSnapshot item, Action<ItemStateSnapshot> change)
    {
        change(item);
        return item;
    }

    private static PlayerSnapshot Player(IEnumerable<ItemStateSnapshot>? pack = null,
        IEnumerable<(int Slot, ItemStateSnapshot State)>? body = null, IEnumerable<(uint Slot, ItemStateSnapshot State)>? belt = null)
    {
        var player = new PlayerSnapshot();
        foreach (var state in pack ?? []) player.Inventory.Add(new ItemSnapshot { State = state });
        foreach (var (slot, state) in body ?? []) player.Equipment.Add(new EquippedItemSnapshot { Slot = (uint)slot, State = state });
        foreach (var (slot, state) in belt ?? []) player.Belt.Add(new BeltItemSnapshot { Slot = slot, State = state });
        return player;
    }

    private static StoreSnapshot Smith() => new() { StoreId = NativeStoreLists.SmithStore };

    private static uint[] Ids(IEnumerable<NativeStoreItem> rows) => rows.Select(row => row.State.StableItemId).ToArray();

    private static PlayerItemReference Pack(uint slot, uint id)
        => new() { Location = PlayerItemLocation.Inventory, Slot = slot, StableItemId = id };

    private static PlayerItemReference Body(int slot, uint id)
        => new() { Location = PlayerItemLocation.Equipment, Slot = (uint)slot, StableItemId = id };

    [Fact]
    public void SellListsThePackThenTheBeltBySlotAndStopsAtFortyEight()
    {
        var player = Player([Weapon(1), Weapon(2)], belt: [(3, Weapon(30)), (1, Weapon(10)), (8, Weapon(80))]);
        Assert.Equal([1u, 2, 10, 30], Ids(NativeStoreLists.Sell(Smith(), player)));

        var full = Player(Enumerable.Range(1, 46).Select(i => Weapon((uint)i)),
            belt: Enumerable.Range(0, 4).Select(i => ((uint)i, Weapon((uint)(100 + i)))));
        var rows = NativeStoreLists.Sell(Smith(), full);
        Assert.Equal(NativeStoreText.MaxSellItems, rows.Count);
        Assert.Equal([100u, 101], Ids(rows.Skip(46)));
        // Without sale quotes the smith pays a quarter of the value.
        Assert.All(rows, row => Assert.Equal(25u, row.Price));
    }

    [Fact]
    public void RepairListsHeadChestAndBothHandsThenThePackAndSkipsWorthlessMagicRepairs()
    {
        var player = Player(
            [Damaged(20), Set(Damaged(21), i => i.MaxDurability = 255), Weapon(22), Set(Potion(23), i => { i.Durability = 1; i.MaxDurability = 2; }),
             Set(Magic(24, identified: true), i => { i.IdentifiedValue = 1; i.Durability = 31; })],
            body: [(HandRight, Damaged(15)), (HandLeft, Damaged(14)), (Chest, Damaged(16)), (Head, Damaged(10)),
                   (RingLeft, Damaged(11))]);
        Assert.Equal([10u, 16, 14, 15, 20], Ids(NativeStoreLists.Repair(Smith(), player)));
    }

    [Fact]
    public void RepairFallbackPricesFollowAddStoreHoldRepair()
    {
        // Normal (and unidentified magic): max(value * due / (maxDur * 2), 1).
        Assert.Equal(18u, NativeStoreLists.RepairPrice(Damaged(1)));
        Assert.Equal(1u, NativeStoreLists.RepairPrice(Set(Damaged(2, 31), i => i.Value = 1)));
        Assert.Equal(18u, NativeStoreLists.RepairPrice(Set(Magic(3, identified: false), i => i.Durability = 20)));
        // Identified magic: 30 * ivalue * due / (maxDur * 100 * 2); zero skips the item.
        Assert.Equal(56u, NativeStoreLists.RepairPrice(Set(Magic(4, identified: true), i => { i.IdentifiedValue = 1000; i.Durability = 20; })));
        Assert.Null(NativeStoreLists.RepairPrice(Set(Magic(5, identified: true), i => { i.IdentifiedValue = 1; i.Durability = 31; })));
        Assert.Null(NativeStoreLists.RepairPrice(Set(Weapon(6), i => i.MaxDurability = 0)));
    }

    [Fact]
    public void RechargeListsTheLeftHandThenThePackWithTheFallbackPrice()
    {
        static ItemStateSnapshot Staff(uint id, int charges, int max) => Set(Weapon(id), i => {
            i.ItemType = 10;
            i.Value = 400;
            i.Charges = charges;
            i.MaxCharges = max;
        });
        var player = Player(
            [Staff(20, 5, 5), Set(Potion(21), i => { i.MiscId = 23; i.Charges = 1; i.MaxCharges = 5; i.Value = 100; }),
             Set(Potion(22), i => { i.MiscId = 60; i.Charges = 0; i.MaxCharges = 3; i.Value = 60; }), Staff(23, 1, 4)],
            body: [(HandRight, Staff(15, 0, 9)), (HandLeft, Staff(14, 2, 10))]);
        var rows = NativeStoreLists.Recharge(Smith(), player);
        Assert.Equal([14u, 21, 22, 23], Ids(rows));
        // value * (max - charges) / (max * 2).
        Assert.Equal([160u, 40, 30, 150], rows.Select(row => row.Price).ToArray());
    }

    [Fact]
    public void IdentifyListsTheSevenBodySlotsInNativeOrderThenThePackAtOneHundredGold()
    {
        var player = Player([Magic(20, identified: false), Magic(21, identified: true), Weapon(22), Magic(23, identified: false)],
            body: [(Amulet, Magic(13, false)), (RingRight, Magic(12, false)), (RingLeft, Magic(11, false)),
                   (HandRight, Magic(15, false)), (HandLeft, Magic(14, false)), (Chest, Magic(16, false)), (Head, Magic(10, false))]);
        var rows = NativeStoreLists.Identify(Smith(), player);
        Assert.Equal([10u, 16, 14, 15, 11, 12, 13, 20, 23], Ids(rows));
        Assert.All(rows, row => Assert.Equal(100u, row.Price));
    }

    [Fact]
    public void HostQuotesOverrideTheFallbackAndUnavailableQuotesSkipTheItem()
    {
        var player = Player([Damaged(20), Damaged(21), Damaged(22)], body: [(Head, Damaged(10))]);
        static StoreItemServiceQuotes Row(PlayerItemReference item, uint price, CommandRejectReason reason = CommandRejectReason.Unspecified)
        {
            var quote = new StoreServicePriceQuote { Price = price, RejectReason = reason };
            return new() { Item = item, Repair = quote.Clone(), Recharge = quote.Clone(), Identify = quote.Clone() };
        }
        var quotes = new StoreServiceQuotesSnapshot();
        quotes.Items.Add(Row(Body(Head, 10), 7));
        quotes.Items.Add(Row(Pack(0, 20), 0, CommandRejectReason.NotAllowed));
        quotes.Items.Add(Row(Pack(1, 21), 900, CommandRejectReason.InsufficientResources));
        var stock = new StoreSnapshot { StoreId = NativeStoreLists.SmithStore, Quotes = quotes };
        var rows = NativeStoreLists.Repair(stock, player);
        // Pack slot 2 has no quote row and is unavailable too.
        Assert.Equal([10u, 21], Ids(rows));
        Assert.Equal([7u, 900], rows.Select(row => row.Price).ToArray());
        Assert.Equal([Body(Head, 10), Pack(1, 21)], rows.Select(row => row.Item!).ToArray());
    }

    [Fact]
    public void VendorRowsTakeTheirStatFlagFromThePlayerAsTheBuyListsDo()
    {
        var stock = Smith();
        // The host's stock flag is not the buyer's: a Short Sword (18 Str) arrives unflagged, a heavy blade flagged.
        stock.Items.Add(new StoreItemSnapshot { StoreSlot = 0, Price = 75, State = Set(Weapon(1), i => {
            i.StatFlag = false;
            i.MinimumStrength = 18;
        }) });
        stock.Items.Add(new StoreItemSnapshot { StoreSlot = 1, Price = 900, State = Set(Weapon(2), i => {
            i.MinimumStrength = 30;
            i.MinimumDexterity = 25;
        }) });
        var player = Player();
        player.Attributes = new PlayerAttributesSnapshot {
            Strength = new AttributeSnapshot { Base = 30, Current = 30 },
            Magic = new AttributeSnapshot { Base = 10, Current = 10 },
            Dexterity = new AttributeSnapshot { Base = 20, Current = 20 },
        };
        var rows = NativeStoreLists.Vendor(stock, player);
        Assert.Equal([true, false], rows.Select(row => row.State.StatFlag).ToArray());
        Assert.Equal([NativeUiFlags.ColorWhite, NativeUiFlags.ColorRed],
            rows.Select(row => NativeInfoBox.TextColorWithStatCheck(row.State)).ToArray());
        // The stock itself is left untouched.
        Assert.False(stock.Items[0].State.StatFlag);
        Assert.True(stock.Items[1].State.StatFlag);
    }

    [Fact]
    public void VendorRowsKeepNativeSlotOrderAndTheOfferSeenAtSelection()
    {
        var stock = new StoreSnapshot { StoreId = NativeStoreLists.SmithStore };
        stock.Items.Add(new StoreItemSnapshot { StoreSlot = 2, Price = 30, State = Weapon(3), OfferId = "offer-3" });
        stock.Items.Add(new StoreItemSnapshot { StoreSlot = 0, Price = 10, State = Weapon(1) });
        stock.Items.Add(new StoreItemSnapshot { StoreSlot = 1, Price = 20, State = Set(Weapon(2), i => i.Deleted = true) });
        var rows = NativeStoreLists.Vendor(stock);
        Assert.Equal([0u, 2], rows.Select(row => row.StoreSlot!.Value).ToArray());
        Assert.Equal([null, "offer-3"], rows.Select(row => row.OfferId).ToArray());
        // Griswold's premium items come from their own list in the same slot order.
        Assert.Empty(NativeStoreLists.Premium(stock));
        stock.PremiumItems.Add(new StoreItemSnapshot { StoreSlot = 5, Price = 50, State = Weapon(5), OfferId = "premium-5" });
        stock.PremiumItems.Add(new StoreItemSnapshot { StoreSlot = 4, Price = 40, State = Weapon(4) });
        Assert.Equal([4u, 5], NativeStoreLists.Premium(stock).Select(row => row.StoreSlot!.Value).ToArray());
        Assert.Equal([0u, 2], NativeStoreLists.Vendor(stock).Select(row => row.StoreSlot!.Value).ToArray());

        // The confirmation's purchase carries the chosen row, even after the stock is refreshed.
        var store = new NativeStoreText();
        store.Open(0, new NativeStoreData {
            Towner = 0, StoreId = 1, StoreReady = true, Gold = 10_000, RoomForGold = 5000, Vendor = rows, CanPlace = _ => true,
        });
        store.StartStore(NativeTalk.SmithBuy);
        store.CurrentLine = 9;
        Assert.Null(store.StoreEnter());
        Assert.Equal(NativeTalk.Confirm, store.Active);
        var effect = store.StoreEnter();
        Assert.Equal(NativeStoreEffectKind.Purchase, effect!.Value.Kind);
        Assert.Equal("offer-3", effect.Value.Item!.OfferId);
    }

    [Fact]
    public void CanPlaceTriesWeaponAutoEquipThenTheBeltThenThePack()
    {
        var fullPack = Enumerable.Range(1, 40).Select(i => Potion((uint)(200 + i))).ToList();
        var fullBelt = Enumerable.Range(0, 8).Select(i => ((uint)i, Potion((uint)(300 + i)))).ToList();
        var bothHands = new[] { (HandLeft, Weapon(50)), (HandRight, Set(Weapon(51), i => i.ItemType = 5)) };

        // A weapon equips into an empty hand even with no other room.
        Assert.True(NativeStoreLists.CanPlace(Player(fullPack, belt: fullBelt), Weapon(1)));
        Assert.False(NativeStoreLists.CanPlace(Player(fullPack, bothHands, fullBelt), Weapon(1)));
        // Only weapons auto-equip: a helm with an empty head still needs room.
        Assert.False(NativeStoreLists.CanPlace(Player(fullPack, belt: fullBelt),
            Set(Weapon(2), i => { i.ItemClass = 2; i.EquipLocation = 4; })));
        // A usable 1x1 item takes a free belt slot, then the pack.
        Assert.True(NativeStoreLists.CanPlace(Player(fullPack, belt: fullBelt.Skip(1)), Potion(3)));
        Assert.False(NativeStoreLists.CanPlace(Player(fullPack, belt: fullBelt), Potion(3)));
        Assert.True(NativeStoreLists.CanPlace(Player(fullPack.Skip(1), belt: fullBelt), Potion(3)));
        // A weapon never goes to the belt.
        Assert.True(NativeStoreLists.CanPlace(Player(fullPack.Skip(1), bothHands, fullBelt.Skip(1)), Weapon(4)));
        Assert.False(NativeStoreLists.CanPlace(Player(fullPack, bothHands, fullBelt.Skip(1)), Weapon(4)));
    }
}
