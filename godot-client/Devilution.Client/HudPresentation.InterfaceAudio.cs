using Devilution.Client.PresentationAssets;
using Devilution.Protocol.V1;
using Godot;

namespace Devilution.Client;

public partial class HudPresentation
{
    internal event Action<NativeInterfaceCue>? InterfaceCue;

    internal bool OwnsInventoryOrPanelButton(BaseButton button)
        => button.GetParent() == nativePanel || button.GetParent() == inventoryGrid || button.GetParent() == stashGrid
            || button.GetParent() == combatBeltQuickUseRow || button.Name.ToString().StartsWith("NativeEquipment", StringComparison.Ordinal);

    private void PlayInventorySelectionCue(PlayerItemReference? previous)
    {
        if (selectedItemReference is { } current && !current.Equals(previous))
            InterfaceCue?.Invoke(NativeInterfaceCue.PickUp);
    }
}
