using Devilution.Client.PresentationAssets;
using Devilution.Client.Protocol;
using Devilution.Protocol.V1;
using Godot;

namespace Devilution.Client;

/** The Classic/Debug interface switch, its 640x480 frame and the native key hooks. */
public partial class Main
{
    private ClientFrame? appliedFrame;
    private bool appliedInteger;
    private ClassicFramePresenter? framePresenter;
    // The HUD owns the effective choice: Classic falls back to Debug without the native UI pack.
    private bool ClassicInterface => hud?.ClassicInterface == true;

    /** Decided once the HUD has looked for the UI pack, before the session menus are installed. */
    private ClientInterface ResolveInterface(bool acceptance, bool classicCapture = false)
        => ClientInterfaceSelection.Resolve(options.Interface,
            System.Environment.GetEnvironmentVariable(ClientInterfaceSelection.EnvironmentVariable),
            acceptance, DisplayServer.GetName() == "headless", hud?.HasNativeHud == true, classicCapture);

    private void InstallInterface(HudPresentation presentation)
    {
        presentation.NativeGameMenuRequested += () => {
            if (ToggleClassicGameMenuOff()) return;
            if (sessionMenus is not null) OpenGameMenu();
            else OpenOptionsPanel();
        };
        presentation.NativeSpeedbookRequested += () => {
            ToggleNativeSpeedbook(closePanels: false);
            // DoSpeedBook then gamemenu_off: the panel button stays live below the game menu.
            if (menuFlow.InGameMenu && !menuBusy) RunMenuOperation(CloseGameMenuAsync);
        };
        presentation.NativeReadiedSpellCleared += ClearReadiedSpell;
        presentation.NativeSpeedbookHotkeyName = SpeedbookHotkeyName;
    }

    /** The interface hotkey: a plain key or pad button bound to InterfaceToggle, outside text entry and key capture. */
    private bool HandleInterfaceToggleInput(InputEvent input)
    {
        if (!IsInterfaceToggleInput(input)) return false;
        SwitchInterface(NativeInterfaceSwitch.Other(options.Interface));
        return true;
    }

    /** The bound switch key or pad button, unless a text field or a key-capture screen owns the input. */
    private bool IsInterfaceToggleInput(InputEvent input)
        => (clientBindings.IsKeyboardAction(input, ClientAction.InterfaceToggle)
                || clientBindings.IsPadButtonAction(input, ClientAction.InterfaceToggle))
            && GetViewport().GuiGetFocusOwner() is not (LineEdit or TextEdit) && !BindingsOpen
            && classicSettings?.Shown is not (NativeSettingsShown.KeyInput or NativeSettingsShown.PadInput);

    private NativeInterfaceSwitchState InterfaceSwitchState()
    {
        var state = new NativeInterfaceSwitchState(options.Interface, interfaceForced, hud?.HasNativeHud == true,
            Busy: menuBusy || sessionTransition || ClassicMultiplayerConnecting || sessionMenus?.Confirming == true
                || nativePauseMode || BindingsOpen || NativeScreensBlockGameplay || NativeMenuScreenOpen
                || characterSetup?.Visible == true,
            SessionMenuOpen: sessionMenus?.Visible == true || menuFlow.InGameMenu,
            GameMenuOpen: menuFlow.InGameMenu,
            OptionsPanelOpen: OptionsOpen,
            ClassicSettingsOpen: classicSettings is not null);
        return hud?.InterfaceSwitchPanels(state) ?? state;
    }

    /**
     * The runtime Classic/Debug switch (the hotkey and the settings entry). Panels one interface owns close while it is
     * still shown, then the options swap the interface, frame, key profile, tooltips and overlays together, and the open
     * session menu is drawn again by the new interface on its current page. The choice is saved like the settings entry.
     */
    private bool SwitchInterface(ClientInterface target)
    {
        var plan = NativeInterfaceSwitch.Plan(InterfaceSwitchState(), target);
        if (!plan.Switches) return false;
        bool Has(NativeInterfaceSwitchSteps step) => (plan.Steps & step) != 0;
        heldMouseWalk = false;
        heldEntityAttack.Release();
        if (routeTravel.Active || interactionTravel.Active) CancelTravel("Travel cancelled by the interface switch.");
        hud?.CloseForInterfaceSwitch(plan.Steps);
        if (Has(NativeInterfaceSwitchSteps.CloseClassicGameMenu)) CloseClassicGameMenu();
        if (Has(NativeInterfaceSwitchSteps.CloseClassicSettings)) {
            classicSettings = null;
            classicSettingsList = null;
        }
        if (Has(NativeInterfaceSwitchSteps.CloseOptionsPanel)) optionsPanel?.Hide();
        if (target == ClientInterface.Classic) ResetClassicFrontEndForSwitch();
        interfaceChoice = target;
        SetClientOptions((options with { Interface = target }).Normalize());
        if (Has(NativeInterfaceSwitchSteps.RedrawSessionMenu)) RenderSessionMenu();
        return true;
    }

    /** The Classic front end resumes at the first Classic screen of the page the Debug panel was on. */
    private void ResetClassicFrontEndForSwitch()
    {
        if (menuFlow.InGameMenu) return;
        if (menuFlow.Page == SessionMenuPage.Main) classicMulti.Connected();
        else if (menuFlow.Mode == GameMode.Multiplayer && classicMulti.Step == NativeMultiplayerStep.None) classicMulti.Start();
        classicStep = menuFlow.Page switch {
            SessionMenuPage.CreateHero => ClassicHeroStep.Class,
            SessionMenuPage.SinglePlayerGame => ClassicHeroStep.Difficulty,
            _ => ClassicHeroStep.List,
        };
    }

    private void ApplyInterface(ClientOptions? before)
    {
        if (options.Interface == before?.Interface) return;
        // Each interface arms spells its own way; none stays armed across the switch.
        spellSourceArmed = false;
        cursorSpell = null;
        ForgetCast();
        heldSpell = NativeHeldSpell.None;
        hud?.SetInterface(options.Interface);
    }

    private void ApplyFrame(Window window)
    {
        if (framePresenter is null) {
            framePresenter = new ClassicFramePresenter { Name = "ClassicFramePresenter" };
            AddChild(framePresenter);
            // A Nearest Classic frame switches between whole and fractional stretch as the window crosses 2x.
            window.SizeChanged += () => ApplyFrame(window);
        }
        var frame = ClientFrame.Resolve(hud?.Interface ?? ClientInterface.Debug, options.Scaling, options.ScalingFilter);
        var integer = frame.IntegerAt(window.Size.X, window.Size.Y);
        if (frame == appliedFrame && integer == appliedInteger || appliedFrame is null && frame.Mode == ClientFrameMode.Disabled) {
            appliedFrame = frame;
            appliedInteger = integer;
            return;
        }
        appliedFrame = frame;
        appliedInteger = integer;
        window.ContentScaleSize = frame.Mode == ClientFrameMode.Disabled ? Vector2I.Zero : new Vector2I(frame.Width, frame.Height);
        window.ContentScaleMode = frame.Mode switch {
            ClientFrameMode.Viewport => Window.ContentScaleModeEnum.Viewport,
            ClientFrameMode.CanvasItems => Window.ContentScaleModeEnum.CanvasItems,
            _ => Window.ContentScaleModeEnum.Disabled,
        };
        window.ContentScaleStretch = integer ? Window.ContentScaleStretchEnum.Integer : Window.ContentScaleStretchEnum.Fractional;
        window.ContentScaleAspect = Window.ContentScaleAspectEnum.Keep;
        // Inside Classic's frame native art draws 1:1, so nearest; Debug's scaled canvas follows the filter.
        window.CanvasItemDefaultTextureFilter = frame.Presented || options.ScalingFilter == ClientScalingFilter.Nearest
            ? Viewport.DefaultCanvasItemTextureFilter.Nearest : Viewport.DefaultCanvasItemTextureFilter.Linear;
        framePresenter.Apply(frame);
    }

    /** The pause, automap type and speedbook keys. */
    private bool HandleNativeKeyHook(ClientAction action)
    {
        switch (action) {
        case ClientAction.Pause or ClientAction.PauseAlternate: ToggleNativePause(); return true;
        case ClientAction.AutomapType: hud?.CycleNativeAutomapType(); return true;
        // DisplaySpellsKeyPressed returns early while the player is in a store.
        case ClientAction.Speedbook when ClassicInterface:
            if (hud?.NativeTownStoreVisible != true) ToggleNativeSpeedbook();
            return true;
        default: return false;
        }
    }

    /**
     * P and Pause in Classic single player: the host's session pause freezes the world, as PauseMode stops the game
     * loop. A host that cannot pause is treated as native treats multiplayer: nothing pauses and the keys keep
     * working. The message is an addition, as for a host that cannot save.
     */
    private void ToggleNativePause()
    {
        if (!ClassicInterface || client is not { IsConnected: true } active || active.ServerGameMode == GameMode.Multiplayer
            || menuBusy || menuFlow.InGameMenu || sessionMenus?.Visible == true)
            return;
        var pause = !nativePauseMode;
        if (!active.CanPauseSession) {
            nativePauseMode = false;
            hud?.ShowDiabloMessage("This host cannot pause the game.");
            return;
        }
        if (pause) {
            heldMouseWalk = false;
            heldEntityAttack.Release();
            CancelTravel("Travel cancelled by pause.");
        }
        RunMenuOperation(async () => {
            await ApplyMenuOperationAsync(pause ? SessionMenuOperation.Pause : SessionMenuOperation.Resume);
            nativePauseMode = pause && client?.SessionPaused == true;
        });
    }

    /** The pause follows the host: a lost connection or a resume from elsewhere ends it. */
    private void ObserveNativePause()
    {
        if (!nativePauseMode) return;
        if (!ClassicInterface || client is not { IsConnected: true } active
            || !active.CanPauseSession || !active.SessionPaused && !active.SessionMenuRequestPending && !menuBusy)
            nativePauseMode = false;
    }

    /**
     * While paused (PauseMode 2) only the pause keys and the game menu reach the game; the rest is dropped.
     * The pad's toggleGameMenu (Start) opens gmenu, whose gmenu_set_items ends the pause, as Esc does.
     */
    private bool BlocksInputWhileNativePaused(InputEvent input)
    {
        if (!nativePauseMode || input is InputEventMouseMotion) return false;
        if (input is not (InputEventKey or InputEventMouseButton or InputEventJoypadButton)) return false;
        if (input is InputEventKey { Keycode: Key.Escape }) return false;
        if (clientBindings.IsPadButtonAction(input, ClientAction.GameMenu)) return false;
        return !clientBindings.IsKeyboardAction(input, ClientAction.Pause)
            && !clientBindings.IsKeyboardAction(input, ClientAction.PauseAlternate)
            && !clientBindings.IsKeyboardAction(input, ClientAction.GameMenu);
    }
}
