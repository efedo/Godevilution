using System.Text.Json;
using Devilution.Client.PresentationAssets;
using Devilution.Data;
using Godevilution.Tools.Archive;

namespace Devilution.Tools.NativeAudio;

public sealed record NativeAudioImportOptions(string TextDataRoot, string OutputRoot, string? ExtractedAudioRoot = null,
    NativeArchiveSource? Archive = null, string? ExpansionEffectsTable = null,
    IReadOnlyList<NativeArchiveSource>? ExpansionArchives = null, IReadOnlySet<int>? ProfileMonsterTypes = null);

public sealed record NativeAudioImportResult(string PackId, int Effects, int MonsterClips, int Music, int DialogueBindings);

/** Extracts the table-driven WAVs once, validates their PCM format and publishes a private pack. */
public static class NativeAudioCompiler
{
    private static readonly (NativeMusicTrack Track, string Full, string Shareware)[] Music = [
        (NativeMusicTrack.Intro, "dintro", "sintro"),
        (NativeMusicTrack.Town, "dtowne", "stowne"),
        (NativeMusicTrack.Cathedral, "dlvla", "slvla"),
        (NativeMusicTrack.Catacombs, "dlvlb", "slvla"),
        (NativeMusicTrack.Caves, "dlvlc", "slvla"),
        (NativeMusicTrack.Hell, "dlvld", "slvla"),
        (NativeMusicTrack.Nest, "dlvlf", "dlvlf"),
        (NativeMusicTrack.Crypt, "dlvle", "dlvle"),
    ];
    private static readonly (NativeMonsterSound Kind, char Suffix)[] MonsterSounds = [
        (NativeMonsterSound.Attack, 'a'), (NativeMonsterSound.Hit, 'h'), (NativeMonsterSound.Death, 'd'), (NativeMonsterSound.Special, 's'),
    ];

    /** Native's supplementary Hellfire archives, in lookup priority. Standalone installs may omit all of them. */
    public static IEnumerable<string> FindExpansionArchives(string archivePath)
    {
        var directory = Path.GetDirectoryName(Path.GetFullPath(archivePath))!;
        string[] roots = [directory, Path.Combine(directory, "hellfire"), Path.Combine(directory, "Hellfire")];
        foreach (var name in new[] { "hfvoice.mpq", "hfmusic.mpq", "hfmonk.mpq", "hellfire.mpq" }) {
            var path = roots.SelectMany(root => new[] { Path.Combine(root, name), Path.Combine(root, name.ToUpperInvariant()) })
                .FirstOrDefault(File.Exists);
            if (path is not null) yield return path;
        }
    }

    public static NativeAudioImportResult Import(NativeAudioImportOptions options)
    {
        if (options.Archive is null && string.IsNullOrEmpty(options.ExtractedAudioRoot))
            throw new ArgumentException("An archive or extracted audio directory is required.");
        var output = Path.GetFullPath(options.OutputRoot);
        if (Directory.Exists(output) || File.Exists(output))
            throw new IOException($"Output root already exists: {output}");
        var staging = Path.Combine(Path.GetDirectoryName(output)!, $".{Path.GetFileName(output)}.staging-{Guid.NewGuid():N}");
        Directory.CreateDirectory(Path.Combine(staging, "waves"));

        try {
            var importer = new Importer(options, staging);
            var result = importer.Build();
            var catalog = Path.Combine(staging, NativeAudioCatalogFormat.FileName);
            NativeAudioPack.Open(catalog).Preflight();
            File.WriteAllText(Path.Combine(staging, ".gdignore"), "");
            Directory.Move(staging, output);
            return result;
        } finally {
            if (Directory.Exists(staging)) Directory.Delete(staging, recursive: true);
        }
    }

    private readonly record struct ClipDefinition(string Id, NativeSoundFlags Flags, string Source, bool Required);

    /** Setup audits the mandatory vanilla inventory independently of a catalog's claimed identity. */
    public static void ValidateInventory(NativeAudioCatalog catalog, string textDataRoot)
    {
        var effects = ReadEffects(Path.Combine(textDataRoot, "sound/effects.tsv"), required: true).ToArray();
        foreach (var definition in effects) Require(definition.Id, definition.Flags);
        foreach (var definition in ReadMonsters(textDataRoot, profileMonsterTypes: null, requireProfileExceptions: true))
            if (definition.Required) Require(definition.Id, definition.Flags);
        foreach (var (track, _, _) in Music)
            if (!OptionalTrack(track)) Require(NativeSoundId.Music(track), NativeSoundFlags.Stream);

        var baseEffects = effects.Select(effect => effect.Id).ToHashSet(StringComparer.Ordinal);
        foreach (var binding in ReadDialogue(textDataRoot)) {
            if (baseEffects.Contains(binding.SoundId)
                && (!catalog.TryGetDialogue(binding.TextId, out var clip) || clip.Id != binding.SoundId))
                throw new InvalidDataException($"Native audio pack lacks required dialogue '{binding.TextId}'.");
        }

        void Require(string id, NativeSoundFlags flags)
        {
            if (!catalog.TryGetClip(id, out var clip) || clip.Flags != flags)
                throw new InvalidDataException($"Native audio pack lacks required clip '{id}' with its native flags.");
        }
    }

    private static bool OptionalTrack(NativeMusicTrack track) => track is NativeMusicTrack.Nest or NativeMusicTrack.Crypt;

    private static IEnumerable<ClipDefinition> ReadEffects(string path, bool required)
    {
        var table = TsvTable.Parse("sound/effects.tsv", File.ReadAllText(path));
        var seen = new HashSet<string>(StringComparer.Ordinal);
        foreach (var row in table.Rows) {
            var id = NativeSoundId.Effect(row.Required("id"));
            if (!seen.Add(id)) throw new InvalidDataException($"Duplicate native effect ID '{id}'.");
            yield return new(id, Flags(row["flags"]), row.Required("path"), required);
        }
    }

    private static IEnumerable<NativeAudioDialogue> ReadDialogue(string textDataRoot)
    {
        foreach (var row in ReadTable(textDataRoot, "text/textdat.tsv").Rows) {
            var name = row.Required("sfxnr");
            if (name != "None") yield return new(row.Required("txtstrid"), NativeSoundId.Effect(name));
        }
    }

    private static IEnumerable<ClipDefinition> ReadMonsters(string textDataRoot, IReadOnlySet<int>? profileMonsterTypes, bool requireProfileExceptions)
    {
        var table = ReadTable(textDataRoot, "monsters/monstdat.tsv");
        if (table.Rows.Count is < 1 or > 512 || profileMonsterTypes?.Any(id => (uint)id >= table.Rows.Count) == true)
            throw new InvalidDataException("Invalid native monster audio type range.");
        for (var type = 0; type < table.Rows.Count; type++) {
            var row = table.Rows[type];
            var availability = row.Required("availability");
            if (availability is not ("Always" or "Retail" or "Never"))
                throw new InvalidDataException($"Unknown monster availability '{availability}'.");
            // GetLevelMTypes reserves Golems and bypasses ordinary availability for Diablo on L16.
            var required = availability != "Never"
                || (requireProfileExceptions && row["_monster_id"] is "MT_GOLEM" or "MT_DIABLO")
                || (profileMonsterTypes?.Contains(type) == true && type is not (>= 56 and <= 59));
            var suffix = row["soundSuffix"] is { Length: > 0 } sound ? sound : row.Required("assetsSuffix");
            var special = row.RequiredBoolean("hasSpecialSound");
            foreach (var (kind, letter) in MonsterSounds) {
                if (kind == NativeMonsterSound.Special && !special) continue;
                for (var variant = 1; variant <= 2; variant++)
                    yield return new(NativeSoundId.Monster(type, kind, variant), NativeSoundFlags.None,
                        $"monsters/{suffix}{letter}{variant}.wav", required);
            }
        }
    }

    private static TsvTable ReadTable(string root, string relative) => TsvTable.Parse(relative,
        File.ReadAllText(Path.Combine(root, relative)));

    private sealed class Importer(NativeAudioImportOptions options, string staging)
    {
        private readonly Dictionary<string, NativeAudioClip> clips = new(StringComparer.Ordinal);
        private readonly Dictionary<string, NativeAudioWave> waves = new(StringComparer.Ordinal);
        private readonly Dictionary<(string Path, bool Expansion), NativeAudioWave?> sources = new();
        private readonly HashSet<string> knownEffects = new(StringComparer.Ordinal);
        private long waveBytes;

        public NativeAudioImportResult Build()
        {
            ImportEffects(Path.Combine(options.TextDataRoot, "sound", "effects.tsv"), expansion: false);
            if (options.ExpansionEffectsTable is { } expansion) ImportEffects(expansion, expansion: true);
            var effectCount = clips.Count;
            var dialogue = ImportDialogue();
            foreach (var definition in ReadMonsters(options.TextDataRoot, options.ProfileMonsterTypes, requireProfileExceptions: false))
                AddClip(definition.Id, definition.Flags, definition.Source, allowExpansion: false, optional: !definition.Required);
            var monsterCount = clips.Count - effectCount;

            // HaveFullMusic (assets.hpp) selects the soundtrack for all levels by the intro's presence.
            // This importer still requires PCM WAV for the selected soundtrack.
            var fullMusic = HasMusicSource("music/dintro.wav") || HasMusicSource("music/dintro.mp3");
            foreach (var (track, full, shareware) in Music) {
                var name = fullMusic ? full : shareware;
                AddClip(NativeSoundId.Music(track), NativeSoundFlags.Stream, $"music/{name}.wav",
                    allowExpansion: true, optional: OptionalTrack(track));
            }

            var data = new NativeAudioCatalogData(NativeAudioCatalogFormat.SchemaVersion, "",
                waves.Values.OrderBy(wave => wave.Sha256, StringComparer.Ordinal).ToArray(),
                clips.Values.OrderBy(clip => clip.Id, StringComparer.Ordinal).ToArray(), dialogue);
            data = data with { PackId = NativeAudioCatalogFormat.PackId(data) };
            File.WriteAllBytes(Path.Combine(staging, NativeAudioCatalogFormat.FileName),
                JsonSerializer.SerializeToUtf8Bytes(data, NativeAudioCatalogFormat.Json));
            return new NativeAudioImportResult(data.PackId, effectCount, monsterCount, clips.Count - effectCount - monsterCount, dialogue.Count);
        }

        private void ImportEffects(string path, bool expansion)
        {
            foreach (var definition in ReadEffects(path, required: !expansion)) {
                // The expansion registry contains the base IDs too. Preserve their Diablo bindings.
                if (!knownEffects.Add(definition.Id)) continue;
                if (!expansion || options.ExpansionArchives is { Count: > 0 })
                    AddClip(definition.Id, definition.Flags, definition.Source, allowExpansion: expansion, optional: !definition.Required);
            }
        }

        private IReadOnlyList<NativeAudioDialogue> ImportDialogue()
        {
            var bindings = new List<NativeAudioDialogue>();
            foreach (var binding in ReadDialogue(options.TextDataRoot)) {
                if (!knownEffects.Contains(binding.SoundId))
                    throw new InvalidDataException($"Unknown dialogue SfxID '{binding.SoundId}'.");
                if (clips.ContainsKey(binding.SoundId)) bindings.Add(binding);
            }
            return bindings;
        }

        private bool HasMusicSource(string path) => options.Archive?.Exists(path) == true
            || (options.ExtractedAudioRoot is { } root && File.Exists(Path.Combine(root, path)))
            || options.ExpansionArchives?.Any(archive => archive.Exists(path)) == true;

        private void AddClip(string id, NativeSoundFlags flags, string source, bool allowExpansion, bool optional)
        {
            var path = NativeArchiveSource.ToArchiveName(source).Replace('\\', '/').ToLowerInvariant();
            if (!path.EndsWith(".wav", StringComparison.Ordinal))
                throw new InvalidDataException($"Native sound '{id}' is not a WAV.");
            if (!sources.TryGetValue((path, allowExpansion), out var wave)) {
                byte[]? bytes = options.Archive is { } archive && archive.Exists(path)
                    ? Read(archive, path) : null;
                if (bytes is null && options.ExtractedAudioRoot is { } root) {
                    var file = Path.Combine(root, path);
                    if (File.Exists(file)) {
                        CheckSize(path, new FileInfo(file).Length);
                        bytes = File.ReadAllBytes(file);
                    }
                }
                if (bytes is null && allowExpansion && options.ExpansionArchives is { } archives) {
                    var expansion = archives.FirstOrDefault(archive => archive.Exists(path));
                    if (expansion is not null) bytes = Read(expansion, path);
                }
                if (bytes is not null) {
                    using var input = new MemoryStream(bytes, writable: false);
                    NativeWaveFormat format;
                    try {
                        format = NativeWaveReader.ReadHeader(input).Format;
                    } catch (InvalidDataException error) {
                        throw new InvalidDataException($"Native sound '{id}' ({path}): {error.Message}", error);
                    }
                    var sha = NativeAudioCatalogFormat.Sha256(bytes);
                    if (!waves.TryGetValue(sha, out wave)) {
                        waveBytes += bytes.Length;
                        if (waveBytes > NativeAudioCatalogFormat.MaximumPackBytes)
                            throw new InvalidDataException("Native audio exceeds the private pack size bound.");
                        wave = new NativeAudioWave(sha, bytes.Length, format);
                        File.WriteAllBytes(Path.Combine(staging, NativeAudioCatalogFormat.WaveFile(sha)), bytes);
                        waves.Add(sha, wave);
                    }
                }
                sources.Add((path, allowExpansion), wave);
            }
            if (wave is null) {
                if (optional) return;
                throw new InvalidDataException($"Required native sound '{id}' is missing: {path}");
            }
            if (!clips.TryAdd(id, new NativeAudioClip(id, flags, wave.Sha256)))
                throw new InvalidDataException($"Duplicate native sound '{id}'.");
        }

        private static byte[] Read(NativeArchiveSource source, string path)
        {
            CheckSize(path, source.Length(path));
            return source.Read(path);
        }

        private static void CheckSize(string path, long length)
        {
            if (length is < 44 or > NativeWaveReader.MaximumFileBytes)
                throw new InvalidDataException($"Invalid native WAV size: {path}");
        }

    }

    private static NativeSoundFlags Flags(string value)
    {
        var flags = NativeSoundFlags.None;
        if (value.Length == 0) return flags;
        foreach (var name in value.Split(',')) {
            var flag = name switch {
                "Stream" => NativeSoundFlags.Stream,
                "Misc" => NativeSoundFlags.Misc,
                "Ui" => NativeSoundFlags.Ui,
                "Monk" => NativeSoundFlags.Monk,
                "Rogue" => NativeSoundFlags.Rogue,
                "Warrior" => NativeSoundFlags.Warrior,
                "Sorcerer" => NativeSoundFlags.Sorcerer,
                _ => throw new InvalidDataException($"Unknown native sound flag '{name}'."),
            };
            if ((flags & flag) != 0) throw new InvalidDataException($"Duplicate native sound flag '{name}'.");
            flags |= flag;
        }
        return flags;
    }
}
