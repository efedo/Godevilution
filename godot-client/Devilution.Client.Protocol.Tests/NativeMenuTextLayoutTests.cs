using Devilution.Client.PresentationAssets;
using Xunit;

namespace Devilution.Client.Protocol.Tests;

/** DrawString, GetLineWidth and WordWrapString rules from legacy-native/engine/render/text_render.cpp. */
public sealed class NativeMenuTextLayoutTests
{
    // Every glyph is 10x20; the newline glyph has no width; '~' has no glyph and falls back to '?'.
    private static NativeUiGlyphSize? Fixed(int codepoint) => codepoint switch {
        '\n' => new NativeUiGlyphSize(0, 0),
        '~' => null,
        '?' => new NativeUiGlyphSize(7, 20),
        _ => new NativeUiGlyphSize(10, 20),
    };

    private static NativeUiTextRun Layout(string text, NativeUiRect rect, NativeUiFlags flags, int spacing = 1,
        int cursor = -1, int highlightBegin = 0, int highlightEnd = 0)
        => NativeUiTextLayout.Layout(text, rect, flags, Fixed, 640, 480, spacing, -1, cursor, highlightBegin, highlightEnd);

    [Fact]
    public void FlagBitsMatchUiFlags()
    {
        Assert.Equal(1u << 6, (uint)NativeUiFlags.ColorUiGold);
        Assert.Equal(1u << 14, (uint)NativeUiFlags.ColorGold);
        Assert.Equal(1u << 23, (uint)NativeUiFlags.AlignCenter);
        Assert.Equal(1u << 27, (uint)NativeUiFlags.ElementDisabled);
        Assert.Equal(1u << 29, (uint)NativeUiFlags.PentaCursor);
        Assert.Equal(1u << 31, (uint)NativeUiFlags.NeedsNextElement);
    }

    [Theory]
    [InlineData(0u, 12, 12, -3)]
    [InlineData(1u << 1, 24, 26, -2)]
    [InlineData(1u << 2, 30, 38, -3)]
    [InlineData(1u << 3, 42, 42, -6)]
    [InlineData(1u << 4, 46, 50, -7)]
    [InlineData(1u << 5, 22, 22, 3)]
    public void FontTablesFollowTheFontSizeFlag(uint flags, int size, int lineHeight, int baseLine)
    {
        Assert.Equal(size, NativeUiFonts.Size((NativeUiFlags)flags));
        Assert.Equal(lineHeight, NativeUiFonts.LineHeight((NativeUiFlags)flags));
        Assert.Equal(baseLine, NativeUiFonts.BaseLineOffset((NativeUiFlags)flags));
    }

    [Fact]
    public void ColourTranslationsFollowGetColorFromFlagsPriority()
    {
        Assert.Equal("fonts/goldui.trn", NativeUiFonts.Translation(NativeUiFlags.ColorUiGold));
        Assert.Equal("fonts/grayui.trn", NativeUiFonts.Translation(NativeUiFlags.ColorUiSilver));
        Assert.Null(NativeUiFonts.Translation(NativeUiFlags.ColorGold));
        Assert.Equal("fonts/black.trn", NativeUiFonts.Translation(NativeUiFlags.ColorBlack | NativeUiFlags.ColorGold));
        Assert.Equal("fonts/white.trn", NativeUiFonts.Translation(NativeUiFlags.ColorWhite | NativeUiFlags.ColorUiGold));
        Assert.Null(NativeUiFonts.Translation(NativeUiFlags.ColorDialogWhite));
        Assert.Equal("fonts/gamedialogwhite.trn", NativeUiFonts.Translation(NativeUiFlags.ColorDialogWhite, inGame: true));
        Assert.Equal("fonts/whitegold.trn", NativeUiFonts.Translation(NativeUiFlags.FontSize24));
    }

    [Fact]
    public void AlignmentPlacesTheLineAndAppliesTheBaseLineOffset()
    {
        var rect = new NativeUiRect(100, 50, 200, 30);
        var left = Layout("abc", rect, NativeUiFlags.FontSize24);
        Assert.Equal(new[] { 100, 111, 122 }, left.Glyphs.Select(g => g.X));
        Assert.All(left.Glyphs, g => Assert.Equal(48, g.Y));

        // "abc" is 3 * 10 + 2 * 1 = 32 wide.
        Assert.Equal(184, Layout("abc", rect, NativeUiFlags.FontSize24 | NativeUiFlags.AlignCenter).Glyphs[0].X);
        Assert.Equal(268, Layout("abc", rect, NativeUiFlags.FontSize24 | NativeUiFlags.AlignRight).Glyphs[0].X);
        // A centred line wider than its box starts at the box edge.
        Assert.Equal(100, Layout(new string('a', 30), rect, NativeUiFlags.AlignCenter).Glyphs[0].X);
    }

    [Fact]
    public void VerticalCentreUsesLineHeightTimesLines()
    {
        var run = Layout("ab", new(0, 100, 640, 100), NativeUiFlags.FontSize46 | NativeUiFlags.VerticalCenter, spacing: 2);
        Assert.Equal(100 + 25 - 7, run.Glyphs[0].Y);
        Assert.Equal(12, run.Glyphs[1].X);
    }

    [Fact]
    public void LinesWrapAtTheRightMarginAndAfterNewlines()
    {
        var run = Layout("abc", new(100, 0, 25, 0), NativeUiFlags.FontSize24);
        Assert.Equal(new[] { (100, -2), (111, -2), (100, 24) }, run.Glyphs.Select(g => (g.X, g.Y)));

        // After a newline native measures the newline glyph plus spacing in the next centred line.
        // Line two is 0 + 1 + 10 = 11 wide, so it starts at 194 rather than 195.
        var centred = Layout("ab\nc", new(100, 0, 200, 0), NativeUiFlags.AlignCenter);
        Assert.Equal(189, centred.Glyphs[0].X);
        Assert.Equal(194, centred.Glyphs[2].X);
        Assert.Equal(12 - 3, centred.Glyphs[2].Y);
    }

    [Fact]
    public void BottomMarginStopsFurtherLines()
    {
        var run = Layout("a\nb\nc", new(0, 0, 640, 24), NativeUiFlags.FontSize12);
        // DoDrawString breaks out and then draws the pending line again at the same place, as native does.
        Assert.Equal(new[] { 'a', 'b', 'b' }, run.Glyphs.Select(g => (char)g.Codepoint));
        Assert.Equal(run.Glyphs[1], run.Glyphs[2]);
        Assert.Equal(24, run.ClipBottom);
    }

    [Fact]
    public void KerningFitReducesSpacingToFitTheBox()
    {
        var lineWidth = 54;
        Assert.Equal(0, NativeUiTextLayout.AdjustSpacingToFitHorizontally(ref lineWidth, 1, 5, 50));
        Assert.Equal(50, lineWidth);
        var run = Layout("abcde", new(0, 0, 50, 0), NativeUiFlags.KerningFitSpacing);
        Assert.Equal(new[] { 0, 10, 20, 30, 40 }, run.Glyphs.Select(g => g.X));
    }

    [Fact]
    public void CaretSitsAtTheGlyphStartAndIsAbsentForEmptyText()
    {
        var rect = new NativeUiRect(0, 0, 300, 30);
        Assert.Equal((11, -2), Layout("ab", rect, NativeUiFlags.FontSize24, cursor: 1).Caret);
        Assert.Equal((22, -2), Layout("ab", rect, NativeUiFlags.FontSize24, cursor: 2).Caret);
        Assert.Null(Layout("", rect, NativeUiFlags.FontSize24, cursor: 0).Caret);
    }

    [Fact]
    public void HighlightCoversSpacingExceptAfterTheLastSelectedGlyph()
    {
        var run = Layout("abc", new(0, 0, 300, 30), NativeUiFlags.FontSize24, highlightBegin: 0, highlightEnd: 2);
        Assert.Equal(new[] { new NativeUiRect(0, -2, 11, 20), new NativeUiRect(11, -2, 10, 20) }, run.Highlights);
    }

    [Fact]
    public void PentaCursorFollowsTheTextAndHidesTheEndCaret()
    {
        var run = Layout("ab", new(0, 0, 640, 0), NativeUiFlags.PentaCursor, cursor: 2);
        Assert.Equal((22, 12), run.PentaCursor);
        Assert.Null(run.Caret);
        var wrapped = Layout("ab", new(0, 0, 30, 0), NativeUiFlags.PentaCursor);
        Assert.Equal((0, 24), wrapped.PentaCursor);
    }

    [Fact]
    public void MissingGlyphsFallBackToQuestionMark()
    {
        var run = Layout("a~b", new(0, 0, 640, 0), NativeUiFlags.None);
        Assert.Equal(new[] { 'a', '?', 'b' }, run.Glyphs.Select(g => (char)g.Codepoint));
        Assert.Equal(19, run.Glyphs[2].X);
        Assert.Throws<InvalidDataException>(() =>
            NativeUiTextLayout.Layout("a", new(0, 0, 640, 0), NativeUiFlags.None, _ => null, 640, 480));
    }

    [Fact]
    public void LineWidthAndListTruncationUseSpacingOne()
    {
        Assert.Equal(32, NativeUiTextLayout.LineWidth("abc", Fixed));
        Assert.Equal(0, NativeUiTextLayout.LineWidth("", Fixed));
        Assert.Equal(10, NativeUiTextLayout.LineWidth("a\nbcd", Fixed));
        Assert.Equal("abc", NativeUiTextLayout.TruncateToWidth("abcdef", 40, Fixed));
        Assert.Equal("abcd", NativeUiTextLayout.TruncateToWidth("abcd", 43, Fixed));
    }

    [Fact]
    public void WordWrapBreaksAtSpacesAndInsideOverlongWords()
    {
        Assert.Equal("aa\nbb\ncc", NativeUiTextLayout.WordWrap("aa bb cc", 50, Fixed));
        Assert.Equal("ab\ncd\nef\ngh", NativeUiTextLayout.WordWrap("abcdefgh", 25, Fixed));
        Assert.Equal("a\nb c", NativeUiTextLayout.WordWrap("a\nb c", 50, Fixed));
        Assert.Equal("", NativeUiTextLayout.WordWrap("", 50, Fixed));
    }
}
