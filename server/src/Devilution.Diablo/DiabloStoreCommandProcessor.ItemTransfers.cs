using Devilution.Domain.Inventory;

namespace Devilution.Diablo;

public sealed partial class DiabloStoreCommandProcessor
{
    private static DiabloIntentResult MoveInventoryItem(
        AuthoritativePlayerState player,
        DiabloPlayerItemReference? reference,
        uint inventoryIndex,
        uint targetCell)
    {
        if (reference is { Location: not DiabloPlayerItemLocation.Inventory }
            || (reference is not null
                && (!DiabloPlayerItemAccess.TryGet(player, reference.Value, out _)
                    || reference.Value.Slot >= player.Inventory.Count)))
            return DiabloIntentResult.Rejected(DiabloRuleFailure.InvalidTarget);
        var resolvedIndex = reference?.Slot ?? inventoryIndex;
        if (!TryGetInventoryItem(player, resolvedIndex, out var item))
            return DiabloIntentResult.Rejected(DiabloRuleFailure.InvalidTarget);
        if (!InventoryGridLayout.CanPlace(
                player.InventoryGrid,
                targetCell,
                item.State.InventoryWidth,
                item.State.InventoryHeight,
                (int)resolvedIndex))
            return DiabloIntentResult.Rejected(DiabloRuleFailure.InvalidTarget);
        InventoryGridLayout.Clear(player.InventoryGrid, (int)resolvedIndex);
        InventoryGridLayout.Fill(
            player.InventoryGrid,
            (int)targetCell,
            (int)resolvedIndex,
            item.State.InventoryWidth,
            item.State.InventoryHeight);
        return DiabloIntentResult.Accepted;
    }

    /**
     * CheckInvPaste's gold merge and, with item content, CanBePlacedOnBelt for belt moves. Off for command logs
     * recorded before replay version 10, which swapped gold piles and allowed any 1x1 item onto the belt.
     */
    internal bool UseNativeItemMoveRules { get; set; } = true;

    private DiabloIntentResult MoveItem(
        AuthoritativePlayerState player,
        DiabloMoveItemIntent intent)
    {
        if (intent.Item.Location == DiabloPlayerItemLocation.Held)
            return PlaceHeldItem(player, intent.Item, intent.Destination);
        if ((intent.Item.Location == DiabloPlayerItemLocation.Stash
                || intent.Destination.Location == DiabloPlayerItemLocation.Stash)
            && !player.StashOpen) {
            return DiabloIntentResult.Rejected(DiabloRuleFailure.NotAllowed);
        }
        if (!TryGetTransfer(player, intent.Item, out var source))
            return DiabloIntentResult.Rejected(DiabloRuleFailure.InvalidTarget);
        if (DiabloGoldInventory.HasGoldIdentity(source.State, combatRules, items)
            && intent.Destination.Location != DiabloPlayerItemLocation.Inventory) {
            return DiabloIntentResult.Rejected(DiabloRuleFailure.NotAllowed);
        }
        if (!IsValidDestination(player, intent.Destination, source.State, intent.Item))
            return DiabloIntentResult.Rejected(DiabloRuleFailure.InvalidTarget);
        if (SameLocation(intent.Item, intent.Destination))
            return DiabloIntentResult.Accepted;

        var destinationIndex = intent.Destination.Location == DiabloPlayerItemLocation.Inventory
            ? InventoryGridLayout.GetItemIndexAt(player.InventoryGrid, intent.Destination.Slot)
            : -1;
        var stashMove = false;
        if (intent.Destination.Location == DiabloPlayerItemLocation.Stash) {
            // CheckStashPaste: the single item under the held item's footprint, the held item itself excluded.
            if (!TryGetStashFootprintOccupant(
                    player,
                    intent.Destination,
                    source.State,
                    intent.Item,
                    out var stashDestination))
                return DiabloIntentResult.Rejected(DiabloRuleFailure.InvalidTarget);
            stashMove = stashDestination is null;
            if (stashDestination is not null) {
                var destinationReference = new DiabloPlayerItemReference(
                    DiabloPlayerItemLocation.Stash,
                    stashDestination.Cell,
                    stashDestination.State.StableItemId,
                    stashDestination.Page);
                if (!TryGetTransfer(player, destinationReference, out var destination))
                    return DiabloIntentResult.Rejected(DiabloRuleFailure.InvalidTarget);
                return SwapTransfers(
                    player,
                    intent.Item,
                    intent.Destination,
                    source,
                    destinationReference,
                    destination);
            }
        }
        if (destinationIndex >= 0) {
            var destinationReference = intent.Destination with {
                Location = DiabloPlayerItemLocation.Inventory,
                Slot = (uint)destinationIndex,
            };
            if (!TryGetTransfer(player, destinationReference, out var destination))
                return DiabloIntentResult.Rejected(DiabloRuleFailure.InvalidTarget);
            if (DiabloGoldInventory.HasGoldIdentity(destination.State, combatRules, items)
                && intent.Item.Location != DiabloPlayerItemLocation.Inventory) {
                return DiabloIntentResult.Rejected(DiabloRuleFailure.NotAllowed);
            }
            if (UseNativeItemMoveRules && intent.Item.Location == DiabloPlayerItemLocation.Inventory
                && destinationIndex != (int)intent.Item.Slot
                && DiabloGoldInventory.HasGoldIdentity(source.State, combatRules, items)
                && DiabloGoldInventory.HasGoldIdentity(destination.State, combatRules, items))
                return MergeGold(player, (int)intent.Item.Slot, destinationIndex);
            return SwapTransfers(
                player,
                intent.Item,
                intent.Destination,
                source,
                destinationReference,
                destination);
        }

        if (intent.Destination.Location != DiabloPlayerItemLocation.Inventory
            && !stashMove
            && DestinationSlotOccupied(player, intent.Destination)) {
            if (!TryGetTransfer(player, intent.Destination, out var destination))
                return DiabloIntentResult.Rejected(DiabloRuleFailure.InvalidTarget);
            if (DiabloGoldInventory.HasGoldIdentity(destination.State, combatRules, items)
                && intent.Item.Location != DiabloPlayerItemLocation.Inventory) {
                return DiabloIntentResult.Rejected(DiabloRuleFailure.NotAllowed);
            }
            return SwapTransfers(
                player,
                intent.Item,
                intent.Destination,
                source,
                intent.Destination,
                destination);
        }

        if (intent.Destination.Location == DiabloPlayerItemLocation.Inventory && destinationIndex < 0) {
            var ignoredIndex = intent.Item.Location == DiabloPlayerItemLocation.Inventory
                ? (int)intent.Item.Slot
                : -1;
            if (!InventoryGridLayout.CanPlace(
                    player.InventoryGrid,
                    intent.Destination.Slot,
                    source.State.InventoryWidth,
                    source.State.InventoryHeight,
                    ignoredIndex))
                return DiabloIntentResult.Rejected(DiabloRuleFailure.NotAllowed);
            if (intent.Item.Location == DiabloPlayerItemLocation.Inventory) {
                InventoryGridLayout.Clear(player.InventoryGrid, (int)intent.Item.Slot);
                InventoryGridLayout.Fill(
                    player.InventoryGrid,
                    (int)intent.Destination.Slot,
                    (int)intent.Item.Slot,
                    source.State.InventoryWidth,
                    source.State.InventoryHeight);
            } else {
                AddTransfer(player, intent.Destination, source);
                RemoveTransfer(player, intent.Item);
                RecalculateEquipmentResourcesIfChanged(
                    player,
                    intent.Item,
                    intent.Destination);
            }
            return DiabloIntentResult.Accepted;
        }

        RemoveTransfer(player, intent.Item);
        AddTransfer(player, intent.Destination, source);
        RecalculateEquipmentResourcesIfChanged(
            player,
            intent.Item,
            intent.Destination);
        return DiabloIntentResult.Accepted;
    }

    /**
     * CheckInvPaste, gold on gold: the pile under the cursor takes up to MaxGold and the rest stays held. The held
     * pile has not left its cell here, so a remainder stays there for the Classic cursor to lift again.
     */
    private DiabloIntentResult MergeGold(AuthoritativePlayerState player, int sourceIndex, int destinationIndex)
    {
        var maximum = (uint)combatRules.DeathGoldMaximumStack;
        var held = player.Inventory[sourceIndex];
        var pile = player.Inventory[destinationIndex];
        if (!DiabloGoldInventory.IsValidStack(held, combatRules, items) || !DiabloGoldInventory.IsValidStack(pile, combatRules, items))
            return DiabloIntentResult.Rejected(DiabloRuleFailure.InvalidTarget);
        if (pile.Price >= maximum) return DiabloIntentResult.Rejected(DiabloRuleFailure.NotAllowed);
        var total = held.Price + pile.Price;
        player.Inventory[destinationIndex] = DiabloGoldInventory.WithValue(pile, Math.Min(total, maximum), combatRules, items);
        if (total <= maximum)
            RemoveTransfer(player, new DiabloPlayerItemReference(DiabloPlayerItemLocation.Inventory, (uint)sourceIndex));
        else
            player.Inventory[sourceIndex] = DiabloGoldInventory.WithValue(held, total - maximum, combatRules, items);
        return DiabloIntentResult.Accepted;
    }

    private DiabloIntentResult AutoEquipItem(
        AuthoritativePlayerState player,
        DiabloAutoEquipItemIntent intent)
    {
        if (intent.Item.Location == DiabloPlayerItemLocation.Held)
            return EquipHeldItem(player, intent);
        // Replay version 10 also equips from the belt, the stash and (two-handed weapons) the other hand.
        var location = intent.Item.Location;
        if (location != DiabloPlayerItemLocation.Inventory
            && !(UseNativeItemMoveRules && location is DiabloPlayerItemLocation.Belt
                or DiabloPlayerItemLocation.Stash or DiabloPlayerItemLocation.Equipment)) {
            return DiabloIntentResult.Rejected(DiabloRuleFailure.InvalidTarget);
        }
        if (location == DiabloPlayerItemLocation.Stash && !player.StashOpen)
            return DiabloIntentResult.Rejected(DiabloRuleFailure.NotAllowed);
        if (!TryGetTransfer(player, intent.Item, out var source)
            || source.State.Deleted
            || !source.State.StatFlag) {
            return DiabloIntentResult.Rejected(DiabloRuleFailure.InvalidTarget);
        }
        if (player.CombatMode > DiabloPlayerCombatMode.WalkSideways)
            return DiabloIntentResult.Rejected(DiabloRuleFailure.NotAllowed);

        var kind = AuthoritativeItemClassification.GetEquipmentSlotKind(source.State, items);
        if (kind == DiabloEquipmentSlotKind.Unknown)
            return DiabloIntentResult.Rejected(DiabloRuleFailure.InvalidTarget);

        var displacementSlots = new List<uint>();
        int targetSlot;
        if (location == DiabloPlayerItemLocation.Equipment) {
            // ChangeTwoHandItem with the weapon lifted from a hand: it lands in the left hand and the other
            // hand's item is displaced. Other body items move with MoveItem.
            if (kind != DiabloEquipmentSlotKind.TwoHanded || intent.Item.Slot is not (4 or 5)
                || intent.EquipmentSlot is { } requested && requested is not (4 or 5))
                return DiabloIntentResult.Rejected(DiabloRuleFailure.InvalidTarget);
            var otherHand = intent.Item.Slot == 4 ? 5U : 4U;
            if (TryGetEquipment(player, otherHand, out _))
                displacementSlots.Add(otherHand);
            else if (intent.Item.Slot == 4)
                return DiabloIntentResult.Accepted;
            targetSlot = 4;
        } else {
            targetSlot = ResolveAutoEquipTarget(
                player,
                source.State,
                kind,
                intent.EquipmentSlot,
                displacementSlots);
        }
        if (targetSlot < 0)
            return DiabloIntentResult.Rejected(DiabloRuleFailure.NotAllowed);

        // Every displaced item is planned into the inventory before anything moves; with no room the move is refused.
        var sourceInventoryIndex = location == DiabloPlayerItemLocation.Inventory ? checked((int)intent.Item.Slot) : -1;
        var plannedCells = PlanDisplacedInventoryCells(
            player,
            sourceInventoryIndex,
            displacementSlots,
            out var plannedDisplacements);
        if (plannedCells is null)
            return DiabloIntentResult.Rejected(DiabloRuleFailure.NotAllowed);

        RemoveTransfer(player, intent.Item);
        foreach (var displacement in plannedDisplacements)
            RemoveTransfer(
                player,
                new DiabloPlayerItemReference(
                    DiabloPlayerItemLocation.Equipment,
                    displacement.Slot));

        AddTransfer(
            player,
            new DiabloPlayerItemReference(
                DiabloPlayerItemLocation.Equipment,
                checked((uint)targetSlot)),
            source);
        for (var index = 0; index < plannedDisplacements.Count; index++)
            AddTransfer(
                player,
                new DiabloPlayerItemReference(
                    DiabloPlayerItemLocation.Inventory,
                    checked((uint)plannedCells[index])),
                plannedDisplacements[index].Item);
        player.RecalculateEquipmentResources();
        return DiabloIntentResult.Accepted;
    }

    private int ResolveAutoEquipTarget(
        AuthoritativePlayerState player,
        AuthoritativeItemState state,
        DiabloEquipmentSlotKind kind,
        uint? requestedSlot,
        List<uint> displacementSlots)
    {
        if (requestedSlot.HasValue)
            return ResolveRequestedAutoEquipTarget(
                player,
                state,
                kind,
                requestedSlot.Value,
                displacementSlots);

        if (kind is DiabloEquipmentSlotKind.Helmet
            or DiabloEquipmentSlotKind.BodyArmor
            or DiabloEquipmentSlotKind.Amulet) {
            var target = kind switch {
                DiabloEquipmentSlotKind.Helmet => 0U,
                DiabloEquipmentSlotKind.BodyArmor => 6U,
                _ => 3U,
            };
            if (TryGetEquipment(player, target, out _))
                displacementSlots.Add(target);
            return checked((int)target);
        }

        if (kind == DiabloEquipmentSlotKind.Ring) {
            if (!TryGetEquipment(player, 1, out _))
                return 1;
            if (!TryGetEquipment(player, 2, out _))
                return 2;
            return -1;
        }

        if (kind == DiabloEquipmentSlotKind.TwoHanded) {
            var leftOccupied = TryGetEquipment(player, 4, out _);
            var rightOccupied = TryGetEquipment(player, 5, out _);
            if (!leftOccupied && !rightOccupied)
                return 4;
            if (!rightOccupied) {
                displacementSlots.Add(4);
                return 4;
            }
            if (!leftOccupied) {
                displacementSlots.Add(5);
                return 4;
            }

            // Native ChangeInvCut prefers moving the off-hand first, then the main
            // hand; PlanDisplacedInventoryCells preserves that order and capacity
            // decision. If the first item cannot fit, the native fallback reverses it.
            displacementSlots.Add(5);
            displacementSlots.Add(4);
            return 4;
        }

        if (kind != DiabloEquipmentSlotKind.Hand)
            return -1;

        var leftItem = TryGetEquipment(player, 4, out var leftEquipped) ? leftEquipped : null;
        var rightItem = TryGetEquipment(player, 5, out var rightEquipped) ? rightEquipped : null;
        if (leftItem is null)
            return 4;
        if (rightItem is null) {
            if (IsSameHandClassification(state, leftItem.State)
                || AuthoritativeItemClassification.IsTwoHanded(leftItem.State, items)) {
                displacementSlots.Add(4);
                return 4;
            }
            return 5;
        }
        if (IsSameHandClassification(state, leftItem.State)
            || AuthoritativeItemClassification.IsTwoHanded(leftItem.State, items)) {
            displacementSlots.Add(4);
            return 4;
        }
        if (IsSameHandClassification(state, rightItem.State)) {
            displacementSlots.Add(5);
            return 5;
        }
        return -1;
    }

    private int ResolveRequestedAutoEquipTarget(
        AuthoritativePlayerState player,
        AuthoritativeItemState state,
        DiabloEquipmentSlotKind kind,
        uint requestedSlot,
        List<uint> displacementSlots)
    {
        if (!AuthoritativeItemClassification.IsCompatibleWithEquipmentSlot(kind, requestedSlot))
            return -1;

        if (kind == DiabloEquipmentSlotKind.TwoHanded)
            return ResolveAutoEquipTarget(player, state, kind, null, displacementSlots);

        if (kind != DiabloEquipmentSlotKind.Hand) {
            if (TryGetEquipment(player, requestedSlot, out _))
                displacementSlots.Add(requestedSlot);
            return checked((int)requestedSlot);
        }

        var selectedSlot = requestedSlot;
        var otherSlot = selectedSlot == 4 ? 5U : 4U;
        var hasOther = TryGetEquipment(player, otherSlot, out var otherItem);
        var dualWield = player.PlayerClass?.Flags.HasFlag(DiabloPlayerClassFlags.DualWield) == true;
        var pasteIntoSelected = !hasOther
            || !IsSameHandClassification(otherItem!.State, state)
            || (dualWield
                && AuthoritativeItemClassification.IsWeapon(otherItem.State, items)
                && AuthoritativeItemClassification.IsWeapon(state, items));
        var dequipTwoHanded = hasOther
            && AuthoritativeItemClassification.IsTwoHanded(otherItem!.State, items);
        var pasteSlot = pasteIntoSelected ? selectedSlot : otherSlot;
        var displacementSlot = dequipTwoHanded ? otherSlot : pasteSlot;
        if (TryGetEquipment(player, displacementSlot, out _))
            displacementSlots.Add(displacementSlot);
        return checked((int)pasteSlot);
    }

    private bool IsSameHandClassification(
        AuthoritativeItemState left,
        AuthoritativeItemState right)
    {
        return AuthoritativeItemClassification.IsWeapon(left, items)
            == AuthoritativeItemClassification.IsWeapon(right, items);
    }

    private List<int>? PlanDisplacedInventoryCells(
        AuthoritativePlayerState player,
        int sourceInventoryIndex,
        IReadOnlyList<uint> displacementSlots,
        out List<(uint Slot, TransferItem Item)> displacements)
    {
        displacements = [];
        var planningGrid = player.InventoryGrid.ToList();
        if (sourceInventoryIndex >= player.Inventory.Count)
            return null;
        // A belt, stash or body source (sourceInventoryIndex -1) frees no inventory cells.
        if (sourceInventoryIndex >= 0) InventoryGridLayout.Clear(planningGrid, sourceInventoryIndex);

        foreach (var slot in displacementSlots) {
            if (!TryGetTransfer(
                    player,
                    new DiabloPlayerItemReference(
                        DiabloPlayerItemLocation.Equipment,
                        slot),
                    out var displacement)) {
                displacements.Clear();
                return null;
            }
            var targetCell = InventoryGridLayout.FindNativePlacement(
                planningGrid,
                displacement.State.InventoryWidth,
                displacement.State.InventoryHeight);
            if (targetCell < 0) {
                // Match native two-handed auto-equip's one permitted fallback: if
                // the first displacement fails, try the reverse order once.
                if (displacements.Count == 0 && displacementSlots.Count == 2)
                    return PlanDisplacedInventoryCellsReversed(
                        player,
                        sourceInventoryIndex,
                        displacementSlots,
                        out displacements);
                displacements.Clear();
                return null;
            }
            displacements.Add((slot, displacement));
            InventoryGridLayout.Fill(
                planningGrid,
                targetCell,
                player.Inventory.Count + displacements.Count,
                displacement.State.InventoryWidth,
                displacement.State.InventoryHeight);
        }

        return FindPlannedCells(player, sourceInventoryIndex, displacements);
    }

    private List<int>? PlanDisplacedInventoryCellsReversed(
        AuthoritativePlayerState player,
        int sourceInventoryIndex,
        IReadOnlyList<uint> displacementSlots,
        out List<(uint Slot, TransferItem Item)> displacements)
    {
        var reversed = displacementSlots.Reverse().ToArray();
        var cells = PlanDisplacedInventoryCellsWithoutFallback(
            player,
            sourceInventoryIndex,
            reversed,
            out displacements);
        return cells;
    }

    private List<int>? PlanDisplacedInventoryCellsWithoutFallback(
        AuthoritativePlayerState player,
        int sourceInventoryIndex,
        IReadOnlyList<uint> displacementSlots,
        out List<(uint Slot, TransferItem Item)> displacements)
    {
        displacements = [];
        var planningGrid = player.InventoryGrid.ToList();
        // A belt, stash or body source (sourceInventoryIndex -1) frees no inventory cells.
        if (sourceInventoryIndex >= 0) InventoryGridLayout.Clear(planningGrid, sourceInventoryIndex);
        var cells = new List<int>(displacementSlots.Count);
        foreach (var slot in displacementSlots) {
            if (!TryGetTransfer(
                    player,
                    new DiabloPlayerItemReference(
                        DiabloPlayerItemLocation.Equipment,
                        slot),
                    out var displacement))
                return null;
            var targetCell = InventoryGridLayout.FindNativePlacement(
                planningGrid,
                displacement.State.InventoryWidth,
                displacement.State.InventoryHeight);
            if (targetCell < 0)
                return null;
            cells.Add(targetCell);
            displacements.Add((slot, displacement));
            InventoryGridLayout.Fill(
                planningGrid,
                targetCell,
                player.Inventory.Count + displacements.Count,
                displacement.State.InventoryWidth,
                displacement.State.InventoryHeight);
        }
        return cells;
    }

    private static List<int> FindPlannedCells(
        AuthoritativePlayerState player,
        int sourceInventoryIndex,
        IReadOnlyList<(uint Slot, TransferItem Item)> displacements)
    {
        var planningGrid = player.InventoryGrid.ToList();
        // A belt, stash or body source (sourceInventoryIndex -1) frees no inventory cells.
        if (sourceInventoryIndex >= 0) InventoryGridLayout.Clear(planningGrid, sourceInventoryIndex);
        var cells = new List<int>(displacements.Count);
        foreach (var displacement in displacements) {
            var targetCell = InventoryGridLayout.FindNativePlacement(
                planningGrid,
                displacement.Item.State.InventoryWidth,
                displacement.Item.State.InventoryHeight);
            if (targetCell < 0)
                throw new InvalidOperationException("Planned displacement no longer fits.");
            cells.Add(targetCell);
            InventoryGridLayout.Fill(
                planningGrid,
                targetCell,
                player.Inventory.Count + cells.Count,
                displacement.Item.State.InventoryWidth,
                displacement.Item.State.InventoryHeight);
        }
        return cells;
    }

    private static bool TryGetEquipment(
        AuthoritativePlayerState player,
        uint slot,
        out EquippedStoreItem item)
    {
        item = player.Equipment.FirstOrDefault(candidate => candidate.Slot == slot)!;
        return item is not null;
    }

    /**
     * Swaps the held item with the item under the destination. destinationReference is where the held item goes
     * (the requested cell, as native drops it there); actualDestinationReference finds the displaced item, whose
     * stash anchor may differ. Everything is validated before the first mutation.
     */
    private DiabloIntentResult SwapTransfers(
        AuthoritativePlayerState player,
        DiabloPlayerItemReference sourceReference,
        DiabloPlayerItemReference destinationReference,
        TransferItem source,
        DiabloPlayerItemReference actualDestinationReference,
        TransferItem destination)
    {
        var equipmentChanged = sourceReference.Location == DiabloPlayerItemLocation.Equipment
            || destinationReference.Location == DiabloPlayerItemLocation.Equipment
            || actualDestinationReference.Location == DiabloPlayerItemLocation.Equipment;
        if (sourceReference.Location == DiabloPlayerItemLocation.Inventory
            && actualDestinationReference.Location == DiabloPlayerItemLocation.Inventory) {
            var sourceIndex = (int)sourceReference.Slot;
            var destinationIndex = (int)actualDestinationReference.Slot;
            var sourceAnchor = InventoryGridLayout.FindAnchor(player.InventoryGrid, sourceIndex);
            if (sourceAnchor < 0
                || !InventoryGridLayout.CanPlace(
                    player.InventoryGrid,
                    (uint)sourceAnchor,
                    destination.State.InventoryWidth,
                    destination.State.InventoryHeight,
                    sourceIndex,
                    destinationIndex)
                || !InventoryGridLayout.CanPlace(
                    player.InventoryGrid,
                    destinationReference.Slot,
                    source.State.InventoryWidth,
                    source.State.InventoryHeight,
                    sourceIndex,
                    destinationIndex))
                return DiabloIntentResult.Rejected(DiabloRuleFailure.NotAllowed);

            InventoryGridLayout.Clear(player.InventoryGrid, sourceIndex);
            InventoryGridLayout.Clear(player.InventoryGrid, destinationIndex);
            player.Inventory[sourceIndex] = ToOwnedItem(destination);
            player.Inventory[destinationIndex] = ToOwnedItem(source);
            InventoryGridLayout.Fill(
                player.InventoryGrid,
                sourceAnchor,
                sourceIndex,
                destination.State.InventoryWidth,
                destination.State.InventoryHeight);
            InventoryGridLayout.Fill(
                player.InventoryGrid,
                (int)destinationReference.Slot,
                destinationIndex,
                source.State.InventoryWidth,
                source.State.InventoryHeight);
            if (equipmentChanged)
                player.RecalculateEquipmentResources();
            return DiabloIntentResult.Accepted;
        }

        if (actualDestinationReference.Location == DiabloPlayerItemLocation.Inventory) {
            var destinationIndex = (int)actualDestinationReference.Slot;
            if (destinationIndex >= player.Inventory.Count
                || !InventoryGridLayout.CanPlace(
                    player.InventoryGrid,
                    destinationReference.Slot,
                    source.State.InventoryWidth,
                    source.State.InventoryHeight,
                    destinationIndex)
                || !CanTakeSourcePlace(player, sourceReference, destination.State, actualDestinationReference, null, source.State)
                || FindReplaceIndex(player, sourceReference) < 0)
                return DiabloIntentResult.Rejected(DiabloRuleFailure.NotAllowed);
            var destinationAnchor = (int)destinationReference.Slot;
            InventoryGridLayout.Clear(player.InventoryGrid, destinationIndex);
            player.Inventory[destinationIndex] = ToOwnedItem(source);
            InventoryGridLayout.Fill(
                player.InventoryGrid,
                destinationAnchor,
                destinationIndex,
                source.State.InventoryWidth,
                source.State.InventoryHeight);
            ReplaceTransfer(player, sourceReference, sourceReference, destination);
            if (equipmentChanged)
                player.RecalculateEquipmentResources();
            return DiabloIntentResult.Accepted;
        }

        if (sourceReference.Location == DiabloPlayerItemLocation.Inventory) {
            var sourceIndex = (int)sourceReference.Slot;
            var sourceAnchor = InventoryGridLayout.FindAnchor(player.InventoryGrid, sourceIndex);
            if (sourceAnchor < 0 || !InventoryGridLayout.CanPlace(
                    player.InventoryGrid,
                    (uint)sourceAnchor,
                    destination.State.InventoryWidth,
                    destination.State.InventoryHeight,
                    sourceIndex)
                || FindReplaceIndex(player, actualDestinationReference) < 0)
                return DiabloIntentResult.Rejected(DiabloRuleFailure.NotAllowed);
            InventoryGridLayout.Clear(player.InventoryGrid, sourceIndex);
            player.Inventory[sourceIndex] = ToOwnedItem(destination);
            InventoryGridLayout.Fill(
                player.InventoryGrid,
                sourceAnchor,
                sourceIndex,
                destination.State.InventoryWidth,
                destination.State.InventoryHeight);
            ReplaceTransfer(player, actualDestinationReference, destinationReference, source);
            if (equipmentChanged)
                player.RecalculateEquipmentResources();
            return DiabloIntentResult.Accepted;
        }

        if (SameLocation(sourceReference, actualDestinationReference)) {
            // A stash item dropped over its own cells: native lifts it first, so it simply moves.
            if (FindReplaceIndex(player, sourceReference) < 0)
                return DiabloIntentResult.Rejected(DiabloRuleFailure.NotAllowed);
            ReplaceTransfer(player, sourceReference, destinationReference, source);
            return DiabloIntentResult.Accepted;
        }

        if (FindReplaceIndex(player, sourceReference) < 0
            || FindReplaceIndex(player, actualDestinationReference) < 0
            || !CanTakeSourcePlace(player, sourceReference, destination.State, actualDestinationReference, destinationReference, source.State))
            return DiabloIntentResult.Rejected(DiabloRuleFailure.NotAllowed);
        ReplaceTransfer(player, sourceReference, sourceReference, destination);
        ReplaceTransfer(player, actualDestinationReference, destinationReference, source);
        if (equipmentChanged)
            player.RecalculateEquipmentResources();
        return DiabloIntentResult.Accepted;
    }

    /**
     * Whether the displaced item may take the held item's old belt, equipment or stash place. Native puts the
     * displaced item on the cursor instead, so a place it could not occupy is refused rather than overfilled.
     */
    private bool CanTakeSourcePlace(
        AuthoritativePlayerState player,
        DiabloPlayerItemReference source,
        AuthoritativeItemState displaced,
        DiabloPlayerItemReference occupant,
        DiabloPlayerItemReference? heldPlacement,
        AuthoritativeItemState held)
    {
        switch (source.Location) {
        case DiabloPlayerItemLocation.Belt:
            return source.Slot < 8 && CanBePlacedOnBelt(displaced);
        case DiabloPlayerItemLocation.Equipment:
            if (!IsValidEquipmentDestination(source.Slot, displaced))
                return false;
            // A two-handed weapon needs the other hand empty, as ChangeTwoHandItem does.
            if (source.Slot is 4 or 5
                && AuthoritativeItemClassification.GetEquipmentSlotKind(displaced, items) == DiabloEquipmentSlotKind.TwoHanded) {
                var otherHand = source.Slot == 4 ? 5U : 4U;
                if (player.Equipment.Any(item => item.Slot == otherHand
                        && !(occupant.Location == DiabloPlayerItemLocation.Equipment && occupant.Slot == otherHand)))
                    return false;
            }
            return true;
        case DiabloPlayerItemLocation.Stash:
            var grid = GetStashPageGrid(player, source.Page, source, occupant);
            if (heldPlacement is { Location: DiabloPlayerItemLocation.Stash } placed && placed.Page == source.Page) {
                if (!DiabloStashLayout.CanPlace(grid, placed.Slot, held.InventoryWidth, held.InventoryHeight))
                    return false;
                DiabloStashLayout.Fill(grid, placed.Slot, held.InventoryWidth, held.InventoryHeight);
            }
            return DiabloStashLayout.CanPlace(grid, source.Slot, displaced.InventoryWidth, displaced.InventoryHeight);
        default:
            return false;
        }
    }

    /** inventory.cpp CanBePlacedOnBelt: a usable 1x1 item, not gold, whose requirements are met. */
    private bool CanBePlacedOnBelt(AuthoritativeItemState item)
        => item.InventoryWidth == 1 && item.InventoryHeight == 1 && item.StatFlag && item.ItemType != 11
            && (items is null || !items.TryGetByState(item, out var definition) || definition.Usable != false);

    /** The list index ReplaceTransfer writes, or -1 when a stale reference names no item. */
    private static int FindReplaceIndex(
        AuthoritativePlayerState player,
        DiabloPlayerItemReference reference)
    {
        return reference.Location switch {
            DiabloPlayerItemLocation.Inventory => reference.Slot < player.Inventory.Count ? (int)reference.Slot : -1,
            DiabloPlayerItemLocation.Belt => player.Belt.FindIndex(candidate => candidate.Slot == reference.Slot),
            DiabloPlayerItemLocation.Equipment => player.Equipment.FindIndex(candidate => candidate.Slot == reference.Slot),
            DiabloPlayerItemLocation.Stash => player.Stash.FindIndex(candidate =>
                candidate.Page == reference.Page && candidate.Cell == reference.Slot),
            _ => -1,
        };
    }

    /** Replaces the item found at lookup with item, placed at placement (a stash item may change cell). */
    private static void ReplaceTransfer(
        AuthoritativePlayerState player,
        DiabloPlayerItemReference lookup,
        DiabloPlayerItemReference placement,
        TransferItem item)
    {
        var index = FindReplaceIndex(player, lookup);
        if (index < 0)
            throw new InvalidOperationException("Item transfers must be validated before they are applied.");
        if (lookup.Location == DiabloPlayerItemLocation.Inventory) {
            player.Inventory[index] = ToOwnedItem(item);
        } else if (lookup.Location == DiabloPlayerItemLocation.Belt) {
            player.Belt[index] = new BeltStoreItem(lookup.Slot, item.ItemSeed, item.State);
        } else if (lookup.Location == DiabloPlayerItemLocation.Equipment) {
            player.Equipment[index] = new EquippedStoreItem(lookup.Slot, item.ItemSeed, item.State);
        } else {
            player.Stash[index] = new StashStoreItem(
                placement.Page,
                placement.Slot,
                item.StoreId,
                item.StoreSlot,
                item.ItemSeed,
                item.Price,
                item.PurchasedAtTick,
                item.State);
        }
    }

    private static bool TryGetTransfer(
        AuthoritativePlayerState player,
        DiabloPlayerItemReference reference,
        out TransferItem item)
    {
        switch (reference.Location) {
        case DiabloPlayerItemLocation.Inventory when reference.Slot < player.Inventory.Count:
            var owned = player.Inventory[(int)reference.Slot];
            item = new TransferItem(
                owned.ItemSeed,
                owned.State,
                owned.StoreId,
                owned.StoreSlot,
                owned.Price,
                owned.PurchasedAtTick);
            return MatchesStableIdentity(owned.State, reference);
        case DiabloPlayerItemLocation.Belt:
            var belt = player.Belt.FirstOrDefault(candidate => candidate.Slot == reference.Slot);
            if (belt is not null) {
                item = new TransferItem(
                    belt.ItemSeed,
                    belt.State,
                    0,
                    belt.Slot,
                    GetReferencePrice(belt.State),
                    0);
                return MatchesStableIdentity(belt.State, reference);
            }
            break;
        case DiabloPlayerItemLocation.Equipment:
            var equipment = player.Equipment.FirstOrDefault(candidate => candidate.Slot == reference.Slot);
            if (equipment is not null) {
                item = new TransferItem(
                    equipment.ItemSeed,
                    equipment.State,
                    0,
                    equipment.Slot,
                    GetReferencePrice(equipment.State),
                    0);
                return MatchesStableIdentity(equipment.State, reference);
            }
            break;
        case DiabloPlayerItemLocation.Stash:
            var stash = player.Stash.FirstOrDefault(candidate =>
                candidate.Page == reference.Page && candidate.Cell == reference.Slot);
            if (stash is not null) {
                item = new TransferItem(
                    stash.ItemSeed,
                    stash.State,
                    stash.StoreId,
                    stash.StoreSlot,
                    stash.Price,
                    stash.PurchasedAtTick);
                return MatchesStableIdentity(stash.State, reference);
            }
            break;
        }

        item = default;
        return false;
    }

    private static bool MatchesStableIdentity(
        AuthoritativeItemState state,
        DiabloPlayerItemReference reference)
    {
        return reference.StableItemId == 0
            || state.StableItemId == reference.StableItemId;
    }

    private bool IsValidDestination(
        AuthoritativePlayerState player,
        DiabloPlayerItemReference reference,
        AuthoritativeItemState state,
        DiabloPlayerItemReference? ignoredReference = null)
    {
        return reference.Location switch {
            DiabloPlayerItemLocation.Inventory => InventoryGridLayout.IsWithinBounds(
                player.InventoryGrid.Count,
                reference.Slot,
                state.InventoryWidth,
                state.InventoryHeight),
            // Logs before replay version 10, and catalog-less simulations, check only the size here; swaps into the
            // belt always use the full rule.
            DiabloPlayerItemLocation.Belt => reference.Slot < 8
                && (UseNativeItemMoveRules && items is not null ? CanBePlacedOnBelt(state)
                    : state.InventoryWidth == 1 && state.InventoryHeight == 1),
            DiabloPlayerItemLocation.Equipment => IsValidEquipmentDestination(reference.Slot, state),
            DiabloPlayerItemLocation.Stash => IsValidStashDestination(
                player,
                reference,
                state,
                ignoredReference),
            _ => false,
        };
    }

    private static bool IsValidStashDestination(
        AuthoritativePlayerState player,
        DiabloPlayerItemReference reference,
        AuthoritativeItemState state,
        DiabloPlayerItemReference? ignoredReference)
    {
        if (reference.Page >= DiabloStashLayout.PageCount
            || reference.Slot >= DiabloStashLayout.CellCount)
            return false;
        if (!TryGetStashFootprintOccupant(player, reference, state, ignoredReference, out var occupied))
            return false;
        DiabloPlayerItemReference? occupant = occupied is null ? null : new DiabloPlayerItemReference(
            DiabloPlayerItemLocation.Stash,
            occupied.Cell,
            occupied.State.StableItemId,
            occupied.Page);
        // Native lifts the held item first, so neither it nor the item it swaps with blocks the drop.
        return DiabloStashLayout.CanPlace(
            GetStashPageGrid(player, reference.Page, ignoredReference, occupant),
            reference.Slot,
            state.InventoryWidth,
            state.InventoryHeight);
    }

    private bool IsValidEquipmentDestination(
        uint slot,
        AuthoritativeItemState state)
    {
        if (slot >= 7)
            return false;

        // Catalog-less simulations retain the historical permissive behavior while
        // content-backed sessions enforce the same slot topology as loadout validation.
        if (items is null)
            return true;

        if (!items.TryGetByState(state, out _)
            && !items.TryGetGenerationTagsByMiscId(state.MiscId, out _)) {
            return true;
        }

        return AuthoritativeItemClassification.IsCompatibleWithEquipmentSlot(
            AuthoritativeItemClassification.GetEquipmentSlotKind(state, items),
            slot);
    }

    private static bool DestinationSlotOccupied(
        AuthoritativePlayerState player,
        DiabloPlayerItemReference reference)
    {
        return reference.Location switch {
            DiabloPlayerItemLocation.Belt => player.Belt.Any(item => item.Slot == reference.Slot),
            DiabloPlayerItemLocation.Equipment => player.Equipment.Any(item => item.Slot == reference.Slot),
            DiabloPlayerItemLocation.Stash => player.Stash.Any(item =>
                item.Page == reference.Page && item.Cell == reference.Slot),
            _ => false,
        };
    }

    private static int[] GetStashPageGrid(
        AuthoritativePlayerState player,
        uint page,
        params DiabloPlayerItemReference?[] ignoredReferences)
    {
        var grid = DiabloStashLayout.CreateEmptyPage();
        foreach (var item in player.Stash.Where(item =>
                     item.Page == page
                     && !ignoredReferences.Any(ignored => ignored is { Location: DiabloPlayerItemLocation.Stash } reference
                         && reference.Page == item.Page
                         && reference.Slot == item.Cell))) {
            if (DiabloStashLayout.CanPlace(
                    grid,
                    item.Cell,
                    item.State.InventoryWidth,
                    item.State.InventoryHeight)) {
                DiabloStashLayout.Fill(
                    grid,
                    item.Cell,
                    item.State.InventoryWidth,
                    item.State.InventoryHeight);
            }
        }
        return grid;
    }

    /**
     * CheckStashPaste's footprint rule: the one stash item under the held item's cells at the requested cell,
     * ignoring the held item. False when the footprint leaves the page or covers two or more items.
     */
    private static bool TryGetStashFootprintOccupant(
        AuthoritativePlayerState player,
        DiabloPlayerItemReference destination,
        AuthoritativeItemState held,
        DiabloPlayerItemReference? ignoredReference,
        out StashStoreItem? occupant)
    {
        occupant = null;
        if (destination.Page >= DiabloStashLayout.PageCount || destination.Slot >= DiabloStashLayout.CellCount)
            return false;
        int width = Math.Max(1, held.InventoryWidth), height = Math.Max(1, held.InventoryHeight);
        int column = (int)destination.Slot % DiabloStashLayout.ColumnCount, row = (int)destination.Slot / DiabloStashLayout.ColumnCount;
        if (column + width > DiabloStashLayout.ColumnCount || row + height > DiabloStashLayout.RowCount)
            return false;
        var items = player.Stash
            .Where(item => item.Page == destination.Page
                && !(ignoredReference is { Location: DiabloPlayerItemLocation.Stash } ignored
                    && ignored.Page == item.Page && ignored.Slot == item.Cell))
            .OrderBy(item => item.Cell)
            .ToArray();
        var grid = DiabloStashLayout.CreateEmptyPage();
        for (var index = 0; index < items.Length; index++) {
            if (!DiabloStashLayout.CanPlace(
                    grid,
                    items[index].Cell,
                    items[index].State.InventoryWidth,
                    items[index].State.InventoryHeight))
                continue;
            DiabloStashLayout.Fill(
                grid,
                items[index].Cell,
                items[index].State.InventoryWidth,
                items[index].State.InventoryHeight,
                index);
        }
        var found = -1;
        for (var y = 0; y < height; y++) {
            for (var x = 0; x < width; x++) {
                var index = grid[(row + y) * DiabloStashLayout.ColumnCount + column + x];
                if (index < 0 || index == found)
                    continue;
                if (found >= 0)
                    return false;
                found = index;
            }
        }
        occupant = found >= 0 ? items[found] : null;
        return true;
    }

    private static OwnedStoreItem ToOwnedItem(TransferItem item)
    {
        return new OwnedStoreItem(
            item.StoreId,
            item.StoreSlot,
            item.ItemSeed,
            item.Price,
            item.PurchasedAtTick,
            item.State);
    }

    private static bool SameLocation(
        DiabloPlayerItemReference source,
        DiabloPlayerItemReference destination)
    {
        return source.Location == destination.Location
            && source.Slot == destination.Slot
            && source.Page == destination.Page;
    }

    private static bool IsClosedStashTarget(
        AuthoritativePlayerState player,
        DiabloPlayerItemReference? reference)
    {
        return !player.StashOpen
            && reference?.Location == DiabloPlayerItemLocation.Stash;
    }

    private static void RecalculateEquipmentResourcesIfChanged(
        AuthoritativePlayerState player,
        DiabloPlayerItemReference source,
        DiabloPlayerItemReference destination)
    {
        if (source.Location == DiabloPlayerItemLocation.Equipment
            || destination.Location == DiabloPlayerItemLocation.Equipment) {
            player.RecalculateEquipmentResources();
        }
    }

    private static void RemoveTransfer(
        AuthoritativePlayerState player,
        DiabloPlayerItemReference reference)
    {
        if (reference.Location == DiabloPlayerItemLocation.Inventory) {
            player.Inventory.RemoveAt((int)reference.Slot);
            InventoryGridLayout.RemoveAndCompact(player.InventoryGrid, (int)reference.Slot);
        } else if (reference.Location == DiabloPlayerItemLocation.Belt) {
            player.Belt.RemoveAll(item => item.Slot == reference.Slot);
        } else if (reference.Location == DiabloPlayerItemLocation.Equipment) {
            player.Equipment.RemoveAll(item => item.Slot == reference.Slot);
        } else {
            player.Stash.RemoveAll(item =>
                item.Page == reference.Page && item.Cell == reference.Slot);
        }
    }

    private static void AddTransfer(
        AuthoritativePlayerState player,
        DiabloPlayerItemReference destination,
        TransferItem item)
    {
        if (destination.Location == DiabloPlayerItemLocation.Inventory) {
            var index = player.Inventory.Count;
            player.Inventory.Add(ToOwnedItem(item));
            InventoryGridLayout.Fill(
                player.InventoryGrid,
                (int)destination.Slot,
                index,
                item.State.InventoryWidth,
                item.State.InventoryHeight);
        } else if (destination.Location == DiabloPlayerItemLocation.Belt) {
            player.Belt.Add(new BeltStoreItem(destination.Slot, item.ItemSeed, item.State));
        } else if (destination.Location == DiabloPlayerItemLocation.Equipment) {
            player.Equipment.Add(new EquippedStoreItem(destination.Slot, item.ItemSeed, item.State));
        } else {
            player.Stash.Add(new StashStoreItem(
                destination.Page,
                destination.Slot,
                item.StoreId,
                item.StoreSlot,
                item.ItemSeed,
                item.Price,
                item.PurchasedAtTick,
                item.State));
        }
    }

}
