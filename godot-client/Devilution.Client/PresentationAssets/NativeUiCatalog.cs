using System.Collections.Frozen;
using System.Globalization;
using System.Text;
using System.Text.Json;
using static Devilution.Client.PresentationAssets.NativeUiCatalogFormat;

namespace Devilution.Client.PresentationAssets;

/** Validated UI art, palettes and glyphs are independent of the server content manifest. */
public sealed class NativeUiCatalog
{
    public NativeUiCatalogData Data { get; }
    public bool HasHudMetadata => Data.Automaps is not null && Data.HudLabels is not null;
    private readonly FrozenDictionary<string, NativeUiSheet> sheets;
    private readonly FrozenDictionary<string, NativeUiPalette> palettes;
    private readonly FrozenDictionary<string, NativeUiTranslation> translations;
    private readonly FrozenDictionary<int, NativeUiFontMetrics> fonts;

    private NativeUiCatalog(NativeUiCatalogData data)
    {
        Data = data;
        sheets = data.Sheets.ToFrozenDictionary(value => value.Id, StringComparer.Ordinal);
        palettes = data.Palettes.ToFrozenDictionary(value => value.Id, StringComparer.Ordinal);
        translations = data.Translations.ToFrozenDictionary(value => value.Id, StringComparer.Ordinal);
        fonts = data.Fonts.ToFrozenDictionary(value => value.Size);
    }

    public bool TryGetSheet(string id, out NativeUiSheet sheet) => sheets.TryGetValue(id, out sheet!);
    public bool TryGetFont(int size, out NativeUiFontMetrics metrics) => fonts.TryGetValue(size, out metrics!);
    public NativeUiAutomapData? Automap(uint level) => Data.Automaps?.FirstOrDefault(map => map.Family == NativeAutomapTables.FamilyFor(level));
    /** By native SpellID. */
    public NativeUiSpellInfo? SpellInfo(uint spellId)
        => Data.HudLabels?.Spells is { } spells && spellId > 0 && spellId <= spells.Count
            ? spells[(int)spellId - 1] : null;

    public uint? NextLevelExperience(uint level)
        => Data.HudLabels is { } labels && level > 0 && level < labels.NextLevelExperience.Count
            ? labels.NextLevelExperience[(int)level - 1] : null;

    public string? QuestTitle(uint quest)
        => Data.HudLabels is { } labels && quest >= 3001 && quest - 3001 < labels.QuestTitles.Count
            ? labels.QuestTitles[(int)(quest - 3001)] : null;

    public ReadOnlyMemory<byte> Palette(string id) => palettes.TryGetValue(id, out var palette) ? palette.Rgb : default;
    public ReadOnlyMemory<byte> Translation(string id) => translations.TryGetValue(id, out var translation) ? translation.Indices : default;

    /** text_render.cpp FontStack uses the language glyph when its width is nonzero. */
    public NativeUiGlyph? Glyph(int size, int codepoint, string? language = null)
    {
        if (!Rune.IsValid(codepoint) || codepoint is '\n' or 0x200B || !fonts.ContainsKey(size))
            return null;

        var key = string.Create(CultureInfo.InvariantCulture, $"{size}-{codepoint >> 8:x2}");
        var index = codepoint & 0xff;
        if (language is not null && sheets.TryGetValue($"fonts/{language}/{key}", out var localized)
            && localized.Frames[index].Width != 0)
            return new(localized, localized.Frames[index]);
        if (sheets.TryGetValue($"fonts/{key}", out var sheet))
            return new(sheet, sheet.Frames[index]);
        return sheets.TryGetValue(string.Create(CultureInfo.InvariantCulture, $"fonts/{size}-00"), out sheet)
            ? new(sheet, sheet.Frames['?']) : null;
    }

    public static bool TryParse(ReadOnlyMemory<byte> json, out NativeUiCatalog? catalog, out string error)
    {
        catalog = null;
        error = string.Empty;
        try {
            if (json.Length is < 1 or > MaximumDocumentBytes)
                throw new InvalidDataException("Native UI catalog exceeds its size bound.");
            using var parsed = JsonDocument.Parse(json, new JsonDocumentOptions { MaxDepth = 16 });
            RejectDuplicateProperties(parsed.RootElement);
            var data = parsed.Deserialize<NativeUiCatalogData>(Json) ?? throw new InvalidDataException("Missing native UI catalog.");
            Validate(data);
            catalog = new(data);
            return true;
        } catch (Exception exception) when (exception is InvalidDataException or JsonException or ArgumentException) {
            error = exception.Message;
            return false;
        }
    }

    private static void Validate(NativeUiCatalogData data)
    {
        if (data.SchemaVersion != SchemaVersion || data.Sources is not { Count: > 0 and <= 1024 }
            || data.Palettes is not { Count: > 0 and <= 128 } || data.Translations is not { Count: <= 128 }
            || data.Sheets is not { Count: > 0 and <= 512 } || data.Fonts is not { Count: <= 6 })
            throw new InvalidDataException("Invalid native UI catalog schema or bounds.");

        var sources = new HashSet<string>(StringComparer.Ordinal);
        foreach (var source in data.Sources)
            if (source is null || !IsSafePath(source.Path) || !sources.Add(source.Path)
                || !NativeSpriteCatalogFormat.IsHash(source.Sha256))
                throw new InvalidDataException("Invalid or duplicate native UI source identity.");

        var palettes = new HashSet<string>(StringComparer.Ordinal);
        foreach (var palette in data.Palettes)
            if (palette is null || !IsSafePath(palette.Id) || !sources.Contains(palette.Id)
                || !palettes.Add(palette.Id) || palette.Rgb is not { Length: 768 })
                throw new InvalidDataException("Invalid or duplicate native UI palette.");

        var translations = new HashSet<string>(StringComparer.Ordinal);
        foreach (var translation in data.Translations)
            if (translation is null || !IsSafePath(translation.Id) || !sources.Contains(translation.Id)
                || !translations.Add(translation.Id) || translation.Indices is not { Length: 256 })
                throw new InvalidDataException("Invalid or duplicate native UI translation.");

        var ids = new HashSet<string>(StringComparer.Ordinal);
        var paths = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
        long pixels = 0;
        foreach (var sheet in data.Sheets) {
            if (sheet is null || !IsSafePath(sheet.Id) || !ids.Add(sheet.Id) || !sources.Contains(sheet.Source)
                || !palettes.Contains(sheet.Palette) || sheet.Frames is not { Count: > 0 and <= MaximumFrames }
                || sheet.Atlas is not { } atlas || !IsSafePath(atlas.Path) || !paths.Add(atlas.Path)
                || !atlas.Path.StartsWith("atlases/", StringComparison.Ordinal) || !atlas.Path.EndsWith(".idx", StringComparison.Ordinal)
                || atlas.Width is < 1 or > MaximumDimension || atlas.Height is < 1 or > MaximumDimension
                || (long)atlas.Width * atlas.Height > MaximumAtlasPixels
                || atlas.ByteLength is < 1 or > MaximumAtlasBytes || !NativeSpriteCatalogFormat.IsHash(atlas.Sha256))
                throw new InvalidDataException($"Invalid native UI sheet or atlas '{sheet?.Id}'.");
            pixels += (long)atlas.Width * atlas.Height;
            if (pixels > MaximumPackPixels)
                throw new InvalidDataException("Native UI pack exceeds its decoded pixel bound.");

            var isFont = sheet.Id.StartsWith("fonts/", StringComparison.Ordinal);
            if (isFont && sheet.Frames.Count != 256)
                throw new InvalidDataException($"Native font page '{sheet.Id}' must contain 256 glyphs.");
            foreach (var frame in sheet.Frames)
                if (frame is null || frame.X < 0 || frame.Y < 0 || frame.Width < 0 || (!isFont && frame.Width == 0)
                    || frame.Height < 0 || (frame.Width > 0 && frame.Height == 0) || frame.Height > MaximumDimension
                    || (long)frame.X + frame.Width > atlas.Width || (frame.Width > 0 && (long)frame.Y + frame.Height > atlas.Height))
                    throw new InvalidDataException($"Invalid native UI frame rectangle in '{sheet.Id}'.");
        }

        var sizes = new HashSet<int>();
        foreach (var font in data.Fonts)
            if (font is null || font.Size is not (12 or 22 or 24 or 30 or 42 or 46) || !sizes.Add(font.Size)
                || font.LineHeight <= 0 || font.TallLineHeight < font.LineHeight || font.TallLineHeight > 128
                || font.BaselineOffset is < -128 or > 128 || font.Spacing is < 0 or > 32
                || !ids.Contains(string.Create(CultureInfo.InvariantCulture, $"fonts/{font.Size}-00")))
                throw new InvalidDataException("Invalid native UI font metrics or missing base glyphs.");
        if (data.Automaps is { } maps) {
            var families = new HashSet<int>();
            foreach (var map in maps) {
                if (map is null || map.Family is < 0 or > 4 || !families.Add(map.Family)
                    || map.Source != NativeAutomapTables.AmpPath(map.Family) || !sources.Contains(map.Source)
                    || map.Definitions is not { Length: NativeAutomapTables.DefinitionBytes }
                    || map.Definitions[0] != 0 || map.Definitions[1] != 0
                    || (map.Family == 0
                        ? map.TownTiles is not { Length: NativeAutomapTables.CellCount } || !sources.Contains(NativeAutomapTables.TownLayoutPath)
                        : map.TownTiles is not null))
                    throw new InvalidDataException("Invalid native automap catalog entry.");
                for (var i = 0; i < map.Definitions.Length; i += 2)
                    if (map.Definitions[i] > (byte)NativeMapType.PentagramOpen)
                        throw new InvalidDataException("Invalid native automap tile type.");
            }
            if (families.Count != 5) throw new InvalidDataException("The native automap catalog requires all five families.");
        }
        if (data.HudLabels is { } labels) {
            if (labels.NextLevelExperience is not { Count: 50 }
                || labels.NextLevelExperience.Zip(labels.NextLevelExperience.Skip(1)).Any(pair => pair.First >= pair.Second)
                || labels.QuestTitles is not { Count: > 0 and <= 64 }
                || labels.QuestTitles.Any(title => string.IsNullOrWhiteSpace(title) || title.Length > 128)
                || !sources.Contains("txtdata/Experience.tsv") || !sources.Contains("txtdata/quests/questdat.tsv")
                || labels.Spells is { } spells && (!sources.Contains("txtdata/spells/spelldat.tsv")
                    || spells.Count is < 1 or > 64
                    || spells.Any(spell => spell.Mana is < 0 or > 255 || spell.ManaAdjustment is < 0 or > 255
                        || spell.MinimumMana is < 0 or > 255)))
                throw new InvalidDataException("Invalid native HUD label metadata.");
        }
        if (data.PackId != PackId(data))
            throw new InvalidDataException("Native UI catalog identity does not match its contents.");
    }

    private static bool IsSafePath(string? path) => path is not null && NativeSpriteCatalogFormat.IsPath(path)
        && path.All(value => value is >= 'a' and <= 'z' or >= 'A' and <= 'Z' or >= '0' and <= '9' or '/' or '-' or '_' or '.')
        && path.Split('/').All(part => !part.EndsWith('.'));

    private static void RejectDuplicateProperties(JsonElement element)
    {
        if (element.ValueKind == JsonValueKind.Object) {
            var names = new HashSet<string>(StringComparer.Ordinal);
            foreach (var property in element.EnumerateObject()) {
                if (!names.Add(property.Name)) throw new InvalidDataException($"Duplicate native UI property '{property.Name}'.");
                RejectDuplicateProperties(property.Value);
            }
        } else if (element.ValueKind == JsonValueKind.Array) {
            foreach (var child in element.EnumerateArray()) RejectDuplicateProperties(child);
        }
    }
}
