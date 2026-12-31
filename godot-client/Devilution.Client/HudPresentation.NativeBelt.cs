using Devilution.Client.PresentationAssets;
using Devilution.Client.Protocol;
using Devilution.Protocol.V1;

namespace Devilution.Client;

public partial class HudPresentation
{
    private void OnCombatBeltPressed(uint slot)
    {
        if (NativeHudInput.BeltPressUsesItem(HasNativeHud)) {
            SubmitCombatBeltConsumable(slot);
            return;
        }
        if (InspectingPlayer || !CanInteractWithBelt(slot) || currentPlayer is not { HeldItem: null } player) return;
        var item = player.Belt.FirstOrDefault(entry => entry.Slot == slot)?.State;
        var destination = new PlayerItemReference { Location = PlayerItemLocation.Belt, Slot = slot };
        if (NativeInventoryToolActive) {
            if (item is not null)
                ApplyNativeItemTarget(new PlayerItemReference { Location = destination.Location, Slot = slot, StableItemId = item.StableItemId });
            return;
        }
        if (NativeHudInput.BeltTransferSource(player, selectedItemReference, slot) is { } source) {
            MoveItemRequested?.Invoke(source, destination);
            ClearSelectedItem();
            return;
        }
        var previous = selectedItemReference;
        ClearSelectedItem();
        if (item is null) return;
        selectedBeltSlot = slot;
        selectedItemReference = ResolveSelectedItemReference(player);
        PlayInventorySelectionCue(previous);
        RefreshSelectedConsumableAvailability();
    }

    private bool CanInteractWithBelt(uint slot) => slot < combatBeltQuickUseButtons.Count
        && currentClientConnected && !sessionMenuTransition && Visible
        && currentPlayer is { Life: > 0, CombatMode: not (PlayerCombatMode.NewLevel or PlayerCombatMode.Quit) };

    private bool UseNativeBeltSlot(uint slot)
    {
        // UseInvItem returns at once while the cursor carries an item or another player is inspected.
        if (ClassicCursorActive || InspectingPlayer) return true;
        if (!CanInteractWithBelt(slot) || currentPlayer is not { HeldItem: null } player) return false;
        var entry = player.Belt.FirstOrDefault(item => item.Slot == slot);
        if (entry?.State is not { } item) return false;
        var reference = new PlayerItemReference { Location = PlayerItemLocation.Belt, Slot = slot, StableItemId = item.StableItemId };
        return HandleNativeItemUse(reference, entry.ItemSeed, item);
    }
}
