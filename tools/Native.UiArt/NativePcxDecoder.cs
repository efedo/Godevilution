using System.Buffers.Binary;
using Devilution.Client.PresentationAssets;
using Devilution.Tools.NativeTownerArt;

namespace Devilution.Tools.NativeUiArt;

public sealed record NativePcxSheet(IReadOnlyList<NativeTownerCelFrame> Frames, byte[]? Palette);

/** Decodes the 8-bit PCX sprite strips used by pcx_to_clx.cpp, with separate opacity. */
public static class NativePcxDecoder
{
    public static NativePcxSheet Decode(ReadOnlySpan<byte> data, int frameCountOrNegativeHeight = 1, byte? transparentIndex = null,
        bool readPalette = true)
    {
        const int header = 128;
        if (data.Length is <= header or > NativeTownerCelDecoder.MaximumInputBytes
            || data[0] != 0x0a || data[2] != 1 || data[3] != 8 || data[65] != 1)
            throw new InvalidDataException("Expected one 8-bit indexed, RLE-encoded PCX plane.");

        var width = Read16(data, 8) - Read16(data, 4) + 1;
        var height = Read16(data, 10) - Read16(data, 6) + 1;
        var stride = Read16(data, 66);
        if (width is < 1 or > NativeUiCatalogFormat.MaximumDimension || height < 1
            || stride < width || stride > NativeUiCatalogFormat.MaximumDimension
            || (long)stride * height > NativeUiCatalogFormat.MaximumAtlasPixels)
            throw new InvalidDataException("Invalid PCX size or scanline stride.");

        var frameHeight = frameCountOrNegativeHeight switch {
            < 0 and >= -NativeUiCatalogFormat.MaximumDimension => -frameCountOrNegativeHeight,
            > 0 and <= NativeUiCatalogFormat.MaximumFrames => height / frameCountOrNegativeHeight,
            _ => 0,
        };
        // PcxToClx imports only whole frames from an unpaletted fixed-height strip (heros.pcx).
        if (frameHeight is < 1 or > NativeUiCatalogFormat.MaximumDimension || height < frameHeight
            || (readPalette || frameCountOrNegativeHeight > 0) && height % frameHeight != 0
            || height / frameHeight > NativeUiCatalogFormat.MaximumFrames
            || (frameCountOrNegativeHeight > 0 && height % frameCountOrNegativeHeight != 0))
            throw new InvalidDataException("PCX sprite strip does not match its native frame count or height.");

        var frames = new List<NativeTownerCelFrame>(height / frameHeight);
        var scanline = new byte[stride];
        var cursor = header;
        for (var frame = 0; frame < height / frameHeight; frame++) {
            var indices = new byte[width * frameHeight];
            var opacity = new byte[indices.Length];
            for (var y = 0; y < frameHeight; y++) {
                for (var x = 0; x < stride;) {
                    if (cursor >= data.Length) throw new InvalidDataException("Truncated PCX scanline.");
                    var value = data[cursor++];
                    var run = 1;
                    if (value >= 0xc0) {
                        run = value & 0x3f;
                        if (run == 0 || cursor >= data.Length) throw new InvalidDataException("Invalid PCX RLE run.");
                        value = data[cursor++];
                    }
                    if (run > stride - x) throw new InvalidDataException("PCX RLE overruns its scanline.");
                    scanline.AsSpan(x, run).Fill(value);
                    x += run;
                }
                scanline.AsSpan(0, width).CopyTo(indices.AsSpan(y * width));
            }
            for (var i = 0; i < indices.Length; i++)
                opacity[i] = indices[i] == transparentIndex ? (byte)0 : (byte)255;
            frames.Add(new(width, frameHeight, indices, opacity));
        }

        if (!readPalette || cursor == data.Length) return new(frames, null);
        if (data.Length - cursor != 769 || data[cursor] != 0x0c)
            throw new InvalidDataException("Invalid PCX palette trailer.");
        return new(frames, data[(cursor + 1)..].ToArray());
    }

    private static int Read16(ReadOnlySpan<byte> data, int offset) => BinaryPrimitives.ReadUInt16LittleEndian(data[offset..]);
}
