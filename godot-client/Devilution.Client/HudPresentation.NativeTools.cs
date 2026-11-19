using Devilution.Client.PresentationAssets;
using Devilution.Client.Protocol;
using Devilution.Protocol.V1;

namespace Devilution.Client;

public partial class HudPresentation
{
    private bool nativeOilAiming;
    internal event Action? NativeItemTargetFinished;
    internal bool NativeOilAiming => nativeOilAiming && selectedItemReference is not null;
    private bool NativeInventoryToolActive => NativeOilAiming
        || nativePointerMode is NativePointerMode.Identify or NativePointerMode.Repair or NativePointerMode.Recharge;
    internal NativePointerMode NativeItemTool(NativePointerMode armed)
        => NativeOilAiming ? NativePointerMode.Oil : armed;

    private bool BeginNativeOil(PlayerItemReference item, ItemActionKind action)
    {
        if (!AuthoritativeItemActionRules.IsTargetedConsumable(action)) return false;
        ClearSelectedItem();
        if (item.Location == PlayerItemLocation.Belt) selectedBeltSlot = item.Slot;
        else selectedInventoryIndex = (int)item.Slot;
        selectedItemReference = item;
        nativeOilAiming = true;
        nativeHideHeldCursor = true;
        NativeItemTargetFinished?.Invoke();
        hudChanges.Invalidate();
        return true;
    }

    private bool ApplyNativeItemTarget(PlayerItemReference item)
    {
        if (!HasNativeHud || !currentClientConnected || currentPlayer is not { Life: > 0, HeldItem: null }) return false;
        if (NativeOilAiming && selectedItemReference is { } oil) {
            if (oil.Location == item.Location && oil.Slot == item.Slot) return true;
            ApplyOilRequested?.Invoke(oil, item);
            ClearSelectedItem();
            return true;
        }
        Action<PlayerItemReference>? action = nativePointerMode switch {
            NativePointerMode.Identify => IdentifyItemRequested,
            NativePointerMode.Repair => RepairItemRequested,
            NativePointerMode.Recharge => RechargeItemRequested,
            _ => null,
        };
        if (action is null) return false;
        action(item);
        NativeItemTargetFinished?.Invoke();
        return true;
    }
}
