using Devilution.Client.Protocol;
using Godot;

namespace Devilution.Client;

/** Classic shows only the native panel; the Debug side panel, warnings and tooltips stay as they were. */
public partial class HudPresentation
{
    internal ClientInterface Interface { get; private set; } = ClientInterface.Debug;
    internal bool ClassicInterface => Interface == ClientInterface.Classic;
    /** The native Menu button opens the in-game menu (gmenu) instead of the Debug tabs. */
    internal event Action? NativeGameMenuRequested;
    /** The readied-spell button opens the speedbook in Classic (spell_list.cpp DoSpeedBook). */
    internal event Action? NativeSpeedbookRequested;

    /** Classic needs the native HUD; without it the caller has already fallen back to Debug. */
    internal void SetInterface(ClientInterface value)
    {
        Interface = value == ClientInterface.Classic && HasNativeHud ? ClientInterface.Classic : ClientInterface.Debug;
        // A store or stash page without a native replacement may still open, but never the Debug tab strip.
        sections.TabsVisible = !ClassicInterface;
        if (ClassicInterface) {
            if (sidePanel?.Visible == true && nativeService.Page is null) HideNativeSidePanel();
            sessionWarning.Visible = false;
            victory.Visible = false;
            // Tooltips assigned while the HUD was built are cleared once; later ones go through Tip.
            StripTooltips(this);
        } else {
            sessionWarning.Visible = sessionWarning.Text.Length != 0;
        }
        layoutDirty = true;
    }

    private bool OpenClassicPanelButton(int index)
    {
        if (!ClassicInterface) return false;
        switch (index) {
        case 3: NativeGameMenuRequested?.Invoke(); return true;
        default: return false;
        }
    }

    private bool OpenClassicSpeedbook()
    {
        if (!ClassicInterface) return false;
        // CheckPanelInfo: Shift+click clears the readied spell instead of opening the speedbook.
        if (Input.IsKeyPressed(Key.Shift)) NativeReadiedSpellCleared?.Invoke();
        else NativeSpeedbookRequested?.Invoke();
        return true;
    }

    /** Every tooltip the HUD assigns after it is built passes through here. */
    private string Tip(string text) => ClientInterfaceSelection.Tooltip(Interface, text);

    private static void StripTooltips(Node node)
    {
        if (node is Control { TooltipText.Length: > 0 } control) control.TooltipText = "";
        var count = node.GetChildCount();
        for (var index = 0; index < count; index++) StripTooltips(node.GetChild(index));
    }
}
