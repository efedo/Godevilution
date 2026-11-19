using System.Security.Cryptography;
using System.Text.Json;

namespace Devilution.Client.PresentationAssets;

/** Private, file-backed pack. The streamed paths never load a complete WAV into the client. */
public sealed class NativeAudioPack
{
    private readonly string directory;
    public NativeAudioCatalog Catalog { get; }

    private NativeAudioPack(string directory, NativeAudioCatalog catalog)
    {
        this.directory = directory;
        Catalog = catalog;
    }

    public static NativeAudioPack Open(string catalogPath)
    {
        var path = Path.GetFullPath(catalogPath);
        using var stream = OpenFile(path);
        if (stream.Length is < 1 or > NativeAudioCatalogFormat.MaximumCatalogBytes)
            throw new InvalidDataException("Native audio catalog exceeds its size bound.");
        try {
            var data = JsonSerializer.Deserialize<NativeAudioCatalogData>(stream, NativeAudioCatalogFormat.Json)
                ?? throw new InvalidDataException("Native audio catalog is empty.");
            return new NativeAudioPack(Path.GetDirectoryName(path)!, new NativeAudioCatalog(data));
        } catch (JsonException error) {
            throw new InvalidDataException("Invalid native audio catalog JSON.", error);
        }
    }

    /** Setup checks both header metadata and file integrity, using bounded streaming reads. */
    public void Preflight()
    {
        foreach (var wave in Catalog.Data.Waves) {
            using var stream = OpenFile(WavePath(wave));
            VerifyHeader(wave, stream);
            stream.Position = 0;
            if (!Convert.ToHexString(SHA256.HashData(stream)).Equals(wave.Sha256, StringComparison.OrdinalIgnoreCase))
                throw new InvalidDataException($"Native audio WAV '{wave.Sha256}' fails its content hash.");
        }
    }

    public NativeWaveReader OpenStream(NativeAudioClip clip)
    {
        if ((clip.Flags & NativeSoundFlags.Stream) == 0)
            throw new InvalidOperationException("Only stream-flagged clips can use the streaming channel.");
        return OpenWave(clip);
    }

    internal NativeWaveSample LoadSample(NativeAudioClip clip)
    {
        if ((clip.Flags & NativeSoundFlags.Stream) != 0)
            throw new InvalidOperationException("Streamed audio cannot be loaded into the resident sample pool.");
        using var reader = OpenWave(clip);
        return reader.ReadSample();
    }

    private NativeWaveReader OpenWave(NativeAudioClip clip)
    {
        var wave = Catalog.Wave(clip);
        var stream = OpenFile(WavePath(wave));
        try {
            if (stream.Length != wave.Bytes)
                throw new InvalidDataException($"Native audio WAV '{wave.Sha256}' has the wrong length.");
            var reader = NativeWaveReader.Open(stream);
            if (reader.Format != wave.Format)
                throw new InvalidDataException($"Native audio WAV '{wave.Sha256}' has the wrong PCM format.");
            return reader;
        } catch {
            stream.Dispose();
            throw;
        }
    }

    private static void VerifyHeader(NativeAudioWave wave, Stream stream)
    {
        if (stream.Length != wave.Bytes || NativeWaveReader.ReadHeader(stream).Format != wave.Format)
            throw new InvalidDataException($"Native audio WAV '{wave.Sha256}' does not match its catalog metadata.");
    }

    private string WavePath(NativeAudioWave wave) => Path.Combine(directory, NativeAudioCatalogFormat.WaveFile(wave.Sha256));
    private static FileStream OpenFile(string path) => new(path, FileMode.Open, System.IO.FileAccess.Read, FileShare.Read | FileShare.Delete);
}
