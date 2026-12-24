using Devilution.Client.Protocol;
using Devilution.Protocol.V1;

namespace Devilution.Client.PresentationAssets;

/**
 * The item lists of stores.cpp (StartSmithSell, StartSmithRepair, StartWitchRecharge, StartStorytellerIdentify and
 * the vendor stocks) in native order. Eligibility follows the native rules, and prices are the host's quotes; without
 * quotes the native formulas are used.
 */
internal static class NativeStoreLists
{
    internal const uint SmithStore = 1, WirtStore = 3, HealerStore = 4, StorytellerStore = 11;
    private const int Head = NativeInvSlots.Head, RingLeft = NativeInvSlots.RingLeft, RingRight = NativeInvSlots.RingRight,
        Amulet = NativeInvSlots.Amulet, HandLeft = NativeInvSlots.HandLeft, HandRight = NativeInvSlots.HandRight, Chest = NativeInvSlots.Chest;
    private const int StaffType = 10, MiscUnique = 60;

    /** The buy lists set each offer's _iStatFlag to MyPlayer->CanUseItem(item) before drawing (stores.cpp). */
    internal static IReadOnlyList<NativeStoreItem> Vendor(StoreSnapshot? stock, PlayerSnapshot? player = null)
        => stock is null ? [] : Offers(stock.Items, player);

    /** Griswold's premium items in their native slots (premiumItems). */
    internal static IReadOnlyList<NativeStoreItem> Premium(StoreSnapshot? stock, PlayerSnapshot? player = null)
        => stock is null ? [] : Offers(stock.PremiumItems, player);

    private static IReadOnlyList<NativeStoreItem> Offers(IEnumerable<StoreItemSnapshot> offers, PlayerSnapshot? player)
        => offers.OrderBy(offer => offer.StoreSlot)
            .Where(offer => offer.State is { Deleted: false })
            .Select(offer => new NativeStoreItem(player is null ? offer.State : WithStatFlag(offer.State, player), offer.Price,
                offer.StoreSlot, OfferId: offer.HasOfferId ? offer.OfferId : null)).ToList();

    /**
     * Player::CanUseItem: current Strength, Magic and Dexterity meet the item's minimums. Its IsItemValid gate (the
     * multiplayer check of an item's creation flags, validation.cpp) is omitted: the authoritative host creates the
     * stock, so there is no peer-made item to reject.
     */
    internal static bool CanUseItem(PlayerSnapshot player, ItemStateSnapshot item)
        => (player.Attributes?.Strength?.Current ?? 0) >= item.MinimumStrength
            && (player.Attributes?.Magic?.Current ?? 0) >= item.MinimumMagic
            && (player.Attributes?.Dexterity?.Current ?? 0) >= item.MinimumDexterity;

    private static ItemStateSnapshot WithStatFlag(ItemStateSnapshot item, PlayerSnapshot player)
    {
        var usable = CanUseItem(player, item);
        if (item.StatFlag == usable) return item;
        var copy = item.Clone();
        copy.StatFlag = usable;
        return copy;
    }

    private static PlayerItemReference Reference(PlayerItemLocation location, uint slot, ItemStateSnapshot state)
        => new() { Location = location, Slot = slot, StableItemId = state.StableItemId };

    private static IEnumerable<(PlayerItemReference Item, ItemStateSnapshot State)> Inventory(PlayerSnapshot player)
    {
        for (var i = 0; i < player.Inventory.Count; i++)
            if (player.Inventory[i].State is { Deleted: false } state)
                yield return (Reference(PlayerItemLocation.Inventory, (uint)i, state), state);
    }

    private static (PlayerItemReference Item, ItemStateSnapshot State)? Body(PlayerSnapshot player, int slot)
        => player.Equipment.FirstOrDefault(entry => entry.Slot == slot) is { State: { Deleted: false } state }
            ? (Reference(PlayerItemLocation.Equipment, (uint)slot, state), state) : null;

    /** StartSmithSell and StartWitchSell: the pack, then the belt; at most 48 rows. */
    internal static IReadOnlyList<NativeStoreItem> Sell(StoreSnapshot stock, PlayerSnapshot player)
    {
        var rows = new List<NativeStoreItem>();
        var candidates = Inventory(player).Concat(player.Belt.OrderBy(entry => entry.Slot)
            .Where(entry => entry.State is { Deleted: false } && entry.Slot < 8)
            .Select(entry => (Reference(PlayerItemLocation.Belt, entry.Slot, entry.State), entry.State)));
        foreach (var (item, state) in candidates) {
            if (rows.Count >= NativeStoreText.MaxSellItems) break;
            if (NativeTownStorePresentation.SalePrice(stock, item, state) is { } price)
                rows.Add(new(state, price, Item: item));
        }
        return rows;
    }

    private static bool NeedsRepair(ItemStateSnapshot state)
        => state.ItemType != NativeInfoBox.MiscType && state.ItemType != NativeInfoBox.GoldType
            && state.Durability != state.MaxDurability && state.MaxDurability != NativeInfoBox.DurIndestructible;

    /** AddStoreHoldRepair's price when the host sends no quote; null when native skips the item. */
    internal static uint? RepairPrice(ItemStateSnapshot state)
    {
        var due = state.MaxDurability - state.Durability;
        if (state.MaxDurability <= 0) return null;
        if (state.Magical != NativeInfoBox.QualityNormal && state.Identified) {
            var value = 30 * state.IdentifiedValue * due / (state.MaxDurability * 100 * 2);
            return value == 0 ? null : (uint)value;
        }
        return (uint)Math.Max(state.Value * due / (state.MaxDurability * 2), 1);
    }

    /** StartSmithRepair: helmet, armor and both hands, then the pack. */
    internal static IReadOnlyList<NativeStoreItem> Repair(StoreSnapshot stock, PlayerSnapshot player)
    {
        var candidates = new[] { Head, Chest, HandLeft, HandRight }.Select(slot => Body(player, slot))
            .Where(entry => entry is { } body && body.State.Durability != body.State.MaxDurability).Select(entry => entry!.Value)
            .Concat(Inventory(player).Where(entry => NeedsRepair(entry.State)));
        return Service(stock, candidates, StoreServiceQuoteAction.Repair, RepairPrice);
    }

    private static bool CanRecharge(ItemStateSnapshot state)
        => state.ItemType == StaffType && state.Charges != state.MaxCharges
            || state.MiscId is MiscUnique or NativeInfoBox.MiscStaff && state.Charges < state.MaxCharges;

    /** StartWitchRecharge: the left hand, then the pack. */
    internal static IReadOnlyList<NativeStoreItem> Recharge(StoreSnapshot stock, PlayerSnapshot player)
    {
        var left = Body(player, HandLeft) is { } hand && (hand.State.ItemType == StaffType || hand.State.MiscId == MiscUnique)
            && hand.State.Charges != hand.State.MaxCharges ? new[] { hand } : [];
        var candidates = left.Concat(Inventory(player).Where(entry => CanRecharge(entry.State)));
        // AddStoreHoldRecharge adds the spell's staff cost, which the client does not know; the host quotes it.
        return Service(stock, candidates, StoreServiceQuoteAction.Recharge,
            state => state.MaxCharges == 0 ? null : (uint)(state.Value * (state.MaxCharges - state.Charges) / (state.MaxCharges * 2)));
    }

    private static bool NeedsIdentify(ItemStateSnapshot state)
        => state.Magical != NativeInfoBox.QualityNormal && !state.Identified;

    /** StartStorytellerIdentify: helmet, armor, hands, rings and amulet, then the pack; 100 gold each. */
    internal static IReadOnlyList<NativeStoreItem> Identify(StoreSnapshot stock, PlayerSnapshot player)
    {
        var candidates = new[] { Head, Chest, HandLeft, HandRight, RingLeft, RingRight, Amulet }.Select(slot => Body(player, slot))
            .Where(entry => entry is { } body && NeedsIdentify(body.State)).Select(entry => entry!.Value)
            .Concat(Inventory(player).Where(entry => NeedsIdentify(entry.State)));
        return Service(stock, candidates, StoreServiceQuoteAction.Identify, _ => 100);
    }

    private static List<NativeStoreItem> Service(StoreSnapshot stock,
        IEnumerable<(PlayerItemReference Item, ItemStateSnapshot State)> candidates, StoreServiceQuoteAction action,
        Func<ItemStateSnapshot, uint?> nativePrice)
    {
        var rows = new List<NativeStoreItem>();
        foreach (var (item, state) in candidates) {
            if (rows.Count >= NativeStoreText.MaxSellItems) break;
            var quote = AuthoritativeStoreServiceQuotePresentation.ResolveItem(stock, item, action, true, true);
            var price = quote.State == StoreServiceQuoteState.Legacy ? nativePrice(state) : quote.Price;
            if (quote.State == StoreServiceQuoteState.Unavailable || price is null) continue;
            rows.Add(new(state, price.Value, Item: item));
        }
        return rows;
    }

    /**
     * StoreAutoPlace(item, false): AutoEquip into an empty body slot when AutoEquipEnabled (only weapons with the
     * default options), then a free belt slot, then room in the pack.
     */
    internal static bool CanPlace(PlayerSnapshot player, ItemStateSnapshot state)
    {
        var weapon = state.ItemClass == NativeInfoBox.ClassWeapon;
        if (weapon) {
            for (var slot = Head; slot <= Chest; slot++)
                if (NativeItemRules.CanEquipInEmpty(player, state, slot)) return true;
        }
        if (NativeItemRules.CanBePlacedOnBelt(state))
            for (uint slot = 0; slot < 8; slot++)
                if (!player.Belt.Any(entry => entry.Slot == slot && entry.State is { Deleted: false })) return true;
        var occupants = InventoryLayout.Build(player.Inventory, player.InventoryGrid).Occupants;
        return NativeItemRules.FindSlotForItem(occupants, (int)Math.Max(1, state.InventoryWidth), (int)Math.Max(1, state.InventoryHeight)) is not null;
    }
}
