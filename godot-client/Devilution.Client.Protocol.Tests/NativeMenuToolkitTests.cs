using Devilution.Client.PresentationAssets;
using Xunit;

namespace Devilution.Client.Protocol.Tests;

/** Animation clocks, text input, dialogs and art requirements of the native menu toolkit. */
public sealed class NativeMenuToolkitTests
{
    [Theory]
    [InlineData(0ul, 0)]
    [InlineData(59ul, 0)]
    [InlineData(60ul, 1)]
    [InlineData(479ul, 7)]
    [InlineData(480ul, 0)]
    public void FocusSpinnerAdvancesEverySixtyMilliseconds(ulong ticks, int frame)
        => Assert.Equal(frame, NativeMenuAnimation.FocusFrame(ticks));

    [Theory]
    [InlineData(49ul, 0)]
    [InlineData(50ul, 1)]
    [InlineData(399ul, 7)]
    [InlineData(400ul, 0)]
    public void PentagramSpinnerAdvancesEveryFiftyMilliseconds(ulong ticks, int frame)
        => Assert.Equal(frame, NativeMenuAnimation.PentSpinFrame(ticks));

    [Fact]
    public void LogoCaretFadeAndSelectorFollowNativeClocks()
    {
        Assert.Equal(14, NativeMenuAnimation.Frame(14 * 60, NativeMenuAnimation.LogoFrames));
        Assert.Equal(0, NativeMenuAnimation.Frame(15 * 60, NativeMenuAnimation.LogoFrames));
        Assert.False(NativeMenuAnimation.CaretVisible(499));
        Assert.True(NativeMenuAnimation.CaretVisible(500));
        Assert.False(NativeMenuAnimation.CaretVisible(1000));
        Assert.Equal(0, NativeMenuAnimation.FadeValue(1000, 1000));
        Assert.Equal(255, NativeMenuAnimation.FadeValue(1000, 1533));
        Assert.Equal(256, NativeMenuAnimation.FadeValue(1000, 1534));
        Assert.Equal(256, NativeMenuAnimation.FadeValue(1000, 9000));
        Assert.Equal("ui_art/focus16", NativeMenuAnimation.FocusSheet(29));
        Assert.Equal("ui_art/focus", NativeMenuAnimation.FocusSheet(30));
        Assert.Equal("ui_art/focus", NativeMenuAnimation.FocusSheet(41));
        Assert.Equal("ui_art/focus42", NativeMenuAnimation.FocusSheet(42));
        Assert.Equal(172, NativeMenuAnimation.CenterOffset(296));
        Assert.Equal(10, NativeMenuAnimation.CenterOffset(20, 40));
    }

    [Fact]
    public void MenuScreensFadeInWhenTheirBackgroundLoads()
    {
        var fade = new NativeMenuFade();
        fade.Open("ui_art/mainmenu");
        Assert.Equal(256, fade.Darkness(1000));
        Assert.Equal(1, fade.Darkness(1533));
        Assert.Equal(0, fade.Darkness(1534));
        // Another step on the same background stays lit; a new or reloaded one starts black again.
        fade.Open("ui_art/mainmenu");
        Assert.Equal(0, fade.Darkness(2000));
        fade.Open("");
        Assert.Equal(256, fade.Darkness(3000));
        fade.Restart();
        Assert.Equal(256, fade.Darkness(9000));
        Assert.Equal(0, fade.Darkness(20000));
    }

    [Fact]
    public void GameMenuLogoAdvancesAfterMoreThanTwentyFiveMilliseconds()
    {
        var clock = new NativeGameMenuLogoClock();
        Assert.Equal(0, clock.Advance(25, 3));
        Assert.Equal(1, clock.Advance(26, 3));
        Assert.Equal(1, clock.Advance(51, 3));
        Assert.Equal(2, clock.Advance(52, 3));
        Assert.Equal(0, clock.Advance(100, 3));
        Assert.Equal(0, clock.Advance(1000, 1));
    }

    [Fact]
    public void TextInputKeepsToTheByteLimit()
    {
        var input = new NativeTextInputState("", 15);
        input.Type("Griswold the Blacksmith");
        Assert.Equal("Griswold the Bl", input.Value);
        Assert.Equal(15, input.Cursor);
        Assert.Equal("Griswold the B", input.Applied);

        var unicode = new NativeTextInputState("", 5);
        unicode.Type("aéé");
        Assert.Equal("aéé", unicode.Value);
        unicode.Type("é");
        Assert.Equal("aéé", unicode.Value);
        Assert.Equal("ab", new NativeTextInputState("abcdef", 2).Value);
    }

    [Fact]
    public void TextInputEditsAtTheCursorAndByWord()
    {
        var input = new NativeTextInputState("foo bar.baz", 32);
        Assert.Equal(11, input.Cursor);
        input.HandleKey(NativeTextKey.Backspace, ctrl: true, alt: false, shift: false);
        Assert.Equal("foo bar.", input.Value);
        input.HandleKey(NativeTextKey.Left, true, false, false);
        Assert.Equal(4, input.Cursor);
        input.Type("big ");
        Assert.Equal("foo big bar.", input.Value);
        input.HandleKey(NativeTextKey.Home, false, false, false);
        input.HandleKey(NativeTextKey.Delete, true, false, false);
        Assert.Equal(" big bar.", input.Value);
        input.HandleKey(NativeTextKey.Right, true, false, false);
        Assert.Equal(4, input.Cursor);
        input.HandleKey(NativeTextKey.Delete, false, false, false);
        Assert.Equal(" bigbar.", input.Value);
    }

    [Fact]
    public void TextEditingLettersStillTypeWithoutCtrl()
    {
        foreach (var key in new[] { NativeTextKey.A, NativeTextKey.C, NativeTextKey.X, NativeTextKey.V }) {
            Assert.True(NativeTextInputState.AlsoTypes(key, ctrl: false));
            Assert.False(NativeTextInputState.AlsoTypes(key, ctrl: true));
        }
        foreach (var key in new[] { NativeTextKey.Backspace, NativeTextKey.Delete, NativeTextKey.Left, NativeTextKey.Right,
            NativeTextKey.Home, NativeTextKey.End })
            Assert.False(NativeTextInputState.AlsoTypes(key, ctrl: false));
        // A plain C keydown leaves the field alone; the letter then types.
        var input = new NativeTextInputState("", 16);
        input.HandleKey(NativeTextKey.C, false, false, false);
        input.Type("C");
        Assert.Equal("C", input.Value);
    }

    [Fact]
    public void TextInputSelectsCutsAndPastes()
    {
        var clipboard = "";
        var input = new NativeTextInputState("hello", 32);
        input.HandleKey(NativeTextKey.Left, false, false, shift: true);
        input.HandleKey(NativeTextKey.Left, false, false, shift: true);
        Assert.Equal((3, 3, 5), (input.Cursor, input.SelectionBegin, input.SelectionEnd));
        input.HandleKey(NativeTextKey.Right, false, false, shift: true);
        Assert.Equal((4, 4, 5), (input.Cursor, input.SelectionBegin, input.SelectionEnd));
        input.HandleKey(NativeTextKey.Home, false, false, shift: true);
        Assert.Equal((0, 0, 5), (input.Cursor, input.SelectionBegin, input.SelectionEnd));
        input.HandleKey(NativeTextKey.X, true, false, false, writeClipboard: text => clipboard = text);
        Assert.Equal(("hello", "", 0), (clipboard, input.Value, input.Cursor));
        input.HandleKey(NativeTextKey.End, false, false, false);
        input.HandleKey(NativeTextKey.V, true, false, false, readClipboard: () => clipboard);
        Assert.Equal("hello", input.Value);
        input.HandleKey(NativeTextKey.A, true, false, false);
        Assert.Equal((0, 5), (input.SelectionBegin, input.SelectionEnd));
        input.Type("x");
        Assert.Equal(("x", 1), (input.Value, input.Cursor));
        Assert.True(input.HandleKey(NativeTextKey.A, false, false, false));
        Assert.Equal("x", input.Value);
    }

    [Theory]
    [InlineData("Arkaine", true)]
    [InlineData("", false)]
    [InlineData("Bad Name", false)]
    [InlineData("who?", false)]
    [InlineData("Adéle", false)]
    [InlineData("theadmin", false)]
    [InlineData("abcdefghijklmnopqrstuvwxyzabcdefg", false)]
    public void PlayerNamesFollowUiValidPlayerName(string name, bool valid)
        => Assert.Equal(valid, NativeTextInputState.ValidPlayerName(name));

    [Fact]
    public void SelOkDialogUsesNativeRects()
    {
        var titled = NativeMenuDialogs.SelOk("Error", "body", "ui_art/mainmenu", hasWidescreen: true);
        Assert.Equal(new[] { "ui_art/mainmenuw", "ui_art/mainmenu", "ui_art/smlogo" },
            titled.Elements.OfType<NativeMenuImage>().Select(i => i.Sheet));
        var texts = titled.Elements.OfType<NativeMenuArtText>().ToList();
        Assert.Equal(new NativeUiRect(24, 161, 590, 35), texts[0].Rect);
        Assert.Equal(3, texts[0].Spacing);
        Assert.Equal(NativeUiFlags.AlignCenter | NativeUiFlags.FontSize30 | NativeUiFlags.ColorUiSilver, texts[0].Flags);
        Assert.Equal(new NativeUiRect(140, 210, 560, 168), texts[1].Rect);
        var list = titled.Elements.OfType<NativeMenuList>().Single();
        Assert.Equal(new NativeUiRect(230, 390, 180, 35), list.Rect);
        Assert.Equal(NativeUiFlags.AlignCenter | NativeUiFlags.FontSize30 | NativeUiFlags.ColorUiGold, list.Flags);
        Assert.False(titled.ItemsWraps);

        var plain = NativeMenuDialogs.SelOk(null, "body", null, false);
        Assert.Equal(new NativeUiRect(140, 197, 560, 168), plain.Elements.OfType<NativeMenuArtText>().Single().Rect);
        Assert.Equal(NativeMenuCanvasLayout.Logo, plain.Elements.OfType<NativeMenuImage>().Single().Sheet);
    }

    [Fact]
    public void SelYesNoDialogWrapsAndMapsYesToZero()
    {
        var dialog = NativeMenuDialogs.SelYesNo("Delete Single Player Hero", "Are you sure?");
        Assert.True(dialog.ItemsWraps);
        Assert.Equal(new NativeUiRect(120, 236, 400, 168), dialog.Elements.OfType<NativeMenuArtText>().Last().Rect);
        var list = dialog.Elements.OfType<NativeMenuList>().Single();
        Assert.Equal(new NativeUiRect(230, 390, 180, 70), list.Rect);
        Assert.True(NativeMenuDialogs.YesNoValue(list, 0));
        Assert.False(NativeMenuDialogs.YesNoValue(list, 1));
        var logo = dialog.Elements.OfType<NativeMenuImage>().Single();
        Assert.Equal((15, 0, true), (logo.Frames, logo.Rect.Y, logo.Centered));
    }

    [Fact]
    public void OkPopupPlacesSpriteTextAndButton()
    {
        Assert.Equal("ui_art/spopup", NativeMenuDialogs.PopupSheet(false, false, true));
        Assert.Equal("ui_art/srpopup", NativeMenuDialogs.PopupSheet(false, true, true));
        Assert.Equal("ui_art/lpopup", NativeMenuDialogs.PopupSheet(true, false, true));
        Assert.Equal("ui_art/dvl_lrpopup", NativeMenuDialogs.PopupSheet(true, true, true));
        Assert.Equal("ui_art/lrpopup", NativeMenuDialogs.PopupSheet(true, true, false));

        var small = NativeMenuDialogs.OkPopup(null, "text", "ui_art/spopup", 280, 144, () => { });
        Assert.False(small.PlaysMenuSounds);
        Assert.Equal(new NativeUiRect(180, 168, 280, 144), small.Elements.OfType<NativeMenuImage>().Single().Rect);
        var text = small.Elements.OfType<NativeMenuDialogText>().Single();
        Assert.Equal(new NativeUiRect(200, 211, 240, 80), text.Rect);
        Assert.Equal(NativeUiFlags.AlignCenter | NativeUiFlags.ColorDialogWhite | NativeUiFlags.FontSizeDialog, text.DrawFlags);
        Assert.Equal(new NativeUiRect(265, 265, 110, 28), small.Elements.OfType<NativeMenuButton>().Single().Rect);

        var large = NativeMenuDialogs.OkPopup("Caption", "text", "ui_art/lpopup", 386, 279, () => { });
        var texts = large.Elements.OfType<NativeMenuDialogText>().ToList();
        Assert.Equal(new NativeUiRect(147, 110, 346, 20), texts[0].Rect);
        Assert.Equal(NativeUiFlags.AlignCenter | NativeUiFlags.ColorYellow, texts[0].Flags);
        Assert.Equal(new NativeUiRect(147, 141, 346, 190), texts[1].Rect);
        Assert.Equal(new NativeUiRect(264, 335, 110, 28), large.Elements.OfType<NativeMenuButton>().Single().Rect);
    }

    [Fact]
    public void DialogBodiesWrapAtFourHundredPixelsAndFitTheNativeBuffer()
    {
        NativeUiGlyphSize? font(int codepoint) => new NativeUiGlyphSize(10, 20);
        var body = NativeMenuDialogs.WrapBody(string.Join(' ', Enumerable.Repeat("word", 100)), font);
        Assert.True(body.Length <= 255);
        Assert.All(body.Split('\n'), line => Assert.True(line.Length * 11 - 1 <= 400));
    }

    [Fact]
    public void MissingArtIsNamedOncePerSheet()
    {
        var frames = new Dictionary<string, int> {
            ["ui_art/smlogo"] = 15, ["fonts/30-00"] = 256, ["ui_art/focus"] = 8, ["ui_art/but_sml"] = 15,
            ["fonts/22-00"] = 256, ["fonts/24-00"] = 256, ["ui_art/sb_arrow"] = 3,
        };
        int count(string sheet) => frames.GetValueOrDefault(sheet);
        var dialog = NativeMenuDialogs.SelYesNo("t", "b");
        Assert.Empty(NativeMenuArt.Missing(dialog.Elements, count));
        Assert.Empty(NativeMenuArt.Missing([new NativeMenuButton("OK", () => { }, new(0, 0, 110, 28))], count));

        var elements = new NativeMenuElement[] {
            new NativeMenuImage("ui_art/mainmenu", new(0, 0, 0, 0)),
            new NativeMenuList([new("a")], 1, 0, 0, 10, 26, NativeUiFlags.FontSize12),
            new NativeMenuList([new("b")], 1, 0, 0, 10, 26, NativeUiFlags.FontSize12),
            new NativeMenuScrollbar(new(0, 0, 25, 100)),
        };
        Assert.Equal(new[] { "ui_art/mainmenu", "ui_art/focus16", "fonts/12-00", "ui_art/sb_bg", "ui_art/sb_thumb", "ui_art/sb_arrow" },
            NativeMenuArt.Missing(elements, count));
        frames.Remove("ui_art/but_sml");
        Assert.Equal(new[] { "ui_art/dvl_but_sml" },
            NativeMenuArt.Missing([new NativeMenuButton("OK", () => { }, new(0, 0, 110, 28))], count));
        Assert.Equal(new[] { "data/diabsmal", "data/pentspin", "data/optbar", "data/option", "fonts/46-00" },
            NativeMenuArt.MissingGameMenu(count));
    }
}
