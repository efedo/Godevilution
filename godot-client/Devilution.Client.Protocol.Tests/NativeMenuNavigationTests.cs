using Devilution.Client.PresentationAssets;
using Xunit;

namespace Devilution.Client.Protocol.Tests;

/** UiList, UiScrollbar and UiFocus* rules from legacy-native/ui/menu/diabloui.cpp and scrollbar.h. */
public sealed class NativeMenuNavigationTests
{
    private static List<NativeMenuListItem> Items(int count, params int[] disabled)
        => Enumerable.Range(0, count)
            .Select(i => new NativeMenuListItem($"Item {i}", i, disabled.Contains(i) ? NativeUiFlags.ElementDisabled : NativeUiFlags.None))
            .ToList();

    private sealed class Recorder
    {
        public List<string> Events { get; } = [];
        public int Moves => Events.Count(e => e == "Focus");
        public int Selects => Events.Count(e => e == "Select");
        public void Cue(NativeInterfaceCue cue) => Events.Add(cue.ToString());
    }

    private static NativeMenuNavigation Navigation(NativeMenuList list, Recorder recorder, bool wraps = false,
        Action<int>? focus = null, Action<int>? select = null, Action? escape = null, int selected = 0,
        params NativeMenuElement[] extra)
        => new([list, .. extra], focus, select ?? (i => recorder.Events.Add($"selected {i}")), escape, wraps, null, selected,
            recorder.Cue);

    [Fact]
    public void ListRectsFollowUiListGeometry()
    {
        // mainmenu.cpp: UiList(items, 6, 64, 192, 510, 43, FontSize42 | ColorUiGold | AlignCenter, 5).
        var main = new NativeMenuList(Items(6), 6, 64, 192, 510, 43,
            NativeUiFlags.FontSize42 | NativeUiFlags.ColorUiGold | NativeUiFlags.AlignCenter, 5);
        Assert.Equal(new NativeUiRect(64, 192, 510, 258), main.Rect);
        Assert.Equal(new NativeUiRect(64, 278, 510, 43), main.ItemRect(2));
        Assert.Equal(3, main.IndexAt(192 + 43 * 3 + 42));
        Assert.Equal(5, main.Spacing);
        Assert.Equal(new NativeUiRect(84, 192, 470, 43), main.TextRect(0, 20));
        Assert.Equal("ui_art/focus42", NativeMenuAnimation.FocusSheet(main.ItemHeight));

        // hero_selection.cpp: the viewport is min(6, count).
        var heroes = new NativeMenuList(Items(3), 6, 265, 256, 320, 26);
        Assert.Equal(3, heroes.ViewportSize);
        Assert.Equal(new NativeUiRect(265, 256, 320, 78), heroes.Rect);
        Assert.Equal("ui_art/focus16", NativeMenuAnimation.FocusSheet(heroes.ItemHeight));
        Assert.Equal(NativeUiFlags.ElementDisabled | NativeUiFlags.FontSize24,
            new NativeMenuList(Items(2, 1), 2, 0, 0, 10, 10, NativeUiFlags.FontSize24).ItemFlags(1));
    }

    [Fact]
    public void FocusMovesWithoutWrapUnlessTheListWraps()
    {
        var recorder = new Recorder();
        var navigation = Navigation(new NativeMenuList(Items(3), 3, 0, 0, 100, 30), recorder);
        navigation.FocusUp();
        Assert.Equal(0, navigation.SelectedItem);
        navigation.FocusDown();
        navigation.FocusDown();
        navigation.FocusDown();
        Assert.Equal(2, navigation.SelectedItem);
        Assert.Equal(2, recorder.Moves);

        var wrapping = Navigation(new NativeMenuList(Items(3), 3, 0, 0, 100, 30), recorder, wraps: true);
        wrapping.FocusUp();
        Assert.Equal(2, wrapping.SelectedItem);
        wrapping.FocusDown();
        Assert.Equal(0, wrapping.SelectedItem);
    }

    [Fact]
    public void FocusSkipsDisabledItemsAndReversesAtTheEndWithoutWrap()
    {
        var recorder = new Recorder();
        var focused = new List<int>();
        var navigation = Navigation(new NativeMenuList(Items(3, 1), 3, 0, 0, 100, 30), recorder, focus: focused.Add);
        navigation.FocusDown();
        Assert.Equal(2, navigation.SelectedItem);
        navigation.FocusUp();
        Assert.Equal(0, navigation.SelectedItem);
        Assert.Equal(new[] { 0, 2, 0 }, focused);

        // The last item is disabled: wrapping lists continue at the top, others turn back.
        var wraps = Navigation(new NativeMenuList(Items(3, 2), 3, 0, 0, 100, 30), recorder, wraps: true, selected: 1);
        wraps.FocusDown();
        Assert.Equal(0, wraps.SelectedItem);
        var back = new Recorder();
        var reverses = Navigation(new NativeMenuList(Items(3, 2), 3, 0, 0, 100, 30), back, selected: 1);
        reverses.FocusDown();
        Assert.Equal(1, reverses.SelectedItem);
        Assert.Equal(1, back.Moves);
    }

    [Fact]
    public void ScrollingKeepsTheSelectionInTheViewport()
    {
        var navigation = Navigation(new NativeMenuList(Items(10), 4, 0, 0, 100, 26), new Recorder());
        for (var i = 0; i < 4; i++) navigation.FocusDown();
        Assert.Equal((4, 1), (navigation.SelectedItem, navigation.ListOffset));
        navigation.FocusUp();
        navigation.FocusUp();
        navigation.FocusUp();
        navigation.FocusUp();
        Assert.Equal((0, 0), (navigation.SelectedItem, navigation.ListOffset));
    }

    [Fact]
    public void PagingMimicsTheOriginalGame()
    {
        var navigation = Navigation(new NativeMenuList(Items(10), 4, 0, 0, 100, 26), new Recorder());
        navigation.FocusPageDown();
        Assert.Equal((4, 4), (navigation.SelectedItem, navigation.ListOffset));
        navigation.FocusPageDown();
        Assert.Equal((6, 6), (navigation.SelectedItem, navigation.ListOffset));
        navigation.FocusPageDown();
        Assert.Equal((9, 6), (navigation.SelectedItem, navigation.ListOffset));
        navigation.FocusPageUp();
        Assert.Equal((5, 2), (navigation.SelectedItem, navigation.ListOffset));
        navigation.FocusPageUp();
        Assert.Equal((3, 0), (navigation.SelectedItem, navigation.ListOffset));
        navigation.FocusPageUp();
        Assert.Equal((0, 0), (navigation.SelectedItem, navigation.ListOffset));
    }

    [Fact]
    public void InitialSelectionAndNeedsNextElementAdjustTheOffset()
    {
        var items = Items(10);
        Assert.Equal(4, Navigation(new NativeMenuList(items, 4, 0, 0, 100, 26), new Recorder(), selected: 7).ListOffset);
        items[7].Flags = NativeUiFlags.NeedsNextElement;
        Assert.Equal(5, Navigation(new NativeMenuList(items, 4, 0, 0, 100, 26), new Recorder(), selected: 7).ListOffset);
    }

    [Fact]
    public void SelectEscapeAndDeletePlayMenuSelect()
    {
        var recorder = new Recorder();
        var escaped = 0;
        var answer = false;
        var navigation = new NativeMenuNavigation([new NativeMenuList(Items(2), 2, 0, 0, 100, 30)], null,
            i => recorder.Events.Add($"selected {i}"), () => escaped++, false, () => answer, 1, recorder.Cue);
        Assert.True(navigation.HandleAction(NativeMenuAction.Select));
        Assert.True(navigation.HandleAction(NativeMenuAction.Back));
        Assert.True(navigation.HandleAction(NativeMenuAction.Delete));
        answer = true;
        navigation.HandleAction(NativeMenuAction.Delete);
        Assert.Equal(new[] { "Select", "selected 1", "Select", "Select" }, recorder.Events);
        Assert.Equal(1, escaped);
        Assert.False(navigation.HandleAction(NativeMenuAction.Left));
        Assert.False(Navigation(new NativeMenuList(Items(1), 1, 0, 0, 10, 10), recorder).HandleAction(NativeMenuAction.Back));
    }

    [Fact]
    public void EmptyEditRefusesSelectionButStillPlaysTheSound()
    {
        var recorder = new Recorder();
        var edit = new NativeMenuEdit("Enter Name", "", 15, false, new(265, 317, 320, 33), NativeUiFlags.FontSize24 | NativeUiFlags.ColorUiGold);
        var navigation = new NativeMenuNavigation([edit], null, i => recorder.Events.Add("selected"), null, cue: recorder.Cue);
        navigation.Select();
        Assert.Equal(new[] { "Select" }, recorder.Events);
        Assert.NotNull(navigation.TextInput);
        navigation.TextInput!.Type("Aidan");
        navigation.Select();
        Assert.Null(navigation.TextInput);
        Assert.Equal("Aidan", edit.Applied);
        Assert.Equal(new NativeUiRect(308, 318, 234, 31), edit.TextRect);
        Assert.Equal("ui_art/focus", NativeMenuAnimation.FocusSheet(edit.Rect.Height));
    }

    [Fact]
    public void SingleClickSelectsWithoutAFocusCallback()
    {
        var recorder = new Recorder();
        var list = new NativeMenuList(Items(3, 2), 3, 230, 390, 180, 35);
        var navigation = Navigation(list, recorder);
        Assert.True(navigation.MouseDown(300, 390 + 35 + 5));
        Assert.True(navigation.MouseUp(300, 390 + 35 + 5, 1000));
        Assert.Equal(1, navigation.SelectedItem);
        Assert.Contains("selected 1", recorder.Events);

        // Release over another item, a disabled item, or outside the list does nothing.
        navigation.MouseDown(300, 395);
        Assert.False(navigation.MouseUp(300, 430, 2000));
        navigation.MouseDown(300, 465);
        Assert.False(navigation.MouseUp(300, 465, 3000));
        Assert.False(navigation.MouseDown(229, 395));
        Assert.Equal(1, recorder.Selects);
    }

    [Fact]
    public void WithAFocusCallbackClicksFocusAndDoubleClicksSelect()
    {
        var recorder = new Recorder();
        var navigation = Navigation(new NativeMenuList(Items(3), 3, 0, 100, 200, 30), recorder, focus: _ => { });
        navigation.MouseDown(10, 135);
        navigation.MouseUp(10, 135, 1000);
        Assert.Equal(1, navigation.SelectedItem);
        Assert.Equal(0, recorder.Selects);
        navigation.MouseDown(10, 135);
        navigation.MouseUp(10, 135, 1500);
        Assert.Equal(1, recorder.Selects);
        navigation.MouseDown(10, 135);
        navigation.MouseUp(10, 135, 2001);
        Assert.Equal(1, recorder.Selects);
        navigation.MouseDown(10, 135);
        navigation.MouseUp(10, 135, 9000, clicks: 2);
        Assert.Equal(2, recorder.Selects);
    }

    [Fact]
    public void ClicksAddTheListOffset()
    {
        var recorder = new Recorder();
        var navigation = Navigation(new NativeMenuList(Items(10), 4, 0, 0, 100, 26), recorder, selected: 9);
        Assert.Equal(6, navigation.ListOffset);
        navigation.MouseDown(5, 30);
        navigation.MouseUp(5, 30, 100);
        Assert.Equal(7, navigation.SelectedItem);
    }

    [Fact]
    public void ScrollbarGeometryMatchesScrollbarHeader()
    {
        var bar = new NativeMenuScrollbar(new(585, 244, 25, 178), arrowHeight: 22, thumbHeight: 12);
        Assert.Equal(new NativeUiRect(585, 244, 25, 22), bar.UpArrowRect);
        Assert.Equal(new NativeUiRect(585, 400, 25, 22), bar.DownArrowRect);
        Assert.Equal(new NativeUiRect(585, 266, 25, 134), bar.BarRect);
        Assert.Equal(new NativeUiRect(588, 266, 22, 12), bar.ThumbRect(0, 10));
        Assert.Equal(new NativeUiRect(588, 388, 22, 12), bar.ThumbRect(9, 10));
        Assert.Equal(new NativeUiRect(588, 320, 22, 12), bar.ThumbRect(4, 10));
        Assert.Equal(new[] { 266, 316, 366 }, bar.BackgroundTiles(50));
    }

    [Fact]
    public void ScrollbarHidesForShortListsAndPagesOrStepsOnClicks()
    {
        var shortBar = new NativeMenuScrollbar(new(585, 244, 25, 178), 22, 12);
        Navigation(new NativeMenuList(Items(4), 6, 265, 256, 320, 26), new Recorder(), extra: new NativeMenuElement[] { shortBar });
        Assert.True(shortBar.IsHidden);

        var bar = new NativeMenuScrollbar(new(585, 244, 25, 178), 22, 12);
        var navigation = Navigation(new NativeMenuList(Items(10), 6, 265, 256, 320, 26), new Recorder(), extra: new NativeMenuElement[] { bar });
        Assert.False(bar.IsHidden);
        navigation.MouseDown(590, 410);
        Assert.True(navigation.DownArrowPressed);
        navigation.MouseUp(590, 410, 0);
        Assert.False(navigation.DownArrowPressed);
        Assert.Equal(1, navigation.SelectedItem);
        // Below the thumb pages down; above it pages up.
        navigation.MouseDown(590, 390);
        navigation.MouseUp(590, 390, 0);
        Assert.Equal((5, 4), (navigation.SelectedItem, navigation.ListOffset));
        navigation.MouseDown(590, 270);
        Assert.Equal(1, navigation.SelectedItem);
        // Releasing the arrow away from it does not step.
        navigation.MouseDown(590, 250);
        navigation.MouseUp(590, 300, 0);
        Assert.Equal(1, navigation.SelectedItem);
    }

    [Fact]
    public void WheelAndKeysMapToMenuActions()
    {
        var navigation = Navigation(new NativeMenuList(Items(3), 3, 0, 0, 100, 30), new Recorder());
        navigation.Wheel(-1);
        Assert.Equal(1, navigation.SelectedItem);
        navigation.Wheel(1);
        Assert.Equal(0, navigation.SelectedItem);

        Assert.Equal(NativeMenuAction.Up, NativeMenuInput.Action(NativeMenuKey.Tab, true, false, false));
        Assert.Equal(NativeMenuAction.Down, NativeMenuInput.Action(NativeMenuKey.Tab, false, false, false));
        Assert.Equal(NativeMenuAction.None, NativeMenuInput.Action(NativeMenuKey.Return, false, true, false));
        Assert.Equal(NativeMenuAction.Select, NativeMenuInput.Action(NativeMenuKey.KeypadEnter, false, true, false));
        Assert.Equal(NativeMenuAction.Select, NativeMenuInput.Action(NativeMenuKey.Space, false, false, false));
        Assert.Equal(NativeMenuAction.None, NativeMenuInput.Action(NativeMenuKey.Space, false, false, true));
        Assert.Equal(NativeMenuAction.None, NativeMenuInput.Action(NativeMenuKey.Left, false, false, true));
        Assert.Equal(NativeMenuAction.Back, NativeMenuInput.Action(NativeMenuKey.Escape, false, false, true));
        Assert.Equal(NativeMenuAction.PageDown, NativeMenuInput.Action(NativeMenuPadButton.RightShoulder));
        Assert.Equal(NativeMenuAction.Delete, NativeMenuInput.Action(NativeMenuPadButton.X));
    }

    [Fact]
    public void ButtonsActivateOnReleaseAfterAPress()
    {
        var activated = 0;
        var button = new NativeMenuButton("OK", () => activated++, new(265, 265, 110, 28));
        var art = new NativeMenuArtTextButton("Cancel", () => activated += 10, new(429, 429, 144, 35), NativeUiFlags.FontSize30);
        var navigation = new NativeMenuNavigation([button, art], null, null, null);
        Assert.False(navigation.MouseUp(300, 270, 0));
        navigation.MouseDown(300, 270);
        Assert.True(button.IsPressed);
        Assert.Equal(new NativeUiRect(265, 265, 110, 28), button.TextRect);
        navigation.MouseUp(300, 270, 0);
        Assert.False(button.IsPressed);
        Assert.Equal(1, activated);
        Assert.False(navigation.MouseDown(430, 430));
        navigation.MouseUp(430, 430, 0);
        Assert.Equal(11, activated);
    }
}
