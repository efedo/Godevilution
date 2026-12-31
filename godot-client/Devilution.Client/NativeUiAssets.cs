using Devilution.Client.PresentationAssets;
using Godot;
using FileAccess = Godot.FileAccess;

namespace Devilution.Client;

/** Raw private UI pack loader. Menus and panels choose their logical palette when requesting a frame. */
internal sealed partial class NativeUiAssets
{
    public const string EnvironmentVariable = "GODEVILUTION_NATIVE_UI_PACK";
    private readonly NativeUiPack? pack;
    private readonly Dictionary<(string Sheet, string Palette, string? Translation, bool SkipZero), ImageTexture> textures = [];
    public NativeUiCatalog? Catalog => pack?.Catalog;
    public string? Diagnostic { get; private set; }

    public NativeUiAssets()
    {
        var configured = System.Environment.GetEnvironmentVariable(EnvironmentVariable);
        if (string.IsNullOrWhiteSpace(configured)) {
            Diagnostic = "Native UI art is not configured.";
            return;
        }
        if (!PresentationAssetPath.TryNormalizeResourcePath(configured, out var path, out var error)) {
            Diagnostic = error;
            return;
        }
        try {
            var name = path[(path.LastIndexOf('/') + 1)..];
            pack = NativeUiPack.Open((relative, limit) => {
                if (!PresentationAssetPath.TryCombineResourcePath(path, relative, out var resource, out _)) return null;
                using var file = FileAccess.Open(resource, FileAccess.ModeFlags.Read);
                if (file is null || file.GetLength() == 0 || file.GetLength() > (ulong)limit) return null;
                return file.GetBuffer((long)file.GetLength());
            }, name);
        } catch (InvalidDataException exception) {
            Diagnostic = exception.Message;
        }
    }

    /** The returned texture can be drawn with Region; zero-width font glyphs have metrics only. */
    public bool TryGetFrame(string id, int frame, out Texture2D texture, out Rect2 region,
        string? activePalette = null, string? translation = null, bool skipIndexZero = false)
    {
        texture = null!;
        region = default;
        if (pack is null || !pack.Catalog.TryGetSheet(id, out var sheet) || (uint)frame >= sheet.Frames.Count)
            return false;
        var cell = sheet.Frames[frame];
        if (cell.Width == 0) return false;
        var palette = sheet.UsesActivePalette && activePalette is not null ? activePalette : sheet.Palette;
        var key = (id, palette, translation, skipIndexZero);
        if (!textures.TryGetValue(key, out var atlas)) {
            try {
                var pixels = pack.LoadRgba(id, palette, translation, skipIndexZero);
                using var image = Image.CreateFromData(sheet.Atlas.Width, sheet.Atlas.Height, false, Image.Format.Rgba8, pixels);
                atlas = ImageTexture.CreateFromImage(image);
                textures.Add(key, atlas);
            } catch (InvalidDataException exception) {
                Diagnostic = exception.Message;
                return false;
            }
        }
        texture = atlas;
        region = new Rect2(cell.X, cell.Y, cell.Width, cell.Height);
        return true;
    }

    private (string Id, int Width, int Height, byte[] Pixels)? indexed;

    /** The palette index of a sheet pixel in frame 0's coordinates; null where it is transparent. Keeps one sheet. */
    public Func<int, int, byte?>? SheetIndices(string id)
    {
        if (pack is null || !pack.Catalog.TryGetSheet(id, out var sheet) || sheet.Frames.Count == 0) return null;
        if (indexed?.Id != id) {
            try {
                indexed = (id, sheet.Atlas.Width, sheet.Atlas.Height, pack.LoadIndices(id));
            } catch (InvalidDataException exception) {
                Diagnostic = exception.Message;
                return null;
            }
        }
        var (_, stride, _, pixels) = indexed!.Value;
        var cell = sheet.Frames[0];
        return (x, y) => {
            if ((uint)x >= (uint)cell.Width || (uint)y >= (uint)cell.Height) return null;
            var at = ((cell.Y + y) * stride + cell.X + x) * 2;
            return pixels[at + 1] == 0 ? null : pixels[at];
        };
    }

    /** Drop cached palette variants when leaving a screen or level. */
    public void ClearTextures() => textures.Clear();
}
