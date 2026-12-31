using Devilution.Client.PresentationAssets;
using Devilution.Protocol.V1;
using Xunit;

namespace Devilution.Client.Protocol.Tests;

/** inventory.cpp CheckInvPaste/CheckInvCut, qol/stash.cpp, TryDropItem and the Classic cursor's host recovery. */
public sealed class NativeItemCursorTests
{
    private const int Potion = 79, Gold = 0;

    private static ItemStateSnapshot State(uint stable, uint width = 1, uint height = 1, int equip = NativeItemRules.LocUnequipable,
        int itemClass = 0, int itemType = 0, int itemIndex = 1, bool statFlag = true)
        => new() { StableItemId = stable, CreateInfo = stable, InventoryWidth = width, InventoryHeight = height, EquipLocation = equip,
            ItemClass = itemClass, ItemType = itemType, ItemIndex = itemIndex, StatFlag = statFlag };

    private static ItemStateSnapshot PotionState(uint stable) => State(stable, itemIndex: Potion);
    private static ItemStateSnapshot GoldState(uint stable, int value) => With(State(stable, itemType: 11, itemIndex: Gold), s => s.Value = value);
    private static ItemStateSnapshot Helm(uint stable, bool usable = true) => State(stable, 2, 2, NativeItemRules.LocHelm, 2, 7, 40, usable);
    private static ItemStateSnapshot Sword(uint stable) => State(stable, 1, 3, NativeItemRules.LocOneHand, 1, 1, 50);
    private static ItemStateSnapshot Shield(uint stable) => State(stable, 2, 2, NativeItemRules.LocOneHand, 2, 5, 60);
    private static ItemStateSnapshot TwoHander(uint stable) => State(stable, 2, 3, NativeItemRules.LocTwoHand, 1, 2, 70);
    private static ItemStateSnapshot Ring(uint stable) => State(stable, equip: NativeItemRules.LocRing, itemClass: 3, itemType: 12, itemIndex: 90);

    private static ItemStateSnapshot With(ItemStateSnapshot item, Action<ItemStateSnapshot> change)
    {
        change(item);
        return item;
    }

    private static PlayerSnapshot Player() => new() {
        EntityId = 1, Life = 64, CombatMode = PlayerCombatMode.Stand,
        InventoryGrid = { Enumerable.Repeat(-1, 40) },
    };

    /** Adds an inventory item whose top-left cell is anchor, filling the authoritative grid. */
    private static PlayerSnapshot AddInventory(PlayerSnapshot player, ItemStateSnapshot state, int anchor)
    {
        var index = player.Inventory.Count;
        player.Inventory.Add(new ItemSnapshot { ItemSeed = 100 + state.StableItemId, State = state });
        for (var y = 0; y < state.InventoryHeight; y++)
            for (var x = 0; x < state.InventoryWidth; x++)
                player.InventoryGrid[anchor + y * 10 + x] = index;
        return player;
    }

    private static PlayerSnapshot Equip(PlayerSnapshot player, ItemStateSnapshot state, uint slot)
    {
        player.Equipment.Add(new EquippedItemSnapshot { Slot = slot, ItemSeed = 100 + state.StableItemId, State = state });
        return player;
    }

    private static PlayerSnapshot Belt(PlayerSnapshot player, ItemStateSnapshot state, uint slot)
    {
        player.Belt.Add(new BeltItemSnapshot { Slot = slot, ItemSeed = 100 + state.StableItemId, State = state });
        return player;
    }

    private static PlayerSnapshot Stash(PlayerSnapshot player, ItemStateSnapshot state, uint page, uint cell)
    {
        player.StashOpen = true;
        player.Stash.Add(new StashItemSnapshot { Page = page, Cell = cell,
            Item = new ItemSnapshot { ItemSeed = 100 + state.StableItemId, State = state } });
        return player;
    }

    private static NativeLocatedItem Find(PlayerSnapshot player, uint stable)
        => NativeItemCursor.Items(player).Single(item => item.State.StableItemId == stable);

    [Fact]
    public void TargetSlotCentresTheItemOnTheHotPixelAndClampsAtTheEdges()
    {
        Assert.Equal(NativeInvSlots.InvFirst, NativeInvSlots.FindTargetSlot((20, 225), null, 1, 1));
        // A 2x2 item over the left/top half of cell (1,1) prefers the column and row before it.
        Assert.Equal(NativeInvSlots.InvFirst, NativeInvSlots.FindTargetSlot((50, 255), null, 2, 2));
        Assert.Equal(NativeInvSlots.InvFirst + 11, NativeInvSlots.FindTargetSlot((70, 275), null, 2, 2));
        // A 2x3 item at the bottom-right cell is clamped inside the 10x4 grid.
        Assert.Equal(NativeInvSlots.InvFirst + 18, NativeInvSlots.FindTargetSlot((300, 330), null, 2, 3));
        Assert.Equal(NativeInvSlots.Head, NativeInvSlots.FindTargetSlot((140, 10), null, 2, 2));
        Assert.Equal(NativeInvSlots.BeltFirst + 1, NativeInvSlots.FindTargetSlot(null, (240, 10), 1, 1));
        Assert.Equal(NativeInvSlots.Count, NativeInvSlots.FindTargetSlot((5, 5), (5, 50), 1, 1));
        Assert.Equal(NativeInvSlots.HandRight, NativeInvSlots.FindSlotUnderCursor((250, 80), null));
        Assert.Null(NativeInvSlots.FindSlotUnderCursor((5, 5), null));
    }

    [Fact]
    public void StashTargetsUseTheTwentyNinePixelGridAndPagesClamp()
    {
        Assert.Equal(0, NativeInvSlots.FindStashTarget(20, 50, 1, 1));
        Assert.Equal(11, NativeInvSlots.StashCellUnder(17 + 29 + 3, 48 + 29 + 3));
        Assert.Equal(88, NativeInvSlots.FindStashTarget(17 + 9 * 29 + 20, 48 + 9 * 29 + 20, 2, 2));
        Assert.Null(NativeInvSlots.FindStashTarget(5, 5, 1, 1));
        Assert.Equal(0u, NativeInvSlots.PreviousPage(5, 10));
        Assert.Equal(4u, NativeInvSlots.PreviousPage(5, 1));
        Assert.Equal(99u, NativeInvSlots.NextPage(95, 10));
        Assert.Equal(99u, NativeInvSlots.NextPage(99, 1));
    }

    [Fact]
    public void BeltAndEquipTypeRulesMatchNative()
    {
        Assert.True(NativeItemRules.CanBePlacedOnBelt(PotionState(1)));
        Assert.False(NativeItemRules.CanBePlacedOnBelt(GoldState(2, 10)));
        Assert.False(NativeItemRules.CanBePlacedOnBelt(State(3, 1, 2, itemIndex: Potion)));
        Assert.False(NativeItemRules.CanBePlacedOnBelt(State(4)));
        Assert.False(NativeItemRules.CanBePlacedOnBelt(With(PotionState(5), s => s.StatFlag = false)));
        Assert.True(NativeItemRules.ShowsBeltKey(PotionState(6)));
        Assert.False(NativeItemRules.ShowsBeltKey(GoldState(7, 1)));
        Assert.Equal(NativeItemRules.LocTwoHand, NativeItemRules.GetItemEquipType(NativeInvSlots.HandRight, NativeItemRules.LocTwoHand));
        Assert.Equal(NativeItemRules.LocOneHand, NativeItemRules.GetItemEquipType(NativeInvSlots.HandLeft, NativeItemRules.LocHelm));
        Assert.Equal(NativeItemRules.LocRing, NativeItemRules.GetItemEquipType(NativeInvSlots.RingRight, 0));
        Assert.Equal(NativeItemRules.LocBelt, NativeItemRules.GetItemEquipType(NativeInvSlots.BeltLast, 0));
        Assert.Equal(NativeItemRules.LocUnequipable, NativeItemRules.GetItemEquipType(NativeInvSlots.InvFirst, 0));
    }

    [Fact]
    public void InventoryPastePlacesSwapsOrRefusesLikeCheckOverlappingItems()
    {
        var player = AddInventory(AddInventory(AddInventory(Player(), Sword(1), 0), PotionState(2), 5), PotionState(3), 17);
        var sword = Find(player, 1);
        // Free area: the item's own cells are ignored, so an inventory move uses MoveInventoryItemRequested.
        var move = NativeCursorPaste.Plan(player, sword, NativeInvSlots.InvFirst + 1);
        Assert.Equal(NativePasteOutcome.Send, move.Outcome);
        Assert.Equal(1u, move.Command!.MoveInventoryItemRequested.TargetCell);
        Assert.Equal(NativePasteOutcome.PutBack, NativeCursorPaste.Plan(player, sword, NativeInvSlots.InvFirst).Outcome);
        // One item under the held item, covering the target's top-left cell: a swap that lifts it.
        var swap = NativeCursorPaste.Plan(player, sword, NativeInvSlots.InvFirst + 5);
        Assert.Equal(NativePasteOutcome.Send, swap.Outcome);
        Assert.Equal(PlayerItemLocation.Inventory, swap.Command!.MoveItemRequested.Destination.Location);
        Assert.Equal(5u, swap.Command.MoveItemRequested.Destination.Slot);
        Assert.Equal(Find(player, 2).Identity, swap.Displaced);
        // The overlapped item is not under the top-left cell: the host cannot express the native swap.
        Assert.Equal(NativePasteOutcome.Unsupported, NativeCursorPaste.Plan(player, sword, NativeInvSlots.InvFirst + 7).Outcome);
        // Two distinct items under a 2x2 area: nothing happens.
        AddInventory(AddInventory(player, PotionState(4), 16), Helm(5), 2);
        Assert.Equal(NativePasteOutcome.Ignore, NativeCursorPaste.Plan(player, Find(player, 5), NativeInvSlots.InvFirst + 6).Outcome);
    }

    [Fact]
    public void GoldPastesOnTheTargetCellAndCombinesThroughTheHost()
    {
        var player = AddInventory(AddInventory(AddInventory(Player(), GoldState(1, 100), 0), GoldState(2, 200), 1), PotionState(3), 2);
        var gold = Find(player, 1);
        var merge = NativeCursorPaste.Plan(player, gold, NativeInvSlots.InvFirst + 1);
        Assert.Equal(NativePasteOutcome.Send, merge.Outcome);
        Assert.Equal(1u, merge.Command!.MoveItemRequested.Destination.Slot);
        Assert.Equal(NativePasteOutcome.Send, NativeCursorPaste.Plan(player, gold, NativeInvSlots.InvFirst + 9).Outcome);
        var swap = NativeCursorPaste.Plan(player, gold, NativeInvSlots.InvFirst + 2);
        Assert.Equal(Find(player, 3).Identity, swap.Displaced);
        Assert.Equal(NativePasteOutcome.Ignore, NativeCursorPaste.Plan(player, gold, NativeInvSlots.BeltFirst).Outcome);
    }

    [Fact]
    public void BodySlotsCheckTheLocationTheStatFlagAndTheMode()
    {
        var player = Equip(AddInventory(Player(), Helm(1), 0), Helm(2), NativeInvSlots.Head);
        var helm = Find(player, 1);
        var equip = NativeCursorPaste.Plan(player, helm, NativeInvSlots.Head);
        Assert.Equal(NativePasteOutcome.Send, equip.Outcome);
        Assert.Equal(0u, equip.Command!.AutoEquipItemRequested.EquipmentSlot);
        Assert.Equal(Find(player, 2).Identity, equip.Displaced);
        Assert.Equal(NativePasteOutcome.Ignore, NativeCursorPaste.Plan(player, helm, NativeInvSlots.Chest).Outcome);
        var unusable = AddInventory(Player(), Helm(3, usable: false), 0);
        Assert.Equal(NativePasteOutcome.CannotUse, NativeCursorPaste.Plan(unusable, Find(unusable, 3), NativeInvSlots.Head).Outcome);
        player.CombatMode = PlayerCombatMode.Attack;
        Assert.Equal(NativePasteOutcome.Ignore, NativeCursorPaste.Plan(player, helm, NativeInvSlots.Head).Outcome);
    }

    [Fact]
    public void HandsFollowChangeEquippedItemAndChangeTwoHandItem()
    {
        var shieldLeft = Equip(Player(), Shield(1), NativeInvSlots.HandLeft);
        Assert.Equal(1u, NativeCursorPaste.DisplacedByEquip(shieldLeft, Sword(9), NativeInvSlots.HandLeft, NativeItemRules.LocOneHand)!.State.StableItemId);
        var mixed = Equip(Equip(Player(), Shield(1), NativeInvSlots.HandLeft), Sword(2), NativeInvSlots.HandRight);
        // The other hand holds the same class, so the sword goes there and displaces it.
        Assert.Equal(2u, NativeCursorPaste.DisplacedByEquip(mixed, Sword(9), NativeInvSlots.HandLeft, NativeItemRules.LocOneHand)!.State.StableItemId);
        var twoHanded = Equip(Player(), TwoHander(3), NativeInvSlots.HandLeft);
        Assert.Equal(3u, NativeCursorPaste.DisplacedByEquip(twoHanded, Shield(9), NativeInvSlots.HandRight, NativeItemRules.LocOneHand)!.State.StableItemId);
        var both = Equip(Equip(Player(), Sword(4), NativeInvSlots.HandLeft), Shield(5), NativeInvSlots.HandRight);
        Assert.Equal(4u, NativeCursorPaste.DisplacedByEquip(both, TwoHander(9), NativeInvSlots.HandLeft, NativeItemRules.LocTwoHand)!.State.StableItemId);
        var swords = Equip(Equip(Player(), Sword(6), NativeInvSlots.HandLeft), Sword(7), NativeInvSlots.HandRight);
        Assert.Equal(7u, NativeCursorPaste.DisplacedByEquip(swords, TwoHander(9), NativeInvSlots.HandLeft, NativeItemRules.LocTwoHand)!.State.StableItemId);
        Assert.Null(NativeCursorPaste.DisplacedByEquip(Player(), TwoHander(9), NativeInvSlots.HandLeft, NativeItemRules.LocTwoHand));
        // A two-handed weapon is a hand item wherever it is dropped on the hands.
        var held = AddInventory(Player(), TwoHander(8), 0);
        Assert.Equal(4u, NativeCursorPaste.Plan(held, Find(held, 8), NativeInvSlots.HandRight).Command!.AutoEquipItemRequested.EquipmentSlot);
    }

    [Fact]
    public void BodyItemsMoveBetweenBodySlotsOnlyWhenTheDisplacedItemFits()
    {
        var player = Equip(Equip(Player(), Ring(1), NativeInvSlots.RingLeft), Ring(2), NativeInvSlots.RingRight);
        var plan = NativeCursorPaste.Plan(player, Find(player, 1), NativeInvSlots.RingRight);
        Assert.Equal(PlayerItemLocation.Equipment, plan.Command!.MoveItemRequested.Destination.Location);
        Assert.Equal(Find(player, 2).Identity, plan.Displaced);
        Assert.Equal(NativePasteOutcome.PutBack, NativeCursorPaste.Plan(player, Find(player, 1), NativeInvSlots.RingLeft).Outcome);
        // A helm lifted from the head cannot take a sword's inventory place through the host's swap.
        var head = AddInventory(Equip(Player(), Helm(3), NativeInvSlots.Head), Sword(4), 0);
        Assert.Equal(NativePasteOutcome.Unsupported, NativeCursorPaste.Plan(head, Find(head, 3), NativeInvSlots.InvFirst).Outcome);
        Assert.Equal(NativePasteOutcome.Send, NativeCursorPaste.Plan(head, Find(head, 3), NativeInvSlots.InvFirst + 5).Outcome);
    }

    [Fact]
    public void TwoHandersAndBeltOrStashItemsEquipThroughTheHostDisplacement()
    {
        // ChangeTwoHandItem from a hand: the left hand takes it and the other hand's item ends on the cursor.
        var right = Equip(Equip(Player(), TwoHander(1), NativeInvSlots.HandRight), Sword(2), NativeInvSlots.HandLeft);
        var plan = NativeCursorPaste.Plan(right, Find(right, 1), NativeInvSlots.HandLeft);
        Assert.Equal((PlayerItemLocation.Equipment, 4u), (plan.Command!.AutoEquipItemRequested.Item.Location,
            plan.Command.AutoEquipItemRequested.EquipmentSlot));
        Assert.Equal(Find(right, 2).Identity, plan.Displaced);
        var full = Equip(Equip(Player(), TwoHander(3), NativeInvSlots.HandLeft), Shield(4), NativeInvSlots.HandRight);
        var back = NativeCursorPaste.Plan(full, Find(full, 3), NativeInvSlots.HandRight);
        Assert.Equal(4u, back.Command!.AutoEquipItemRequested.EquipmentSlot);
        Assert.Equal(Find(full, 4).Identity, back.Displaced);
        var alone = Equip(Player(), TwoHander(5), NativeInvSlots.HandLeft);
        Assert.Equal(NativePasteOutcome.PutBack, NativeCursorPaste.Plan(alone, Find(alone, 5), NativeInvSlots.HandRight).Outcome);

        // A stash or belt item into an occupied body slot: the host displaces the occupant.
        var stash = Equip(Stash(Player(), Helm(6), 0, 0), Helm(7), NativeInvSlots.Head);
        var helm = NativeCursorPaste.Plan(stash, Find(stash, 6), NativeInvSlots.Head);
        Assert.Equal(PlayerItemLocation.Stash, helm.Command!.AutoEquipItemRequested.Item.Location);
        Assert.Equal(Find(stash, 7).Identity, helm.Displaced);
        var belt = Equip(Belt(Player(), Ring(8), 1), Ring(9), NativeInvSlots.RingLeft);
        var ring = NativeCursorPaste.Plan(belt, Find(belt, 8), NativeInvSlots.RingLeft);
        Assert.Equal(PlayerItemLocation.Belt, ring.Command!.AutoEquipItemRequested.Item.Location);
        Assert.Equal(Find(belt, 9).Identity, ring.Displaced);
        // An empty slot still takes a plain move.
        Assert.NotNull(NativeCursorPaste.Plan(belt, Find(belt, 8), NativeInvSlots.RingRight).Command!.MoveItemRequested);
    }

    [Fact]
    public void BeltPasteSwapsWithTheBeltItem()
    {
        var player = Belt(AddInventory(Player(), PotionState(1), 0), PotionState(2), 3);
        var plan = NativeCursorPaste.Plan(player, Find(player, 1), NativeInvSlots.BeltFirst + 3);
        Assert.Equal(PlayerItemLocation.Belt, plan.Command!.MoveItemRequested.Destination.Location);
        Assert.Equal(3u, plan.Command.MoveItemRequested.Destination.Slot);
        Assert.Equal(Find(player, 2).Identity, plan.Displaced);
        Assert.Null(NativeCursorPaste.Plan(player, Find(player, 1), NativeInvSlots.BeltFirst).Displaced);
        Assert.Equal(NativePasteOutcome.PutBack, NativeCursorPaste.Plan(player, Find(player, 2), NativeInvSlots.BeltFirst + 3).Outcome);
        var helm = AddInventory(Player(), Helm(4), 0);
        Assert.Equal(NativePasteOutcome.Ignore, NativeCursorPaste.Plan(helm, Find(helm, 4), NativeInvSlots.BeltFirst).Outcome);
    }

    [Fact]
    public void StashPasteDepositsGoldAndSwapsOnlyWithTheAnchoredItem()
    {
        var player = Stash(AddInventory(AddInventory(Player(), GoldState(1, 300), 0), PotionState(2), 1), Helm(3), 0, 22);
        var deposit = NativeCursorPaste.PlanStash(player, Find(player, 1), 0, 0);
        Assert.Equal(300u, deposit.Command!.DepositStashGoldRequested.Amount);
        var place = NativeCursorPaste.PlanStash(player, Find(player, 2), 0, 0);
        Assert.Equal(PlayerItemLocation.Stash, place.Command!.MoveItemRequested.Destination.Location);
        Assert.Null(place.Displaced);
        var swap = NativeCursorPaste.PlanStash(player, Find(player, 2), 0, 22);
        Assert.Equal(Find(player, 3).Identity, swap.Displaced);
        // A non-anchor cell of the helm: the held item lands at 33 and the helm is lifted.
        var nonAnchor = NativeCursorPaste.PlanStash(player, Find(player, 2), 0, 33);
        Assert.Equal(33u, nonAnchor.Command!.MoveItemRequested.Destination.Slot);
        Assert.Equal(Find(player, 3).Identity, nonAnchor.Displaced);
        Assert.Equal(NativePasteOutcome.PutBack, NativeCursorPaste.PlanStash(player, Find(player, 3), 0, 22).Outcome);
    }

    [Fact]
    public void StashItemsMoveOverTheirOwnCellsAndSwapOnlyWhenTheDisplacedItemFits()
    {
        var player = Stash(Stash(Player(), Helm(1), 0, 22), PotionState(2), 0, 0);
        // The helm dropped one cell lower, over its own cells: a plain move.
        var nudge = NativeCursorPaste.PlanStash(player, Find(player, 1), 0, 32);
        Assert.Equal(32u, nudge.Command!.MoveItemRequested.Destination.Slot);
        Assert.Null(nudge.Displaced);
        // The potion at cell 0 swapped onto a non-anchor helm cell: the helm takes cell 0.
        var swap = NativeCursorPaste.PlanStash(player, Find(player, 2), 0, 33);
        Assert.Equal(Find(player, 1).Identity, swap.Displaced);
        // With a blocker at cell 1 the helm cannot take cell 0, so the host would refuse.
        Stash(player, PotionState(3), 0, 1);
        Assert.Equal(NativePasteOutcome.Unsupported, NativeCursorPaste.PlanStash(player, Find(player, 2), 0, 33).Outcome);
    }

    [Fact]
    public void AutomaticMovesUseTheNativeSearchOrder()
    {
        Assert.Equal(30, NativeItemRules.FindSlotForItem(Enumerable.Repeat(-1, 40).ToArray(), 1, 1));
        Assert.Equal(8, NativeItemRules.FindSlotForItem(Enumerable.Repeat(-1, 40).ToArray(), 2, 2));
        Assert.Equal(0, NativeItemRules.FindSlotForItem(Enumerable.Repeat(-1, 40).ToArray(), 2, 3));
        Assert.Null(NativeItemRules.FindSlotForItem(Enumerable.Repeat(0, 40).ToArray(), 1, 1));
        var player = Belt(AddInventory(Equip(Player(), Helm(1), NativeInvSlots.Head), PotionState(2), 0), PotionState(3), 0);
        Assert.Equal(PlayerItemLocation.Inventory, NativeCursorPaste.AutomaticMove(player, Find(player, 1), out _)!.MoveItemRequested.Destination.Location);
        Assert.Equal(1u, NativeCursorPaste.AutomaticMove(player, Find(player, 2), out _)!.MoveItemRequested.Destination.Slot);
        var full = AddInventory(Player(), PotionState(9), 0);
        for (uint slot = 0; slot < 8; slot++) Belt(full, PotionState(10 + slot), slot);
        Assert.Null(NativeCursorPaste.AutomaticMove(full, Find(full, 9), out var failed));
        Assert.True(failed);
        Assert.NotNull(NativeCursorPaste.AutomaticMove(AddInventory(Player(), Helm(4), 0), Find(AddInventory(Player(), Helm(4), 0), 4), out _)!.AutoEquipItemRequested);
    }

    [Fact]
    public void RoomForGoldAndTheWithdrawalClamp()
    {
        Assert.Equal(40 * 5000, NativeItemRules.RoomForGold(Player()));
        Assert.Equal(39 * 5000 + 4000, NativeItemRules.RoomForGold(AddInventory(Player(), GoldState(1, 1000), 0)));
        Assert.Equal(38 * 5000, NativeItemRules.RoomForGold(AddInventory(AddInventory(Player(), GoldState(2, 5000), 0), PotionState(3), 1)));
        Assert.Equal("1200", NativeItemRules.ClampWithdrawText("99999", 1200));
        Assert.Equal("120", NativeItemRules.ClampWithdrawText("120", 1200));
        Assert.Equal("", NativeItemRules.ClampWithdrawText("", 1200));
    }

    [Fact]
    public void DropsUseTheFacingDirectionThenAlternateSidesAndNeverAStashItem()
    {
        var tried = new List<(int, int)>();
        var tile = NativeCursorPaste.FindAdjacentPosition((10, 10), 0, (x, y) => { tried.Add((x, y)); return false; });
        Assert.Null(tile);
        Assert.Equal(new (int, int)[] { (11, 11), (11, 10), (10, 11), (11, 9), (9, 11), (10, 9), (9, 10), (9, 9), (10, 10) }, tried);
        Assert.Equal((11, 10), NativeCursorPaste.FindAdjacentPosition((10, 10), 0, (x, y) => (x, y) != (11, 11)));
        var player = Stash(AddInventory(Player(), PotionState(1), 0), PotionState(2), 0, 0);
        Assert.NotNull(NativeCursorPaste.Drop(Find(player, 1), (1, 1))!.DropItemRequested);
        Assert.Null(NativeCursorPaste.Drop(Find(player, 2), (1, 1)));
    }

    [Fact]
    public void AnAcceptedSwapLiftsTheDisplacedItemFromTheHeldItemsOldSlot()
    {
        var before = Belt(AddInventory(Player(), PotionState(1), 0), PotionState(2), 0);
        var cursor = new NativeItemCursor();
        cursor.Pick(Find(before, 1));
        Assert.Equal(new NativeItemPlace(PlayerItemLocation.Inventory, 0, 0, 0), cursor.HiddenPlace);
        cursor.BeginPlacement(7, Find(before, 2).Identity, 0);
        Assert.Null(cursor.Observe(before, 0.1));
        Assert.True(cursor.Waiting);
        // The host swapped: the potion from the belt now lies in the inventory, the held one on the belt.
        var after = Belt(AddInventory(Player(), PotionState(2), 0), PotionState(1), 0);
        var held = cursor.Observe(after, 0.2);
        Assert.Equal(2u, held!.State.StableItemId);
        Assert.Equal(PlayerItemLocation.Inventory, cursor.HiddenPlace!.Value.Location);
    }

    [Fact]
    public void ARejectionRestoresTheItemBecauseItNeverLeftItsSlot()
    {
        var player = AddInventory(Player(), PotionState(1), 0);
        var cursor = new NativeItemCursor();
        cursor.Pick(Find(player, 1));
        cursor.BeginPlacement(9, null, 0);
        cursor.ObserveReceipt(8, accepted: false);
        Assert.True(cursor.Waiting);
        cursor.Retry(9, 10);
        cursor.ObserveReceipt(10, accepted: false);
        Assert.False(cursor.Active);
        Assert.Null(cursor.HiddenPlace);
        // A placement that never shows up in a snapshot is released after the timeout.
        cursor.Pick(Find(player, 1));
        cursor.BeginPlacement(11, null, 0);
        Assert.True(cursor.Waiting);
        cursor.Observe(player, 5);
        Assert.False(cursor.Active);
        // A command that was never queued releases the item at once.
        cursor.Pick(Find(player, 1));
        cursor.BeginPlacement(0, null, 0);
        Assert.False(cursor.Active);
    }

    [Fact]
    public void AHeldItemFollowsItsIdentityAndDropsWhenItIsGone()
    {
        var player = AddInventory(AddInventory(Player(), PotionState(1), 0), PotionState(2), 1);
        var cursor = new NativeItemCursor();
        cursor.Pick(Find(player, 2));
        // The list index shifts when an earlier item is removed; the identity still finds it.
        var shifted = AddInventory(Player(), PotionState(2), 1);
        Assert.Equal(0u, cursor.Observe(shifted, 0)!.Place.Slot);
        Assert.Null(cursor.Observe(Player(), 0));
        Assert.False(cursor.Active);
        cursor.Pick(Find(player, 1));
        var dead = AddInventory(Player(), PotionState(1), 0);
        dead.Life = 0;
        Assert.Null(cursor.Observe(dead, 0));
    }

    [Fact]
    public void StashItemsAreOnlyLocatedWhileTheStashIsOpen()
    {
        var player = Stash(Player(), PotionState(1), 2, 5);
        Assert.Equal(new NativeItemPlace(PlayerItemLocation.Stash, 5, 2, 5), Find(player, 1).Place);
        Assert.Equal(1u, NativeItemCursor.StashItemAt(player, 2, 5)!.State.StableItemId);
        player.StashOpen = false;
        Assert.Empty(NativeItemCursor.Items(player));
    }

    [Fact]
    public void HoverMaskCacheIsBounded()
    {
        var cache = new NativeHoverMaskCache<string>(3);
        for (var i = 0; i < 5; i++) cache.Add(1, i, 0, 1, 1, $"mask{i}");
        Assert.Equal(3, cache.Count);
        Assert.False(cache.TryGet(1, 0, 0, 1, 1, out _));
        Assert.True(cache.TryGet(1, 2, 0, 1, 1, out var kept));
        Assert.Equal("mask2", kept);
        // The touched entry survives the next eviction; the least recently used one goes.
        cache.Add(1, 9, 0, 1, 1, "mask9");
        Assert.True(cache.TryGet(1, 2, 0, 1, 1, out _));
        Assert.False(cache.TryGet(1, 3, 0, 1, 1, out _));
    }

    [Fact]
    public void HoverOutlinesComeFromTheAtlasMasksAndSkipColourZero()
    {
        // Two opaque pixels, the first of palette index 0: picking accepts both, the outline only follows the second.
        var mask = NativeAtlasOpacity.FromRgba(2, 1, [0, 0, 0, 255, 9, 9, 9, 255], [0, 4]);
        Assert.True(mask.IsOpaque(0, 0));
        var outline = mask.Outline(0, 0, 2, 1)!;
        Assert.Equal(4, outline.Count(value => value != 0));
        Assert.Equal(255, outline[1 * 4 + 1]);
        Assert.Equal(0, outline[1 * 4 + 2]);
        Assert.Null(mask.Outline(1, 0, 2, 1));
        Assert.Null(mask.Outline(0, 0, 0, 1));
        // An atlas without an index plane has no colour zero to skip.
        Assert.Equal(6, NativeAtlasOpacity.FromRgba(2, 1, [0, 0, 0, 255, 9, 9, 9, 255]).Outline(0, 0, 2, 1)!.Count(value => value != 0));
        Assert.Throws<ArgumentException>(() => NativeAtlasOpacity.FromRgba(2, 1, new byte[8], [1]));
    }

    [Fact]
    public void ShiftClickInTheStashFillsTheBeltOrWearsTheItem()
    {
        var player = Stash(Stash(Stash(Player(), PotionState(1), 0, 0), Helm(2), 0, 5), Helm(3, usable: false), 0, 20);
        var move = NativeCursorPaste.AutomaticStashMove(player, Find(player, 1))!.MoveItemRequested;
        Assert.Equal((PlayerItemLocation.Belt, 0u), (move.Destination.Location, move.Destination.Slot));
        Assert.Equal(PlayerItemLocation.Stash, NativeCursorPaste.AutomaticStashMove(player, Find(player, 2))!.AutoEquipItemRequested.Item.Location);
        Assert.Null(NativeCursorPaste.AutomaticStashMove(player, Find(player, 3)));
        for (uint slot = 0; slot < 8; slot++) Belt(player, PotionState(10 + slot), slot);
        Assert.Null(NativeCursorPaste.AutomaticStashMove(player, Find(player, 1)));
    }
}
