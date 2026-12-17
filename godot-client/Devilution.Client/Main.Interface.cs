using Devilution.Client.Protocol;
using Godot;

namespace Devilution.Client;

/** The Classic/Debug interface switch, its 640x480 frame and the native key hooks. */
public partial class Main
{
    private ClientFrame? appliedFrame;
    // The HUD owns the effective choice: Classic falls back to Debug without the native UI pack.
    private bool ClassicInterface => hud?.ClassicInterface == true;

    /** Decided once the HUD has looked for the UI pack, before the session menus are installed. */
    private ClientInterface ResolveInterface(bool acceptance)
        => ClientInterfaceSelection.Resolve(options.Interface,
            System.Environment.GetEnvironmentVariable(ClientInterfaceSelection.EnvironmentVariable),
            acceptance, DisplayServer.GetName() == "headless", hud?.HasNativeHud == true);

    private void InstallInterface(HudPresentation presentation)
    {
        presentation.NativeGameMenuRequested += () => {
            if (sessionMenus is not null) OpenGameMenu();
            else OpenOptionsPanel();
        };
        presentation.NativeSpeedbookRequested += ToggleNativeSpeedbook;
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
        case ClientAction.Speedbook when ClassicInterface: ToggleNativeSpeedbook(); return true;
        default: return false;
        }
    }

    // Placeholder: the speedbook (spell_list.cpp DoSpeedBook) is batch C3.
    private void ToggleNativeSpeedbook() { }

    // Placeholder: PauseGame and its overlay (gmenu_draw_pause) are batch C2.
    private void ToggleNativePause() { }

    // Placeholder: CycleAutomapType (automap.cpp) is not ported yet.
    private void CycleNativeAutomapType() { }
}
