using System.IO.Compression;
using System.Text.Json;
using Devilution.Client.PresentationAssets;
using Godevilution.Tools.Setup;

namespace Devilution.Diablo.Tests;

/** A synthetic one-pixel sidecar for tests of setup-state reuse and publication. */
internal static class NativeSetupUiFixture
{
    public static string Write(string repository)
    {
        var directory = Path.Combine(NativeSetupBuilder.ClientAssetsDirectory(repository), "native-ui", "setup-fixture");
        Directory.CreateDirectory(Path.Combine(directory, "atlases"));
        File.WriteAllText(Path.Combine(directory, ".gdignore"), string.Empty);
        const string atlas = "atlases/000.idx";
        using var encoded = new MemoryStream();
        using (var stream = new ZLibStream(encoded, CompressionLevel.Fastest, leaveOpen: true))
            stream.Write([0, 255]);
        var bytes = encoded.ToArray();
        File.WriteAllBytes(Path.Combine(directory, atlas), bytes);
        const string palette = NativeUiCatalogFormat.TownPalette;
        var rgb = new byte[768];
        var data = new NativeUiCatalogData(NativeUiCatalogFormat.SchemaVersion, "",
            [new(palette, NativeSpriteCatalogFormat.Sha256(rgb)), new("test.cel", NativeSpriteCatalogFormat.Sha256(bytes))],
            [new(palette, rgb)], [], [new("test", "test.cel", palette, true,
                new(atlas, 1, 1, bytes.Length, NativeSpriteCatalogFormat.Sha256(bytes)), [new(0, 0, 1, 1)])], []);
        data = data with { PackId = NativeUiCatalogFormat.PackId(data) };
        File.WriteAllBytes(Path.Combine(directory, NativeUiCatalogFormat.FileName),
            JsonSerializer.SerializeToUtf8Bytes(data, NativeUiCatalogFormat.Json));
        return NativeSetupBuilder.FileToResource(repository, directory, NativeUiCatalogFormat.FileName);
    }
}
