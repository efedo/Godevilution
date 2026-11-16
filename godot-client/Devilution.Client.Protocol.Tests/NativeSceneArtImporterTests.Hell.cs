using System.Buffers.Binary;
using System.Text.Json;
using Devilution.Tools.NativePlayerArt;
using Devilution.Tools.NativeSceneArt;
using Devilution.Client.PresentationAssets;
using Xunit;

namespace Devilution.Client.Protocol.Tests;

public sealed partial class NativeSceneArtImporterTests
{
    [Fact]
    public void NativeHellSolCorrectionPrecedesFloorRasterAndFoliageConversion()
    {
        var source = BuildSyntheticFamily();
        var min = new byte[211 * 16 * sizeof(ushort)];
        BinaryPrimitives.WriteUInt16LittleEndian(min.AsSpan(210 * 32 + 14 * sizeof(ushort)), 0x1001);
        var sol = new byte[211]; sol[210] = NativeSceneArtDecoder.SolidFlag | NativeSceneArtDecoder.BlockMissileFlag;
        var family = NativeSceneArtDecoder.DecodeFamily("hell", source.Cel, min, source.Til, sol, source.Palette);
        var piece = family.Pieces[210]; Assert.Equal(0, piece.Properties); Assert.True(piece.IsFloorPiece);
        var slot = piece.Slots[0]; Assert.True(slot.IsFloorBase); Assert.NotNull(slot.FloorRaster); Assert.NotNull(slot.ContentRaster);
        var frame = Assert.Single(family.Frames); Assert.True(frame.IsFloorTransform);
        Assert.Equal(Devilution.Tools.NativeSceneArt.NativeSceneTileType.LeftTriangle, frame.StoredType);
        Assert.Equal(5, sol[210]); // The archive bytes remain untouched.
    }

    [Fact]
    public void HellReadsSixteenDiskBlocksButPublishesTwelveMicrosSharedSpecialsAndAllFourPalettes()
    {
        using var f = new SceneImportFixture();
        var source = BuildSyntheticFamily();
        var min = new byte[2 * 16 * sizeof(ushort)];
        source.Min.CopyTo(min, 32);
        // SetDungeonMicros considers the four hidden top blocks for first-use frame compaction, too.
        BinaryPrimitives.WriteUInt16LittleEndian(min.AsSpan(32 + 2 * sizeof(ushort)), 2);
        BinaryPrimitives.WriteUInt16LittleEndian(min.AsSpan(32 + 5 * sizeof(ushort)), 9); // visible top slot 11
        f.WriteSource("levels/l4data/l4.cel", source.Cel);
        f.WriteSource("levels/l4data/l4.min", min);
        f.WriteSource("levels/l4data/l4.til", new byte[8]);
        f.WriteSource("levels/l4data/l4.sol", [0, 0]);
        for (var palette = 1; palette <= 4; palette++) f.WriteSource($"levels/l4data/l4_{palette}.pal", BuildPalette());
        var loaded = NativePlayerArtProfiles.LoadDirectories([f.ProfileRoot]);
        var profiles = new NativePlayerArtProfileSet(loaded.ContentManifestHashes, [.. loaded.LevelBindings,
            .. Enumerable.Range(13, 4).Select(level => new NativePlayerArtLevelBinding(f.ManifestHash, (uint)level, "hell"))]);
        var output = Path.Combine(f.Root, "hell");
        NativeSceneArtCompiler.Import(f.Options(output), profiles);
        var json = File.ReadAllText(Path.Combine(output, "native-scene-catalog.json"));
        Assert.True(NativeSceneCatalog.TryParse(json, out var catalog, out var errors), string.Join(" ", errors));
        for (uint level = 13; level <= 16; level++) {
            Assert.True(catalog!.TryResolveFamily(f.ManifestHash, level, out var family));
            Assert.Equal(NativeSceneLocation.Hell, family.Location);
            Assert.Equal(12, family.MicroTileLength);
            Assert.Equal(12, family.GetSlots(1).Count);
            Assert.NotNull(family.GetSlots(1)[11].Raster);
            Assert.Equal(9, family.GetSlots(1)[11].SourceFrameId);
            Assert.True(family.HasValidFinePieceLayer(1, 1, [1]));
        }
        using var document = JsonDocument.Parse(json);
        var hell = document.RootElement.GetProperty("families").EnumerateArray().Single(v => v.GetProperty("location").GetString() == "hell");
        var hidden = hell.GetProperty("frames").EnumerateArray().Single(v => v.GetProperty("sourceFrameId").GetUInt16() == 2);
        Assert.Equal(12, hidden.GetProperty("firstUseSlotIndex").GetInt32());
        var paths = hell.GetProperty("sourceHashes").EnumerateArray().Select(v => v.GetProperty("path").GetString()).ToArray();
        Assert.Contains("levels/l1data/l1s.cel", paths);
        Assert.DoesNotContain("levels/l4data/l4s.cel", paths);
        for (var palette = 1; palette <= 4; palette++) Assert.Contains($"levels/l4data/l4_{palette}.pal", paths);
        f.WriteSource("levels/l4data/l4.min", min[..^2]);
        var failed = Path.Combine(f.Root, "truncated-hell");
        Assert.Throws<InvalidDataException>(() => NativeSceneArtCompiler.Import(f.Options(failed), profiles));
        Assert.False(Directory.Exists(failed));
    }
}
