using System.Text.Json;
using Devilution.Client.PresentationAssets;
using Godevilution.Tools.Setup;

namespace Devilution.Diablo.Tests;

internal static class NativeSetupAudioFixture
{
    public static string Write(string repository, string? directory = null)
    {
        directory ??= Path.Combine(NativeSetupBuilder.ClientAssetsDirectory(repository), NativeAudioCatalogFormat.Folder, "setup-fixture");
        Directory.CreateDirectory(Path.Combine(directory, "waves"));
        File.WriteAllText(Path.Combine(directory, ".gdignore"), "");
        // One silent 8-bit/8 kHz PCM frame. The final odd chunk has its alignment byte.
        var wav = Convert.FromHexString("524946462600000057415645666D74201000000001000100401F0000401F00000100080064617461010000008000");
        var hash = NativeAudioCatalogFormat.Sha256(wav);
        File.WriteAllBytes(Path.Combine(directory, NativeAudioCatalogFormat.WaveFile(hash)), wav);
        var data = new NativeAudioCatalogData(NativeAudioCatalogFormat.SchemaVersion, "",
            [new(hash, wav.Length, new(8000, 1, 8, 1))], [new("music/town", NativeSoundFlags.Stream, hash)], []);
        data = data with { PackId = NativeAudioCatalogFormat.PackId(data) };
        File.WriteAllBytes(Path.Combine(directory, NativeAudioCatalogFormat.FileName),
            JsonSerializer.SerializeToUtf8Bytes(data, NativeAudioCatalogFormat.Json));
        return NativeSetupBuilder.FileToResource(repository, directory, NativeAudioCatalogFormat.FileName);
    }
}
