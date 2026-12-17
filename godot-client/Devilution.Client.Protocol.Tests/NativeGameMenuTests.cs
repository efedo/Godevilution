using Devilution.Client.PresentationAssets;
using Xunit;

namespace Devilution.Client.Protocol.Tests;

/** gmenu rules and geometry from legacy-native/ui/menu_framework.cpp. */
public sealed class NativeGameMenuTests
{
    private sealed class Log
    {
        public List<string> Events { get; } = [];
        public int Moves => Events.Count(e => e == "Focus");
        public Action<bool> Item(string name) => activated => Events.Add($"{name}:{activated}");
    }

    // Every item text is 100 pixels wide.
    private static NativeGameMenu Menu(Log log, int screenWidth = 640)
        => new(_ => 100, screenWidth, 352, cue => log.Events.Add(cue.ToString()));

    private static NativeGameMenuItem Slider(Log log, string name, int steps, int step)
    {
        var item = new NativeGameMenuItem(name, log.Item(name), NativeGameMenuItem.EnabledFlag | NativeGameMenuItem.SliderFlag);
        NativeGameMenu.SliderSetSteps(item, steps);
        item.SliderStep = step;
        return item;
    }

    [Fact]
    public void ItemFlagsPackStepAndStepCount()
    {
        var item = new NativeGameMenuItem("Music", _ => { }, NativeGameMenuItem.EnabledFlag | NativeGameMenuItem.SliderFlag);
        NativeGameMenu.SliderSetSteps(item, 16);
        item.SliderStep = 5;
        Assert.Equal(0xC0010005u, item.Flags);
        Assert.Equal((5, 16, true, true), (item.SliderStep, item.SliderSteps, item.Enabled, item.IsSlider));
        // setSliderSteps ORs into the field; gmenu_slider_steps clears it first.
        item.SliderSteps = 1;
        Assert.Equal(17, item.SliderSteps);
        NativeGameMenu.SliderSetSteps(item, 1);
        Assert.Equal(1, item.SliderSteps);
        item.Enabled = false;
        Assert.Equal(0x40001005u, item.Flags);
    }

    [Fact]
    public void SetItemsSelectsTheFirstEnabledItemWithoutSound()
    {
        var log = new Log();
        var menu = Menu(log);
        menu.SetItems([new("Save Game", log.Item("save"), 0), new("Options", log.Item("options")), new("New Game", log.Item("new"))]);
        Assert.Equal(1, menu.Current);
        Assert.Equal(1, log.Moves);

        var quiet = new Log();
        var single = new NativeGameMenu(_ => 100, cue: cue => quiet.Events.Add(cue.ToString()));
        single.SetItems([new("Only", _ => { })]);
        Assert.Equal(0, single.Current);
        Assert.Equal(0, quiet.Moves);
    }

    [Fact]
    public void UpDownWrapsAndSkipsDisabledItems()
    {
        var log = new Log();
        var menu = Menu(log);
        menu.SetItems([new("A", log.Item("a")), new("B", log.Item("b"), 0), new("C", log.Item("c"))]);
        Assert.Equal(0, menu.Current);
        log.Events.Clear();
        menu.UpDown(true);
        Assert.Equal(2, menu.Current);
        menu.UpDown(true);
        Assert.Equal(0, menu.Current);
        menu.UpDown(false);
        Assert.Equal(2, menu.Current);
        Assert.Equal(3, log.Moves);

        // With every other item disabled the search ends on the same item and stays silent.
        var lone = new Log();
        var only = Menu(lone);
        only.SetItems([new("A", lone.Item("a"), 0), new("B", lone.Item("b")), new("C", lone.Item("c"), 0)]);
        lone.Events.Clear();
        only.UpDown(true);
        Assert.Equal(1, only.Current);
        Assert.Equal(0, lone.Moves);
    }

    [Fact]
    public void KeysActivateCloseAndAdjustSliders()
    {
        var log = new Log();
        var menu = Menu(log);
        var volume = Slider(log, "volume", 16, 16);
        menu.SetItems([volume, new("Previous Menu", log.Item("back"))]);
        log.Events.Clear();
        Assert.True(menu.PressKey(NativeGameMenuKey.Right));
        Assert.Empty(log.Events);
        menu.PressKey(NativeGameMenuKey.Left);
        Assert.Equal(15, volume.SliderStep);
        Assert.Equal(new[] { "volume:False" }, log.Events);
        Assert.False(menu.PressKey(NativeGameMenuKey.Space));
        Assert.True(menu.PressKey(NativeGameMenuKey.Other));
        menu.PressKey(NativeGameMenuKey.Down);
        menu.PressKey(NativeGameMenuKey.Left);
        menu.PressKey(NativeGameMenuKey.Return);
        Assert.Equal(new[] { "volume:False", "Focus", "Focus", "back:True" }, log.Events);
        menu.Items[1].Enabled = false;
        menu.PressKey(NativeGameMenuKey.KeypadEnter);
        Assert.Equal(4, log.Events.Count);
        menu.PressKey(NativeGameMenuKey.Escape);
        Assert.False(menu.IsActive);
        Assert.Equal("Focus", log.Events[^1]);
        Assert.False(menu.PressKey(NativeGameMenuKey.Return));
    }

    [Fact]
    public void MouseHitsItemsWithinTheirWidth()
    {
        var log = new Log();
        var menu = Menu(log);
        menu.SetItems([new("Save Game", log.Item("save"), 0), new("Options", log.Item("options")), new("Quit", log.Item("quit"))]);
        log.Events.Clear();
        Assert.True(menu.LeftMouse(true, 320, 116));
        Assert.True(menu.LeftMouse(true, 320, 117 + 10));
        Assert.Empty(log.Events);
        Assert.True(menu.LeftMouse(true, 269, 117 + 45 + 10));
        Assert.Empty(log.Events);
        Assert.True(menu.LeftMouse(true, 270, 117 + 90 + 44));
        Assert.Equal(new[] { "Focus", "quit:True" }, log.Events);
        Assert.Equal(2, menu.Current);
        Assert.True(menu.LeftMouse(true, 320, 117 + 135));
        Assert.False(menu.LeftMouse(true, 320, 352));
        Assert.False(menu.LeftMouse(false, 320, 200));
    }

    [Fact]
    public void SliderDragMapsTheFillOntoSteps()
    {
        var log = new Log();
        var menu = Menu(log);
        var gamma = Slider(log, "gamma", 16, 0);
        menu.SetItems([gamma]);
        log.Events.Clear();
        // The slider item is 490 wide; a press on the label part selects without dragging.
        Assert.True(menu.LeftMouse(true, 100, 130));
        Assert.False(menu.IsDraggingSlider);
        Assert.Equal(new[] { "Focus" }, log.Events);
        Assert.True(menu.LeftMouse(true, 263 + 141, 130));
        Assert.True(menu.IsDraggingSlider);
        Assert.Equal(8, gamma.SliderStep);
        Assert.True(menu.MouseMove(263 + 5));
        Assert.Equal(0, gamma.SliderStep);
        Assert.True(menu.MouseMove(263 + 400));
        Assert.Equal(16, gamma.SliderStep);
        Assert.True(menu.LeftMouse(false, 0, 0));
        Assert.False(menu.MouseMove(263 + 141));
        Assert.Equal(16, gamma.SliderStep);
        menu.UpDown(true);
        Assert.False(menu.IsDraggingSlider);
    }

    [Theory]
    [InlineData(16, 0, 100, 50, 8, 50)]
    [InlineData(16, 0, 100, 0, 0, 0)]
    [InlineData(16, 0, 100, 100, 16, 100)]
    [InlineData(16, 0, 100, 33, 5, 31)]
    [InlineData(0, -1600, 0, -800, 1, -800)]
    [InlineData(10, 30, 255, 100, 3, 97)]
    public void SliderValuesMapThroughSteps(int steps, int min, int max, int value, int step, int read)
    {
        var item = new NativeGameMenuItem("x", _ => { }, NativeGameMenuItem.EnabledFlag | NativeGameMenuItem.SliderFlag);
        NativeGameMenu.SliderSetSteps(item, steps);
        NativeGameMenu.SliderSet(item, min, max, value);
        Assert.Equal(step, item.SliderStep);
        Assert.Equal(read, NativeGameMenu.SliderGet(item, min, max));
    }

    [Fact]
    public void GeometryFollowsGmenuDraw()
    {
        var log = new Log();
        var menu = Menu(log);
        menu.SetItems([new("Options", log.Item("o")), Slider(log, "music", 16, 8)]);
        Assert.Equal(new NativeClxAnchor(172, 102), menu.Logo(296));
        Assert.Equal(110, menu.ItemY(0));
        Assert.Equal(155, menu.ItemY(1));
        Assert.Equal(new NativeUiRect(270, 110, 370, 0), menu.TextRect(0));
        Assert.Equal((new NativeClxAnchor(216, 161), new NativeClxAnchor(374, 161)), menu.Spinners(0));
        Assert.Equal((new NativeClxAnchor(21, 206), new NativeClxAnchor(569, 206)), menu.Spinners(1));
        Assert.Equal(new NativeClxAnchor(261, 195), menu.OptionBar(1));
        Assert.Equal(new NativeUiRect(263, 165, 141, 29), menu.SliderFill(1));
        Assert.Equal(new NativeClxAnchor(391, 193), menu.SliderMarker(1));
        Assert.Equal(NativeUiFlags.FontSize46 | NativeUiFlags.ColorGold, NativeGameMenu.TextFlags(menu.Items[0]));
        menu.Items[0].Enabled = false;
        Assert.Equal(NativeUiFlags.FontSize46 | NativeUiFlags.ColorBlack, NativeGameMenu.TextFlags(menu.Items[0]));
        Assert.Equal(new NativeUiRect(0, 0, 640, 352), menu.PauseRect);
        Assert.Equal(170, new NativeClxAnchor(0, 200).Top(31));
    }

    [Fact]
    public void WideScreensOffsetSlidersByTheUiRectangle()
    {
        var log = new Log();
        var menu = Menu(log, 800);
        var music = Slider(log, "music", 16, 0);
        menu.SetItems([music]);
        Assert.Equal(80, menu.UiX);
        Assert.Equal(new NativeUiRect(343, 120, 13, 29), menu.SliderFill(0));
        Assert.Equal(new NativeClxAnchor(101, 161), menu.Spinners(0).Left);
        Assert.True(menu.LeftMouse(true, 343 + 13 + 128, 130));
        Assert.Equal(8, music.SliderStep);
    }
}
