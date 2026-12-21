using Devilution.Client.PresentationAssets;
using Xunit;

namespace Devilution.Client.Protocol.Tests;

/** ui/menu/settingsmenu.cpp on the client's options: levels, value changes, bindings, layout and persistence. */
public sealed class NativeSettingsMenuTests
{
    private ClientOptions options = new();
    private ClientInterface nextStart = ClientInterface.Classic;

    private NativeSettingsMenu Menu(bool canPause = false, string interfaceKey = "`")
        => new(NativeSettingsCatalog.Build(["Default", "Speakers"], canPause, () => nextStart, choice => nextStart = choice, interfaceKey),
            () => options, value => options = value.Normalize());

    private static int Width(string text) => text.Length * 15;

    private static NativeSettingsMenu.Screen Open(NativeSettingsMenu menu, string category)
    {
        var screen = menu.Build(540, Width);
        menu.Select(screen.Items.Single(item => item.Text == category));
        return menu.Build(540, Width);
    }

    [Fact]
    public void CategoriesThenEntriesThenPreviousMenu()
    {
        var menu = Menu();
        var screen = menu.Build(540, Width);

        Assert.Equal("Settings", screen.Title);
        Assert.Equal(["Interface", "Language", "Start Up", "Audio", "Graphics", "Gameplay", "Keymapping", "Padmapping", "", "Previous Menu"],
            screen.Items.Select(item => item.Text));
        Assert.Equal(NativeSettingsMenu.PreviousMenu, screen.Items[^1].Value);
        Assert.True(screen.Items[^2].Flags.HasFlag(NativeUiFlags.ElementDisabled));
        Assert.Equal("Graphics Settings", menu.Description(screen.Items[4]));

        var graphics = Open(menu, "Graphics");
        Assert.Equal("Graphics", graphics.Title);
        Assert.Equal("Fullscreen: OFF", graphics.Items[0].Text);
        Assert.Equal([("Fullscreen: ", NativeUiFlags.ColorUiGold), ("OFF", NativeUiFlags.ColorUiSilver)], graphics.Items[0].Segments!);
        Assert.Equal("Display the game in windowed or fullscreen mode.", menu.Description(graphics.Items[0]));

        menu.Back();
        Assert.Equal(4, menu.Build(540, Width).SelectedItem); // the category comes back focused
        menu.Back();
        Assert.True(menu.BackToMain);
    }

    [Theory]
    [InlineData("Graphics", "Scaling", (int)NativeSettingsShown.ListOption)]
    [InlineData("Keymapping", null, (int)NativeSettingsShown.KeyInput)]
    [InlineData("Padmapping", null, (int)NativeSettingsShown.PadInput)]
    public void PreviousMenuGoesBackOneLevelAtEveryDepth(string category, string? entry, int deepest)
    {
        var menu = Menu();
        static NativeMenuListItem Previous(NativeSettingsMenu.Screen screen) => screen.Items.Single(item => item.Text == "Previous Menu");
        var entries = Open(menu, category);
        menu.Select(entry is null ? entries.Items[0] : entries.Items.First(item => item.Text.StartsWith(entry + ":", StringComparison.Ordinal)));
        Assert.Equal((NativeSettingsShown)deepest, menu.Shown);
        menu.Select(Previous(menu.Build(540, Width)));
        Assert.Equal(NativeSettingsShown.Settings, menu.Shown);
        menu.Select(Previous(menu.Build(540, Width)));
        Assert.Equal(NativeSettingsShown.Categories, menu.Shown);
        Assert.False(menu.BackToMain);
        menu.Select(Previous(menu.Build(540, Width)));
        Assert.True(menu.BackToMain);
    }

    [Fact]
    public void BooleansAndTwoEntryListsChangeInPlace()
    {
        var menu = Menu();
        var graphics = Open(menu, "Graphics");

        menu.Select(graphics.Items[0]);
        Assert.True(options.Fullscreen);
        Assert.Equal(NativeSettingsShown.Settings, menu.Shown);
        Assert.Equal("Fullscreen: ON", menu.Build(540, Width).Items[0].Text);

        menu.Back();
        var ui = Open(menu, "Interface");
        Assert.Equal("Interface: Classic", ui.Items[0].Text);
        Assert.DoesNotContain("next started", menu.Description(ui.Items[0]));
        Assert.EndsWith("` switches between them.", menu.Description(ui.Items[0]));
        var running = options.Interface;
        menu.Select(ui.Items[0]);
        // The entry hands the choice to the runtime switch, which changes the options itself.
        Assert.Equal(ClientInterface.Debug, nextStart);
        Assert.Equal(running, options.Interface);
        Assert.False(menu.RecreateUi);
        Assert.Equal("Interface: Debug", menu.Build(540, Width).Items[0].Text);
    }

    [Fact]
    public void TheInterfaceEntryNamesTheBoundSwitchKey()
    {
        var rebound = Menu(interfaceKey: "Home");
        Assert.EndsWith("Home switches between them.", rebound.Description(Open(rebound, "Interface").Items[0]));
        var unbound = Menu(interfaceKey: "");
        Assert.EndsWith("development panels.", unbound.Description(Open(unbound, "Interface").Items[0]));
    }

    [Theory]
    [InlineData(Godot.Key.KpEnter, "KpEnter")]
    [InlineData(Godot.Key.Quoteleft, "Quoteleft")]
    [InlineData(Godot.Key.Apostrophe, "Apostrophe")]
    [InlineData(Godot.Key.Bracketleft, "Bracketleft")]
    [InlineData(Godot.Key.Bracketright, "Bracketright")]
    [InlineData(Godot.Key.Semicolon, "Semicolon")]
    [InlineData(Godot.Key.Comma, "Comma")]
    [InlineData(Godot.Key.Period, "Period")]
    [InlineData(Godot.Key.Slash, "Slash")]
    [InlineData(Godot.Key.Backslash, "Backslash")]
    [InlineData(Godot.Key.Pageup, "Pageup")]
    [InlineData(Godot.Key.Pagedown, "Pagedown")]
    [InlineData(Godot.Key.Home, "Home")]
    [InlineData(Godot.Key.End, "End")]
    [InlineData(Godot.Key.Insert, "Insert")]
    [InlineData(Godot.Key.Delete, "Delete")]
    [InlineData(Godot.Key.Backspace, "Backspace")]
    [InlineData(Godot.Key.Tab, "Tab")]
    [InlineData(Godot.Key.Space, "Space")]
    [InlineData(Godot.Key.Enter, "Enter")]
    [InlineData(Godot.Key.Shift, "Shift")]
    [InlineData(Godot.Key.Alt, "Alt")]
    [InlineData(Godot.Key.Pause, "Pause")]
    [InlineData(Godot.Key.Up, "Up")]
    [InlineData(Godot.Key.Left, "Left")]
    [InlineData(Godot.Key.A, "A")]
    [InlineData(Godot.Key.Z, "Z")]
    [InlineData(Godot.Key.Key0, "0")]
    [InlineData(Godot.Key.Key9, "9")]
    [InlineData(Godot.Key.F1, "F1")]
    [InlineData(Godot.Key.F12, "F12")]
    public void CapturedKeyNamesAreValidBindings(Godot.Key key, string name)
    {
        Assert.Equal(name, GodotClientBindings.KeyName(key));
        Assert.True(ClientBindings.ValidKey(ClientInputDevice.Keyboard, GodotClientBindings.KeyName(key)));
    }

    [Theory]
    [InlineData(Godot.Key.Escape)]
    [InlineData(Godot.Key.Ctrl)]
    [InlineData(Godot.Key.Kp1)]
    public void ReservedOrUnsupportedKeysAreRefused(Godot.Key key)
        => Assert.False(ClientBindings.ValidKey(ClientInputDevice.Keyboard, GodotClientBindings.KeyName(key)));

    [Fact]
    public void TheScalingFilterIsAGraphicsListDefaultingToSharp()
    {
        var menu = Menu();
        var graphics = Open(menu, "Graphics");
        var filter = graphics.Items.Single(item => item.Text.StartsWith("Scaling Filter:", StringComparison.Ordinal));
        Assert.Equal("Scaling Filter: Sharp", filter.Text);
        menu.Select(filter);
        var list = menu.Build(540, Width);
        Assert.Equal(["Sharp", "Nearest", "Smooth", "", "Previous Menu"], list.Items.Select(item => item.Text));
        menu.Select(list.Items[2]);
        Assert.Equal(ClientScalingFilter.Smooth, options.ScalingFilter);
        Assert.Equal(NativeSettingsShown.Settings, menu.Shown);
    }

    [Fact]
    public void LongerListsOpenTheirOwnScreen()
    {
        var menu = Menu();
        var graphics = Open(menu, "Graphics");
        var scaling = graphics.Items.Single(item => item.Text.StartsWith("Scaling:", StringComparison.Ordinal));

        menu.Select(scaling);
        var list = menu.Build(540, Width);
        Assert.Equal(NativeSettingsShown.ListOption, menu.Shown);
        Assert.Equal("Scaling", list.Title);
        Assert.Equal(["Responsive", "Fit", "Integer", "", "Previous Menu"], list.Items.Select(item => item.Text));
        Assert.Equal((int)options.Scaling, list.SelectedItem);

        menu.Select(list.Items[2]);
        Assert.Equal(ClientScaling.Integer, options.Scaling);
        Assert.Equal(NativeSettingsShown.Settings, menu.Shown);
        Assert.Equal(graphics.Items.ToList().IndexOf(scaling), menu.Build(540, Width).SelectedItem);
    }

    [Fact]
    public void LongValuesTakeASecondDisabledLine()
    {
        Assert.False(NativeSettingsMenu.NeedsTwoLines("Zoom", "ON", 540, Width));
        Assert.True(NativeSettingsMenu.NeedsTwoLines("Show Item Graphics in Stores", "ON", 540, Width));

        var menu = Menu();
        var gameplay = Open(menu, "Gameplay");
        var index = gameplay.Items.ToList().FindIndex(item => item.Text == "Show Item Graphics in Stores:");
        Assert.True(gameplay.Items[index].Flags.HasFlag(NativeUiFlags.NeedsNextElement));
        Assert.Equal(("ON", NativeUiFlags.ColorUiSilver | NativeUiFlags.ElementDisabled),
            (gameplay.Items[index + 1].Text, gameplay.Items[index + 1].Flags));
        Assert.Equal(gameplay.Items[index].Value, gameplay.Items[index + 1].Value);
    }

    [Fact]
    public void GameplayListsTheRunBinding()
    {
        var gameplay = Open(Menu(), "Gameplay");
        var index = gameplay.Items.ToList().FindIndex(item => item.Text.StartsWith("Run:", StringComparison.Ordinal));
        Assert.True(index >= 0);
        Assert.Contains(gameplay.Items.Skip(index).Take(2), item => item.Text.Contains('T'));
    }

    [Fact]
    public void FocusPauseIsListedOnlyWhenTheHostCanPause()
    {
        Assert.DoesNotContain(Open(Menu(), "Gameplay").Items, item => item.Text.StartsWith("Pause Game", StringComparison.Ordinal));
        Assert.Contains(Open(Menu(canPause: true), "Gameplay").Items, item => item.Text.StartsWith("Pause Game", StringComparison.Ordinal));
    }

    [Fact]
    public void KeyScreenBindsTheFocusedValueAndUnbinds()
    {
        var menu = Menu();
        var keys = Open(menu, "Keymapping");
        var help = keys.Items.Single(item => item.Text.StartsWith(ClientBindings.Actions[(int)ClientAction.Help].Label + ":", StringComparison.Ordinal));

        menu.Select(help);
        var screen = menu.Build(540, Width);
        Assert.Equal(NativeSettingsShown.KeyInput, menu.Shown);
        Assert.Equal(["Bound key:", options.Bindings.Get(ClientInputDevice.Keyboard, ClientAction.Help).ToString(),
            "Press any key to change.", "", "Unbind key", "", "Previous Menu"], screen.Items.Select(item => item.Text));
        Assert.Equal(NativeSettingsMenu.IndexKeyOrPadInput, screen.SelectedItem);

        Assert.False(menu.TryBindKey("K", selectedItem: 4)); // only while the value is focused
        Assert.False(menu.TryBindKey("Escape", NativeSettingsMenu.IndexKeyOrPadInput)); // reserved: navigation goes back
        Assert.True(menu.TryBindKey("K", NativeSettingsMenu.IndexKeyOrPadInput));
        Assert.Equal(new ClientBinding("K"), options.Bindings.Get(ClientInputDevice.Keyboard, ClientAction.Help));

        menu.Select(screen.Items[4]);
        Assert.False(options.Bindings.Get(ClientInputDevice.Keyboard, ClientAction.Help).Bound);
        menu.Select(screen.Items[^1]);
        Assert.Equal(NativeSettingsShown.Settings, menu.Shown);
    }

    [Fact]
    public void PadScreenTakesACombinationWhileTheTimerRuns()
    {
        var menu = Menu();
        var pads = Open(menu, "Padmapping");
        menu.Select(pads.Items.Single(item => item.Text.StartsWith(ClientBindings.Actions[(int)ClientAction.Help].Label + ":",
            StringComparison.Ordinal)));
        var screen = menu.Build(540, Width, 1000);
        Assert.Equal(["Bound button combo:", options.Bindings.Get(ClientInputDevice.Gamepad, ClientAction.Help).ToString(), "", "",
            "Unbind button combo", "", "Previous Menu"], screen.Items.Select(item => item.Text));

        Assert.False(menu.PadEdge("A", down: true)); // the timer is not running
        menu.Select(screen.Items[NativeSettingsMenu.IndexKeyOrPadInput], 1000);
        Assert.True(menu.PadEntryActive);
        var entering = menu.Build(540, Width, 3500);
        Assert.Equal("Press gamepad buttons to change. 8", entering.Items[NativeSettingsMenu.IndexPadTimerText].Text);
        Assert.True(entering.Items[4].Flags.HasFlag(NativeUiFlags.ElementHidden));
        Assert.True(entering.Items[^1].Flags.HasFlag(NativeUiFlags.ElementHidden));

        menu.PadEdge("LeftShoulder", down: true);
        menu.PadEdge("Y", down: true);
        Assert.Equal(new ClientBinding("Y", "LeftShoulder"), options.Bindings.Get(ClientInputDevice.Gamepad, ClientAction.Help));
        menu.PadEdge("Y", down: false);
        Assert.False(menu.PadEntryActive);

        menu.Select(screen.Items[NativeSettingsMenu.IndexKeyOrPadInput], 20000);
        Assert.Equal("", menu.PadTimerText(30001)); // ten seconds without a combo stops the timer
        Assert.False(menu.PadEntryActive);
    }

    [Fact]
    public void LayoutFollowsUiSettingsMenu()
    {
        var menu = Menu();
        var categories = menu.Build(540, Width);
        var (elements, list, description) = NativeSettingsMenu.Elements(categories);

        Assert.Equal((50, 204, 540, 208), (list.Rect.X, list.Rect.Y, list.Rect.Width, list.Rect.Height)); // eight 26-pixel rows
        Assert.Equal(8, list.ViewportSize);
        Assert.Equal(NativeUiFlags.FontSize24 | NativeUiFlags.AlignCenter, list.Flags);
        var bar = elements.OfType<NativeMenuScrollbar>().Single();
        Assert.Equal((595, 204, 25, 208), (bar.Rect.X, bar.Rect.Y, bar.Rect.Width, bar.Rect.Height));
        Assert.Equal((24, 428, 590, 64), (description.Rect.X, description.Rect.Y, description.Rect.Width, description.Rect.Height));
        Assert.Equal(18, description.LineHeight);
        var title = elements.OfType<NativeMenuArtText>().First();
        Assert.Equal(("Settings", 0, 161, 640, 35, 8), (title.Text, title.Rect.X, title.Rect.Y, title.Rect.Width, title.Rect.Height, title.Spacing));
        Assert.Equal("ui_art/smlogo", elements.OfType<NativeMenuImage>().Single().Sheet); // black background, then the logo

        menu.Select(categories.Items[1]); // Language: one entry plus the gap and Previous Menu
        var (_, shortList, shortDescription) = NativeSettingsMenu.Elements(menu.Build(540, Width));
        Assert.Equal(3 * 26, shortList.Rect.Height);
        Assert.Equal(204 + 78 + 16, shortDescription.Rect.Y);
    }

    [Fact]
    public void ChangesMadeInTheMenuPersist()
    {
        var menu = Menu();
        var graphics = Open(menu, "Graphics");
        menu.Select(graphics.Items.Single(item => item.Text.StartsWith("Show FPS", StringComparison.Ordinal)));
        menu.Back();
        menu.Back();
        var keys = Open(menu, "Keymapping");
        menu.Select(keys.Items.Single(item => item.Text.StartsWith(ClientBindings.Actions[(int)ClientAction.Automap].Label + ":",
            StringComparison.Ordinal)));
        menu.TryBindKey("F9", NativeSettingsMenu.IndexKeyOrPadInput);

        var store = new ClientOptionsTests.MemorySettings();
        Assert.True(options.Save(store));
        var loaded = ClientOptions.Load(store);
        Assert.True(loaded.ShowFps);
        Assert.Equal(new ClientBinding("F9"), loaded.Bindings.Get(ClientInputDevice.Keyboard, ClientAction.Automap));
    }
}
