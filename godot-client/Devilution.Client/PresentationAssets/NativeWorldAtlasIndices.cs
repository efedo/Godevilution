using System.Buffers;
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
        try {
            using var image = new MemoryStream(png, writable: false);
            var size = LocateIndexPlane(image, width, height);
            if (size <= 0) return null;
            using var data = new ZLibStream(new MemoryStream(png, (int)image.Position, size), CompressionMode.Decompress);
            var result = new byte[width * height];
            data.ReadExactly(result);
            return data.ReadByte() == -1 ? result : null;
        } catch (Exception exception) when (exception is InvalidDataException or EndOfStreamException) {
            return null;
        }
    }

    /** Check the private index plane without reading the diffuse PNG data or allocating a decoded atlas. */
    public static bool HasValidIndexPlane(Stream png, int width, int height)
    {
        try {
            var size = LocateIndexPlane(png, width, height);
            if (size <= 0) return false;
            var buffer = ArrayPool<byte>.Shared.Rent(size);
            try {
                png.ReadExactly(buffer.AsSpan(0, size));
                using var data = new ZLibStream(new MemoryStream(buffer, 0, size), CompressionMode.Decompress);
                Span<byte> pixels = stackalloc byte[8192];
                var remaining = width * height;
                while (remaining != 0) {
                    var count = Math.Min(pixels.Length, remaining);
                    data.ReadExactly(pixels[..count]);
                    remaining -= count;
                }
                return data.ReadByte() == -1;
            } finally {
                ArrayPool<byte>.Shared.Return(buffer);
            }
        } catch (Exception exception) when (exception is InvalidDataException or EndOfStreamException) {
            return false;
        }
    }

    private static int LocateIndexPlane(Stream png, int width, int height)
    {
        if (width <= 0 || height <= 0 || (long)width * height > MaximumPixels) return -1;
        Span<byte> header = stackalloc byte[24];
        png.ReadExactly(header);
        if (!header[..8].SequenceEqual(Signature) || BinaryPrimitives.ReadUInt32BigEndian(header[8..]) != 13
            || !header[12..16].SequenceEqual("IHDR"u8) || BinaryPrimitives.ReadUInt32BigEndian(header[16..]) != width
            || BinaryPrimitives.ReadUInt32BigEndian(header[20..]) != height) return -1;
        png.Position += 9; // Rest of IHDR and its checksum.
        var chunk = header[..8];
        while (png.Position <= png.Length - 12) {
            png.ReadExactly(chunk);
            var length = BinaryPrimitives.ReadUInt32BigEndian(chunk);
            if (length > png.Length - png.Position - 4 || chunk[4..].SequenceEqual("IEND"u8)) return -1;
            if (chunk[4..].SequenceEqual(ChunkName))
                return length <= (long)width * height + 65536 ? (int)length : -1; // zlib overhead.
            png.Position += length + 4;
        }
        return -1;
    }
}
