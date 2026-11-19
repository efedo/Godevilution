using System.Globalization;
using System.Security.Cryptography;
using System.Text.Json;
using System.Text.Json.Serialization;

namespace Devilution.Client.PresentationAssets;

/** Bit values match sfx_flag in legacy-native/engine/audio/sound_effect_enums.h. */
[Flags]
public enum NativeSoundFlags : byte
{
    None = 0, Stream = 1, Misc = 2, Ui = 4, Monk = 8, Rogue = 16, Warrior = 32, Sorcerer = 64,
}

public enum NativeMonsterSound { Attack, Hit, Death, Special }
public enum NativeMusicTrack { Intro, Town, Cathedral, Catacombs, Caves, Hell, Nest, Crypt }
internal enum NativeSoundKind { Invalid, Effect, Monster, Music }

/** Stable logical IDs for native audio events. Variants are chosen by the caller before playback. */
public static class NativeSoundId
{
    public static string Effect(string name) => IsSymbol(name)
        ? $"sfx/{name}" : throw new ArgumentException("Invalid native SfxID.", nameof(name));

    /** Native _monster_id (zero-based monstdat row) and the one-based WAV variant (1 or 2). */
    public static string Monster(int type, NativeMonsterSound sound, int variant)
    {
        ArgumentOutOfRangeException.ThrowIfNegative(type);
        if (variant is not (1 or 2)) throw new ArgumentOutOfRangeException(nameof(variant));
        var action = sound switch {
            NativeMonsterSound.Attack => "attack",
            NativeMonsterSound.Hit => "hit",
            NativeMonsterSound.Death => "death",
            NativeMonsterSound.Special => "special",
            _ => throw new ArgumentOutOfRangeException(nameof(sound)),
        };
        return FormattableString.Invariant($"monster/{type}/{action}/{variant}");
    }

    public static string Music(NativeMusicTrack track) => track switch {
        NativeMusicTrack.Intro => "music/intro",
        NativeMusicTrack.Town => "music/town",
        NativeMusicTrack.Cathedral => "music/cathedral",
        NativeMusicTrack.Catacombs => "music/catacombs",
        NativeMusicTrack.Caves => "music/caves",
        NativeMusicTrack.Hell => "music/hell",
        NativeMusicTrack.Nest => "music/nest",
        NativeMusicTrack.Crypt => "music/crypt",
        _ => throw new ArgumentOutOfRangeException(nameof(track)),
    };

    internal static bool IsSymbol(string? text)
        => text is { Length: > 0 and <= 64 } && char.IsAsciiLetter(text[0])
            && text.All(c => char.IsAsciiLetterOrDigit(c) || c == '_');

    internal static NativeSoundKind Kind(string? id)
    {
        if (id is null) return NativeSoundKind.Invalid;
        if (id.StartsWith("sfx/", StringComparison.Ordinal) && IsSymbol(id[4..]))
            return NativeSoundKind.Effect;
        if (id is "music/intro" or "music/town" or "music/cathedral" or "music/catacombs"
            or "music/caves" or "music/hell" or "music/nest" or "music/crypt") return NativeSoundKind.Music;
        if (id.StartsWith("monster/", StringComparison.Ordinal)) {
            var parts = id.Split('/');
            if (parts.Length == 4 && int.TryParse(parts[1], NumberStyles.None, CultureInfo.InvariantCulture, out var type)
                && parts[1] == type.ToString(CultureInfo.InvariantCulture)
                && parts[2] is "attack" or "hit" or "death" or "special" && parts[3] is "1" or "2")
                return NativeSoundKind.Monster;
        }
        return NativeSoundKind.Invalid;
    }
}

public sealed record NativeAudioClip(string Id, NativeSoundFlags Flags, string Wave);
public sealed record NativeAudioWave(string Sha256, int Bytes, NativeWaveFormat Format);
public sealed record NativeAudioDialogue(string TextId, string SoundId);
public sealed record NativeAudioCatalogData(int SchemaVersion, string PackId, IReadOnlyList<NativeAudioWave> Waves,
    IReadOnlyList<NativeAudioClip> Clips, IReadOnlyList<NativeAudioDialogue> Dialogue);

public static class NativeAudioCatalogFormat
{
    public const string Folder = "native-audio";
    public const string FileName = "native-audio-catalog.json";
    public const int SchemaVersion = 1;
    public const int MaximumCatalogBytes = 2 * 1024 * 1024;
    public const int MaximumClips = 4096;
    public const long MaximumPackBytes = 512L * 1024 * 1024;
    internal const NativeSoundFlags AllFlags = NativeSoundFlags.Stream | NativeSoundFlags.Misc | NativeSoundFlags.Ui
        | NativeSoundFlags.Monk | NativeSoundFlags.Rogue | NativeSoundFlags.Warrior | NativeSoundFlags.Sorcerer;

    public static JsonSerializerOptions Json { get; } = new() {
        PropertyNamingPolicy = JsonNamingPolicy.CamelCase,
        Converters = { new JsonStringEnumConverter<NativeSoundFlags>(allowIntegerValues: false) },
    };
    public static string Sha256(ReadOnlySpan<byte> data) => Convert.ToHexString(SHA256.HashData(data)).ToLowerInvariant();
    public static string PackId(NativeAudioCatalogData data) => Sha256(JsonSerializer.SerializeToUtf8Bytes(data with { PackId = "" }, Json));
    public static string WaveFile(string sha256) => IsHash(sha256)
        ? $"waves/{sha256}.wav" : throw new InvalidDataException("Invalid native audio payload hash.");

    internal static bool IsHash(string? hash) => hash is { Length: 64 } && hash.All(c => c is >= '0' and <= '9' or >= 'a' and <= 'f');
}

/** Validated index. Asset aliases can share one WAV without sharing their repeat state. */
public sealed class NativeAudioCatalog
{
    private const long MaximumResidentBytes = 64L * 1024 * 1024;
    private readonly Dictionary<string, NativeAudioClip> clips = new(StringComparer.Ordinal);
    private readonly Dictionary<string, NativeAudioWave> waves = new(StringComparer.Ordinal);
    private readonly Dictionary<string, NativeAudioClip> dialogue = new(StringComparer.Ordinal);

    public NativeAudioCatalogData Data { get; }

    public NativeAudioCatalog(NativeAudioCatalogData data)
    {
        if (data.SchemaVersion != NativeAudioCatalogFormat.SchemaVersion
            || data.Clips is not { Count: > 0 and <= NativeAudioCatalogFormat.MaximumClips }
            || data.Waves is not { Count: > 0 and <= NativeAudioCatalogFormat.MaximumClips }
            || data.Dialogue is not { Count: <= NativeAudioCatalogFormat.MaximumClips })
            throw new InvalidDataException("Unsupported native audio catalog schema or size.");

        foreach (var wave in data.Waves) {
            if (wave is null || !NativeAudioCatalogFormat.IsHash(wave.Sha256) || !wave.Format.IsValid
                || wave.Bytes > NativeWaveReader.MaximumFileBytes
                || wave.Bytes < 44L + (long)wave.Format.Frames * wave.Format.FrameBytes
                || !waves.TryAdd(wave.Sha256, wave))
                throw new InvalidDataException("Invalid or duplicate native audio WAV metadata.");
        }

        if (waves.Values.Sum(wave => (long)wave.Bytes) > NativeAudioCatalogFormat.MaximumPackBytes)
            throw new InvalidDataException("Native audio exceeds the private pack size bound.");

        var referenced = new HashSet<string>(StringComparer.Ordinal);
        var resident = new HashSet<string>(StringComparer.Ordinal);
        foreach (var clip in data.Clips) {
            if (clip is null || !NativeAudioCatalogFormat.IsHash(clip.Wave) || !waves.TryGetValue(clip.Wave, out var wave)
                || (clip.Flags & ~NativeAudioCatalogFormat.AllFlags) != 0)
                throw new InvalidDataException("Invalid native audio clip reference or flags.");
            var kind = NativeSoundId.Kind(clip.Id);
            if (kind == NativeSoundKind.Invalid
                || kind == NativeSoundKind.Music && clip.Flags != NativeSoundFlags.Stream
                || kind == NativeSoundKind.Monster && clip.Flags != NativeSoundFlags.None
                || (clip.Flags & NativeSoundFlags.Stream) == 0 && wave.Bytes > NativeWaveReader.MaximumResidentBytes
                || !clips.TryAdd(clip.Id, clip))
                throw new InvalidDataException($"Invalid or duplicate native audio clip '{clip.Id}'.");
            referenced.Add(clip.Wave);
            if ((clip.Flags & NativeSoundFlags.Stream) == 0) resident.Add(clip.Wave);
        }
        if (resident.Sum(hash => (long)waves[hash].Bytes) > MaximumResidentBytes)
            throw new InvalidDataException("Native effects exceed the resident sample size bound.");
        if (referenced.Count != waves.Count)
            throw new InvalidDataException("Native audio catalog has an unreferenced WAV.");

        foreach (var row in data.Dialogue) {
            if (row is null || !NativeSoundId.IsSymbol(row.TextId) || NativeSoundId.Kind(row.SoundId) != NativeSoundKind.Effect
                || !clips.TryGetValue(row.SoundId, out var clip) || !dialogue.TryAdd(row.TextId, clip))
                throw new InvalidDataException("Invalid or duplicate native audio dialogue binding.");
        }
        if (data.PackId != NativeAudioCatalogFormat.PackId(data))
            throw new InvalidDataException("Native audio catalog identity does not match its contents.");
        Data = data;
    }

    public bool TryGetClip(string id, out NativeAudioClip clip) => clips.TryGetValue(id, out clip!);
    public bool TryGetDialogue(string textId, out NativeAudioClip clip) => dialogue.TryGetValue(textId, out clip!);
    public double DurationSeconds(NativeAudioClip clip) => waves[clip.Wave].Format.DurationSeconds;
    internal NativeAudioWave Wave(NativeAudioClip clip) => waves[clip.Wave];
}
