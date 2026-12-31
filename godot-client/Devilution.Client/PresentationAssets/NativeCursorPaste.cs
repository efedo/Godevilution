using Devilution.Client.Protocol;
using Devilution.Protocol.V1;

namespace Devilution.Client.PresentationAssets;

/**
 * CheckInvPaste, CheckStashPaste, the automatic moves of CheckInvCut and TryDropItem, mapped onto the existing
 * authoritative commands. The host swaps a displaced item into the held item's old slot; the Classic cursor then lifts
 * it from there, which is what native shows. Where the host's swap could not hold the displaced item, the plan is
 * Unsupported rather than a command that would be rejected or would leave an item in a slot it cannot occupy.
 */
internal static class NativeCursorPaste
{
    internal static NativePastePlan Plan(PlayerSnapshot player, NativeLocatedItem held, int slot)
    {
        if (slot is < 0 or >= NativeInvSlots.Count) return NativePastePlan.Ignored;
        var item = held.State;
        var desired = item.EquipLocation;
        var location = NativeItemRules.GetItemEquipType(slot, desired);
        if (location == NativeItemRules.LocBelt) {
            if (!NativeItemRules.CanBePlacedOnBelt(item)) return NativePastePlan.Ignored;
        } else if (location != NativeItemRules.LocUnequipable && desired != location) {
            return NativePastePlan.Ignored;
        }
        if (location is not (NativeItemRules.LocUnequipable or NativeItemRules.LocBelt)) {
            if (!item.StatFlag) return new(NativePasteOutcome.CannotUse);
            if (player.CombatMode > PlayerCombatMode.WalkSideways) return NativePastePlan.Ignored;
            return Equip(player, held, slot, location);
        }
        return location == NativeItemRules.LocBelt
            ? Belt(player, held, (uint)(slot - NativeInvSlots.BeltFirst))
            : Inventory(player, held, slot - NativeInvSlots.InvFirst);
    }

    private static NativePastePlan Equip(PlayerSnapshot player, NativeLocatedItem held, int slot, int location)
    {
        var source = held.Place;
        if (source.Location == PlayerItemLocation.Equipment) {
            // Natively the lifted item has left its slot, so placing it on its own slot puts it back.
            if (location == NativeItemRules.LocTwoHand) {
                // ChangeTwoHandItem: the weapon lands in the left hand and the other hand's item is displaced.
                var other = source.Slot == NativeInvSlots.HandLeft ? NativeInvSlots.HandRight : NativeInvSlots.HandLeft;
                var displaced = Located(player, PlayerItemLocation.Equipment, (uint)other);
                if (source.Slot == NativeInvSlots.HandLeft && displaced is null) return new(NativePasteOutcome.PutBack);
                return Send(AutoEquip(held, NativeInvSlots.HandLeft), displaced?.Identity);
            }
            if (source.Slot == slot) return new(NativePasteOutcome.PutBack);
            var occupant = Located(player, PlayerItemLocation.Equipment, (uint)slot);
            if (occupant is null) return Send(Move(held, new() { Location = PlayerItemLocation.Equipment, Slot = (uint)slot }));
            // The host swaps the occupant into the source body slot.
            var lies = occupant.State.EquipLocation == NativeItemRules.GetItemEquipType((int)source.Slot, occupant.State.EquipLocation)
                && occupant.State.EquipLocation != NativeItemRules.LocTwoHand && occupant.State.StatFlag;
            return lies ? Send(Move(held, new() { Location = PlayerItemLocation.Equipment, Slot = (uint)slot }), occupant.Identity)
                : NativePastePlan.Gap("The displaced item cannot take the held item's body slot.");
        }
        if (source.Location is not (PlayerItemLocation.Inventory or PlayerItemLocation.Held) && NativeItemRules.CanEquipInEmpty(player, held.State, slot))
            return Send(Move(held, new() { Location = PlayerItemLocation.Equipment, Slot = (uint)slot }));
        // ChangeTwoHandItem always equips the left hand. The host parks displaced items in the inventory, or refuses
        // when there is no room; the cursor lifts the one native leaves held.
        var bodySlot = location == NativeItemRules.LocTwoHand ? NativeInvSlots.HandLeft : slot;
        return Send(AutoEquip(held, bodySlot), DisplacedByEquip(player, held.State, slot, location)?.Identity);
    }

    private static Command AutoEquip(NativeLocatedItem held, int bodySlot) => new() {
        AutoEquipItemRequested = new AutoEquipItemRequested { Item = held.Reference, EquipmentSlot = (uint)bodySlot },
    };

    /** ChangeBodyEquipment, ChangeEquippedItem and ChangeTwoHandItem: the item that ends on the cursor. */
    internal static NativeLocatedItem? DisplacedByEquip(PlayerSnapshot player, ItemStateSnapshot item, int slot, int location)
    {
        NativeLocatedItem? AtSlot(int body) => Located(player, PlayerItemLocation.Equipment, (uint)body);
        if (location == NativeItemRules.LocOneHand) {
            var other = slot == NativeInvSlots.HandLeft ? NativeInvSlots.HandRight : NativeInvSlots.HandLeft;
            var otherItem = AtSlot(other);
            var pasteIntoSelected = otherItem is null || otherItem.State.ItemClass != item.ItemClass;
            var dequipTwoHanded = otherItem is { State.EquipLocation: NativeItemRules.LocTwoHand };
            return dequipTwoHanded ? otherItem : AtSlot(pasteIntoSelected ? slot : other);
        }
        if (location == NativeItemRules.LocTwoHand) {
            var left = AtSlot(NativeInvSlots.HandLeft);
            var right = AtSlot(NativeInvSlots.HandRight);
            if (left is not null && right is not null) return right.State.ItemType == NativeItemRules.TypeShield ? left : right;
            return left ?? right;
        }
        return AtSlot(slot);
    }

    private static NativePastePlan Belt(PlayerSnapshot player, NativeLocatedItem held, uint belt)
    {
        if (held.Place is { Location: PlayerItemLocation.Belt } source && source.Slot == belt) return new(NativePasteOutcome.PutBack);
        var destination = new PlayerItemReference { Location = PlayerItemLocation.Belt, Slot = belt };
        var occupant = Located(player, PlayerItemLocation.Belt, belt);
        if (occupant is null) return Send(Move(held, destination));
        if (held.Place.Location == PlayerItemLocation.Equipment)
            return NativePastePlan.Gap("A body item cannot take a belt item's place.");
        return Send(Move(held, destination), occupant.Identity);
    }

    private static NativePastePlan Inventory(PlayerSnapshot player, NativeLocatedItem held, int target)
    {
        var layout = InventoryLayout.Build(player.Inventory, player.InventoryGrid);
        var heldIndex = held.Place.Location == PlayerItemLocation.Inventory ? (int)held.Place.Slot : -1;
        int width = (int)Math.Max(1, held.State.InventoryWidth), height = (int)Math.Max(1, held.State.InventoryHeight);
        var destination = new PlayerItemReference { Location = PlayerItemLocation.Inventory, Slot = (uint)target };
        int overlapped;
        if (NativeItemRules.IsGold(held.State)) {
            // GetPrevItemId for gold looks only at the target cell.
            var cell = layout.Occupants[target];
            overlapped = cell == heldIndex ? -1 : cell;
            // The host merges gold dropped on gold up to MaxGold; a remainder stays in the held pile's cell.
            if (overlapped >= 0 && player.Inventory[overlapped].State is { } pile && NativeItemRules.IsGold(pile))
                return heldIndex >= 0 || held.Place.Location == PlayerItemLocation.Held ? Send(Move(held, destination)) : NativePastePlan.Ignored;
        } else {
            overlapped = -1;
            for (var y = 0; y < height; y++)
                for (var x = 0; x < width; x++) {
                    var index = layout.Occupants[(target / NativeInvSlots.Columns + y) * NativeInvSlots.Columns + target % NativeInvSlots.Columns + x];
                    if (index < 0 || index == heldIndex || index == overlapped) continue;
                    if (overlapped >= 0) return NativePastePlan.Ignored;
                    overlapped = index;
                }
        }
        if (overlapped < 0) {
            if (heldIndex < 0) return Send(Move(held, destination));
            if (held.Place.Anchor == target) return new(NativePasteOutcome.PutBack);
            // MoveInventoryItemRequested ignores the item's own cells, which MoveItem would treat as a swap with itself.
            return Send(new Command {
                MoveInventoryItemRequested = new MoveInventoryItemRequested {
                    InventoryIndex = (uint)heldIndex, TargetCell = (uint)target, Item = held.Reference,
                },
            });
        }
        // The displaced item becomes the server's held item, wherever it lay.
        if (held.Place.Location == PlayerItemLocation.Held) return Send(Move(held, destination));
        if (layout.Occupants[target] != overlapped)
            return NativePastePlan.Gap("The host swaps only with the item under the target's top-left cell.");
        var displaced = Located(player, PlayerItemLocation.Inventory, (uint)overlapped)!;
        if (!CanTakeSourcePlace(player, held, displaced, layout))
            return NativePastePlan.Gap("The displaced item does not fit where the held item lies.");
        return Send(Move(held, destination), displaced.Identity);
    }

    internal static NativePastePlan PlanStash(PlayerSnapshot player, NativeLocatedItem held, uint page, int target)
    {
        var item = held.State;
        if (NativeItemRules.IsGold(item)) {
            if (item.Value <= 0) return NativePastePlan.Ignored;
            if (held.Place.Location == PlayerItemLocation.Held)
                return Send(Move(held, new() { Location = PlayerItemLocation.Stash, Page = page }));
            return Send(new Command { DepositStashGoldRequested = new DepositStashGoldRequested { Amount = (uint)item.Value } });
        }
        int width = (int)Math.Max(1, item.InventoryWidth), height = (int)Math.Max(1, item.InventoryHeight);
        var layout = StashLayout.Build(player.Stash, page);
        var heldIndex = held.Place.Location == PlayerItemLocation.Stash && held.Place.Page == page
            ? StashIndex(player, held.Place) : -1;
        var overlapped = -1;
        for (var y = 0; y < height; y++)
            for (var x = 0; x < width; x++) {
                var index = layout.Occupants[(target / NativeInvSlots.StashColumns + y) * NativeInvSlots.StashColumns
                    + target % NativeInvSlots.StashColumns + x];
                if (index < 0 || index == heldIndex || index == overlapped) continue;
                if (overlapped >= 0) return NativePastePlan.Ignored;
                overlapped = index;
            }
        var destination = new PlayerItemReference { Location = PlayerItemLocation.Stash, Page = page, Slot = (uint)target };
        if (held.Place.Location == PlayerItemLocation.Held) return Send(Move(held, destination));
        if (overlapped < 0) {
            if (heldIndex >= 0 && held.Place.Anchor == target) return new(NativePasteOutcome.PutBack);
            // A stash item dropped over its own cells simply moves there; the host does the same.
            return Send(Move(held, destination));
        }
        // The host swaps with the item covering the target cells and places the held item at the target, as native does.
        var entry = player.Stash[overlapped];
        var displaced = NativeItemCursor.Items(player).First(candidate => candidate.Place.Location == PlayerItemLocation.Stash
            && candidate.Place.Page == entry.Page && candidate.Place.Slot == entry.Cell);
        if (!CanTakeSourcePlace(player, held, displaced, InventoryLayout.Build(player.Inventory, player.InventoryGrid),
                (page, target)))
            return NativePastePlan.Gap("The displaced item does not fit where the held item lies.");
        return Send(Move(held, destination), displaced.Identity);
    }

    /**
     * The host's swap puts the displaced item into the held item's old place and refuses the move when it does not
     * fit there (native would put it on the cursor). stashTarget is where the held item lands in the stash.
     */
    private static bool CanTakeSourcePlace(PlayerSnapshot player, NativeLocatedItem held, NativeLocatedItem displaced,
        InventoryLayout inventory, (uint Page, int Cell)? stashTarget = null)
    {
        var item = displaced.State;
        int width = (int)Math.Max(1, item.InventoryWidth), height = (int)Math.Max(1, item.InventoryHeight);
        switch (held.Place.Location) {
        case PlayerItemLocation.Inventory:
            return held.Place.Anchor >= 0 && Fits(inventory.Occupants, NativeInvSlots.Columns, NativeInvSlots.Rows,
                held.Place.Anchor, width, height, (int)held.Place.Slot,
                displaced.Place.Location == PlayerItemLocation.Inventory ? (int)displaced.Place.Slot : -1);
        case PlayerItemLocation.Belt:
            return NativeItemRules.CanBePlacedOnBelt(item);
        case PlayerItemLocation.Equipment:
            return item.StatFlag && item.EquipLocation != NativeItemRules.LocTwoHand
                && item.EquipLocation == NativeItemRules.GetItemEquipType((int)held.Place.Slot, item.EquipLocation);
        case PlayerItemLocation.Stash:
            var page = StashLayout.Build(player.Stash, held.Place.Page);
            var ignoreDisplaced = displaced.Place.Location == PlayerItemLocation.Stash && displaced.Place.Page == held.Place.Page
                ? StashIndex(player, displaced.Place) : -1;
            var occupants = page.Occupants.ToArray();
            if (stashTarget is { } landing && landing.Page == held.Place.Page) {
                // The held item already lies at its target when the displaced item is placed.
                int heldWidth = (int)Math.Max(1, held.State.InventoryWidth), heldHeight = (int)Math.Max(1, held.State.InventoryHeight);
                for (var y = 0; y < heldHeight; y++)
                    for (var x = 0; x < heldWidth; x++)
                        occupants[(landing.Cell / NativeInvSlots.StashColumns + y) * NativeInvSlots.StashColumns
                            + landing.Cell % NativeInvSlots.StashColumns + x] = int.MaxValue;
            }
            return Fits(occupants, NativeInvSlots.StashColumns, NativeInvSlots.StashRows, held.Place.Anchor, width, height,
                StashIndex(player, held.Place), ignoreDisplaced);
        default:
            return false;
        }
    }

    private static bool Fits(IReadOnlyList<int> occupants, int columns, int rows, int anchor, int width, int height, int ignoreA, int ignoreB)
    {
        if (anchor < 0) return false;
        int column = anchor % columns, row = anchor / columns;
        if (column + width > columns || row + height > rows) return false;
        for (var y = 0; y < height; y++)
            for (var x = 0; x < width; x++) {
                var occupant = occupants[(row + y) * columns + column + x];
                if (occupant >= 0 && occupant != ignoreA && occupant != ignoreB) return false;
            }
        return true;
    }

    private static int StashIndex(PlayerSnapshot player, NativeItemPlace place)
    {
        for (var i = 0; i < player.Stash.Count; i++)
            if (player.Stash[i].Page == place.Page && player.Stash[i].Cell == place.Slot) return i;
        return -1;
    }

    /**
     * CheckInvCut with Shift: a body item goes to the inventory, an inventory item to the belt or its body slot, a belt
     * item to the inventory (the server-backed automatic moves). Null with failed=true means "I have no room".
     */
    internal static Command? AutomaticMove(PlayerSnapshot player, NativeLocatedItem item, out bool failed)
    {
        failed = false;
        var layout = InventoryLayout.Build(player.Inventory, player.InventoryGrid);
        int width = (int)Math.Max(1, item.State.InventoryWidth), height = (int)Math.Max(1, item.State.InventoryHeight);
        switch (item.Place.Location) {
        case PlayerItemLocation.Equipment:
        case PlayerItemLocation.Belt:
            if (NativeItemRules.FindSlotForItem(layout.Occupants, width, height) is { } cell)
                return Move(item, new() { Location = PlayerItemLocation.Inventory, Slot = (uint)cell });
            failed = true;
            return null;
        case PlayerItemLocation.Inventory:
            if (NativeItemRules.CanBePlacedOnBelt(item.State)) {
                for (uint belt = 0; belt < 8; belt++)
                    if (Located(player, PlayerItemLocation.Belt, belt) is null)
                        return Move(item, new() { Location = PlayerItemLocation.Belt, Slot = belt });
                failed = true;
                return null;
            }
            if (NativeItemRules.CanEquip(item.State))
                return new Command { AutoEquipItemRequested = new AutoEquipItemRequested { Item = item.Reference } };
            return null;
        default:
            return null;
        }
    }

    /** CheckStashCut with Shift: a belt item goes to the first free belt slot, equipment to its body slot; else null. */
    internal static Command? AutomaticStashMove(PlayerSnapshot player, NativeLocatedItem item)
    {
        if (!NativeItemRules.CanBePlacedOnBelt(item.State))
            return NativeItemRules.CanEquip(item.State)
                ? new Command { AutoEquipItemRequested = new AutoEquipItemRequested { Item = item.Reference } } : null;
        for (uint belt = 0; belt < 8; belt++)
            if (Located(player, PlayerItemLocation.Belt, belt) is null)
                return Move(item, new() { Location = PlayerItemLocation.Belt, Slot = belt });
        return null;
    }

    /** TransferItemToStash (Ctrl-click with the stash open): the first free area from the shown page onward. */
    internal static Command? TransferToStash(PlayerSnapshot player, NativeLocatedItem item, uint page)
    {
        if (NativeItemRules.IsGold(item.State))
            return item.State.Value > 0 ? new Command { DepositStashGoldRequested = new() { Amount = (uint)item.State.Value } } : null;
        int width = (int)Math.Max(1, item.State.InventoryWidth), height = (int)Math.Max(1, item.State.InventoryHeight);
        for (uint counter = 0; counter < NativeInvSlots.StashPages; counter++) {
            var index = (page + counter) % NativeInvSlots.StashPages;
            var layout = StashLayout.Build(player.Stash, index);
            for (var y = 0; y <= NativeInvSlots.StashRows - height; y++)
                for (var x = 0; x <= NativeInvSlots.StashColumns - width; x++)
                    if (Fits(layout.Occupants, NativeInvSlots.StashColumns, NativeInvSlots.StashRows, y * 10 + x, width, height, -1, -1))
                        return Move(item, new() { Location = PlayerItemLocation.Stash, Page = index, Slot = (uint)(y * 10 + x) });
        }
        return null;
    }

    /** TransferItemToInventory (Ctrl-click a stash item). */
    internal static Command? TransferToInventory(PlayerSnapshot player, NativeLocatedItem item)
    {
        var layout = InventoryLayout.Build(player.Inventory, player.InventoryGrid);
        return NativeItemRules.FindSlotForItem(layout.Occupants, (int)Math.Max(1, item.State.InventoryWidth),
                (int)Math.Max(1, item.State.InventoryHeight)) is { } cell
            ? Move(item, new() { Location = PlayerItemLocation.Inventory, Slot = (uint)cell }) : null;
    }

    /** TryDropItem's server-backed command: stash items cannot be dropped into the world, and the server's own held item has its command. */
    internal static Command? Drop(NativeLocatedItem item, (int X, int Y) tile) => item.Place.Location switch {
        PlayerItemLocation.Stash => null,
        PlayerItemLocation.Held => new Command { DropHeldItemRequested = new DropHeldItemRequested { TargetX = tile.X, TargetY = tile.Y } },
        _ => new Command { DropItemRequested = new DropItemRequested { Item = item.Reference, TargetX = tile.X, TargetY = tile.Y } },
    };

    /** FindAdjacentPositionForItem: facing, then alternately left and right of it, behind, and the origin. */
    internal static (int X, int Y)? FindAdjacentPosition((int X, int Y) origin, int facing, Func<int, int, bool> canPut)
    {
        int[] order = [0, 7, 1, 6, 2, 5, 3, 4];
        foreach (var turn in order) {
            var (dx, dy) = Offset((facing + turn) % 8);
            if (canPut(origin.X + dx, origin.Y + dy)) return (origin.X + dx, origin.Y + dy);
        }
        return canPut(origin.X, origin.Y) ? origin : null;
    }

    /** Displacement(Direction): South, SouthWest, West, NorthWest, North, NorthEast, East, SouthEast. */
    internal static (int X, int Y) Offset(int direction) => direction switch {
        0 => (1, 1), 1 => (0, 1), 2 => (-1, 1), 3 => (-1, 0), 4 => (-1, -1), 5 => (0, -1), 6 => (1, -1), 7 => (1, 0), _ => (0, 0),
    };

    private static NativeLocatedItem? Located(PlayerSnapshot player, PlayerItemLocation location, uint slot)
        => NativeItemCursor.Items(player).FirstOrDefault(item => item.Place.Location == location && item.Place.Slot == slot);

    private static Command Move(NativeLocatedItem item, PlayerItemReference destination)
        => new() { MoveItemRequested = new MoveItemRequested { Item = item.Reference, Destination = destination } };

    private static NativePastePlan Send(Command command, NativeItemIdentity? displaced = null)
        => new(NativePasteOutcome.Send, command, displaced);
}
