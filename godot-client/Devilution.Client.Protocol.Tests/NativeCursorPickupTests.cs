using Devilution.Client.PresentationAssets;
using Devilution.Protocol.V1;
using Xunit;

namespace Devilution.Client.Protocol.Tests;

/** The Classic cursor over the server's held item, and the party portrait hit areas. */
public sealed class NativeCursorPickupTests
{
    private static ItemStateSnapshot State(uint stable, uint width = 1, uint height = 1, int equip = NativeItemRules.LocUnequipable,
        int itemClass = 0, int itemType = 0, int itemIndex = 1, int value = 0)
        => new() { StableItemId = stable, CreateInfo = stable, InventoryWidth = width, InventoryHeight = height, EquipLocation = equip,
            ItemClass = itemClass, ItemType = itemType, ItemIndex = itemIndex, StatFlag = true, Value = value };

    private static ItemStateSnapshot Sword(uint stable) => State(stable, 1, 3, NativeItemRules.LocOneHand, 1, 1, 50);
    private static ItemStateSnapshot Potion(uint stable) => State(stable, itemIndex: 79);
    private static ItemStateSnapshot Gold(uint stable, int value) => State(stable, itemType: 11, itemIndex: 0, value: value);

    private static PlayerSnapshot Player(ItemStateSnapshot? held, params (ItemStateSnapshot State, int Cell)[] pack)
    {
        var player = new PlayerSnapshot { EntityId = 1, Life = 64, CombatMode = PlayerCombatMode.Stand, StashOpen = true,
            InventoryGrid = { Enumerable.Repeat(-1, 40) } };
        foreach (var (state, cell) in pack) {
            for (var y = 0; y < state.InventoryHeight; y++)
                for (var x = 0; x < state.InventoryWidth; x++) player.InventoryGrid[cell + y * 10 + x] = player.Inventory.Count;
            player.Inventory.Add(new ItemSnapshot { ItemSeed = 100 + state.StableItemId, State = state });
        }
        if (held is not null) player.HeldItem = new ItemSnapshot { ItemSeed = 500, State = held };
        return player;
    }

    private static (PlayerItemReference Item, PlayerItemReference Destination) Move(NativePastePlan plan)
    {
        Assert.Equal(NativePasteOutcome.Send, plan.Outcome);
        return (plan.Command!.MoveItemRequested.Item, plan.Command.MoveItemRequested.Destination);
    }

    [Fact]
    public void AServerHeldItemIsPlacedFromTheHeldLocation()
    {
        var player = Player(Sword(1), (Potion(2), 11), (Potion(3), 5), (Potion(4), 25));
        var held = NativeItemCursor.ServerHeld(player)!;
        // Its middle cell lies on a potion: the host swaps by footprint, and the potion becomes the held item.
        var (item, destination) = Move(NativeCursorPaste.Plan(player, held, NativeInvSlots.InvFirst + 1));
        Assert.Equal(new PlayerItemReference { Location = PlayerItemLocation.Held, StableItemId = 1 }, item);
        Assert.Equal((PlayerItemLocation.Inventory, 1u), (destination.Location, destination.Slot));
        Assert.Equal(NativePasteOutcome.Ignore, NativeCursorPaste.Plan(player, held, NativeInvSlots.InvFirst + 5).Outcome);
        Assert.Equal(NativePasteOutcome.Ignore, NativeCursorPaste.Plan(player, held, NativeInvSlots.BeltFirst).Outcome);
        var equip = NativeCursorPaste.Plan(player, held, NativeInvSlots.HandLeft).Command!.AutoEquipItemRequested;
        Assert.Equal((PlayerItemLocation.Held, 4u), (equip.Item.Location, equip.EquipmentSlot));
        var (_, stash) = Move(NativeCursorPaste.PlanStash(player, held, 3, 12));
        Assert.Equal((PlayerItemLocation.Stash, 3u, 12u), (stash.Location, stash.Page, stash.Slot));
        Assert.Equal(NativeInterfaceAudio.Placement(player.HeldItem.State),
            NativeInterfaceAudio.CommandCue(new Command { AutoEquipItemRequested = equip }, player)!.Value.Id);
    }

    [Fact]
    public void HeldGoldMergesAndGoesToTheStashAsAMove()
    {
        var player = Player(Gold(1, 500), (Gold(2, 100), 7), (Potion(3), 8));
        var held = NativeItemCursor.ServerHeld(player)!;
        foreach (var cell in new[] { 7, 8, 9 })
            Assert.Equal((uint)cell, Move(NativeCursorPaste.Plan(player, held, NativeInvSlots.InvFirst + cell)).Destination.Slot);
        Assert.Equal(PlayerItemLocation.Stash, Move(NativeCursorPaste.PlanStash(player, held, 0, 0)).Destination.Location);
    }

    /** CloseStash drops what the cursor holds beside the player. */
    [Fact]
    public void ClosingTheStashDropsTheServersHeldItemWithItsOwnCommand()
    {
        var player = Player(Sword(1), (Potion(2), 0));
        var held = NativeCursorPaste.Drop(NativeItemCursor.ServerHeld(player)!, (4, 5))!;
        Assert.Equal(new DropHeldItemRequested { TargetX = 4, TargetY = 5 }, held.DropHeldItemRequested);
        var carried = NativeCursorPaste.Drop(NativeItemCursor.Items(player).Single(), (4, 5))!;
        Assert.Equal(PlayerItemLocation.Inventory, carried.DropItemRequested.Item.Location);
    }

    [Fact]
    public void TheCursorFollowsTheServersHeldItem()
    {
        var cursor = new NativeItemCursor();
        // A local lift ends when the server's item arrives; the lifted item never left its slot.
        cursor.Pick(NativeItemCursor.Items(Player(null, (Potion(2), 0))).Single());
        var player = Player(Sword(1), (Potion(2), 0));
        Assert.Equal(PlayerItemLocation.Held, cursor.Observe(player, 0, placesServerItem: true)!.Place.Location);

        cursor.BeginPlacement(9, null, 0);
        Assert.Null(cursor.Observe(player, 1, placesServerItem: true));
        Assert.True(cursor.Waiting);
        // The swap put the potion on the server's cursor.
        Assert.Equal(2u, cursor.Observe(Player(Potion(2)), 2, placesServerItem: true)!.State.StableItemId);
        Assert.False(cursor.Waiting);

        cursor.BeginPlacement(10, null, 2);
        cursor.ObserveReceipt(10, accepted: false);
        Assert.NotNull(cursor.Observe(Player(Potion(2)), 2, placesServerItem: true));
        cursor.BeginPlacement(11, null, 2);
        Assert.Null(cursor.Observe(Player(null), 3, placesServerItem: true));
        Assert.False(cursor.Active);
    }

    [Fact]
    public void ALostPlacementTimesOutAndAMergedPileIsHeldAgain()
    {
        var cursor = new NativeItemCursor();
        var gold = Player(Gold(1, 500));
        cursor.Observe(gold, 0, placesServerItem: true);
        cursor.BeginPlacement(1, null, 0);
        Assert.Null(cursor.Observe(gold, 1, placesServerItem: true));
        Assert.NotNull(cursor.Observe(gold, 10, placesServerItem: true));
        cursor.BeginPlacement(2, null, 10);
        Assert.Equal(200, cursor.Observe(Player(Gold(1, 200)), 10.1, placesServerItem: true)!.State.Value);
    }

    [Fact]
    public void AnOlderHostsHeldItemCanOnlyBeDropped()
    {
        var cursor = new NativeItemCursor();
        Assert.Null(cursor.Observe(Player(Sword(1)), 0));
        Assert.False(cursor.Active);
    }

    [Theory]
    [InlineData(8, 8, true, false)] // The life bar is hovered but not inside the frame.
    [InlineData(11, 18, true, true)]
    [InlineData(52, 55, true, true)]
    [InlineData(53, 40, true, false)] // The frame's right border.
    [InlineData(30, 59, false, true)] // Native hover covers 48 rows from the life bar, the click area lies lower.
    [InlineData(30, 60, false, false)]
    [InlineData(60, 30, false, false)]
    public void PortraitsAreHoveredAndClickedInTheirNativeAreas(int x, int y, bool hovered, bool clicked)
    {
        var member = new NativePartyMember(7, "Ann", 0, false, 64, 64, 0, 0, false, false);
        NativePartyPortrait[] portraits = [new(member, 1, NativePartyPanel.PanelX, NativePartyPanel.PanelY)];
        Assert.Equal(hovered ? 7u : null, NativePartyPanel.Hovered(portraits, x, y)?.EntityId);
        Assert.Equal(clicked ? 7u : null, NativePartyPanel.Clicked(portraits, x, y)?.EntityId);
    }
}
