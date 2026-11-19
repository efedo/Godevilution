using System.Buffers.Binary;
using System.IO.Compression;

namespace Devilution.Client.PresentationAssets;

/** The native indices of opaque pixels, in the same layout as the diffuse PNG.
 * A private ancillary chunk keeps old texture loaders and pack catalogs compatible. */
public static class NativeWorldAtlasIndices
{
    public static ReadOnlySpan<byte> ChunkName => "gdIx"u8;
    private static ReadOnlySpan<byte> Signature => [137, 80, 78, 71, 13, 10, 26, 10];
    private const int MaximumPixels = 4 * 1024 * 1024;

    public static byte[] Encode(ReadOnlySpan<byte> indices)
    {
        if (indices.Length is < 1 or > MaximumPixels)
            throw new InvalidDataException("Native atlas indices exceed the pixel bound.");
        using var buffer = new MemoryStream();
        using (var compressor = new ZLibStream(buffer, CompressionLevel.Optimal, leaveOpen: true))
            compressor.Write(indices);
        return buffer.ToArray();
    }

    public static byte[]? Decode(byte[] png, int width, int height)
    {
        if (width <= 0 || height <= 0 || (long)width * height > MaximumPixels) return null;
        ReadOnlySpan<byte> bytes = png;
        if (!bytes.StartsWith(Signature)) return null;
        for (var offset = 8; offset <= bytes.Length - 12;) {
            var length = BinaryPrimitives.ReadUInt32BigEndian(bytes[offset..]);
            if (length > bytes.Length - offset - 12) return null;
            var name = bytes.Slice(offset + 4, 4);
            if (name.SequenceEqual("IEND"u8)) break;
            if (name.SequenceEqual(ChunkName)) {
                try {
                    using var stream = new ZLibStream(new MemoryStream(png, offset + 8, (int)length), CompressionMode.Decompress);
                    var result = new byte[width * height];
                    stream.ReadExactly(result);
                    return stream.ReadByte() == -1 ? result : null;
                } catch (Exception exception) when (exception is InvalidDataException or EndOfStreamException) {
                    return null;
                }
            }
            offset += (int)length + 12;
        }
        return null;
    }
}
