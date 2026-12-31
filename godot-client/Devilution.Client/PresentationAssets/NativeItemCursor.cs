using Devilution.Client.Protocol;
using Devilution.Protocol.V1;

namespace Devilution.Client.PresentationAssets;

/** An item's identity, independent of the slot it occupies (PlayerItemReferenceForSeed). */
internal readonly record struct NativeItemIdentity(uint Seed, uint StableItemId, uint CreateInfo, int ItemIndex)
{
    internal static NativeItemIdentity Of(uint seed, ItemStateSnapshot state)
        => new(seed, state.StableItemId, state.CreateInfo, state.ItemIndex);
}

/** Where an item lies: inventory list index and top-left cell, belt or body slot, or stash page and top-left cell. */
internal readonly record struct NativeItemPlace(PlayerItemLocation Location, uint Slot, uint Page = 0, int Anchor = -1)
{
    internal PlayerItemReference Reference(uint stableItemId)
        => new() { Location = Location, Slot = Slot, Page = Page, StableItemId = stableItemId };
}

internal sealed record NativeLocatedItem(NativeItemIdentity Identity, NativeItemPlace Place, ItemStateSnapshot State)
{
    internal PlayerItemReference Reference => Place.Reference(State.StableItemId);
}

/** inventory.cpp InvRect and the slot numbering (inv_xy_slot), and the stash grid of qol/stash.cpp. */
internal static class NativeInvSlots
{
    internal const int Head = 0, RingLeft = 1, RingRight = 2, Amulet = 3, HandLeft = 4, HandRight = 5, Chest = 6;
    internal const int InvFirst = 7, InvLast = 46, BeltFirst = 47, BeltLast = 54, Count = 55;
    internal const int SlotSize = 28, HalfSlot = SlotSize / 2, Columns = 10, Rows = 4;
    internal const int StashColumns = 10, StashRows = 10, StashPages = 100;

    /** Right-panel coordinates for the body and grid slots, main-panel coordinates for the belt. */
    internal static readonly NativeUiRect[] Rects = BuildRects();

    /** CheckStashButtonPress: 10 left, 1 left, withdraw gold, 1 right, 10 right. */
    internal static readonly NativeUiRect[] StashButtons = [
        new(19, 19, 27, 16), new(56, 19, 27, 16), new(93, 19, 27, 16), new(242, 19, 27, 16), new(279, 19, 27, 16),
    ];

    private static NativeUiRect[] BuildRects()
    {
        var rects = new NativeUiRect[Count];
        for (var i = 0; i < NativeHudGeometry.Equipment.Length; i++) rects[i] = NativeHudGeometry.Equipment[i];
        for (var i = 0; i < Columns * Rows; i++) rects[InvFirst + i] = NativeHudGeometry.InventoryCell(i);
        for (var i = 0; i < 8; i++) rects[BeltFirst + i] = new(205 + i * 29, 5, 29, 29);
        return rects;
    }

    /** FindTargetSlotUnderItemCursor: the top-left cell of the area the held item covers, or Count. */
    internal static int FindTargetSlot((int X, int Y)? right, (int X, int Y)? main, int width, int height)
    {
        if (right is { } r) {
            for (var slot = Head; slot <= Chest; slot++)
                if (Rects[slot].Contains(r.X, r.Y)) return slot;
            for (var slot = InvFirst; slot <= InvLast; slot++) {
                if (!Rects[slot].Contains(r.X, r.Y)) continue;
                if (height <= 1 && width <= 1) return slot;
                int dx = (width - 1) / 2, dy = (height - 1) / 2;
                if (width % 2 == 0 && Rects[slot].Contains(r.X + HalfSlot, r.Y)) dx++;
                if (height % 2 == 0 && Rects[slot].Contains(r.X, r.Y + HalfSlot)) dy++;
                var cell = slot - InvFirst;
                var row = Math.Clamp(cell / Columns - dy, 0, Math.Max(0, Rows - height));
                var column = Math.Clamp(cell % Columns - dx, 0, Math.Max(0, Columns - width));
                return InvFirst + row * Columns + column;
            }
        }
        if (main is { } m)
            for (var slot = BeltFirst; slot <= BeltLast; slot++)
                if (Rects[slot].Contains(m.X, m.Y)) return slot;
        return Count;
    }

    /** FindSlotUnderCursor for CheckInvCut. */
    internal static int? FindSlotUnderCursor((int X, int Y)? right, (int X, int Y)? main)
    {
        if (right is { } r)
            for (var slot = Head; slot < BeltFirst; slot++)
                if (Rects[slot].Contains(r.X, r.Y)) return slot;
        if (main is { } m)
            for (var slot = BeltFirst; slot < Count; slot++)
                if (Rects[slot].Contains(m.X, m.Y)) return slot;
        return null;
    }

    /** GetStashSlotCoord in stash-panel coordinates: cells are 29 pixels apart from (17, 48). */
    internal static NativeUiRect StashCell(int column, int row) => new(17 + column * 29, 48 + row * 29, 29, 29);

    internal static int? StashCellUnder(int x, int y)
    {
        for (var row = 0; row < StashRows; row++)
            for (var column = 0; column < StashColumns; column++)
                if (StashCell(column, row).Contains(x, y)) return row * StashColumns + column;
        return null;
    }

    /** stash.cpp FindTargetSlotUnderItemCursor: the top-left stash cell, or null off the grid. */
    internal static int? FindStashTarget(int x, int y, int width, int height)
    {
        for (var row = 0; row < StashRows; row++)
            for (var column = 0; column < StashColumns; column++) {
                var cell = StashCell(column, row);
                if (!cell.Contains(x, y)) continue;
                if (height <= 1 && width <= 1) return row * StashColumns + column;
                int dx = (width - 1) / 2, dy = (height - 1) / 2;
                if (width % 2 == 0 && cell.Contains(x + HalfSlot, y)) dx++;
                if (height % 2 == 0 && cell.Contains(x, y + HalfSlot)) dy++;
                var targetRow = Math.Clamp(row - dy, 0, Math.Max(0, StashRows - height));
                var targetColumn = Math.Clamp(column - dx, 0, Math.Max(0, StashColumns - width));
                return targetRow * StashColumns + targetColumn;
            }
        return null;
    }

    internal static uint PreviousPage(uint page, uint offset) => page > StashPages - 1 ? StashPages - 1 : page - Math.Min(offset, page);
    internal static uint NextPage(uint page, uint offset) => page > StashPages - 1 ? StashPages - 1 : page + Math.Min(offset, StashPages - 1 - page);
}

/** Item placement predicates of inventory.cpp (CanBePlacedOnBelt, GetItemEquipType, CanEquip, CanWield). */
internal static class NativeItemRules
{
    internal const int LocNone = 0, LocOneHand = 1, LocTwoHand = 2, LocArmor = 3, LocHelm = 4, LocRing = 5, LocAmulet = 6;
    internal const int LocUnequipable = 7, LocBelt = 8;
    internal const int TypeShield = 5, ClassWeapon = 1;
    internal const int MaxGold = 5000;

    // itemdat.tsv rows whose usable column is true (AllItemsList[IDidx].iUsable).
    private static readonly HashSet<int> UsableItemIndices = [
        0, 20, 22, 24, 25, 26, 27, 29, 30, 34, 35, 45, 77, 78, 79, 80, 81, 82, 83, 84, 85, 86, 87, 88, 89, 90, 91, 92, 93,
        94, 95, 96, 97, 98, 99, 100, 101, 102, 103, 104, 105, 106, 107, 109, 110, 112, 113, 114, 115, 116, 117, 161, 162,
        163, 164, 165, 167,
    ];

    internal static bool IsUsable(ItemStateSnapshot item) => UsableItemIndices.Contains(item.ItemIndex);
    internal static bool IsGold(ItemStateSnapshot item) => NativeInfoBox.IsGold(item);
    internal static bool IsEquipment(ItemStateSnapshot item) => item.EquipLocation is >= LocOneHand and <= LocAmulet;
    internal static bool CanEquip(ItemStateSnapshot item) => IsEquipment(item) && item.StatFlag;

    internal static bool CanBePlacedOnBelt(ItemStateSnapshot item)
        => item.InventoryWidth == 1 && item.InventoryHeight == 1 && !IsGold(item) && item.StatFlag && IsUsable(item);

    /** The belt shows the 1-8 key over usable items other than gold (DrawInvBelt). */
    internal static bool ShowsBeltKey(ItemStateSnapshot item) => IsUsable(item) && !IsGold(item);

    internal static int GetItemEquipType(int slot, int desired) => slot switch {
        NativeInvSlots.Head => LocHelm,
        NativeInvSlots.RingLeft or NativeInvSlots.RingRight => LocRing,
        NativeInvSlots.Amulet => LocAmulet,
        NativeInvSlots.HandLeft or NativeInvSlots.HandRight => desired == LocTwoHand ? LocTwoHand : LocOneHand,
        NativeInvSlots.Chest => LocArmor,
        >= NativeInvSlots.BeltFirst and <= NativeInvSlots.BeltLast => LocBelt,
        _ => LocUnequipable,
    };

    /** CanEquip(player, item, bodyLocation) for an empty body slot. */
    internal static bool CanEquipInEmpty(PlayerSnapshot player, ItemStateSnapshot item, int slot)
    {
        if (!CanEquip(item) || player.CombatMode > PlayerCombatMode.WalkSideways || At(player, slot) is not null) return false;
        return slot switch {
            NativeInvSlots.Amulet => item.EquipLocation == LocAmulet,
            NativeInvSlots.Chest => item.EquipLocation == LocArmor,
            NativeInvSlots.HandLeft or NativeInvSlots.HandRight => CanWield(player, item),
            NativeInvSlots.Head => item.EquipLocation == LocHelm,
            NativeInvSlots.RingLeft or NativeInvSlots.RingRight => item.EquipLocation == LocRing,
            _ => false,
        };
    }

    /** CanWield without the Hellfire dual-wield class flag. */
    internal static bool CanWield(PlayerSnapshot player, ItemStateSnapshot item)
    {
        if (!CanEquip(item) || item.EquipLocation is not (LocOneHand or LocTwoHand)) return false;
        var left = At(player, NativeInvSlots.HandLeft);
        var right = At(player, NativeInvSlots.HandRight);
        if (left is null && right is null) return true;
        if (left is not null && right is not null) return false;
        var occupied = left ?? right!;
        return item.EquipLocation == LocOneHand && occupied.EquipLocation == LocOneHand && item.ItemClass != occupied.ItemClass;
    }

    internal static ItemStateSnapshot? At(PlayerSnapshot player, int bodySlot)
    {
        foreach (var item in player.Equipment)
            if (item.Slot == bodySlot && item.State is { Deleted: false } state) return state;
        return null;
    }

    /** RoomForGold: free cells hold a full pile; partial piles hold the rest. */
    internal static int RoomForGold(PlayerSnapshot player)
    {
        var layout = InventoryLayout.Build(player.Inventory, player.InventoryGrid);
        var amount = 0;
        for (var cell = 0; cell < layout.Occupants.Count; cell++) {
            var index = layout.Occupants[cell];
            if (index < 0) { amount += MaxGold; continue; }
            if (layout.Anchors[index] != cell) continue;
            if (player.Inventory[index].State is { } pile && IsGold(pile) && pile.Value < MaxGold) amount += MaxGold - pile.Value;
        }
        return amount;
    }

    /** The withdrawal amount is clamped to min(RoomForGold, stash gold), as its NumberInputState is. */
    internal static string ClampWithdrawText(string text, int maximum)
        => text.Length == 0 ? text : long.TryParse(text, out var value) && value > maximum ? Math.Max(0, maximum).ToString() : text;

    /** FindSlotForItem: the native search order for automatic inventory placement. */
    internal static int? FindSlotForItem(IReadOnlyList<int> occupants, int width, int height, int ignore = -1)
    {
        bool Fits(int cell)
        {
            var row = cell / NativeInvSlots.Columns;
            for (var j = 0; j < height; j++, row++) {
                if (row >= NativeInvSlots.Rows) return false;
                var column = cell % NativeInvSlots.Columns;
                for (var i = 0; i < width; i++, column++) {
                    if (column >= NativeInvSlots.Columns) return false;
                    var occupant = occupants[row * NativeInvSlots.Columns + column];
                    if (occupant >= 0 && occupant != ignore) return false;
                }
            }
            return true;
        }
        if (height == 1) {
            for (var i = 30; i <= 39; i++) if (Fits(i)) return i;
            for (var x = 9; x >= 0; x--) for (var y = 2; y >= 0; y--) if (Fits(10 * y + x)) return 10 * y + x;
            return null;
        }
        if (height == 2) {
            for (var x = 10 - width; x >= 0; x--) for (var y = 0; y < 3; y++) if (Fits(10 * y + x)) return 10 * y + x;
            return null;
        }
        if (width == 1 && height == 3) {
            for (var i = 0; i < 20; i++) if (Fits(i)) return i;
            return null;
        }
        if (width == 2 && height == 3) {
            for (var i = 0; i < 9; i++) if (Fits(i)) return i;
            for (var i = 10; i < 19; i++) if (Fits(i)) return i;
            return null;
        }
        return null;
    }
}

internal enum NativePasteOutcome
{
    /** Native does nothing (off the grid, two items under the item, wrong body slot, busy). */
    Ignore,
    /** "I can't use this yet." */
    CannotUse,
    /** The item goes back where it lies; no command is needed. */
    PutBack,
    /** Send Command; Displaced, if any, comes onto the cursor once the host applies it. */
    Send,
    /** Native allows it, but no existing authoritative command performs it (see Reason). */
    Unsupported,
}

internal sealed record NativePastePlan(NativePasteOutcome Outcome, Command? Command = null, NativeItemIdentity? Displaced = null,
    string? Reason = null)
{
    internal static readonly NativePastePlan Ignored = new(NativePasteOutcome.Ignore);
    internal static NativePastePlan Gap(string reason) => new(NativePasteOutcome.Unsupported, Reason: reason);
}

/**
 * The local cursor of the Classic interface. The protocol has no "held" location for a carried item, so a picked item
 * stays in its authoritative slot (hidden there) until a click places it; only that final placement is sent, as the
 * native server-backed client does (BeginInventoryItemDrag / MoveItem / AutoEquipItem / DropItem). A host rejection
 * leaves the item in its slot, so clearing the cursor is the whole recovery.
 * An item picked up from the floor onto the cursor is the server's PlayerSnapshot.held_item instead: it has no slot,
 * placing it moves it from PLAYER_ITEM_LOCATION_HELD, and what it displaces becomes the next held item.
 */
internal sealed class NativeItemCursor
{
    private const double PendingTimeout = 3.0;
    private NativeLocatedItem? held;
    private Pending? pending;

    private sealed record Pending(NativeLocatedItem Placed, NativeItemIdentity? Displaced, ulong Sequence, double Deadline)
    {
        internal bool Accepted { get; set; }
    }

    internal NativeLocatedItem? Held => held;
    internal bool Active => held is not null || pending is not null;
    internal bool Waiting => pending is not null;
    /** The slot whose icon is lifted onto the cursor (or sent and not yet moved). */
    internal NativeItemPlace? HiddenPlace => pending?.Placed.Place ?? held?.Place;

    internal void Pick(NativeLocatedItem item)
    {
        pending = null;
        held = item;
    }

    internal void Clear()
    {
        held = null;
        pending = null;
    }

    /** The held item was sent to the host. Sequence zero means the command was never queued. */
    internal void BeginPlacement(ulong sequence, NativeItemIdentity? displaced, double now)
    {
        if (held is not { } placed) return;
        held = null;
        pending = sequence == 0 ? null : new Pending(placed, displaced, sequence, now + PendingTimeout);
    }

    internal void ObserveReceipt(ulong sequence, bool accepted)
    {
        if (pending is not { } wait || wait.Sequence != sequence) return;
        if (accepted) wait.Accepted = true;
        else pending = null;
    }

    internal void Retry(ulong previous, ulong next)
    {
        if (pending is { } wait && wait.Sequence == previous) pending = wait with { Sequence = next };
    }

    /** The server's own cursor item. */
    internal static NativeLocatedItem? ServerHeld(PlayerSnapshot player)
        => player.HeldItem is { State: { Deleted: false } state } item
            ? new(NativeItemIdentity.Of(item.ItemSeed, state), new(PlayerItemLocation.Held, 0), state) : null;

    /**
     * Re-resolves the cursor against an admitted snapshot; returns the held item, if any. placesServerItem: the host
     * accepts placements of its held item; otherwise that item can only be dropped, and it is not returned.
     */
    internal NativeLocatedItem? Observe(PlayerSnapshot? player, double now, bool placesServerItem = false)
    {
        if (player is not { Life: > 0 }) {
            Clear();
            return null;
        }
        if (player.HeldItem is not null) {
            // It displaces a local lift, whose item never left its slot. A sent placement holds it until it changes.
            var server = placesServerItem ? ServerHeld(player) : null;
            if (pending is not { Placed.Place.Location: PlayerItemLocation.Held } sent || server is null
                || sent.Placed.Identity != server.Identity || sent.Placed.State.Value != server.State.Value || now >= sent.Deadline)
                pending = null;
            return held = pending is null ? server : null;
        }
        if (pending?.Placed.Place.Location == PlayerItemLocation.Held) pending = null;
        if (held?.Place.Location == PlayerItemLocation.Held) held = null;
        if (pending is { } wait) {
            var placed = Locate(player, wait.Placed.Identity, wait.Placed.Place);
            var moved = placed is null || placed.Place != wait.Placed.Place;
            if (moved || wait.Accepted && now >= wait.Deadline) {
                pending = null;
                held = wait.Displaced is { } displaced ? Locate(player, displaced, null) : null;
            } else if (now >= wait.Deadline) {
                pending = null;
            }
            return held;
        }
        if (held is { } current) held = Locate(player, current.Identity, current.Place);
        return held;
    }

    /** Every place of the item; an exact match of the preferred place wins over the first match. */
    internal static NativeLocatedItem? Locate(PlayerSnapshot player, NativeItemIdentity identity, NativeItemPlace? preferred)
    {
        NativeLocatedItem? first = null;
        foreach (var candidate in Items(player)) {
            if (candidate.Identity != identity) continue;
            if (preferred is { } place && candidate.Place == place) return candidate;
            first ??= candidate;
        }
        return first;
    }

    internal static IEnumerable<NativeLocatedItem> Items(PlayerSnapshot player)
    {
        var layout = InventoryLayout.Build(player.Inventory, player.InventoryGrid);
        for (var i = 0; i < player.Inventory.Count; i++)
            if (player.Inventory[i].State is { Deleted: false } state)
                yield return new(NativeItemIdentity.Of(player.Inventory[i].ItemSeed, state),
                    new(PlayerItemLocation.Inventory, (uint)i, 0, layout.Anchors[i]), state);
        foreach (var item in player.Belt)
            if (item.State is { Deleted: false } state)
                yield return new(NativeItemIdentity.Of(item.ItemSeed, state), new(PlayerItemLocation.Belt, item.Slot), state);
        foreach (var item in player.Equipment)
            if (item.State is { Deleted: false } state)
                yield return new(NativeItemIdentity.Of(item.ItemSeed, state), new(PlayerItemLocation.Equipment, item.Slot), state);
        if (!player.StashOpen) yield break;
        foreach (var item in player.Stash)
            if (item.Item is { State: { Deleted: false } state } stored)
                yield return new(NativeItemIdentity.Of(stored.ItemSeed, state),
                    new(PlayerItemLocation.Stash, item.Cell, item.Page, (int)item.Cell), state);
    }

    /** The item a cut at a slot lifts: a body slot, any cell of an inventory item, or a belt slot. */
    internal static NativeLocatedItem? ItemAtSlot(PlayerSnapshot player, int slot)
    {
        if (slot is >= NativeInvSlots.Head and <= NativeInvSlots.Chest)
            return Items(player).FirstOrDefault(item => item.Place.Location == PlayerItemLocation.Equipment && item.Place.Slot == slot);
        if (slot is >= NativeInvSlots.InvFirst and <= NativeInvSlots.InvLast) {
            var layout = InventoryLayout.Build(player.Inventory, player.InventoryGrid);
            var index = layout.Occupants[slot - NativeInvSlots.InvFirst];
            return index < 0 ? null
                : Items(player).FirstOrDefault(item => item.Place.Location == PlayerItemLocation.Inventory && item.Place.Slot == index);
        }
        if (slot is >= NativeInvSlots.BeltFirst and <= NativeInvSlots.BeltLast)
            return Items(player).FirstOrDefault(item => item.Place.Location == PlayerItemLocation.Belt
                && item.Place.Slot == slot - NativeInvSlots.BeltFirst);
        return null;
    }

    internal static NativeLocatedItem? StashItemAt(PlayerSnapshot player, uint page, int cell)
    {
        var layout = StashLayout.Build(player.Stash, page);
        var index = cell >= 0 && cell < layout.Occupants.Count ? layout.Occupants[cell] : -1;
        if (index < 0) return null;
        var entry = player.Stash[index];
        return Items(player).FirstOrDefault(item => item.Place.Location == PlayerItemLocation.Stash
            && item.Place.Page == entry.Page && item.Place.Slot == entry.Cell);
    }
}
