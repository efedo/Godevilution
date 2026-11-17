using System.Buffers.Binary;
using Devilution.Tools.NativeSceneArt;
using Xunit;

namespace Devilution.Client.Protocol.Tests;

public sealed partial class NativeSceneArtImporterTests
{
    [Theory]
    [InlineData("town")] [InlineData("cathedral")] [InlineData("catacombs")] [InlineData("caves")] [InlineData("hell")]
    public void ImportAppliesExactlyTheNativeLoadLevelSolCorrectionsWithoutDiscardingSourceFlags(string location)
    {
        // dungeon_common.cpp LoadLevelSOLData: Cathedral arches/pillar, no Catacombs changes, Caves stair/fences.
        var source = BuildSyntheticFamily();
        var sol = Enumerable.Range(0, 512).Select(index => (byte)(index % 16 == 0 ? 1 : 8)).ToArray();
        sol[481] = 4; sol[487] = 2;
        var original = sol.ToArray(); var expected = sol.ToArray();
        if (location == "cathedral") {
            foreach (var piece in new[] { 9, 15, 16, 20, 21, 51, 56, 58, 61, 63, 65, 72, 208, 247, 253, 257, 323, 450 }) expected[piece] |= 6;
            expected[27] |= 4; expected[28] |= 4; expected[403] |= 2; expected[24] |= 2;
        } else if (location == "caves") {
            expected[170] |= 4; expected[481] |= 1; expected[487] |= 1;
        } else if (location == "hell") {
            expected[210] = 0;
        }
        var min = new byte[512 * (location is "town" or "hell" ? 16 : 10) * sizeof(ushort)];
        var family = NativeSceneArtDecoder.DecodeFamily(location, source.Cel, min, source.Til, sol, source.Palette);
        Assert.Equal(expected, family.Pieces.Select(piece => piece.Properties));
        Assert.Equal(original, sol);
    }

    [Theory]
    [InlineData(170, 4)] [InlineData(481, 1)] [InlineData(487, 1)]
    public void CorrectedCavesPiecesKeepWallRastersInsteadOfBeingConvertedIntoFloorFoliage(int pieceId, byte flags)
    {
        var source = BuildSyntheticFamily();
        var min = new byte[(pieceId + 1) * 10 * sizeof(ushort)];
        // Native MIN swizzle puts render slot zero at disk slot eight. A unique transparent-square first use
        // proves that SOL correction happens before FindFirstUses and the floor-to-triangle conversion.
        BinaryPrimitives.WriteUInt16LittleEndian(min.AsSpan(pieceId * 20 + 16), 0x1001);
        var family = NativeSceneArtDecoder.DecodeFamily("caves", source.Cel, min, source.Til, new byte[pieceId + 1], source.Palette);
        var piece = family.Pieces[pieceId];
        Assert.Equal(flags, piece.Properties); Assert.False(piece.IsFloorPiece);
        var slot = piece.Slots[0];
        Assert.False(slot.IsFloorBase); Assert.Null(slot.FloorRaster); Assert.NotNull(slot.ContentRaster);
        Assert.Equal(NativeSceneTileType.TransparentSquare, slot.DrawType);
        var frame = Assert.Single(family.Frames);
        Assert.False(frame.IsFloorTransform); Assert.Equal(NativeSceneTileType.TransparentSquare, frame.StoredType);
    }
}
