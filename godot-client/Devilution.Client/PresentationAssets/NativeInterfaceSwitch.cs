using Devilution.Client.Protocol;

namespace Devilution.Client.PresentationAssets;

/** Why a switch does nothing: the interface is forced for this run, Classic lacks its UI pack, or a step is running. */
internal enum NativeInterfaceSwitchBlock { None, Forced, Unavailable, Busy }

/** What a runtime switch closes or redraws; each step runs before the swap, while the old interface is still live. */
[Flags]
internal enum NativeInterfaceSwitchSteps
{
    None = 0,
    /** The local Classic cursor lets go of its item; the host never moved it, so it shows back in its slot. */
    DropClassicCursor = 1 << 0,
    CloseSpeedbook = 1 << 1,
    /** The open store closes on the host, which both interfaces' store pages follow. */
    CloseStore = 1 << 2,
    CloseStash = 1 << 3,
    CloseGoldPrompt = 1 << 4,
    CloseQuestLog = 1 << 5,
    CloseHelp = 1 << 6,
    /** Inventory, character, spellbook, automap and the Debug side panel. */
    ClosePanels = 1 << 7,
    CloseClassicGameMenu = 1 << 8,
    CloseOptionsPanel = 1 << 9,
    CloseClassicSettings = 1 << 10,
    /** The open session menu (front end or game menu) is drawn again by the new interface on its current page. */
    RedrawSessionMenu = 1 << 11,
}

/** The state the switch reads. Busy covers a menu operation, a session transition, a connection, a confirmation and pause. */
internal readonly record struct NativeInterfaceSwitchState(
    ClientInterface Current, bool Forced, bool NativeUiAvailable, bool Busy,
    bool SessionMenuOpen = false, bool GameMenuOpen = false, bool OptionsPanelOpen = false, bool ClassicSettingsOpen = false,
    bool ClassicCursorHeld = false, bool SpeedbookOpen = false, bool StoreOpen = false, bool StashOpen = false,
    bool GoldPromptOpen = false, bool QuestLogOpen = false, bool HelpOpen = false, bool PanelsOpen = false);

/** The decided switch: Persist saves the new choice as the settings entry does. */
internal readonly record struct NativeInterfaceSwitchPlan(
    NativeInterfaceSwitchBlock Block, ClientInterface Target, NativeInterfaceSwitchSteps Steps, bool Persist)
{
    internal bool Switches => Block == NativeInterfaceSwitchBlock.None && Persist;
}

/**
 * The Classic/Debug runtime switch shared by the hotkey and the settings menu's Interface entry. Every panel that one
 * interface owns closes first, so no input routes to a hidden canvas afterwards; the open session menu is redrawn by
 * the new interface. A forced interface (an override, acceptance, headless) never switches or persists.
 */
internal static class NativeInterfaceSwitch
{
    /** A Classic menu screen leaves the switch key to Main unless a text field is taking keys. */
    internal static bool PassesThroughMenu(bool textInputActive, bool switchInput) => switchInput && !textInputActive;

    internal static ClientInterface Other(ClientInterface current)
        => current == ClientInterface.Classic ? ClientInterface.Debug : ClientInterface.Classic;

    internal static NativeInterfaceSwitchPlan Toggle(NativeInterfaceSwitchState state) => Plan(state, Other(state.Current));

    internal static NativeInterfaceSwitchPlan Plan(NativeInterfaceSwitchState state, ClientInterface target)
    {
        if (state.Forced) return new(NativeInterfaceSwitchBlock.Forced, state.Current, NativeInterfaceSwitchSteps.None, false);
        if (target == ClientInterface.Classic && !state.NativeUiAvailable)
            return new(NativeInterfaceSwitchBlock.Unavailable, state.Current, NativeInterfaceSwitchSteps.None, false);
        if (target == state.Current) return new(NativeInterfaceSwitchBlock.None, target, NativeInterfaceSwitchSteps.None, false);
        if (state.Busy) return new(NativeInterfaceSwitchBlock.Busy, state.Current, NativeInterfaceSwitchSteps.None, false);
        var steps = NativeInterfaceSwitchSteps.None;
        void Add(bool when, NativeInterfaceSwitchSteps step)
        {
            if (when) steps |= step;
        }
        var leavingClassic = state.Current == ClientInterface.Classic;
        Add(leavingClassic && state.ClassicCursorHeld, NativeInterfaceSwitchSteps.DropClassicCursor);
        Add(state.SpeedbookOpen, NativeInterfaceSwitchSteps.CloseSpeedbook);
        Add(state.StoreOpen, NativeInterfaceSwitchSteps.CloseStore);
        Add(state.StashOpen, NativeInterfaceSwitchSteps.CloseStash);
        Add(state.GoldPromptOpen, NativeInterfaceSwitchSteps.CloseGoldPrompt);
        Add(state.QuestLogOpen, NativeInterfaceSwitchSteps.CloseQuestLog);
        Add(state.HelpOpen, NativeInterfaceSwitchSteps.CloseHelp);
        Add(state.PanelsOpen, NativeInterfaceSwitchSteps.ClosePanels);
        Add(leavingClassic && state.GameMenuOpen, NativeInterfaceSwitchSteps.CloseClassicGameMenu);
        Add(state.OptionsPanelOpen, NativeInterfaceSwitchSteps.CloseOptionsPanel);
        Add(leavingClassic && state.ClassicSettingsOpen, NativeInterfaceSwitchSteps.CloseClassicSettings);
        Add(state.SessionMenuOpen || state.GameMenuOpen, NativeInterfaceSwitchSteps.RedrawSessionMenu);
        return new(NativeInterfaceSwitchBlock.None, target, steps, true);
    }
}
