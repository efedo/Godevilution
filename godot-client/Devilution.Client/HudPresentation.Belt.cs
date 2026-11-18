using Devilution.Protocol.V1;
using Devilution.Client.Protocol;

namespace Devilution.Client;

public partial class HudPresentation
{
    private void StoreSelectedItemInBelt()
    {
        if (!currentClientConnected || MoveItemRequested is null || HudBeltPlacement.Resolve(currentPlayer, selectedItemReference) is not { } move) return;
        MoveItemRequested(move.Source, move.Destination);
        ClearSelectedItem();
    }
}

/** A manual belt refill uses the existing authoritative carried-item move, never quick use. */
internal static class HudBeltPlacement
{
    internal readonly record struct Move(PlayerItemReference Source, PlayerItemReference Destination);
    internal static Move? Resolve(PlayerSnapshot? player, PlayerItemReference? selected)
    {
        if (player is not { Life: > 0 } || player.HeldItem is not null || selected is not { Location: PlayerItemLocation.Inventory }
            || selected.Slot >= player.Inventory.Count) return null;
        var state = player.Inventory[(int)selected.Slot].State;
        if (state is not { Deleted: false, InventoryWidth: 1, InventoryHeight: 1 } || state.StableItemId != selected.StableItemId
            || !AuthoritativeItemActionRules.IsTargetlessConsumable(state.ItemActionKind)) return null;
        for (uint slot = 0; slot < 8; slot++)
            if (!player.Belt.Any(item => item.Slot == slot)) return new(selected.Clone(), new() { Location = PlayerItemLocation.Belt, Slot = slot });
        return null;
    }
}
