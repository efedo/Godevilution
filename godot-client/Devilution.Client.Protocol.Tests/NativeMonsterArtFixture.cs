using System.Buffers.Binary;
using System.IO.Compression;
using System.Text;
using System.Text.Json;
using Devilution.Client.PresentationAssets;
using Devilution.Diablo;
using Devilution.Tools.NativeMonsterArt;

namespace Devilution.Client.Protocol.Tests;

/** Tiny synthetic CL2/TRN sources: never retail graphics or extracted fixtures. */
internal sealed class NativeMonsterArtFixture : IDisposable
{
    internal static string Hash => new('a', 64);
    internal string Root { get; } = Path.Combine(Path.GetTempPath(), "godevilution-monster-art-" + Guid.NewGuid().ToString("N"));
    internal string Source => Path.Combine(Root, "source");
    internal string Metadata => Path.Combine(Root, "metadata");
    internal NativeMonsterArtFixture()
    {
        Directory.CreateDirectory(Root);
        WriteMetadata();
        for (var graphic = 0; graphic < 6; graphic++) Write($"monsters/test/test{"nwahds"[graphic]}.cl2", Sheet(new[] { 2, 3, 2, 1, 2, 3 }[graphic]));
        var baseTrn = Enumerable.Range(0, 256).Select(i => (byte)i).ToArray(); baseTrn[5] = 7; baseTrn[7] = 255;
        var uniqueTrn = Enumerable.Range(0, 256).Select(i => (byte)i).ToArray(); uniqueTrn[7] = 10; uniqueTrn[0] = 12;
        var stone = Enumerable.Range(0, 256).Select(i => (byte)i).ToArray(); stone[7] = 33;
        Write("plrgfx/stone.trn", stone);
        Write("monsters/test/base.trn", baseTrn); Write("monsters/monsters/unique.trn", uniqueTrn);
        foreach (var (path, channel) in new[] { ("levels/towndata/town.pal", 2), ("levels/l1data/l1_1.pal", 0), ("levels/l2data/l2_1.pal", 1) }) {
            var palette = new byte[768]; for (var i = 0; i < 256; i++) palette[i * 3 + channel] = (byte)i;
            Write(path, palette);
        }
    }
    internal void WriteMetadata(int width = 2, string suffix = "test/test", string frames = "2,3,2,1,2,3", bool golem = false)
    {
        var path = Path.Combine(Metadata, "monsters"); Directory.CreateDirectory(path);
        if (golem) {
            foreach (var (suffixChar, count) in new[] { ('d', 2), ('s', 3) }) {
                var sheet = Sheet(count); var start = (int)BinaryPrimitives.ReadUInt32LittleEndian(sheet);
                var end = (int)BinaryPrimitives.ReadUInt32LittleEndian(sheet.AsSpan(4));
                Write($"monsters/test/test{suffixChar}.cl2", sheet[start..end]);
            }
        }
        var header = "_monster_id\tassetsSuffix\ttrnFile\twidth\tframes[6]\trate[6]\thasSpecial\n";
        var rows = golem ? Enumerable.Range(0, 110).Select(i => $"{(i == 109 ? "MT_GOLEM" : "MT_TEST")}\t{suffix}\ttest/base\t{width}\t{(i == 109 ? "0,3,2,0,2,3" : frames)}\t4,1,2,1,2,3\ttrue\n")
            : new[] { $"MT_TEST\t{suffix}\ttest/base\t{width}\t{frames}\t4,1,2,1,2,3\ttrue\n" };
        File.WriteAllText(Path.Combine(path, "monstdat.tsv"), header + string.Concat(rows), new UTF8Encoding(false));
        File.WriteAllText(Path.Combine(path, "unique_monstdat.tsv"), "type\ttrn\nMT_TEST\tunique\n", new UTF8Encoding(false));
    }
    internal void Write(string path, byte[] bytes)
    {
        var file = Path.Combine(Source, path); Directory.CreateDirectory(Path.GetDirectoryName(file)!); File.WriteAllBytes(file, bytes);
    }
    internal AuthoritativeCathedralQuestPieces CathedralQuests()
    {
        var root = Path.Combine(Root, AuthoritativeCathedralQuestPieces.SidecarDirectory);
        var pack = AuthoritativeCathedralQuestPieces.CreatePack(path => path switch {
            "levels/l1data/rnd6.dun" => QuestRoom(6, 6),
            "levels/l1data/skngdo.dun" => QuestRoom(7, 7),
            "levels/l1data/banner2.dun" => QuestRoom(8, 8),
            "levels/l1data/banner1.dun" => QuestRoom(8, 8, 13, 31, 16, 50, 0x0132),
            _ => throw new ArgumentException($"Unexpected fixture room {path}."),
        });
        foreach (var asset in pack.Assets) {
            var path = Path.Combine(root, asset.SourcePath);
            Directory.CreateDirectory(Path.GetDirectoryName(path)!);
            File.WriteAllBytes(path, asset.Contents.ToArray());
        }
        File.WriteAllText(Path.Combine(root, "content-pack.json"),
            JsonSerializer.Serialize(new { formatVersion = 1, id = pack.Id, version = pack.Version }));
        return AuthoritativeCathedralQuestPieces.LoadDirectory(root);
    }

    internal AuthoritativeCatacombsQuestAssets CatacombsQuests()
    {
        var root = Directory.CreateDirectory(Path.Combine(Root, AuthoritativeCatacombsQuestAssets.DirectoryName)).FullName;
        foreach (var name in AuthoritativeCatacombsQuestAssets.FileNames) {
            var room = name switch {
                "blind1.dun" => QuestRoom(11, 11),
                "blind2.dun" => QuestRoom(11, 11, 50),
                "blood1.dun" => QuestRoom(10, 16),
                "blood2.dun" => QuestRoom(10, 16, 13),
                _ => QuestRoom(7, 7),
            };
            File.WriteAllBytes(Path.Combine(root, name), room);
        }
        File.WriteAllText(Path.Combine(root, AuthoritativeCatacombsQuestAssets.ZharSpeechFileName), "60\r\n");
        return AuthoritativeCatacombsQuestAssets.LoadDirectory(root);
    }

    private static byte[] QuestRoom(ushort width, ushort height, params ushort[] monsters)
    {
        var size = width * height;
        var room = new byte[sizeof(ushort) * (2 + 17 * size)];
        BinaryPrimitives.WriteUInt16LittleEndian(room, width);
        BinaryPrimitives.WriteUInt16LittleEndian(room.AsSpan(2), height);
        // The monster layer follows the mega-tile and reserved fine-cell layers.
        for (var i = 0; i < monsters.Length; i++)
            BinaryPrimitives.WriteUInt16LittleEndian(room.AsSpan(sizeof(ushort) * (2 + 5 * size + i)), monsters[i]);
        return room;
    }

    internal NativeMonsterImportOptions Options(string? output = null) => new(Source, Metadata, [], output ?? Path.Combine(Root, Guid.NewGuid().ToString("N")));
    internal static NativeMonsterProfileSelection Selection(bool unique = true, bool golem = false) => new([
        new(Hash, 1, "cathedral"), new(Hash, 5, "catacombs"),
    ], [new(golem ? 109 : 0, "cathedral"), new(golem ? 109 : 0, "catacombs")], unique ? [new(0, 0, "cathedral"), new(0, 0, "catacombs")] : []);
    internal NativeMonsterCatalogData Import(bool unique = true, bool golem = false)
    {
        var options = Options(); NativeMonsterArtCompiler.Import(options, Selection(unique, golem));
        return JsonSerializer.Deserialize<NativeMonsterCatalogData>(File.ReadAllText(Path.Combine(options.OutputRoot, NativeMonsterArtCompiler.CatalogFileName)), NativeMonsterCatalogFormat.Json)!;
    }
    internal static byte[] Sheet(int count, int width = 2, int height = 2)
    {
        using var output = new MemoryStream(); using var writer = new BinaryWriter(output);
        for (var d = 0; d < 8; d++) writer.Write((uint)0);
        var offsets = new uint[8];
        for (var d = 0; d < 8; d++) {
            offsets[d] = (uint)output.Position;
            writer.Write((uint)count);
            var headerSize = (count + 2) * 4;
            var pixels = new byte[] { 10, 0, 0, 0, 0, 0, 0, 0, 0, 0, 254, 5, 7, 254, 8, 9 };
            if (width != 2 || height != 2) {
                var raster = new List<byte> { 10, 0, 0, 0, 0, 0, 0, 0, 0, 0 };
                for (var row = 0; row < height; row++) {
                    for (var remaining = width - 1; remaining > 0;) { var n = Math.Min(127, remaining); raster.Add((byte)n); remaining -= n; }
                    raster.Add(255); raster.Add(5);
                }
                pixels = raster.ToArray();
            }
            for (var f = 0; f <= count; f++) writer.Write((uint)(headerSize + f * pixels.Length));
            for (var f = 0; f < count; f++) writer.Write(pixels);
        }
        output.Position = 0; foreach (var offset in offsets) writer.Write(offset);
        return output.ToArray();
    }
    internal static (int Width, int Height, byte[] Rgba) Png(byte[] bytes)
    {
        var width = (int)BinaryPrimitives.ReadUInt32BigEndian(bytes.AsSpan(16, 4));
        var height = (int)BinaryPrimitives.ReadUInt32BigEndian(bytes.AsSpan(20, 4));
        using var compressed = new MemoryStream();
        for (var offset = 8; offset < bytes.Length;) {
            var length = (int)BinaryPrimitives.ReadUInt32BigEndian(bytes.AsSpan(offset, 4));
            if (bytes.AsSpan(offset + 4, 4).SequenceEqual("IDAT"u8)) compressed.Write(bytes, offset + 8, length);
            offset += length + 12;
        }
        compressed.Position = 0; using var zlib = new ZLibStream(compressed, CompressionMode.Decompress); using var raw = new MemoryStream(); zlib.CopyTo(raw);
        var data = raw.ToArray(); var rgba = new byte[width * height * 4];
        for (var y = 0; y < height; y++) { if (data[y * (width * 4 + 1)] != 0) throw new InvalidDataException("Expected synthetic PNG filter zero."); Array.Copy(data, y * (width * 4 + 1) + 1, rgba, y * width * 4, width * 4); }
        return (width, height, rgba);
    }
    public void Dispose()
    {
        var full = Path.GetFullPath(Root);
        if (Path.GetDirectoryName(full) != Path.GetFullPath(Path.GetTempPath()).TrimEnd(Path.DirectorySeparatorChar)
            || !Path.GetFileName(full).StartsWith("godevilution-monster-art-", StringComparison.Ordinal)) throw new InvalidOperationException("Unexpected synthetic fixture path.");
        Directory.Delete(full, true);
    }
}
