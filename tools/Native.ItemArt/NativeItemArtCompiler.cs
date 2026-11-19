using System.Globalization;
using System.Text.RegularExpressions;
using Devilution.Client.PresentationAssets;
using Devilution.Tools.NativeTownerArt;
using Godevilution.Tools.Archive;

namespace Devilution.Tools.NativeItemArt;

public sealed record NativeItemImportOptions(string SourceRoot, string NativeItemsSource, string CursorWidthsFile,
    IReadOnlyList<string> ProfileDirectories, string OutputRoot, NativeArchiveSource? Archive = null);
public sealed record NativeItemImportResult(string OutputDirectory, string PackId);

/** items.cpp InitItemGFX/ItemCAnimTbl and cursor.cpp InitCursor: base Diablo uses 35 floor CELs and objcurs.cel. */
public static class NativeItemArtCompiler
{
    public const string CatalogFileName = "native-item-catalog.json";
    public static NativeItemImportResult Import(NativeItemImportOptions options)
        => Import(options, NativeSpritePackWriter.Bindings(options.ProfileDirectories));
    internal static NativeItemImportResult Import(NativeItemImportOptions o, IReadOnlyList<NativeSpriteBinding> bindings)
    {
        var source = File.ReadAllText(o.NativeItemsSource);
        var names = Regex.Matches(Array("ItemDropNames"), "\"([a-z0-9]+)\"").Select(m => m.Groups[1].Value).ToArray();
        var lengths = Integers(Array("ItemAnimLs")); var mapping = Integers(Array("ItemCAnimTbl"));
        if (names.Length != 43 || lengths.Length != names.Length || mapping.Length != 229 || mapping.Any(i => i < 0 || i >= names.Length))
            throw new InvalidDataException("Native item animation metadata is malformed.");
        var widthBytes = File.ReadAllBytes(o.CursorWidthsFile);
        var widths = File.ReadAllLines(o.CursorWidthsFile).Select(Integer).ToArray();
        if (widths.Length != 179) throw new InvalidDataException("Base objcurs requires its 179 native widths.");
        using var pack = new NativeSpritePackWriter(o.SourceRoot, o.OutputRoot, "items", bindings, o.Archive);
        pack.Track("metadata/items.cpp", File.ReadAllBytes(o.NativeItemsSource)); pack.Track("metadata/objcurs-widths.txt", widthBytes);
        var families = bindings.Select(b => b.Location).Distinct().OrderBy(s => s, StringComparer.Ordinal).ToArray();
        for (var drop = 0; drop < 35; drop++) {
            var path = $"items/{names[drop]}.cel";
            var sheet = NativeTownerCelDecoder.Decode(pack.Read(path), 96, 1, lengths[drop]);
            var outlines = sheet.Directions[0].Select(Outline).ToArray();
            foreach (var family in families) {
                pack.Clip("drop", drop, family, sheet.Directions, [1]);
                pack.Clip("drop-outline", drop, family, [outlines], [1], outline: true);
            }
        }
        var icons = NativeTownerCelDecoder.DecodeList(pack.Read("data/inv/objcurs.cel"), widths);
        for (var cursor = 0; cursor < 168; cursor++) {
            // CURSOR_FIRSTITEM is 12; both the cursor graphic and decoded frame indices are zero-based.
            foreach (var family in families) pack.Clip("icon", cursor, family, [[icons[cursor + 11]]], [0], icon: true);
            // Rune icons are interleaved in objcurs, but InitItemGFX does not load their Hellfire floor art.
            if (mapping[cursor] < 35) pack.Alias("floor", cursor, "drop", mapping[cursor]);
        }
        return new(Path.GetFullPath(o.OutputRoot), pack.Publish(CatalogFileName));
        string Array(string name) {
            var match = Regex.Match(source, "\\b" + name + @"\s*\[[^\]]*\]\s*=\s*\{([^}]+)\}", RegexOptions.Singleline | RegexOptions.CultureInvariant);
            if (!match.Success) throw new InvalidDataException($"Missing native item array {name}.");
            return Regex.Replace(match.Groups[1].Value, @"/\*.*?\*/|//[^\r\n]*", "", RegexOptions.Singleline);
        }
    }
    private static NativeTownerCelFrame Outline(NativeTownerCelFrame frame)
    {
        var mask = NativeItemOutlineRaster.Mask(frame.Indices, frame.Opacity, frame.Width, frame.Height);
        return new(frame.Width + 2, frame.Height + 2, new byte[mask.Length], mask);
    }

    private static int[] Integers(string s) => s.Split(',', StringSplitOptions.RemoveEmptyEntries | StringSplitOptions.TrimEntries)
        .Select(Integer).ToArray();
    private static int Integer(string value) => int.TryParse(value, NumberStyles.None, CultureInfo.InvariantCulture, out var result)
        ? result : throw new InvalidDataException("Invalid integer in native item art metadata.");
}
