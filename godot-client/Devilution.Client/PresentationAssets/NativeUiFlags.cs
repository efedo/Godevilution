namespace Devilution.Client.PresentationAssets;

/** UiFlags bits from legacy-native/ui/menu/ui_flags.hpp. */
[Flags]
internal enum NativeUiFlags : uint
{
    None = 0,
    FontSize12 = 1u << 0,
    FontSize24 = 1u << 1,
    FontSize30 = 1u << 2,
    FontSize42 = 1u << 3,
    FontSize46 = 1u << 4,
    FontSizeDialog = 1u << 5,
    ColorUiGold = 1u << 6,
    ColorUiSilver = 1u << 7,
    ColorUiGoldDark = 1u << 8,
    ColorUiSilverDark = 1u << 9,
    ColorDialogWhite = 1u << 10,
    ColorDialogYellow = 1u << 11,
    ColorDialogRed = 1u << 12,
    ColorYellow = 1u << 13,
    ColorGold = 1u << 14,
    ColorBlack = 1u << 15,
    ColorWhite = 1u << 16,
    ColorWhitegold = 1u << 17,
    ColorRed = 1u << 18,
    ColorBlue = 1u << 19,
    ColorOrange = 1u << 20,
    ColorButtonface = 1u << 21,
    ColorButtonpushed = 1u << 22,
    AlignCenter = 1u << 23,
    AlignRight = 1u << 24,
    VerticalCenter = 1u << 25,
    KerningFitSpacing = 1u << 26,
    ElementDisabled = 1u << 27,
    ElementHidden = 1u << 28,
    PentaCursor = 1u << 29,
    Outlined = 1u << 30,
    NeedsNextElement = 1u << 31,
}

/** Font tables and colour translations from engine/render/text_render.cpp. */
internal static class NativeUiFonts
{
    // GameFontTables order: GameFont12, GameFont24, GameFont30, GameFont42, GameFont46, FontSizeDialog.
    private static readonly int[] Sizes = [12, 24, 30, 42, 46, 22];
    private static readonly int[] LineHeights = [12, 26, 38, 42, 50, 22];
    private static readonly int[] BaseLineOffsets = [-3, -2, -3, -6, -7, 3];

    internal static bool Has(NativeUiFlags flags, NativeUiFlags any) => (flags & any) != 0;

    /** GetFontSizeFromUiFlags: the font sheet size, as in fonts/{size}-{row}. */
    internal static int Size(NativeUiFlags flags) => Sizes[Table(flags)];

    internal static int LineHeight(NativeUiFlags flags) => LineHeights[Table(flags)];

    internal static int BaseLineOffset(NativeUiFlags flags) => BaseLineOffsets[Table(flags)];

    private static int Table(NativeUiFlags flags)
    {
        if (Has(flags, NativeUiFlags.FontSize24)) return 1;
        if (Has(flags, NativeUiFlags.FontSize30)) return 2;
        if (Has(flags, NativeUiFlags.FontSize42)) return 3;
        if (Has(flags, NativeUiFlags.FontSize46)) return 4;
        if (Has(flags, NativeUiFlags.FontSizeDialog)) return 5;
        return 0;
    }

    /** GetColorFromFlags plus ColorTranslations; null draws the base glyph colours. */
    internal static string? Translation(NativeUiFlags flags, bool inGame = false)
    {
        if (Has(flags, NativeUiFlags.ColorWhite)) return "fonts/white.trn";
        if (Has(flags, NativeUiFlags.ColorBlue)) return "fonts/blue.trn";
        if (Has(flags, NativeUiFlags.ColorOrange)) return "fonts/orange.trn";
        if (Has(flags, NativeUiFlags.ColorRed)) return "fonts/red.trn";
        if (Has(flags, NativeUiFlags.ColorBlack)) return "fonts/black.trn";
        if (Has(flags, NativeUiFlags.ColorGold)) return null;
        if (Has(flags, NativeUiFlags.ColorUiGold)) return "fonts/goldui.trn";
        if (Has(flags, NativeUiFlags.ColorUiSilver)) return "fonts/grayui.trn";
        if (Has(flags, NativeUiFlags.ColorUiGoldDark)) return "fonts/golduis.trn";
        if (Has(flags, NativeUiFlags.ColorUiSilverDark)) return "fonts/grayuis.trn";
        if (Has(flags, NativeUiFlags.ColorDialogWhite)) return inGame ? "fonts/gamedialogwhite.trn" : null;
        if (Has(flags, NativeUiFlags.ColorDialogYellow)) return "fonts/gamedialogyellow.trn";
        if (Has(flags, NativeUiFlags.ColorDialogRed)) return "fonts/gamedialogred.trn";
        if (Has(flags, NativeUiFlags.ColorYellow)) return "fonts/yellow.trn";
        if (Has(flags, NativeUiFlags.ColorButtonface)) return "fonts/buttonface.trn";
        if (Has(flags, NativeUiFlags.ColorButtonpushed)) return "fonts/buttonpushed.trn";
        return "fonts/whitegold.trn";
    }
}
