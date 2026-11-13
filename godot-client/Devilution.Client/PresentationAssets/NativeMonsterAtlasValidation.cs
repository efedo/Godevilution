using System.Buffers.Binary;

namespace Devilution.Client.PresentationAssets;

/** Validate dimensions and identity before the image decoder can allocate from an untrusted PNG header. */
public static class NativeMonsterAtlasValidation
{
    public static bool HasExpectedPng(ReadOnlySpan<byte> bytes, NativeMonsterAtlas atlas)
        => bytes.Length is >= 33 and <= NativeMonsterCatalog.MaximumAtlasFileBytes
            && bytes[..8].SequenceEqual(new byte[] { 137, 80, 78, 71, 13, 10, 26, 10 })
            && BinaryPrimitives.ReadUInt32BigEndian(bytes.Slice(8, 4)) == 13 && bytes.Slice(12, 4).SequenceEqual("IHDR"u8)
            && BinaryPrimitives.ReadUInt32BigEndian(bytes.Slice(16, 4)) == atlas.Width
            && BinaryPrimitives.ReadUInt32BigEndian(bytes.Slice(20, 4)) == atlas.Height
            && NativeMonsterCatalogFormat.Sha256(bytes) == atlas.Sha256;
}
