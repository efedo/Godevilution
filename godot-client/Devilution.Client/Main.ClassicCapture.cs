namespace Devilution.Client;

/** Read-only observations for the windowed Classic capture (Acceptance/SessionAcceptance.ClassicCapture.cs). */
public partial class Main
{
    internal bool ObservedClassicInterface => ClassicInterface;
    internal bool ObservedInterfaceForced => interfaceForced;
    /** The keyboard key bound to the interface switch, or Key.None when it has none. */
    internal Godot.Key ObservedInterfaceToggleKey
        => GodotClientBindings.KeyFor(options.Bindings.Get(Protocol.ClientInputDevice.Keyboard, Protocol.ClientAction.InterfaceToggle));
    internal bool ObservedInGameMenu => menuFlow.InGameMenu;
    internal bool ObservedClassicGameMenuActive => classicGameMenuModel?.IsActive == true;
    internal int ObservedClassicGameMenuItemCount => classicGameMenuModel?.Items.Count ?? 0;
    internal string? ObservedClassicGameMenuCurrentText
        => classicGameMenuModel is { IsActive: true, Current: >= 0 } menu && menu.Current < menu.Items.Count
            ? menu.Items[menu.Current].Text : null;
    internal bool ObservedClassicSettingsOpen => classicSettings is not null;
    /** The session menu page, the single-player hero step and the multiplayer step, as "Page/Step/Step". */
    internal string ObservedClassicMenuStep => $"{menuFlow.Page}/{classicStep}/{classicMulti.Step}";
    internal bool ObservedSupportsNativeCampaign => menuHostRecipe is { SupportsNativeCampaign: true };
    internal bool ObservedSupportsMultiplayer => menuHostRecipe is { SupportsMultiplayer: true };
    internal bool ObservedRunAllowed => client?.RunAllowed == true;
    internal int ObservedDebugZoom => options.DebugZoom;
    internal Protocol.ClientScalingFilter ObservedScalingFilter => options.ScalingFilter;
    /** The keyboard key bound to an action in the running interface, or Key.None. */
    internal Godot.Key ObservedKey(Protocol.ClientAction action)
        => GodotClientBindings.KeyFor(options.Bindings.Get(Protocol.ClientInputDevice.Keyboard, action));
    /** The presented Classic window (ClassicFramePresenter), or null when Godot's own stretch shows it. */
    internal Godot.Image? ObservedPresentedWindow() => framePresenter?.CaptureWindow();
}
