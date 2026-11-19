using System.Buffers.Binary;
using System.Text.Json;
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

    internal static byte[] WithoutIndexPlane()
    {
        var type = IndexedPng.AsSpan().IndexOf(NativeWorldAtlasIndices.ChunkName);
        var length = (int)BinaryPrimitives.ReadUInt32BigEndian(IndexedPng.AsSpan(type - 4));
        return [..IndexedPng[..(type - 4)], ..IndexedPng[(type + length + 8)..]];
    }
}
