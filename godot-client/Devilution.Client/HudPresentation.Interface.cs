using Devilution.Client.PresentationAssets;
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
            // Tooltips assigned while the HUD was built are kept aside; later ones go through Tip.
            StripTooltips(this);
        } else {
            RestoreTooltips(this);
            nativeMap.ResetType();
            sessionWarning.Visible = sessionWarning.Text.Length != 0;
        }
        InvalidateTooltipGates();
        layoutDirty = true;
    }

    /** Controls retipped through Tip while the other interface was shown get their tooltips (or none) again. */
    private void InvalidateTooltipGates()
    {
        hudChanges.Invalidate();
        inventoryChanges.Invalidate();
        beltChanges.Invalidate();
        equipmentChanges.Invalidate();
        storeChanges.Invalidate();
        stashChanges.Invalidate();
        spellChanges.Invalidate();
        quickBeltChanges.Invalidate();
        nativeGridChanges.Invalidate();
        nativeEquipmentChanges.Invalidate();
        spellFrameKey = null;
        nativeStoreListKey = null;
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

    private const string DebugTooltipMeta = "godevilution_debug_tooltip";

    /** Classic hides the Debug tooltips; each is kept on its control so a switch back to Debug restores it. */
    private static void StripTooltips(Node node)
    {
        if (node is Control { TooltipText.Length: > 0 } control) {
            control.SetMeta(DebugTooltipMeta, control.TooltipText);
            control.TooltipText = "";
        }
        var count = node.GetChildCount();
        for (var index = 0; index < count; index++) StripTooltips(node.GetChild(index));
    }

    /** A control that set a new tooltip while Classic was shown keeps that one. */
    private static void RestoreTooltips(Node node)
    {
        if (node is Control control && control.HasMeta(DebugTooltipMeta)) {
            if (control.TooltipText.Length == 0) control.TooltipText = control.GetMeta(DebugTooltipMeta).AsString();
            control.RemoveMeta(DebugTooltipMeta);
        }
        var count = node.GetChildCount();
        for (var index = 0; index < count; index++) RestoreTooltips(node.GetChild(index));
    }

    /** The HUD's part of NativeInterfaceSwitchState, read while the old interface is still shown. */
    internal NativeInterfaceSwitchState InterfaceSwitchPanels(NativeInterfaceSwitchState state) => !HasNativeHud ? state : state with {
        ClassicCursorHeld = ClassicCursorActive,
        SpeedbookOpen = NativeSpeedbookOpen,
        StoreOpen = classicStore.IsOpen || nativeTownStore?.Visible == true || currentPlayer?.ActiveStoreId > 0,
        StashOpen = currentPlayer?.StashOpen == true || classicStashBoard?.Visible == true,
        GoldPromptOpen = nativeGoldSplit?.Visible == true || classicGoldInput is not null,
        QuestLogOpen = nativeQuestLog?.Visible == true,
        HelpOpen = ClassicHelpOpen,
        PanelsOpen = nativeRightPanel?.Visible == true || nativeLeftPanel?.Visible == true || sidePanel?.Visible == true
            || nativeDialogue?.Visible == true || NativeOwnedItemTargeting,
    };

    /** Runs the switch's HUD steps before SetInterface, so the Classic-only closers still see Classic. */
    internal void CloseForInterfaceSwitch(NativeInterfaceSwitchSteps steps)
    {
        if (!HasNativeHud) return;
        bool Has(NativeInterfaceSwitchSteps step) => (steps & step) != 0;
        if (Has(NativeInterfaceSwitchSteps.DropClassicCursor)) {
            // The host never moved the lifted item: clearing the local cursor shows it back in its slot.
            classicCursor.Clear();
            RefreshClassicCursor();
        }
        if (Has(NativeInterfaceSwitchSteps.CloseSpeedbook)) CloseNativeSpeedbook();
        if (Has(NativeInterfaceSwitchSteps.CloseGoldPrompt)) CloseNativeGoldSplit();
        if (Has(NativeInterfaceSwitchSteps.CloseHelp)) CloseClassicHelp();
        if (Has(NativeInterfaceSwitchSteps.CloseStash)) {
            CloseClassicStash();
            if (currentClientConnected && currentPlayer?.StashOpen == true && !classicStashClosing) CloseStashRequested?.Invoke();
            if (classicStashBoard is not null) classicStashBoard.Visible = false;
            classicWithdrawOpen = false;
        }
        if (Has(NativeInterfaceSwitchSteps.CloseStore)) {
            classicStore.Close();
            classicStorePending = NativeTalk.None;
            if (currentClientConnected && currentPlayer?.ActiveStoreId > 0) CloseStoreRequested?.Invoke();
            ResetNativeTownStore();
        }
        if (Has(NativeInterfaceSwitchSteps.CloseQuestLog)) nativeQuestLog?.Hide();
        if (Has(NativeInterfaceSwitchSteps.ClosePanels)) {
            if (NativeOwnedItemTargeting) ClearSelectedItem();
            nativeDialogue?.Hide();
            if (nativeRightPanel?.Visible == true) {
                nativeRightPanel.Hide();
                nativeInventoryDrag = null;
            }
            if (sidePanel?.Visible == true) HideNativeSidePanel();
        }
        if (Has(NativeInterfaceSwitchSteps.CloseQuestLog) || Has(NativeInterfaceSwitchSteps.ClosePanels)) {
            nativeCharacterSheet?.Hide();
            nativeLeftPanel?.Hide();
        }
        layoutDirty = true;
        hudChanges.Invalidate();
    }
}
