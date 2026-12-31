using Devilution.Client.PresentationAssets;
using Godot;

namespace Devilution.Client;

/**
 * Draws native menu sprites and DrawString text with pixel positions from the private UI pack.
 * Each glyph is a CLX frame of fonts/{size}-{row}, recoloured by the colour translation of its UiFlags.
 */
internal sealed class NativeMenuPainter
{
    private readonly NativeUiAssets assets;
    private readonly NativeUiGlyphCache glyphs;
    private readonly NativeUiTextRunCache runs = new();
    private readonly HashSet<string> reported = [];

    public NativeMenuPainter(NativeUiAssets assets)
    {
        this.assets = assets;
        glyphs = new NativeUiGlyphCache(Resolve);
        RefreshLanguage();
    }

    public NativeUiAssets Assets => assets;
    /** The logical palette of the current background, as DiabloUI sets the system palette. */
    public string Palette { get; set; } = NativeUiCatalogFormat.MenuPalette;
    /** ColorDialogWhite maps to the in-game dialog translation once the game runs. */
    public bool InGame { get; set; }

    public int FrameCount(string sheet)
        => assets.Catalog is { } catalog && catalog.TryGetSheet(sheet, out var data) ? data.Frames.Count : 0;

    public (int Width, int Height) FrameSize(string sheet, int frame)
    {
        if (assets.Catalog is not { } catalog || !catalog.TryGetSheet(sheet, out var data) || (uint)frame >= data.Frames.Count)
            return (0, 0);
        return (data.Frames[frame].Width, data.Frames[frame].Height);
    }

    /** Fails with the missing sheet names and the pack diagnostic; the Debug fallback belongs to the caller. */
    public void RequireArt(IReadOnlyList<string> missing)
    {
        if (missing.Count == 0) return;
        throw new InvalidOperationException(
            $"Native menu art is missing: {string.Join(", ", missing)}. {assets.Diagnostic ?? "Check the native UI pack."}");
    }

    public NativeUiGlyphMetrics Metrics(int size) => glyphs.Metrics(size);

    /** Reads the locale once; canvases call it on NOTIFICATION_TRANSLATION_CHANGED. Metrics and glyphs then agree. */
    public void RefreshLanguage()
    {
        if (glyphs.SetLanguage(TranslationServer.GetLocale().Split('_', '-')[0].ToLowerInvariant()))
            runs.Clear();
    }

    public string TruncateToWidth(string text, int width, int size) => runs.TruncateToWidth(text, width, Metrics(size));

    private NativeUiGlyphEntry? Resolve(int size, string? language, int codepoint)
    {
        if (assets.Catalog is not { } catalog) return null;
        if (codepoint == '\n') {
            // CurrentFont measures the newline glyph of row 00 while breaking lines.
            var sheet = $"fonts/{size}-00";
            return catalog.TryGetSheet(sheet, out var data)
                ? new NativeUiGlyphEntry(sheet, '\n', new(data.Frames['\n'].Width, data.Frames['\n'].Height)) : null;
        }
        if (catalog.Glyph(size, codepoint, language) is not { } glyph) return null;
        var index = codepoint & 0xff;
        if (!ReferenceEquals(glyph.Sheet.Frames[index], glyph.Frame)) index = '?';
        return new NativeUiGlyphEntry(glyph.Sheet.Id, index, new(glyph.Frame.Width, glyph.Frame.Height));
    }

    /** RenderClxSprite: top-left placement, cut at the DrawString clip edges when given. */
    public bool DrawSprite(CanvasItem canvas, string sheet, int frame, int x, int y, string? translation = null,
        int clipRight = int.MaxValue, int clipBottom = int.MaxValue)
    {
        if (!assets.TryGetFrame(sheet, frame, out var texture, out var region, Palette, translation)) {
            Report(sheet, frame);
            return false;
        }
        var width = NativeUiRect.ClipLength((int)region.Size.X, x, clipRight);
        var height = NativeUiRect.ClipLength((int)region.Size.Y, y, clipBottom);
        if (width <= 0 || height <= 0) return true;
        canvas.DrawTextureRectRegion(texture, new Rect2(x, y, width, height), new Rect2(region.Position, new Vector2(width, height)));
        return true;
    }

    /** ClxDraw: the anchor is the bottom-left pixel. */
    public void DrawClx(CanvasItem canvas, string sheet, int frame, NativeClxAnchor anchor)
    {
        var (_, height) = FrameSize(sheet, frame);
        DrawSprite(canvas, sheet, frame, anchor.X, anchor.Top(height));
    }

    public void Fill(CanvasItem canvas, NativeUiRect rect, int paletteIndex)
        => canvas.DrawRect(new Rect2(rect.X, rect.Y, rect.Width, rect.Height), assets.PaletteColor(Palette, paletteIndex));

    /** DrawString with the native text options. Returns the laid-out run for callers that need positions. */
    public NativeUiTextRun DrawText(CanvasItem canvas, string text, NativeUiRect rect, NativeUiFlags flags, int surfaceWidth,
        int surfaceHeight, int spacing = 1, int lineHeight = -1, int cursorPosition = -1, int highlightBegin = 0,
        int highlightEnd = 0, ulong ticks = 0)
    {
        var size = NativeUiFonts.Size(flags);
        var run = runs.Layout(text, rect, flags, Metrics(size), surfaceWidth, surfaceHeight, spacing, lineHeight,
            cursorPosition, highlightBegin, highlightEnd, FrameSize(NativeMenuArt.PentSpn2, 0).Width);
        var translation = NativeUiFonts.Translation(flags, InGame);
        var outlined = (flags & NativeUiFlags.Outlined) != 0;
        foreach (var highlight in run.Highlights)
            Fill(canvas, Clip(highlight, run), NativeMenuEdit.HighlightColor);
        foreach (var glyph in run.Glyphs)
            DrawGlyph(canvas, size, glyph.Codepoint, glyph.X, glyph.Y, translation, run, outlined);
        if (run.Caret is { } caret && NativeMenuAnimation.CaretVisible(ticks))
            DrawGlyph(canvas, size, '|', caret.X, caret.Y, translation, run);
        if (run.PentaCursor is { } pent) {
            var frame = NativeMenuAnimation.PentSpinFrame(ticks);
            var (_, height) = FrameSize(NativeMenuArt.PentSpn2, frame);
            var anchor = new NativeClxAnchor(pent.X, pent.Y);
            DrawSprite(canvas, NativeMenuArt.PentSpn2, frame, anchor.X, anchor.Top(height), null, run.ClipRight, run.ClipBottom);
        }
        return run;
    }

    private void DrawGlyph(CanvasItem canvas, int size, int codepoint, int x, int y, string? translation, NativeUiTextRun run,
        bool outlined = false)
    {
        if (glyphs.Glyph(size, codepoint) is not { } glyph || glyph.Size.Width == 0) return;
        if (outlined) DrawOutline(canvas, glyph.Sheet, glyph.Frame, x, y, run.ClipRight, run.ClipBottom);
        DrawSprite(canvas, glyph.Sheet, glyph.Frame, x, y, translation, run.ClipRight, run.ClipBottom);
    }

    private static readonly (int X, int Y)[] OutlineOffsets = [(-1, 0), (1, 0), (0, -1), (0, 1)];

    /** DrawFont's ClxDrawOutlineSkipColorZero: colour 0 on the four neighbours of every pixel not of index 0. */
    private void DrawOutline(CanvasItem canvas, string sheet, int frame, int x, int y, int clipRight, int clipBottom)
    {
        if (!assets.TryGetFrame(sheet, frame, out var texture, out var region, Palette, null, skipIndexZero: true)) return;
        var color = assets.PaletteColor(Palette, 0);
        foreach (var (dx, dy) in OutlineOffsets) {
            var width = NativeUiRect.ClipLength((int)region.Size.X, x + dx, clipRight);
            var height = NativeUiRect.ClipLength((int)region.Size.Y, y + dy, clipBottom);
            if (width <= 0 || height <= 0) continue;
            // Modulating by the colour paints every opaque texel in it; palette entry 0 is black.
            canvas.DrawTextureRectRegion(texture, new Rect2(x + dx, y + dy, width, height),
                new Rect2(region.Position, new Vector2(width, height)), color);
        }
    }

    private static NativeUiRect Clip(NativeUiRect rect, NativeUiTextRun run)
        => rect with { Width = Math.Max(0, Math.Min(rect.Width, run.ClipRight - rect.X)), Height = Math.Max(0, Math.Min(rect.Height, run.ClipBottom - rect.Y)) };

    private void Report(string sheet, int frame)
    {
        if (reported.Add($"{sheet}#{frame}"))
            GD.PushError($"Native menu art '{sheet}' frame {frame} is missing. {assets.Diagnostic}");
    }
}
