using System.Buffers.Binary;
using System.Text.Json;
using Devilution.Tests;
using Devilution.Tools.NativeTownerArt;
using NativeTownerAtlas = Devilution.Tools.NativeTownerArt.NativeTownerAtlas;
using NativeTownerSourceHash = Devilution.Tools.NativeTownerArt.NativeTownerSourceHash;
using Devilution.Client.PresentationAssets;
using Devilution.Tools.NativeObjectArt;
using Devilution.Tools.NativePlayerArt;

namespace Devilution.Diablo.Tests;

/** The smallest indexed PNG and the three existing world catalog shapes. */
internal static class NativeSetupWorldArtFixture
{
    internal static readonly string[] Folders = ["native-players", "native-scenes", "native-towners", "native-objects",
        "native-monsters", "native-items", "native-missiles"];
    internal const string AtlasPath = "sprites/test.png";
    private static readonly byte[] IndexedPng = NativePlayerArtPng.EncodeAtlas(
        new(Enumerable.Repeat<IReadOnlyList<NativeCl2Frame>>([new(1, 1, [27], [255])], 8).ToArray()),
        new(new byte[768]));

    internal static void Write(string directory, int pack, string catalog = "catalog.json")
    {
        Directory.CreateDirectory(Path.Combine(directory, "sprites"));
        if (pack == 2) {
            WriteTownCatalog(directory, catalog, includeWounded: true);
            return;
        }
        File.WriteAllBytes(Path.Combine(directory, AtlasPath), IndexedPng);
        var atlas = new { path = AtlasPath, width = 1, height = 8 };
        var atlases = new[] { atlas };
        object data = pack switch {
            0 => new { clips = new[] { new { path = AtlasPath, frameWidth = 1, frameHeight = 1, framesPerDirection = 1 } } },
            1 => new { families = Enumerable.Repeat(new { atlases }, 5).ToArray() },
            _ => new { atlases },
        };
        var json = JsonSerializer.Serialize(data);
        File.WriteAllText(Path.Combine(directory, catalog), json);
        if (pack == 3)
            foreach (var name in new[] { NativeObjectArtCompiler.CatacombsCatalogFileName,
                         NativeObjectArtCompiler.CavesCatalogFileName, NativeObjectArtCompiler.HellCatalogFileName })
                File.WriteAllText(Path.Combine(directory, name), json);
    }

    internal static void WriteTownCatalog(string directory, string catalog, bool includeWounded)
    {
        var textData = Path.Combine(CavesMetadataTestFixture.RepositoryRoot(), "assets/txtdata");
        var sources = NativeTownerArtCompiler.ReadBaseTownSpriteMetadata(textData, includeWounded);
        var residents = NativeTownerArtCompiler.ReadBaseTownRoster(textData, includeWounded);
        var atlases = new List<NativeTownerAtlas>();
        var sprites = new List<NativeTownerSpriteMetadata>();
        var fakeHash = new string('b', 64);
        var palette = new NativePlayerPalette(new byte[768]);
        foreach (var source in sources) {
            var groups = source.SpriteId == 8 ? 8 : 1;
            var frames = Enumerable.Range(0, groups).SelectMany(group => Enumerable.Range(0, source.AnimationFrames)
                .Select(frame => new NativeTownerFrameRegion(group, frame, source.SpriteId, frame, group, 1, 1))).ToArray();
            var path = $"sprites/{source.SpriteId}.png";
            var pixels = Enumerable.Repeat(new NativeCl2Frame(1, 1, [27], [255]), source.AnimationFrames).ToArray();
            var sheet = new NativeCl2Sheet(Enumerable.Repeat<IReadOnlyList<NativeCl2Frame>>(pixels, groups).ToArray());
            File.WriteAllBytes(Path.Combine(directory, path), NativePlayerArtPng.EncodeAtlas(sheet, palette, allowPartialDirections: true));
            atlases.Add(new(source.SpriteId, path, source.AnimationFrames, groups, fakeHash));
            sprites.Add(new(source.SpriteId, source.AlignmentWidth, groups, source.AnimationFrames, source.AnimationFrames,
                source.TicksPerFrame, source.AnimationOrder, frames));
        }
        var hashes = sources.Select(source => new NativeTownerSourceHash(source.SourcePath, fakeHash))
            .Append(new(NativeTownerArtCompiler.TownPalettePath, fakeHash))
            .Append(new("assets/txtdata/towners/towners.tsv", NativeTownerArtCompiler.CanonicalTownerMetadataSha256))
            .OrderBy(hash => hash.Path, StringComparer.Ordinal).ToArray();
        var data = new NativeTownerArtCatalog(1, "", [new(fakeHash, fakeHash, 0, "town")], hashes, atlases, sprites, residents);
        var options = new JsonSerializerOptions { PropertyNamingPolicy = JsonNamingPolicy.CamelCase };
        var id = NativeTownerCatalog.CalculatePackId(JsonSerializer.Serialize(data, options));
        File.WriteAllText(Path.Combine(directory, catalog), JsonSerializer.Serialize(data with { PackId = id }, options));
    }

    internal static byte[] WithoutIndexPlane(byte[]? indexed = null)
    {
        indexed ??= IndexedPng;
        var type = indexed.AsSpan().IndexOf(NativeWorldAtlasIndices.ChunkName);
        var length = (int)BinaryPrimitives.ReadUInt32BigEndian(indexed.AsSpan(type - 4));
        return [..indexed[..(type - 4)], ..indexed[(type + length + 8)..]];
    }
}
