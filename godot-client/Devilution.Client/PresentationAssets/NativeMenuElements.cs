namespace Devilution.Client.PresentationAssets;

/** The 640x480 DiabloUI surface. Native centres it in the window; this canvas is that UI rectangle. */
internal static class NativeMenuCanvasLayout
{
    internal const int Width = 640;
    internal const int Height = 480;
    internal const string Logo = "ui_art/smlogo";
    internal const string Cursor = "ui_art/cursor";

    /** UiAddBackground: the widescreen variant first, both centred at the top of the UI rectangle. */
    internal static IEnumerable<NativeMenuImage> Background(string sheet, bool hasWidescreen)
    {
        if (hasWidescreen)
            yield return new NativeMenuImage(sheet + "w", new(0, 0, 0, 0), NativeUiFlags.AlignCenter);
        yield return new NativeMenuImage(sheet, new(0, 0, 0, 0), NativeUiFlags.AlignCenter);
    }

    /** UiAddLogo: ui_art/smlogo, 15 frames at 60 ms, centred. */
    internal static NativeMenuImage AddLogo(int y = 0)
        => new(Logo, new(0, y, 0, 0), NativeUiFlags.AlignCenter, NativeMenuAnimation.LogoFrames);
}

/** UiItemBase: a rectangle and UiFlags. Hidden or disabled items ignore the mouse. */
internal abstract class NativeMenuElement(NativeUiRect rect, NativeUiFlags flags)
{
    public NativeUiRect Rect { get; protected set; } = rect;
    public NativeUiFlags Flags { get; set; } = flags;
    public bool IsHidden => NativeUiFonts.Has(Flags, NativeUiFlags.ElementHidden);
    public bool IsNotInteractive => NativeUiFonts.Has(Flags, NativeUiFlags.ElementHidden | NativeUiFlags.ElementDisabled);
    public void Hide() => Flags |= NativeUiFlags.ElementHidden;
    public void Show() => Flags &= ~NativeUiFlags.ElementHidden;
}

/** UiImageClx or, with Frames > 1, UiImageAnimatedClx (60 ms frames). AlignCenter centres in Rect.Width or 640. */
internal sealed class NativeMenuImage(string sheet, NativeUiRect rect, NativeUiFlags flags = NativeUiFlags.None,
    int frames = 1, int frame = 0, string? palette = null) : NativeMenuElement(rect, flags)
{
    public string Sheet { get; set; } = sheet;
    public int Frames { get; } = frames;
    public int Frame { get; set; } = frame;
    public string? Palette { get; } = palette;
    /** The right edge the sprite is cut at, as a subregion (the progress bar fill). */
    public int ClipRight { get; set; } = int.MaxValue;
    public bool Centered => NativeUiFonts.Has(Flags, NativeUiFlags.AlignCenter);

    public int CurrentFrame(ulong ticks) => Frames > 1 ? NativeMenuAnimation.Frame(ticks, Frames) : Frame;

    public int X(int spriteWidth) => Rect.X + (Centered ? NativeMenuAnimation.CenterOffset(spriteWidth, Rect.Width) : 0);
}

/** UiArtText: DrawString with the item's own flags, spacing and line height. */
internal sealed class NativeMenuArtText(string text, NativeUiRect rect, NativeUiFlags flags, int spacing = 1, int lineHeight = -1)
    : NativeMenuElement(rect, flags)
{
    public string Text { get; set; } = text;
    public int Spacing { get; } = spacing;
    public int LineHeight { get; } = lineHeight;
}

/** UiText: dialog text, always drawn with FontSizeDialog. */
internal sealed class NativeMenuDialogText(string text, NativeUiRect rect, NativeUiFlags flags) : NativeMenuElement(rect, flags)
{
    public string Text { get; set; } = text;
    public NativeUiFlags DrawFlags => Flags | NativeUiFlags.FontSizeDialog;
}

/** UiArtTextButton: art text that activates on a left mouse release inside its rectangle. */
internal sealed class NativeMenuArtTextButton(string text, Action activate, NativeUiRect rect, NativeUiFlags flags)
    : NativeMenuElement(rect, flags)
{
    public string Text { get; } = text;
    public void Activate() => activate();
}

/** UiButton: the but_sml dialog button, 110x28 (button.h). */
internal sealed class NativeMenuButton(string text, Action activate, NativeUiRect rect) : NativeMenuElement(rect, NativeUiFlags.None)
{
    internal const int DialogButtonWidth = 110;
    internal const int DialogButtonHeight = 28;
    public string Text { get; } = text;
    public bool IsPressed { get; private set; }
    public void Press() => IsPressed = true;
    public void Release() => IsPressed = false;
    public void Activate() => activate();

    /** RenderButton: text centred in the button, one pixel higher while released. */
    public NativeUiRect TextRect => new(Rect.X, Rect.Y - (IsPressed ? 0 : 1), Rect.Width, Rect.Height);
    public const NativeUiFlags TextFlags = NativeUiFlags.AlignCenter | NativeUiFlags.FontSizeDialog | NativeUiFlags.ColorDialogWhite;
}

internal sealed class NativeMenuListItem(string text, int value = 0, NativeUiFlags flags = NativeUiFlags.None)
{
    public string Text { get; set; } = text;
    public int Value { get; } = value;
    public NativeUiFlags Flags { get; set; } = flags;
    /** DrawStringWithColors format arguments: consecutive parts with their own colours, laid out as Text. */
    public IReadOnlyList<(string Text, NativeUiFlags Color)>? Segments { get; init; }
}

/** UiList: the viewport is the smaller of the requested size and the item count. */
internal sealed class NativeMenuList : NativeMenuElement
{
    private int pressedIndex = -1;

    public NativeMenuList(IReadOnlyList<NativeMenuListItem> items, int viewportMaxSize, int x, int y, int itemWidth,
        int itemHeight, NativeUiFlags flags = NativeUiFlags.None, int spacing = 1)
        : base(new(x, y, itemWidth, itemHeight * Math.Min(viewportMaxSize, items.Count)), flags)
    {
        Items = items;
        ViewportSize = Math.Min(viewportMaxSize, items.Count);
        ItemHeight = itemHeight;
        Spacing = spacing;
    }

    public IReadOnlyList<NativeMenuListItem> Items { get; }
    public int ViewportSize { get; }
    public int ItemHeight { get; }
    public int Spacing { get; }

    public NativeUiRect ItemRect(int i) => new(Rect.X, Rect.Y + ItemHeight * i, Rect.Width, ItemHeight);

    public int IndexAt(int y) => (y - Rect.Y) / ItemHeight;

    /** Render(UiList): the text is inset horizontally by the selector sprite width on both sides. */
    public NativeUiRect TextRect(int i, int selectorWidth)
    {
        var rect = ItemRect(i);
        return new(rect.X + selectorWidth, rect.Y, rect.Width - 2 * selectorWidth, rect.Height);
    }

    public NativeUiFlags ItemFlags(int index) => Flags | Items[index].Flags;

    public bool IsPressed(int index) => pressedIndex == index;
    public void Press(int index) => pressedIndex = index;
    public void Release() => pressedIndex = -1;
}

/** UiScrollbar with scrollbar.h geometry. Arrow and thumb heights come from ui_art/sb_arrow and ui_art/sb_thumb. */
internal sealed class NativeMenuScrollbar(NativeUiRect rect, int arrowHeight = 0, int thumbHeight = 0)
    : NativeMenuElement(rect, NativeUiFlags.None)
{
    internal const int BackgroundWidth = 25;
    internal const int ArrowWidth = 25;
    internal const int ThumbOffsetX = 3;
    // ScrollBarArrowFrame order in ui_art/sb_arrow.
    internal const int UpActiveFrame = 0, UpFrame = 1, DownActiveFrame = 2, DownFrame = 3;

    public int ArrowHeight { get; set; } = arrowHeight;
    public int ThumbHeight { get; set; } = thumbHeight;

    public NativeUiRect UpArrowRect => new(Rect.X, Rect.Y, ArrowWidth, ArrowHeight);
    public NativeUiRect DownArrowRect => new(Rect.X, Rect.Y + Rect.Height - ArrowHeight, ArrowWidth, ArrowHeight);
    public int BarHeight => Rect.Height - 2 * ArrowHeight;
    public NativeUiRect BarRect => new(Rect.X, Rect.Y + ArrowHeight, ArrowWidth, BarHeight);

    public NativeUiRect ThumbRect(int selectedIndex, int numItems)
    {
        var thumbMaxY = BarHeight - ThumbHeight;
        var thumbY = numItems > 1 ? selectedIndex * thumbMaxY / (numItems - 1) : 0;
        return new(Rect.X + ThumbOffsetX, Rect.Y + ArrowHeight + thumbY, Rect.Width - ThumbOffsetX, ThumbHeight);
    }

    /** The background tiles from the bottom of the up arrow to the top of the down arrow. */
    public IEnumerable<int> BackgroundTiles(int tileHeight)
    {
        var top = Rect.Y + ArrowHeight;
        var height = DownArrowRect.Y - top;
        for (var y = 0; tileHeight > 0 && y < height; y += tileHeight)
            yield return top + y;
    }
}

/** UiEdit: a text field with the selector around its rectangle and text inset by {43, 1}. */
internal sealed class NativeMenuEdit(string hint, string value, int maxLength, bool allowEmpty, NativeUiRect rect, NativeUiFlags flags)
    : NativeMenuElement(rect, flags)
{
    internal const int TextInsetX = 43, TextInsetY = 1;
    internal const int HighlightColor = 126;

    public string Hint { get; } = hint;
    public int MaxLength { get; } = maxLength;
    public bool AllowEmpty { get; } = allowEmpty;
    public NativeTextInputState State { get; } = new(value, maxLength);
    public string? Applied { get; private set; }

    public NativeUiRect TextRect => new(Rect.X + TextInsetX, Rect.Y + TextInsetY, Rect.Width - 2 * TextInsetX, Rect.Height - 2 * TextInsetY);

    public void ApplyEdit() => Applied = State.Applied;
}

/** Layout of coloured list-item parts (DrawStringWithColors). */
internal static class NativeMenuSegments
{
    internal const NativeUiFlags ColorMask = NativeUiFlags.ColorUiGold | NativeUiFlags.ColorUiSilver | NativeUiFlags.ColorUiGoldDark
        | NativeUiFlags.ColorUiSilverDark | NativeUiFlags.ColorDialogWhite | NativeUiFlags.ColorDialogYellow
        | NativeUiFlags.ColorDialogRed | NativeUiFlags.ColorYellow | NativeUiFlags.ColorGold | NativeUiFlags.ColorBlack
        | NativeUiFlags.ColorWhite | NativeUiFlags.ColorWhitegold | NativeUiFlags.ColorRed | NativeUiFlags.ColorBlue
        | NativeUiFlags.ColorOrange | NativeUiFlags.ColorButtonface | NativeUiFlags.ColorButtonpushed;

    /** The x step to the next part: the part's glyphs, each followed by the spacing. */
    internal static int Advance(string text, NativeUiGlyphMetrics metrics, int spacing)
        => text.Length == 0 ? 0 : NativeUiTextLayout.LineWidth(text, metrics, spacing) + spacing;
}
