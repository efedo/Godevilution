using Devilution.Client.Protocol;
using Devilution.Protocol.V1;
using Godot;

namespace Devilution.Client;

/** The Classic/Debug interface switch, its 640x480 frame and the native key hooks. */
public partial class Main
{
    private ClientFrame? appliedFrame;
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

    private void ApplyInterface(ClientOptions? before)
    {
        if (options.Interface == before?.Interface) return;
        hud?.SetInterface(options.Interface);
    }

    private void ApplyFrame(Window window)
    {
        var frame = ClientFrame.Resolve(hud?.Interface ?? ClientInterface.Debug, options.Scaling);
        if (frame == appliedFrame || appliedFrame is null && frame.Mode == ClientFrameMode.Disabled) {
            appliedFrame = frame;
            return;
        }
        appliedFrame = frame;
        window.ContentScaleSize = frame.Mode == ClientFrameMode.Disabled ? Vector2I.Zero : new Vector2I(frame.Width, frame.Height);
        window.ContentScaleMode = frame.Mode switch {
            ClientFrameMode.Viewport => Window.ContentScaleModeEnum.Viewport,
            ClientFrameMode.CanvasItems => Window.ContentScaleModeEnum.CanvasItems,
            _ => Window.ContentScaleModeEnum.Disabled,
        };
        window.ContentScaleStretch = frame.Integer ? Window.ContentScaleStretchEnum.Integer : Window.ContentScaleStretchEnum.Fractional;
        window.ContentScaleAspect = Window.ContentScaleAspectEnum.Keep;
    }

    /** Native keymapper actions whose features arrive in later batches; the keys are reserved now. */
    private bool HandleNativeKeyHook(ClientAction action)
    {
        switch (action) {
        case ClientAction.Pause or ClientAction.PauseAlternate: ToggleNativePause(); return true;
        case ClientAction.AutomapType: CycleNativeAutomapType(); return true;
        // DisplaySpellsKeyPressed returns early while the player is in a store.
        case ClientAction.Speedbook when ClassicInterface:
            if (hud?.NativeTownStoreVisible != true) ToggleNativeSpeedbook();
            return true;
        default: return false;
        }
    }

    /**
     * P and Pause in Classic single player: the host's session pause freezes the world, as PauseMode stops the game
     * loop. A host without pause support still shows the overlay; the world then keeps running.
     */
    private void ToggleNativePause()
    {
        if (!ClassicInterface || client is not { IsConnected: true } active || active.ServerGameMode == GameMode.Multiplayer
            || menuBusy || menuFlow.InGameMenu || sessionMenus?.Visible == true)
            return;
        var pause = !nativePauseMode;
        if (!active.CanPauseSession) {
            nativePauseMode = pause;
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
            || active.CanPauseSession && !active.SessionPaused && !active.SessionMenuRequestPending && !menuBusy)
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

    // Placeholder: CycleAutomapType (automap.cpp) is not ported yet.
    private void CycleNativeAutomapType() { }
}
