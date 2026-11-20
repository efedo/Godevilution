using Devilution.Client.PresentationAssets;
using Devilution.Client.Protocol;
using Devilution.Protocol.V1;

namespace Devilution.Client;

public partial class HudPresentation
{
    private bool nativeOilAiming;
    private NativeIdentifyScroll? nativeIdentifyScroll;
    internal event Action<PlayerItemReference, PlayerItemReference>? IdentifyWithScrollRequested;
    internal event Action? NativeItemTargetFinished;
    internal bool NativeOilAiming => nativeOilAiming && selectedItemReference is not null;
    internal bool NativeIdentifyAiming => nativeIdentifyScroll is not null;
    internal bool NativeOwnedItemTargeting => NativeOilAiming || NativeIdentifyAiming;
    private bool NativeInventoryToolActive => NativeOwnedItemTargeting
        || nativePointerMode is NativePointerMode.Identify or NativePointerMode.Repair or NativePointerMode.Recharge;
    internal NativePointerMode NativeItemTool(NativePointerMode armed)
        => NativeOilAiming ? NativePointerMode.Oil : nativeIdentifyScroll is not null ? NativePointerMode.Identify : armed;

    private bool BeginNativeIdentify(PlayerItemReference item, uint seed, ItemStateSnapshot state)
    {
        var scroll = NativeIdentifyScroll.Arm(item, seed, state);
        if (scroll is null || !scroll.IsCurrent(currentPlayer)) return false;
        ClearSelectedItem();
        nativeIdentifyScroll = scroll;
        ShowNativeRightSheet(nativeInventorySheet!);
        NativeItemTargetFinished?.Invoke();
        return true;
    }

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
        if (nativeIdentifyScroll is { } scroll) {
            if (AuthoritativeItemActionRules.AreSameReference(scroll.Reference, item)) return true;
            if (scroll.IsCurrent(currentPlayer))
                IdentifyWithScrollRequested?.Invoke(item, scroll.Reference);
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
