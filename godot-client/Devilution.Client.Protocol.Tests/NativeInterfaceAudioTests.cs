using Devilution.Client.PresentationAssets;
using Devilution.Protocol.V1;
using Xunit;

namespace Devilution.Client.Protocol.Tests;

public sealed class NativeInterfaceAudioTests
{
    [Fact]
    public void MapsNativeFocusSelectionBackAndInventoryEffects()
    {
        Assert.Equal("sfx/MenuMove", NativeInterfaceAudio.Effect(NativeInterfaceCue.Focus));
        Assert.Equal("sfx/MenuMove", NativeInterfaceAudio.Effect(NativeInterfaceCue.Back));
        Assert.Equal("sfx/MenuMove", NativeInterfaceAudio.Effect(NativeInterfaceCue.Panel));
        Assert.Equal("sfx/MenuSelect", NativeInterfaceAudio.Effect(NativeInterfaceCue.Select));
        Assert.Equal("sfx/GrabItem", NativeInterfaceAudio.Effect(NativeInterfaceCue.PickUp));
        Assert.Equal("sfx/ItemGold", NativeInterfaceAudio.Effect(NativeInterfaceCue.Gold));
    }

    [Theory]
    [InlineData(0, "ItemPotion")]
    [InlineData(4, "ItemGold")]
    [InlineData(32, "ItemPotion")]
    [InlineData(59, "ItemSword")]
    [InlineData(110, "ItemSword")]
    [InlineData(255, "GrabItem")]
    public void MapsInventoryPlacementThroughNativeCursorAnimationTable(int cursor, string effect)
        => Assert.Equal($"sfx/{effect}", NativeInterfaceAudio.Placement(new ItemStateSnapshot { NativeCursorGraphic = cursor }));

    [Fact]
    public void ItemCueUsesTheMovedItemAndOnlyPlaysForTheCorrelatedSuccessfulReceipt()
    {
        var player = new PlayerSnapshot();
        player.Belt.Add(new BeltItemSnapshot {
            Slot = 5, State = new ItemStateSnapshot { StableItemId = 19, NativeCursorGraphic = 32 },
        });
        player.Belt.Add(new BeltItemSnapshot {
            Slot = 6, State = new ItemStateSnapshot { StableItemId = 20, NativeCursorGraphic = 59 },
        });
        var source = new PlayerItemReference { Location = PlayerItemLocation.Belt, Slot = 5, StableItemId = 19 };
        var command = new Command { MoveItemRequested = new MoveItemRequested {
            Item = source, Destination = new PlayerItemReference { Location = PlayerItemLocation.Belt, Slot = 6 },
        } };
        var cue = NativeInterfaceAudio.CommandCue(command, player);
        Assert.Equal(("sfx/ItemPotion", false), cue);
        var receipts = new NativeInventoryCueReceipts();
        receipts.Register(20, cue!.Value.Id);
        Assert.Null(receipts.Complete(new CommandResult { ClientSequence = 21, Status = CommandStatus.Accepted }));
        Assert.Null(receipts.Complete(new CommandResult {
            ClientSequence = 20, Status = CommandStatus.Rejected, RejectReason = CommandRejectReason.TooLate,
        }));
        receipts.Retry(20, 22);
        Assert.Null(receipts.Complete(new CommandResult { ClientSequence = 20, Status = CommandStatus.Accepted }));
        var admitted = new CommandResult { ClientSequence = 22, Status = CommandStatus.Accepted };
        Assert.Equal(cue, receipts.Complete(admitted));
        Assert.Null(receipts.Complete(admitted));

        source.StableItemId = 20;
        Assert.Equal(("sfx/GrabItem", false), NativeInterfaceAudio.CommandCue(command, player));
        Assert.Equal(("sfx/ItemGold", false), NativeInterfaceAudio.CommandCue(
            new Command { SplitGoldRequested = new SplitGoldRequested() }, player));
    }

    [Fact]
    public void OptionalWorldPickupSoundUsesNativeGrabOnlyAfterAdmissionAndLeavesGoldToTheHost()
    {
        var snapshot = new Snapshot();
        snapshot.WorldItems.Add(new WorldItemSnapshot { EntityId = 23, State = new() { NativeCursorGraphic = 32 } });
        snapshot.WorldItems.Add(new WorldItemSnapshot { EntityId = 24, State = new() { NativeCursorGraphic = 4 } });
        var command = new Command { PickupWorldItemRequested = new() { ItemEntityId = 23 } };
        Assert.Null(NativeInterfaceAudio.WorldPickupFallback(command, snapshot, hasAuthoritativeAudio: true));
        var cue = NativeInterfaceAudio.WorldPickupFallback(command, snapshot, hasAuthoritativeAudio: false);
        Assert.Equal("sfx/GrabItem", cue);
        var receipts = new NativeInventoryCueReceipts();
        receipts.Register(1, cue!, groundPickup: true);
        Assert.Null(receipts.Complete(new CommandResult { ClientSequence = 1, Status = CommandStatus.Rejected }));
        receipts.Register(2, cue!, groundPickup: true);
        Assert.Equal((cue, false), receipts.Complete(new CommandResult { ClientSequence = 2, Status = CommandStatus.Accepted }));
        receipts.Register(3, cue!, groundPickup: true);
        Assert.Null(receipts.Complete(new CommandResult { ClientSequence = 3, Status = CommandStatus.Accepted }, itemPickupSound: false));
        receipts.Register(4, cue!); // GrabItem can also be an inventory placement fallback.
        Assert.Equal((cue, false), receipts.Complete(new CommandResult { ClientSequence = 4, Status = CommandStatus.Accepted }, itemPickupSound: false));
        command.PickupWorldItemRequested.ItemEntityId = 24;
        Assert.Null(NativeInterfaceAudio.WorldPickupFallback(command, snapshot, hasAuthoritativeAudio: false));
    }

    [Theory]
    [InlineData(CommandStatus.Rejected, CommandRejectReason.InvalidTarget, true)]
    [InlineData(CommandStatus.Rejected, CommandRejectReason.TooLate, false)]
    [InlineData(CommandStatus.Rescheduled, CommandRejectReason.Unspecified, false)]
    [InlineData(CommandStatus.Accepted, CommandRejectReason.Unspecified, false)]
    public void ErrorSoundSkipsSuccessfulAndRetriedCommands(CommandStatus status, CommandRejectReason reason, bool error)
        => Assert.Equal(error, NativeInterfaceAudio.IsRejection(new CommandResult { Status = status, RejectReason = reason }));
}
