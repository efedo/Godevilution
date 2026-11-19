using System.Buffers.Binary;
using Devilution.Tools.NativeTownerArt;
using Devilution.Tools.NativeUiArt;
using Xunit;

namespace Devilution.Client.Protocol.Tests;

public sealed class NativeUiDecoderTests
{
    [Fact]
    public void PcxStripsPreservePaletteIndicesAndSkipPaddedBytes()
    {
        var palette = Enumerable.Range(0, 768).Select(i => (byte)i).ToArray();
        var pcx = NativeUiTestImages.Pcx(3, 4, 4,
            [0, 0xc2, 250, 7, 2, 3, 4, 7, 0xc3, 5, 7, 0xc1, 255, 0, 1, 7], palette);
        var image = NativePcxDecoder.Decode(pcx, -2, transparentIndex: 250);
        Assert.Equal(palette, image.Palette);
        Assert.Equal(2, image.Frames.Count);
        Assert.Equal((3, 2), (image.Frames[0].Width, image.Frames[0].Height));
        Assert.Equal(new byte[] { 0, 250, 250, 2, 3, 4 }, image.Frames[0].Indices);
        Assert.Equal(new byte[] { 255, 0, 0, 255, 255, 255 }, image.Frames[0].Opacity);
        Assert.Equal(new byte[] { 5, 5, 5, 255, 0, 1 }, image.Frames[1].Indices);
    }

    [Fact]
    public void HeroPortraitsIgnoreTheTrailingScanlineWhenNoPaletteIsRequested()
    {
        var data = NativeUiTestImages.Pcx(2, 153, 2, [..Enumerable.Repeat((byte)7, 152), ..Enumerable.Repeat((byte)8, 152), 9, 9]);
        var sheet = NativePcxDecoder.Decode(data, -76, readPalette: false);
        Assert.Null(sheet.Palette);
        Assert.Collection(sheet.Frames,
            frame => { Assert.Equal(76, frame.Height); Assert.All(frame.Indices, pixel => Assert.Equal(7, pixel)); },
            frame => { Assert.Equal(76, frame.Height); Assert.All(frame.Indices, pixel => Assert.Equal(8, pixel)); });
        Assert.Throws<InvalidDataException>(() => NativePcxDecoder.Decode(data, -76));
        Assert.Throws<InvalidDataException>(() => NativePcxDecoder.Decode(data.AsSpan(0, 128 + 303), -76, readPalette: false));
    }

    [Theory]
    [InlineData("zero run")] [InlineData("overrun")] [InlineData("truncated")] [InlineData("palette")]
    [InlineData("multiple planes")] [InlineData("wrong frame count")] [InlineData("image height")]
    public void InvalidPcxIsRejected(string fault)
    {
        var raster = fault switch {
            "zero run" => new byte[] { 0xc0, 1 },
            "overrun" => new byte[] { 0xc5, 1 },
            "truncated" => new byte[] { 0xc4 },
            "palette" => new byte[] { 0xc4, 1, 0x0c, 1 },
            _ => new byte[] { 0xc4, 1 },
        };
        var pcx = NativeUiTestImages.Pcx(4, 1, 4, raster);
        if (fault == "multiple planes") pcx[65] = 2;
        if (fault == "image height") BinaryPrimitives.WriteUInt16LittleEndian(pcx.AsSpan(10), 65535);
        Assert.Throws<InvalidDataException>(() => NativePcxDecoder.Decode(pcx, fault == "wrong frame count" ? 2 : 1));
    }

    [Fact]
    public void WideCelUsesNativeFrameHeadersAndBottomUpRows()
    {
        var first = new byte[] { 10, 0, 0, 0, 0, 0, 0, 0, 0, 0, 1, 11, 0x80, 0x80, 0xc1,
            1, 0, 0x80, 0x80, 0xc1 };
        var second = new byte[] { 1, 8, 0xff };
        var list = NativeTownerCelDecoder.DecodeUiList(NativeUiTestImages.List([first, second]), 0, [320, 2]);
        Assert.Equal((320, 2), (list[0].Width, list[0].Height));
        Assert.Equal(0, list[0].Indices[0]);
        Assert.Equal(255, list[0].Opacity[0]);
        Assert.Equal(0, list[0].Opacity[1]);
        Assert.Equal(11, list[0].Indices[320]);
        Assert.Equal(new byte[] { 8, 0 }, list[1].Indices);
    }

    [Theory]
    [InlineData("frame header")] [InlineData("run")] [InlineData("offset")]
    public void CelRejectsTruncatedHeadersRleAndDirectories(string fault)
    {
        var frame = fault == "frame header" ? new byte[] { 10, 0, 0 } : new byte[] { 3, 1, 2 };
        var cel = NativeUiTestImages.List([frame]);
        if (fault == "offset") BinaryPrimitives.WriteUInt32LittleEndian(cel.AsSpan(4), 0);
        Assert.Throws<InvalidDataException>(() => NativeTownerCelDecoder.DecodeUiList(cel, 3));
    }

    [Fact]
    public void ClxKeepsVariableGlyphWidthsAndRetainsZeroWidthLanguageHoles()
    {
        // Bottom row: literal opaque zero, transparent cell, palette index 8.
        // Top row: a three-pixel fill. A CLX header may carry extra bytes after its width and height.
        var glyph = NativeUiTestImages.Clx(3, 2, [255, 0, 1, 255, 8, 0xbc, 9], header: 10);
        var blank = NativeUiTestImages.Clx(0, 20, []);
        var frames = NativeUiClxDecoder.Decode(NativeUiTestImages.List([glyph, blank]));
        Assert.Equal(new byte[] { 9, 9, 9, 0, 0, 8 }, frames[0].Indices);
        Assert.Equal(new byte[] { 255, 255, 255, 255, 0, 255 }, frames[0].Opacity);
        Assert.Equal((0, 20), (frames[1].Width, frames[1].Height));
        Assert.Empty(frames[1].Indices);
    }

    [Theory]
    [InlineData("short list")] [InlineData("bad frame header")] [InlineData("short literal")]
    [InlineData("cross row")] [InlineData("excess data")]
    public void ClxRejectsInvalidDeclaredFrames(string fault)
    {
        var frame = fault switch {
            "short literal" => NativeUiTestImages.Clx(2, 1, [254, 1]),
            "cross row" => NativeUiTestImages.Clx(2, 2, [253, 1, 2, 3, 1]),
            "excess data" => NativeUiTestImages.Clx(2, 1, [3]),
            _ => NativeUiTestImages.Clx(2, 1, [2]),
        };
        var clx = NativeUiTestImages.List([frame]);
        if (fault == "bad frame header") clx[12] = 5;
        if (fault == "short list") Array.Resize(ref clx, clx.Length - 1);
        Assert.Throws<InvalidDataException>(() => NativeUiClxDecoder.Decode(clx));
    }
}

/** Synthetic indexed images exercise the same decoders used for the private archive import. */
internal static class NativeUiTestImages
{
    public static byte[] Pcx(int width, int height, int stride, byte[] pixels, byte[]? palette = null)
    {
        var data = new byte[128 + pixels.Length + (palette is null ? 0 : 769)];
        data[0] = 0x0a;
        data[1] = 5;
        data[2] = 1;
        data[3] = 8;
        data[65] = 1;
        BinaryPrimitives.WriteUInt16LittleEndian(data.AsSpan(8), (ushort)(width - 1));
        BinaryPrimitives.WriteUInt16LittleEndian(data.AsSpan(10), (ushort)(height - 1));
        BinaryPrimitives.WriteUInt16LittleEndian(data.AsSpan(66), (ushort)stride);
        pixels.CopyTo(data, 128);
        if (palette is not null) {
            data[128 + pixels.Length] = 0x0c;
            palette.CopyTo(data, 129 + pixels.Length);
        }
        return data;
    }

    public static byte[] List(IReadOnlyList<byte[]> frames)
    {
        var offset = (frames.Count + 2) * 4;
        var data = new byte[offset + frames.Sum(frame => frame.Length)];
        BinaryPrimitives.WriteInt32LittleEndian(data, frames.Count);
        for (var i = 0; i < frames.Count; i++) {
            BinaryPrimitives.WriteInt32LittleEndian(data.AsSpan((i + 1) * 4), offset);
            frames[i].CopyTo(data, offset);
            offset += frames[i].Length;
        }
        BinaryPrimitives.WriteInt32LittleEndian(data.AsSpan((frames.Count + 1) * 4), offset);
        return data;
    }

    public static byte[] Clx(int width, int height, byte[] runs, int header = 6)
    {
        var bytes = new byte[header + runs.Length];
        BinaryPrimitives.WriteUInt16LittleEndian(bytes, (ushort)header);
        BinaryPrimitives.WriteUInt16LittleEndian(bytes.AsSpan(2), (ushort)width);
        BinaryPrimitives.WriteUInt16LittleEndian(bytes.AsSpan(4), (ushort)height);
        runs.CopyTo(bytes, header);
        return bytes;
    }
}
