using Devilution.Client.Protocol;
using Devilution.Protocol;
using Devilution.Protocol.V1;

namespace Devilution.Client.PresentationAssets;

internal enum NativeInterfaceCue { Focus, Select, Back, Panel, PickUp, Gold, Rejected }

internal static class NativeInterfaceAudio
{
    public static string Effect(NativeInterfaceCue cue) => cue switch {
        NativeInterfaceCue.Select => "sfx/MenuSelect",
        NativeInterfaceCue.PickUp => "sfx/GrabItem",
        NativeInterfaceCue.Gold => "sfx/ItemGold",
        _ => "sfx/MenuMove",
    };

    // ItemCAnimTbl and ItemInvSnds in legacy-native/game/items/items.cpp.
    private static ReadOnlySpan<byte> CursorToAnimation => [
        20, 16, 16, 16, 4, 4, 4, 12, 12, 12, 12, 12, 12, 12, 12, 21, 21, 25, 12, 28,
        28, 28, 38, 38, 38, 32, 38, 38, 38, 24, 24, 26, 2, 25, 22, 23, 24, 21, 27, 27,
        29, 0, 0, 0, 12, 12, 12, 12, 12, 0, 8, 8, 0, 8, 8, 8, 8, 8, 8, 6,
        8, 8, 8, 6, 8, 8, 6, 8, 8, 6, 6, 6, 8, 8, 8, 5, 9, 13, 13, 13,
        5, 5, 5, 15, 5, 5, 18, 18, 18, 30, 5, 5, 14, 5, 14, 13, 16, 18, 5, 5,
        7, 1, 3, 17, 1, 15, 10, 14, 3, 11, 8, 0, 1, 7, 0, 7, 15, 7, 3, 3,
        3, 6, 6, 11, 11, 11, 31, 14, 14, 14, 6, 6, 7, 3, 8, 14, 0, 14, 14, 0,
        33, 1, 1, 1, 1, 1, 7, 7, 7, 14, 14, 17, 17, 17, 0, 34, 1, 0, 3, 17,
        8, 8, 6, 1, 3, 3, 11, 3, 12, 12, 12, 12, 12, 12, 12, 12, 12, 12, 12, 12,
        12, 12, 12, 12, 12, 12, 12, 35, 39, 36, 36, 36, 37, 38, 38, 38, 38, 38, 41, 42,
        8, 8, 8, 17, 0, 6, 8, 11, 11, 3, 3, 1, 6, 6, 6, 1, 8, 6, 11, 3,
        6, 8, 1, 6, 6, 17, 40, 0, 0,
    ];
    private static readonly string[] PlacementSounds = [
        "sfx/ItemArmor", "sfx/ItemAxe", "sfx/ItemPotion", "sfx/ItemBow", "sfx/ItemGold",
        "sfx/ItemCap", "sfx/ItemSword", "sfx/ItemShield", "sfx/ItemSword", "sfx/ItemRock",
        "sfx/ItemAxe", "sfx/ItemStaff", "sfx/ItemRing", "sfx/ItemCap", "sfx/ItemLeather",
        "sfx/ItemShield", "sfx/ItemScroll", "sfx/ItemArmor", "sfx/ItemBook", "sfx/ItemArmor",
        "sfx/ItemPotion", "sfx/ItemPotion", "sfx/ItemPotion", "sfx/ItemPotion", "sfx/ItemPotion",
        "sfx/ItemPotion", "sfx/ItemPotion", "sfx/ItemPotion", "sfx/ItemBodyPart", "sfx/ItemBodyPart",
        "sfx/ItemMushroom", "sfx/ItemSign", "sfx/ItemBloodStone", "sfx/ItemAnvil", "sfx/ItemStaff",
        "sfx/ItemRock", "sfx/ItemScroll", "sfx/ItemScroll", "sfx/ItemRock", "sfx/ItemMushroom",
        "sfx/ItemArmor", "sfx/ItemLeather", "sfx/ItemLeather",
    ];

    public static string Placement(ItemStateSnapshot? item)
    {
        if (item is null) return Effect(NativeInterfaceCue.PickUp);
        if (ItemPresentationStyle.Resolve(item) == Protocol.ItemPresentationKind.Gold) return Effect(NativeInterfaceCue.Gold);
        var cursor = item.NativeCursorGraphic;
        return item.HasNativeCursorGraphic && (uint)cursor < CursorToAnimation.Length
            ? PlacementSounds[CursorToAnimation[cursor]] : Effect(NativeInterfaceCue.PickUp);
    }

    public static (string Id, bool AutoEquip)? CommandCue(Command command, PlayerSnapshot? player)
    {
        switch (command.IntentCase) {
        case Command.IntentOneofCase.DepositStashGoldRequested:
        case Command.IntentOneofCase.WithdrawStashGoldRequested:
        case Command.IntentOneofCase.SplitGoldRequested:
            return (Effect(NativeInterfaceCue.Gold), false);
        case Command.IntentOneofCase.MoveItemRequested when command.MoveItemRequested.Item is { } source:
            return (Placement(FindItem(player, source)), false);
        case Command.IntentOneofCase.MoveInventoryItemRequested when command.MoveInventoryItemRequested is { } move:
            return (Placement(move.Item is { } item ? FindItem(player, item) : InventoryAt(player, move.InventoryIndex)), false);
        case Command.IntentOneofCase.AutoEquipItemRequested when command.AutoEquipItemRequested is { Item: { } equipped } autoEquip:
            return (Placement(FindItem(player, equipped)), !autoEquip.HasEquipmentSlot);
        default:
            return null;
        }
    }

    /** Peers without an audio stream can still play the legacy receipt-based pickup cue. */
    public static string? WorldPickupFallback(Command command, Snapshot? snapshot, bool hasAuthoritativeAudio)
    {
        if (hasAuthoritativeAudio || command.PickupWorldItemRequested is not { } request || snapshot is null) return null;
        var item = snapshot.WorldItems.FirstOrDefault(candidate => candidate.EntityId == request.ItemEntityId)?.State;
        // Placement recognizes the native gold cursor even in an older snapshot with no presentation kind.
        return item is not null && Placement(item) != Effect(NativeInterfaceCue.Gold)
            ? Effect(NativeInterfaceCue.PickUp) : null;
    }

    private static ItemStateSnapshot? InventoryAt(PlayerSnapshot? player, uint slot)
        => player is not null && slot < player.Inventory.Count ? player.Inventory[(int)slot].State : null;

    private static ItemStateSnapshot? FindItem(PlayerSnapshot? player, PlayerItemReference reference)
    {
        if (player is null) return null;
        var item = reference.Location switch {
            PlayerItemLocation.Inventory => InventoryAt(player, reference.Slot),
            PlayerItemLocation.Belt => player.Belt.FirstOrDefault(item => item.Slot == reference.Slot)?.State,
            PlayerItemLocation.Equipment => player.Equipment.FirstOrDefault(item => item.Slot == reference.Slot)?.State,
            PlayerItemLocation.Stash => player.Stash.FirstOrDefault(item => item.Page == reference.Page && item.Cell == reference.Slot)?.Item?.State,
            PlayerItemLocation.Held => player.HeldItem?.State,
            _ => null,
        };
        return reference.StableItemId == 0 || item?.StableItemId == reference.StableItemId ? item : null;
    }

    public static bool IsRejection(CommandResult receipt)
        => receipt.Status == CommandStatus.Rejected && receipt.RejectReason != CommandRejectReason.TooLate;
}

internal sealed class NativeInventoryCueReceipts
{
    // As with the pending transport ledger, a session can only sustain a bounded number of unacknowledged commands.
    private readonly Dictionary<ulong, (string Id, bool AutoEquip, bool GroundPickup)> pending = [];

    public void Register(ulong sequence, string cue, bool autoEquip = false, bool groundPickup = false)
    {
        if (sequence == 0) return;
        if (pending.Count >= 256) pending.Remove(pending.Keys.Min());
        pending[sequence] = (cue, autoEquip, groundPickup);
    }

    public void Retry(ulong previous, ulong next)
    {
        if (pending.Remove(previous, out var cue)) Register(next, cue.Id, cue.AutoEquip, cue.GroundPickup);
    }

    public (string Id, bool AutoEquip)? Complete(CommandResult receipt, bool itemPickupSound = true)
    {
        if (receipt.Status == CommandStatus.Rejected && receipt.RejectReason == CommandRejectReason.TooLate) return null;
        if (!pending.Remove(receipt.ClientSequence, out var cue) || cue.GroundPickup && !itemPickupSound) return null;
        return AuthoritativeCommandAckValidator.IsAcceptedOrSuccessfulDuplicate(receipt) ? (cue.Id, cue.AutoEquip) : null;
    }

    public void Clear() => pending.Clear();
}
