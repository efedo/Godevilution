using System.IO.Compression;
using System.Text;
using System.Text.Json;
using Devilution.Client.PresentationAssets;
using Xunit;

namespace Devilution.Client.Protocol.Tests;

public sealed class NativeUiCatalogTests
{
    [Fact]
    public void LoaderUsesActivePaletteForOverlaysAndThePairedPaletteForLoadingScreens()
    {
        var files = Fixture();
        var pack = NativeUiPack.Open((path, limit) => files.TryGetValue(path, out var data) && data.Length <= limit ? data : null);
        pack.Preflight();

        // Both rasters have an opaque palette index 0 and a transparent palette index 1.
        Assert.Equal(new byte[] { 12, 34, 56, 255, 0, 0, 0, 0 }, pack.LoadRgba("panel"));
        Assert.Equal(new byte[8], pack.LoadRgba("panel", skipIndexZero: true));
        Assert.Equal(new byte[] { 44, 55, 66, 255, 0, 0, 0, 0 }, pack.LoadRgba("panel", "title.pcx"));
        Assert.Equal(new byte[] { 44, 55, 66, 255, 0, 0, 0, 0 }, pack.LoadRgba("cut", "game.pal"));
        Assert.Equal(new byte[] { 88, 99, 111, 255, 0, 0, 0, 0 }, pack.LoadRgba("panel", "title.pcx", "fonts/gold.trn"));
        Assert.Throws<InvalidDataException>(() => pack.LoadRgba("panel", "missing.pal"));
        Assert.Throws<InvalidDataException>(() => pack.LoadRgba("panel", "game.pal", "fonts/missing.trn"));
    }

    [Theory]
    [InlineData("missing")] [InlineData("corrupt")] [InlineData("oversized")]
    [InlineData("short raster")] [InlineData("extra pixels")] [InlineData("bad opacity")]
    public void PreflightRejectsIncompleteOrInvalidAtlasData(string fault)
    {
        var files = Fixture();
        var pack = NativeUiPack.Open((path, _) => files.GetValueOrDefault(path));
        const string path = "atlases/000.idx";
        switch (fault) {
        case "missing": files.Remove(path); break;
        case "corrupt": files[path][0] ^= 1; break;
        case "oversized": files[path] = [..files[path], 1]; break;
        case "short raster": files[path] = Compress([0, 255]); break;
        case "extra pixels": files[path] = Compress([0, 255, 1, 0, 5, 255]); break;
        case "bad opacity": files[path] = Compress([0, 99, 1, 0]); break;
        }
        if (fault is "short raster" or "extra pixels" or "bad opacity") {
            // Even with a matching hash and declared compressed size, raster admission must fail.
            var original = pack.Catalog.Data;
            var sheets = original.Sheets.ToArray();
            sheets[0] = sheets[0] with { Atlas = Atlas(path, files[path]) };
            files[NativeUiCatalogFormat.FileName] = Serialize(original with { Sheets = sheets });
            pack = NativeUiPack.Open((file, _) => files.GetValueOrDefault(file));
        }
        Assert.Contains(path, Assert.Throws<InvalidDataException>(pack.Preflight).Message);
    }

    [Theory]
     [InlineData("atlas escape")] [InlineData("rectangle")]
     [InlineData("bad palette")] [InlineData("bad trn")]
    [InlineData("missing palette")] [InlineData("atlas bounds")]
     [InlineData("font frame count")]
    public void CatalogRejectsInvalidBindingsBeforeReadingAtlases(string fault)
        => CheckCatalogRejectsInvalidBindingsBeforeReadingAtlases(fault);

    internal static void CheckCatalogRejectsInvalidBindingsBeforeReadingAtlases(string fault)
    {
        var files = Fixture();
        var data = NativeUiPack.Open((path, _) => files.GetValueOrDefault(path)).Catalog.Data;
        var sheet = data.Sheets[0];
        var invalid = fault switch {
            "schema" => data with { SchemaVersion = 0 },
            "atlas escape" => data with { Sheets = [sheet with { Atlas = sheet.Atlas with { Path = "atlases/../elsewhere.idx" } }] },
            "rectangle" => data with { Sheets = [sheet with { Frames = [new(int.MaxValue, 0, 1, 1)] }] },
            "duplicate sheet" => data with { Sheets = [sheet, sheet] },
            "bad palette" => data with { Palettes = [new("game.pal", new byte[767])] },
            "bad trn" => data with { Translations = [new("fonts/gold.trn", new byte[255])] },
            "missing palette" => data with { Sheets = [sheet with { Palette = "missing.pal" }] },
            "atlas bounds" => data with { Sheets = [sheet with { Atlas = sheet.Atlas with { Width = 4096, Height = 4097 } }] },
            "font frame count" => data with { Sheets = [sheet with { Id = "fonts/12-00" }] },
            _ => data,
        };
        var bytes = Serialize(invalid);
        if (fault == "identity") bytes = JsonSerializer.SerializeToUtf8Bytes(data with { PackId = "wrong-identity" }, NativeUiCatalogFormat.Json);
        if (fault == "duplicate property") bytes = Encoding.UTF8.GetBytes("{\"schemaVersion\":1," + Encoding.UTF8.GetString(bytes)[1..]);
        var reads = 0;
        Assert.Throws<InvalidDataException>(() => NativeUiPack.Open((path, _) => {
            reads++;
            Assert.Equal(NativeUiCatalogFormat.FileName, path);
            return bytes;
        }));
        Assert.Equal(1, reads);
    }

    private static Dictionary<string, byte[]> Fixture()
    {
        var game = new byte[768]; new byte[] { 12, 34, 56 }.CopyTo(game, 0);
        var menu = new byte[768]; new byte[] { 44, 55, 66, 88, 99, 111 }.CopyTo(menu, 0);
        var trn = new byte[256]; trn[0] = 1;
        var compressed = Compress([0, 255, 1, 0]);
        var a = Atlas("atlases/000.idx", compressed); var b = Atlas("atlases/001.idx", compressed);
        var sourceHash = NativeSpriteCatalogFormat.Sha256(compressed);
        var data = new NativeUiCatalogData(NativeUiCatalogFormat.SchemaVersion, "",
            [new("panel.cel", sourceHash), new("game.pal", sourceHash), new("title.pcx", sourceHash), new("fonts/gold.trn", sourceHash)],
            [new("game.pal", game), new("title.pcx", menu)], [new("fonts/gold.trn", trn)],
            [new("panel", "panel.cel", "game.pal", true, a, [new(0, 0, 2, 1)]),
             new("cut", "title.pcx", "title.pcx", false, b, [new(0, 0, 2, 1)])], []);
        return new() { [NativeUiCatalogFormat.FileName] = Serialize(data), [a.Path] = compressed, [b.Path] = (byte[])compressed.Clone() };
    }

    private static NativeUiAtlas Atlas(string path, byte[] compressed)
        => new(path, 2, 1, compressed.Length, NativeSpriteCatalogFormat.Sha256(compressed));

    private static byte[] Serialize(NativeUiCatalogData data)
        => JsonSerializer.SerializeToUtf8Bytes(data with { PackId = NativeUiCatalogFormat.PackId(data) }, NativeUiCatalogFormat.Json);

    private static byte[] Compress(byte[] indices)
    {
        using var result = new MemoryStream();
        using (var zlib = new ZLibStream(result, CompressionLevel.Fastest, leaveOpen: true))
            zlib.Write(indices);
        return result.ToArray();
    }
}
