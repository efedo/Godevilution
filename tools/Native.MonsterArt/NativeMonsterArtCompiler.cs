using System.Globalization;
using System.Text;
using System.Text.Json;
using Devilution.Client.PresentationAssets;
using Devilution.Data;
using Devilution.Tools.NativePlayerArt;
using Godevilution.Tools.Archive;

namespace Devilution.Tools.NativeMonsterArt;

public sealed record NativeMonsterImportOptions(string SourceRoot, string TextDataRoot,
    IReadOnlyList<string> ProfileDirectories, string OutputRoot, NativeArchiveSource? Archive = null);
public sealed record NativeMonsterImportResult(string OutputDirectory, string PackId, int ClipCount, IReadOnlyList<string> MissingAssets);

/** Imports only profile population types; the player importer owns the shared CL2 decoder and PNG writer. */
public static class NativeMonsterArtCompiler
{
    public const string CatalogFileName = NativeMonsterCatalogFormat.FileName;
    public const long MaximumPackPixels = 2L * 1024 * 1024 * 1024;
    private sealed record Monster(string Symbol, string Suffix, string Translation, int Width, int[] Frames, int[] Rates, bool Special);

    public static NativeMonsterImportResult Import(NativeMonsterImportOptions options)
        => Import(options, NativeMonsterArtProfiles.Load(options.ProfileDirectories));

    internal static NativeMonsterImportResult Import(NativeMonsterImportOptions options, NativeMonsterProfileSelection selection)
    {
        var output = Path.GetFullPath(options.OutputRoot);
        if (Directory.Exists(output) || File.Exists(output)) throw new IOException($"Output root already exists: {output}");
        var monsters = TsvTable.Parse("monsters/monstdat.tsv", File.ReadAllText(Path.Combine(options.TextDataRoot, "monsters", "monstdat.tsv"))).Rows
            .Select(row => new Monster(row.Required("_monster_id"), SourcePart(row.Required("assetsSuffix")),
                row["trnFile"], row.RequiredInt32("width"), Six(row.Required("frames[6]"), 0, 64),
                Six(row.Required("rate[6]"), 1, 64), row.RequiredBoolean("hasSpecial"))).ToArray();
        var uniques = TsvTable.Parse("monsters/unique_monstdat.tsv", File.ReadAllText(Path.Combine(options.TextDataRoot, "monsters", "unique_monstdat.tsv"))).Rows.ToArray();
        if (monsters.Length is < 1 or > 512 || selection.Types.Count is < 1 or > 1024
            || selection.Bindings.Count is < 1 or > 4096 || selection.UniqueTypes.Count > 1024)
            throw new InvalidDataException("Monster metadata/profile selection exceeds its bounds.");
        foreach (var type in selection.Types)
            if ((uint)type.Type >= monsters.Length || monsters[type.Type].Width is < 1 or > 512
                || type.Location is not ("town" or "cathedral" or "catacombs")) throw new InvalidDataException("Invalid selected native monster type.");
        foreach (var unique in selection.UniqueTypes)
            if ((uint)unique.UniqueType >= uniques.Length || (uint)unique.Type >= monsters.Length
                || uniques[unique.UniqueType].Required("type") != monsters[unique.Type].Symbol
                || !selection.Types.Contains(new(unique.Type, unique.Location))) throw new InvalidDataException("Unique monster metadata does not match its population type.");
        var sources = new SortedDictionary<string, NativeMonsterSourceHash>(StringComparer.Ordinal);
        var missing = new SortedSet<string>(StringComparer.Ordinal);
        var palettes = new Dictionary<string, NativePlayerPalette>();
        var clips = new List<NativeMonsterClipData>(); var atlases = new List<NativeMonsterAtlas>();
        var atlasByHash = new Dictionary<string, int>(StringComparer.Ordinal);
        long pixels = 0;
        var parent = Path.GetDirectoryName(output)!; Directory.CreateDirectory(parent);
        var staging = Path.Combine(parent, $".{Path.GetFileName(output)}.staging-{Guid.NewGuid():N}");
        Directory.CreateDirectory(Path.Combine(staging, "sprites"));
        try {
            // Runtime reads PNG bytes with FileAccess; editor texture imports only duplicate this large pack.
            File.WriteAllText(Path.Combine(staging, ".gdignore"), string.Empty);
            foreach (var path in new[] { "monsters/monstdat.tsv", "monsters/unique_monstdat.tsv" })
                sources.Add(path, new(path, NativeMonsterCatalogFormat.Sha256(File.ReadAllBytes(Path.Combine(options.TextDataRoot, path)))));
            var stoneTrn = Translation("plrgfx/stone.trn", baseTranslation: false, optional: false)!;
            foreach (var group in selection.Types.OrderBy(t => t.Type).ThenBy(t => t.Location, StringComparer.Ordinal).GroupBy(t => t.Type)) {
                var type = group.Key; var monster = monsters[type];
                // Native never spawns Worm types; the original archive intentionally has no Worm sheets.
                var optional = type is >= 56 and <= 59;
                if (selection.Definitions.TryGetValue(type, out var declared)
                    && (declared.Width != monster.Width || declared.HasSpecial != monster.Special
                        || !declared.Frames.SequenceEqual(monster.Frames) || !declared.Rates.SequenceEqual(monster.Rates)))
                    throw new InvalidDataException($"monstdat animation metadata disagrees with the compiled population for type {type}.");
                for (var graphic = 0; graphic < (monster.Special ? 6 : 5); graphic++) {
                    if (monster.Frames[graphic] == 0) continue;
                    var sourcePath = $"monsters/{monster.Suffix}{"nwahds"[graphic]}.cl2";
                    if (Read(sourcePath, optional) is not { } bytes) continue;
                    NativeCl2Sheet decoded;
                    try { decoded = monster.Symbol == "MT_GOLEM" && graphic is 4 or 5
                        ? NativeCl2SpriteSheetDecoder.DecodeSingleDirection(bytes, monster.Width, monster.Frames[graphic], allowAdditionalFrames: true)
                        : NativeCl2SpriteSheetDecoder.Decode(bytes, monster.Width, monster.Frames[graphic], allowAdditionalFrames: true); }
                    catch (InvalidDataException error) { throw new InvalidDataException($"{sourcePath}: {error.Message}", error); }
                    // Some original sheets store unused trailing frames (for example an eight-frame sheet with a six-frame cycle).
                    // Native anim.frames limits the cursor; publish exactly that cycle after validating the complete source.
                    var sheet = new NativeCl2Sheet(decoded.Directions.Select(d => (IReadOnlyList<NativeCl2Frame>)d.Take(monster.Frames[graphic]).ToArray()).ToArray());
                    byte[]? baseTrn = null;
                    // Bestiary::InitMonsterTRN: counsellor Walk bypasses the base remap.
                    if (!string.IsNullOrEmpty(monster.Translation)
                        && !(graphic == 1 && monster.Symbol is "MT_COUNSLR" or "MT_MAGISTR" or "MT_CABALIST" or "MT_ADVOCATE")) {
                        baseTrn = Translation($"monsters/{SourcePart(monster.Translation)}.trn", baseTranslation: true, optional);
                        if (baseTrn is null) continue;
                    }
                    foreach (var binding in group) {
                        WriteVariant(null, null, binding.Location);
                        WriteVariant(null, stoneTrn, binding.Location, petrified: true);
                        foreach (var unique in selection.UniqueTypes.Where(u => u.Type == type && u.Location == binding.Location)) {
                            var path = $"monsters/monsters/{SourcePart(uniques[unique.UniqueType].Required("trn"))}.trn";
                            if (Translation(path, baseTranslation: false, optional) is { } uniqueTrn) WriteVariant(unique.UniqueType, uniqueTrn, binding.Location);
                        }
                    }

                    void WriteVariant(int? unique, byte[]? uniqueTrn, string location, bool petrified = false)
                    {
                        if (!palettes.TryGetValue(location, out var palette)) {
                            var path = location switch { "town" => "levels/towndata/town.pal", "cathedral" => "levels/l1data/l1_1.pal", _ => "levels/l2data/l2_1.pal" };
                            palettes.Add(location, palette = NativePlayerPalette.Parse(Read(path, optional: false)!, path));
                        }
                        var png = NativePlayerArtPng.EncodeAtlas(sheet, palette, baseTrn is null ? (ReadOnlyMemory<byte>?)null : new ReadOnlyMemory<byte>(baseTrn),
                            uniqueTrn is null ? (ReadOnlyMemory<byte>?)null : new ReadOnlyMemory<byte>(uniqueTrn));
                        var cellWidth = sheet.Directions.SelectMany(d => d).Max(f => f.Width);
                        var cellHeight = sheet.Directions.SelectMany(d => d).Max(f => f.Height);
                        var width = checked(cellWidth * monster.Frames[graphic]); var height = checked(cellHeight * 8);
                        var hash = NativeMonsterCatalogFormat.Sha256(png);
                        if (!atlasByHash.TryGetValue(hash, out var atlasId)) {
                            atlasId = atlases.Count; pixels = checked(pixels + (long)width * height);
                            if (pixels > MaximumPackPixels || atlasId >= 2048) throw new InvalidDataException($"Native monster atlas pack exceeds its pixel/count bound: {pixels} pixels, {atlasId} atlases, type {type}, graphic {graphic}, unique {unique}, family {location}.");
                            var path = $"sprites/{atlasId}.png"; File.WriteAllBytes(Path.Combine(staging, path), png);
                            atlases.Add(new(atlasId, path, width, height, hash)); atlasByHash.Add(hash, atlasId);
                        }
                        var regions = new List<NativeMonsterFrameRegion>();
                        for (var direction = 0; direction < 8; direction++)
                            for (var frame = 0; frame < monster.Frames[graphic]; frame++) {
                                var raster = sheet.Directions[direction][frame];
                                regions.Add(new(direction, frame, frame * cellWidth, direction * cellHeight + cellHeight - raster.Height,
                                    raster.Width, raster.Height, -(monster.Width / 2), 1 - raster.Height));
                            }
                        clips.Add(new(type, unique, location, graphic + 1, monster.Width, monster.Frames[graphic], monster.Rates[graphic], atlasId, regions, petrified));
                        // MonsterIdle/startStand use the Walk cycle for a Golem, whose Stand count is zero.
                        if (monster.Symbol == "MT_GOLEM" && graphic == 1)
                            clips.Add(new(type, unique, location, 1, monster.Width, monster.Frames[graphic], monster.Rates[graphic], atlasId, regions, petrified));
                    }
                }
            }
            var data = new NativeMonsterCatalogData(NativeMonsterCatalogFormat.SchemaVersion, "", selection.Bindings,
                sources.Values.ToArray(), atlases, clips, missing.ToArray());
            data = data with { PackId = NativeMonsterCatalogFormat.PackId(data) };
            var json = JsonSerializer.SerializeToUtf8Bytes(data, NativeMonsterCatalogFormat.Json);
            if (json.Length > 64 * 1024 * 1024) throw new InvalidDataException("Native monster catalog exceeds its document bound.");
            File.WriteAllBytes(Path.Combine(staging, CatalogFileName), json);
            Directory.Move(staging, output);
            return new(output, data.PackId, clips.Count, data.MissingAssets);
        } finally {
            if (Directory.Exists(staging)) Directory.Delete(staging, recursive: true);
        }

        byte[]? Read(string path, bool optional)
        {
            NativeArchiveSource.ToArchiveName(path);
            var file = Path.Combine(options.SourceRoot, path);
            if (!(options.Archive?.Exists(path) ?? File.Exists(file))) {
                if (!optional) throw new InvalidDataException($"Required monster art source is missing: {path}");
                missing.Add(path); return null;
            }
            var length = options.Archive?.Length(path) ?? new FileInfo(file).Length;
            if (length is < 1 or > NativeCl2SpriteSheetDecoder.MaximumInputBytes) throw new InvalidDataException($"Monster art input size is invalid: {path}");
            var bytes = options.Archive?.Read(path) ?? File.ReadAllBytes(file);
            sources[path] = new(path, NativeMonsterCatalogFormat.Sha256(bytes)); return bytes;
        }
        byte[]? Translation(string path, bool baseTranslation, bool optional)
        {
            var bytes = Read(path, optional);
            if (bytes is null) return null;
            if (bytes.Length != 256) throw new InvalidDataException($"Monster TRN must contain exactly 256 bytes: {path}");
            if (baseTranslation) for (var i = 0; i < bytes.Length; i++) if (bytes[i] == 255) bytes[i] = 0;
            return bytes;
        }
    }

    private static string SourcePart(string value)
    {
        var path = value.Replace('\\', '/');
        if (!NativeMonsterCatalogFormat.IsPath(path)) throw new InvalidDataException($"Unsafe native monster source path: {value}");
        return path;
    }
    private static int[] Six(string value, int minimum, int maximum)
    {
        var parts = value.Split(',');
        if (parts.Length != 6) throw new InvalidDataException("Monster animation metadata requires six bounded values.");
        var values = new int[6];
        for (var index = 0; index < parts.Length; index++)
            if (!int.TryParse(parts[index], NumberStyles.Integer, CultureInfo.InvariantCulture, out values[index])
                || values[index] < minimum || values[index] > maximum)
                throw new InvalidDataException("Monster animation metadata requires six bounded values.");
        return values;
    }
}
