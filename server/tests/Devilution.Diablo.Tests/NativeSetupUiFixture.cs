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
        var maps = Enumerable.Range(0, 5).Select(family => new NativeUiAutomapData(family,
            family == 0 ? "levels/towndata/automap.amp" : $"levels/l{family}data/l{family}.amp",
            new byte[512], family == 0 ? new byte[40 * 40] : null)).ToArray();
        var sources = maps.Select(map => map.Source).Concat([
            "levels/towndata/automap.dun", "txtdata/Experience.tsv", "txtdata/quests/questdat.tsv",
        ]).Select(path => new NativeSpriteSource(path, NativeSpriteCatalogFormat.Sha256([])));
        data = data with {
            Automaps = maps,
            HudLabels = new(Enumerable.Range(1, 50).Select(value => (uint)value).ToArray(), ["Quest"]),
            Sources = [..data.Sources, ..sources],
        };
        data = data with { PackId = NativeUiCatalogFormat.PackId(data) };
        File.WriteAllBytes(Path.Combine(directory, NativeUiCatalogFormat.FileName),
            JsonSerializer.SerializeToUtf8Bytes(data, NativeUiCatalogFormat.Json));
        return NativeSetupBuilder.FileToResource(repository, directory, NativeUiCatalogFormat.FileName);
    }
}
