using System.IO.Compression;
using System.Text.Json;
using Devilution.Client.PresentationAssets;
using Godevilution.Tools.Setup;
using Devilution.Tools.NativeUiArt;

namespace Devilution.Diablo.Tests;

/** Small synthetic rasters for setup-state reuse and publication. */
internal static class NativeSetupUiFixture
{
    public static string Write(string repository, bool complete = true, string? directory = null)
    {
        directory ??= Path.Combine(NativeSetupBuilder.ClientAssetsDirectory(repository), "native-ui", "setup-fixture");
        Directory.CreateDirectory(Path.Combine(directory, "atlases"));
        File.WriteAllText(Path.Combine(directory, ".gdignore"), string.Empty);
        using var encoded = new MemoryStream();
        using (var stream = new ZLibStream(encoded, CompressionLevel.Fastest, leaveOpen: true))
            stream.Write([0, 255]);
        var bytes = encoded.ToArray();
        const string palette = NativeUiCatalogFormat.TownPalette;
        var rgb = new byte[768];
        var palettes = NativeUiArtCompiler.RequiredPalettes().Select(id => new NativeUiPalette(id, rgb)).ToArray();
        var fonts = complete ? NativeUiArtCompiler.FontMetrics : [];
        NativeUiTranslation[] translations = [
            ..NativeUiArtCompiler.FontTranslations.Select(name => new NativeUiTranslation($"fonts/{name}.trn", new byte[256])),
            new("plrgfx/infra.trn", new byte[256]),
        ];
        (string Id, int Frames)[] inventory = complete
            ? [..NativeUiArtCompiler.RequiredSheets(), ("ui_art/but_sml", 15), ..fonts.Select(metrics => ($"fonts/{metrics.Size}-00", 256))]
            : [("test", 1)];
        var hash = NativeSpriteCatalogFormat.Sha256(bytes);
        var sheets = inventory.Select((sheet, index) => {
            var atlas = $"atlases/{index:D3}.idx";
            File.WriteAllBytes(Path.Combine(directory, atlas), bytes);
            return new NativeUiSheet(sheet.Id, "test.cel", palette, true, new(atlas, 1, 1, bytes.Length, hash),
                Enumerable.Repeat(new NativeUiFrame(0, 0, 1, 1), sheet.Frames).ToArray());
        }).ToArray();
        var data = new NativeUiCatalogData(NativeUiCatalogFormat.SchemaVersion, "",
            [..palettes.Select(value => new NativeSpriteSource(value.Id, NativeSpriteCatalogFormat.Sha256(value.Rgb))), new("test.cel", hash),
                ..translations.Select(trn => new NativeSpriteSource(trn.Id, NativeSpriteCatalogFormat.Sha256(trn.Indices)))],
            palettes, translations, sheets, fonts);
        data = data with { PackId = NativeUiCatalogFormat.PackId(data) };
        File.WriteAllBytes(Path.Combine(directory, NativeUiCatalogFormat.FileName),
            JsonSerializer.SerializeToUtf8Bytes(data, NativeUiCatalogFormat.Json));
        return NativeSetupBuilder.FileToResource(repository, directory, NativeUiCatalogFormat.FileName);
    }
}
