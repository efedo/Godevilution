using System.Buffers.Binary;
using Devilution.Client.PresentationAssets;
using Devilution.Tools.NativeTownerArt;

namespace Devilution.Tools.NativeUiArt;

/** CLX list decoding for the open panel, menu and font assets. See clx_sprite.hpp and clx_decode.hpp. */
public static class NativeUiClxDecoder
{
    public static IReadOnlyList<NativeTownerCelFrame> Decode(ReadOnlySpan<byte> data)
    {
        if (data.Length is < 12 or > NativeTownerCelDecoder.MaximumInputBytes)
            throw new InvalidDataException("Invalid CLX list size.");
        var count = BinaryPrimitives.ReadUInt32LittleEndian(data);
        if (count is < 1 or > NativeUiCatalogFormat.MaximumFrames)
            throw new InvalidDataException("Invalid CLX list frame count.");
        var tableEnd = ((int)count + 2) * 4;
        if (tableEnd > data.Length || ReadOffset(data, 4) != tableEnd || ReadOffset(data, tableEnd - 4) != data.Length)
            throw new InvalidDataException("Invalid CLX frame directory.");

        var frames = new List<NativeTownerCelFrame>((int)count);
        var start = tableEnd;
        long pixels = 0;
        for (var i = 0; i < count; i++) {
            var end = ReadOffset(data, (i + 2) * 4);
            if (end > data.Length || end - start < 6) throw new InvalidDataException("Invalid CLX frame bounds.");
            var frame = data[start..end];
            var header = Read16(frame, 0);
            var width = Read16(frame, 2);
            var height = Read16(frame, 4);
            pixels += (long)width * height;
            if (header < 6 || header > frame.Length || width > NativeUiCatalogFormat.MaximumDimension
                || height > NativeUiCatalogFormat.MaximumDimension || pixels > NativeUiCatalogFormat.MaximumAtlasPixels)
                throw new InvalidDataException($"Invalid CLX dimensions/header in frame {i}.");
            frames.Add(DecodeFrame(frame[header..], width, height));
            start = end;
        }
        return frames;
    }

    private static NativeTownerCelFrame DecodeFrame(ReadOnlySpan<byte> data, int width, int height)
    {
        var indices = new byte[width * height];
        var opacity = new byte[indices.Length];
        var source = 0;
        var pixel = 0;
        while (source < data.Length) {
            var control = data[source++];
            var skip = control < 0x80;
            var fill = !skip && control < 0xbf;
            var run = skip ? control : fill ? 0xbf - control : 256 - control;
            if (run == 0 || run > indices.Length - pixel)
                throw new InvalidDataException("Invalid CLX run length.");
            if (!skip) {
                var encodedLength = fill ? 1 : run;
                var x = pixel % width;
                if (encodedLength > data.Length - source || run > width - x)
                    throw new InvalidDataException("CLX opaque run overruns its data or row.");
                // Native draws from the bottom left. Publish top-down texture rows.
                var dest = (height - 1 - pixel / width) * width + x;
                if (fill) indices.AsSpan(dest, run).Fill(data[source]);
                else data.Slice(source, run).CopyTo(indices.AsSpan(dest, run));
                opacity.AsSpan(dest, run).Fill(255);
                source += encodedLength;
            }
            pixel += run;
        }
        if (pixel != indices.Length) throw new InvalidDataException("CLX frame ends before its declared dimensions.");
        return new(width, height, indices, opacity);
    }

    private static int Read16(ReadOnlySpan<byte> data, int offset) => BinaryPrimitives.ReadUInt16LittleEndian(data[offset..]);
    private static int ReadOffset(ReadOnlySpan<byte> data, int offset)
    {
        var value = BinaryPrimitives.ReadUInt32LittleEndian(data[offset..]);
        if (value > int.MaxValue) throw new InvalidDataException("CLX offset is out of range.");
        return (int)value;
    }
}
