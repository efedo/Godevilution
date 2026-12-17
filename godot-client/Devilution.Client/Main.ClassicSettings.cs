using Devilution.Client.PresentationAssets;
using Godot;

namespace Devilution.Client;

/**
 * The Classic settings menu (ui/menu/settingsmenu.cpp), reached from the main menu's Settings row. Every change goes
 * through SetClientOptions, as the Debug options panel's do; leaving the menu saves the options (SaveOptions).
 */
public partial class Main
{
    private const int ClassicSettingsListWidth = 540;
    private NativeSettingsMenu? classicSettings;
    private NativeMenuList? classicSettingsList;
    private readonly GodotClientBindings classicPadCapture = new();

    private void OpenClassicSettings()
    {
        classicSettings = new NativeSettingsMenu(
            NativeSettingsCatalog.Build(AudioServer.GetOutputDeviceList(), CurrentNativeOptionAvailability().CanPauseOnFocusLoss,
                () => interfaceChoice, ChooseInterfaceFromSettings,
                options.Bindings.Get(Devilution.Client.Protocol.ClientInputDevice.Keyboard, Devilution.Client.Protocol.ClientAction.InterfaceToggle).ToString()),
            () => options, SetClientOptions);
        RenderSessionMenu();
    }

    private void OpenClassicSettingsScreen(NativeMenuCanvas canvas)
    {
        var menu = classicSettings!;
        var metrics24 = canvas.Painter.Metrics(24);
        var metrics12 = canvas.Painter.Metrics(12);
        var screen = menu.Build(ClassicSettingsListWidth, text => NativeUiTextLayout.LineWidth(text, metrics24),
            (uint)Time.GetTicksMsec());
        var (elements, list, description) = NativeSettingsMenu.Elements(screen);
        classicSettingsList = list;
        NativeMenuNavigation? navigation = null;
        navigation = OpenClassic(canvas, elements, NativeUiCatalogFormat.MenuPalette,
            index => description.Text = NativeUiTextLayout.WordWrap(menu.Description(list.Items[index]), description.Rect.Width, metrics12),
            index => {
                menu.Select(list.Items[index], (uint)Time.GetTicksMsec());
                AfterClassicSettingsChange();
            }, () => {
                menu.Back();
                AfterClassicSettingsChange();
            }, itemsWraps: true, selectedItem: screen.SelectedItem);
        canvas.EventHandler = input => HandleClassicSettingsInput(menu, navigation!, input);
    }

    /** The key and pad screens' event handlers, ahead of the menu navigation. */
    private bool HandleClassicSettingsInput(NativeSettingsMenu menu, NativeMenuNavigation navigation, InputEvent input)
    {
        if (menu.Shown == NativeSettingsShown.KeyInput && input is InputEventKey { Pressed: true, Echo: false } key) {
            if (!menu.TryBindKey(GodotClientBindings.KeyName(key.Keycode), navigation.SelectedItem)) return false;
            Callable.From(() => RenderSessionMenu()).CallDeferred();
            return true;
        }
        if (menu.Shown != NativeSettingsShown.PadInput || !menu.PadEntryActive) return false;
        if (input is InputEventKey { Keycode: Godot.Key.Escape, Pressed: false }) {
            menu.StopPadEntry();
        } else if (classicPadCapture.PadEdge(input) is { } edge) {
            menu.PadEdge(edge.Name, edge.Down);
        } else if (input is not (InputEventJoypadButton or InputEventJoypadMotion or InputEventKey)) {
            return false;
        }
        Callable.From(() => RenderSessionMenu()).CallDeferred();
        return true;
    }

    private void AfterClassicSettingsChange()
    {
        if (classicSettings is { BackToMain: true }) {
            classicSettings = null;
            classicSettingsList = null;
            if (persistentOptions) FlushOptions();
        }
        // Rebuilt after the navigation callback returns, so the canvas never replaces the layer it is driving.
        Callable.From(() => RenderSessionMenu()).CallDeferred();
    }

    /** UpdatePadEntryTimerText each frame while a combo is entered; the screen is rebuilt when the timer ends. */
    private void UpdateClassicSettingsTimer()
    {
        if (classicSettings is not { Shown: NativeSettingsShown.PadInput } menu || classicSettingsList is not { } list
            || sessionMenus?.NativeVisible != true) return;
        var active = menu.PadEntryActive;
        var text = menu.PadTimerText((uint)Time.GetTicksMsec());
        if (list.Items.Count > NativeSettingsMenu.IndexPadTimerText) list.Items[NativeSettingsMenu.IndexPadTimerText].Text = text;
        if (active && !menu.PadEntryActive) RenderSessionMenu();
    }
}
