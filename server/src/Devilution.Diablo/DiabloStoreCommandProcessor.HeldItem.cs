using Devilution.Domain.Inventory;

namespace Devilution.Diablo;

/**
 * inventory.cpp CheckInvPaste and qol/stash.cpp CheckStashPaste for the server's cursor item. The item it displaces
 * takes its place on the cursor. Every rule is checked before the first change, so a refusal changes nothing and the
 * item is always in exactly one place.
 */
public sealed partial class DiabloStoreCommandProcessor
{
    /** Off for command logs older than replay version 13, whose hosts could only drop the cursor item. */
    internal bool PlacesHeldItem { get; set; } = true;

    private static readonly DiabloIntentResult HeldPlacementRefused = DiabloIntentResult.Rejected(DiabloRuleFailure.NotAllowed);

    private bool TryGetHeldItem(AuthoritativePlayerState player, DiabloPlayerItemReference reference, out OwnedStoreItem held)
    {
        held = player.HeldItem!;
        return PlacesHeldItem && player.Life > 0 && player.HeldItem is { State.Deleted: false }
            && reference.Slot == 0 && MatchesStableIdentity(held.State, reference);
    }

    private bool IsGold(OwnedStoreItem item) => DiabloGoldInventory.HasGoldIdentity(item.State, combatRules, items);

    private DiabloIntentResult PlaceHeldItem(
        AuthoritativePlayerState player,
        DiabloPlayerItemReference source,
        DiabloPlayerItemReference destination)
    {
        if (!TryGetHeldItem(player, source, out var held)
            || IsGold(held) && !DiabloGoldInventory.IsValidStack(held, combatRules, items))
            return DiabloIntentResult.Rejected(DiabloRuleFailure.InvalidTarget);
        return destination.Location switch {
            DiabloPlayerItemLocation.Inventory => PlaceHeldInInventory(player, held, destination.Slot),
            DiabloPlayerItemLocation.Belt => PlaceHeldInBelt(player, held, destination),
            DiabloPlayerItemLocation.Stash => PlaceHeldInStash(player, held, destination),
            _ => DiabloIntentResult.Rejected(DiabloRuleFailure.InvalidTarget),
        };
    }

    /** ChangeInvItem: gold merges with a pile, and one overlapped item changes places with the held one. */
    private DiabloIntentResult PlaceHeldInInventory(AuthoritativePlayerState player, OwnedStoreItem held, uint cell)
    {
        int width = held.State.InventoryWidth, height = held.State.InventoryHeight;
        if (!InventoryGridLayout.IsWithinBounds(player.InventoryGrid.Count, cell, width, height))
            return DiabloIntentResult.Rejected(DiabloRuleFailure.InvalidTarget);
        var occupant = -1;
        for (var row = 0; row < height; row++)
            for (var column = 0; column < width; column++) {
                var index = InventoryGridLayout.GetItemIndexAt(player.InventoryGrid, cell + (uint)(row * NativeInventoryColumns + column));
                if (index < 0 || index == occupant)
                    continue;
                if (occupant >= 0)
                    return HeldPlacementRefused;
                occupant = index;
            }
        var displaced = occupant >= 0 ? player.Inventory[occupant] : null;
        var added = IsGold(held) ? held.Price : 0;
        if (added != 0 && displaced is not null && IsGold(displaced))
            return MergeHeldGold(player, held, occupant);
        // The wallet counts gold in the backpack only.
        var removed = displaced is not null && IsGold(displaced) ? displaced.Price : 0;
        if (removed > player.Gold || (ulong)player.Gold - removed + added > int.MaxValue)
            return HeldPlacementRefused;
        if (displaced is null) {
            occupant = player.Inventory.Count;
            player.Inventory.Add(held);
        } else {
            InventoryGridLayout.Clear(player.InventoryGrid, occupant);
            player.Inventory[occupant] = held;
        }
        InventoryGridLayout.Fill(player.InventoryGrid, (int)cell, occupant, width, height);
        player.Gold = player.Gold - removed + added;
        player.HeldItem = displaced;
        return DiabloIntentResult.Accepted;
    }

    private DiabloIntentResult MergeHeldGold(AuthoritativePlayerState player, OwnedStoreItem held, int pileIndex)
    {
        var maximum = (uint)combatRules.DeathGoldMaximumStack;
        var pile = player.Inventory[pileIndex];
        if (!DiabloGoldInventory.IsValidStack(pile, combatRules, items) || pile.Price >= maximum)
            return HeldPlacementRefused;
        var moved = Math.Min(held.Price, maximum - pile.Price);
        if ((ulong)player.Gold + moved > int.MaxValue)
            return HeldPlacementRefused;
        player.Inventory[pileIndex] = DiabloGoldInventory.WithValue(pile, pile.Price + moved, combatRules, items);
        player.HeldItem = moved == held.Price ? null : DiabloGoldInventory.WithValue(held, held.Price - moved, combatRules, items);
        player.Gold += moved;
        return DiabloIntentResult.Accepted;
    }

    /** ChangeBeltItem. */
    private DiabloIntentResult PlaceHeldInBelt(AuthoritativePlayerState player, OwnedStoreItem held, DiabloPlayerItemReference destination)
    {
        if (destination.Slot >= 8)
            return DiabloIntentResult.Rejected(DiabloRuleFailure.InvalidTarget);
        if (IsGold(held) || !CanBePlacedOnBelt(held.State))
            return HeldPlacementRefused;
        var displaced = TakeOccupant(player, destination with { StableItemId = 0 });
        player.Belt.Add(new BeltStoreItem(destination.Slot, held.ItemSeed, held.State));
        player.HeldItem = displaced;
        return DiabloIntentResult.Accepted;
    }

    /** CheckStashPaste. Gold joins the stash's gold. */
    private DiabloIntentResult PlaceHeldInStash(AuthoritativePlayerState player, OwnedStoreItem held, DiabloPlayerItemReference destination)
    {
        if (!player.StashOpen)
            return HeldPlacementRefused;
        if (IsGold(held)) {
            if ((ulong)player.StashGold + held.Price > int.MaxValue)
                return HeldPlacementRefused;
            player.StashGold += held.Price;
            player.HeldItem = null;
            return DiabloIntentResult.Accepted;
        }
        if (!IsValidStashDestination(player, destination, held.State, ignoredReference: null)
            || !TryGetStashFootprintOccupant(player, destination, held.State, null, out var occupant))
            return DiabloIntentResult.Rejected(DiabloRuleFailure.InvalidTarget);
        var displaced = occupant is null ? null
            : TakeOccupant(player, new(DiabloPlayerItemLocation.Stash, occupant.Cell, 0, occupant.Page));
        AddTransfer(player, destination, new TransferItem(held.ItemSeed, held.State, held.StoreId, held.StoreSlot, held.Price, held.PurchasedAtTick));
        player.HeldItem = displaced;
        return DiabloIntentResult.Accepted;
    }

    /** ChangeBodyEquipment, ChangeEquippedItem and ChangeTwoHandItem. */
    private DiabloIntentResult EquipHeldItem(AuthoritativePlayerState player, DiabloAutoEquipItemIntent intent)
    {
        if (!TryGetHeldItem(player, intent.Item, out var held) || !held.State.StatFlag)
            return DiabloIntentResult.Rejected(DiabloRuleFailure.InvalidTarget);
        if (player.CombatMode > DiabloPlayerCombatMode.WalkSideways)
            return HeldPlacementRefused;
        var kind = AuthoritativeItemClassification.GetEquipmentSlotKind(held.State, items);
        if (kind == DiabloEquipmentSlotKind.Unknown)
            return DiabloIntentResult.Rejected(DiabloRuleFailure.InvalidTarget);
        var displacementSlots = new List<uint>();
        var target = ResolveAutoEquipTarget(player, held.State, kind, intent.EquipmentSlot, displacementSlots);
        if (target < 0)
            return HeldPlacementRefused;

        var backpackCell = -1;
        if (displacementSlots.Count == 2) {
            // Only one item fits the cursor: the shield, else the left hand's item, goes to the backpack first.
            const uint left = 4, right = 5;
            _ = TryGetEquipment(player, right, out var rightItem);
            var toBackpack = rightItem.State.ItemType == NativeShieldItemType ? right : left;
            _ = TryGetEquipment(player, toBackpack, out var unequipped);
            backpackCell = InventoryGridLayout.FindNativePlacement(player.InventoryGrid,
                unequipped.State.InventoryWidth, unequipped.State.InventoryHeight);
            if (backpackCell < 0)
                return HeldPlacementRefused;
            displacementSlots = [toBackpack, toBackpack == right ? left : right];
        }
        OwnedStoreItem? displaced = null;
        foreach (var slot in displacementSlots) {
            displaced = TakeOccupant(player, new(DiabloPlayerItemLocation.Equipment, slot));
            if (backpackCell < 0)
                continue;
            InventoryGridLayout.Fill(player.InventoryGrid, backpackCell, player.Inventory.Count,
                displaced!.State.InventoryWidth, displaced.State.InventoryHeight);
            player.Inventory.Add(displaced);
            backpackCell = -1;
        }
        player.Equipment.Add(new EquippedStoreItem((uint)target, held.ItemSeed, held.State));
        player.HeldItem = displaced;
        player.RecalculateEquipmentResources();
        return DiabloIntentResult.Accepted;
    }

    /** Removes and returns the belt, body or stash item at a place, or null when it is empty. */
    private static OwnedStoreItem? TakeOccupant(AuthoritativePlayerState player, DiabloPlayerItemReference place)
    {
        if (!TryGetTransfer(player, place, out var occupant))
            return null;
        RemoveTransfer(player, place);
        return ToOwnedItem(occupant) with { StoreId = 0, StoreSlot = 0 };
    }

    private const int NativeInventoryColumns = 10, NativeShieldItemType = 5;
}
