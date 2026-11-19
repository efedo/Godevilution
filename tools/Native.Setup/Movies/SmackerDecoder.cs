// SPDX-License-Identifier: LGPL-2.1-or-later
// Smacker packet and block decoding follows libsmackerdec (Barry Duncan, 2011)
// and FFmpeg's smacker.c (Konstantin Shishkov, 2006).
using System.Buffers.Binary;
using Devilution.Client.PresentationAssets;

namespace Godevilution.Tools.Setup;

/** Sequential decoder for the SMK2/SMK4 indexed frames and track zero used by storm_svid.cpp. */
internal sealed partial class SmackerDecoder
{
    internal const int MaximumSourceBytes = 128 * 1024 * 1024;

    private readonly ReadOnlyMemory<byte> source;
    private readonly int[] sizes;
    private readonly byte[] flags;
    private readonly bool version4, packedAudio;
    private readonly Huffman map, colors, full, types;
    private readonly byte[] pixels;
    private readonly byte[] palette = new byte[768];
    private byte[] pcm = [];
    private int position, index;

    public NativeMovieVideo Video { get; }
    public NativeWaveFormat Audio { get; }
    public ReadOnlySpan<byte> Pixels => pixels;
    public ReadOnlySpan<byte> Palette => palette;
    public ReadOnlySpan<byte> AudioPacket => pcm.AsSpan(0, audioLength);

    public SmackerDecoder(ReadOnlyMemory<byte> source)
    {
        if (source.Length is < 104 or > MaximumSourceBytes)
            throw new InvalidDataException("Invalid Smacker source length.");
        this.source = source;
        var input = new Packet(source.Span);
        var signature = input.Take(4);
        version4 = signature.SequenceEqual("SMK4"u8);
        if (!version4 && !signature.SequenceEqual("SMK2"u8))
            throw new InvalidDataException("Expected an SMK2 or SMK4 movie.");

        var width = input.Int32();
        var height = input.Int32();
        var frames = input.Int32();
        var delay = input.Int32();
        var movieFlags = input.Int32();
        if (frames is < 1 or > NativeMovieVideo.MaximumFrames || (movieFlags & ~7) != 0)
            throw new InvalidDataException("Invalid Smacker frame count or flags.");
        // SVidPlayBegin uses an integer FPS, then converts back to Smacker time units (10 microseconds).
        var fps = delay switch { > 0 => 1000 / delay, < 0 => (int)(100000L / -(long)delay), _ => 10 };
        if (fps is < 1 or > 1000)
            throw new InvalidDataException("Invalid Smacker frame rate.");
        Video = new(width, height, frames + (movieFlags & 1), 100000 / fps);
        if (!Video.IsValid || (width & 3) != 0 || (height & 3) != 0)
            throw new InvalidDataException("Invalid Smacker block dimensions.");
        pixels = new byte[Video.PixelCount];

        input.Take(7 * 4); // Maximum sizes of the seven audio tracks.
        var treeSize = input.Int32();
        var mapSize = input.Int32();
        var colorSize = input.Int32();
        var fullSize = input.Int32();
        var typeSize = input.Int32();
        var audio = (uint)input.Int32();
        input.Take(6 * 4 + 4); // Six alternate track descriptors and the reserved word.
        packedAudio = (audio & 0x80000000) != 0;
        var rate = (int)(audio & 0xffffff);
        if (rate != 0) {
            Audio = new(rate, (audio & 0x10000000) == 0 ? 1 : 2, (audio & 0x20000000) == 0 ? 8 : 16, 1);
            if (rate is < 8000 or > 192000 || (audio & 0x0c000000) != 0)
                throw new InvalidDataException("Unsupported Smacker audio track zero.");
        }

        sizes = new int[Video.Frames];
        long total = 0;
        for (var frame = 0; frame < sizes.Length; frame++) {
            var size = input.Int32() & ~3;
            if (size < 0) throw new InvalidDataException("Invalid Smacker frame size.");
            sizes[frame] = size;
            total += size;
        }
        flags = input.Take(Video.Frames).ToArray();
        var trees = new Bits(input.Take(treeSize));
        map = Huffman.ReadWide(ref trees, mapSize);
        colors = Huffman.ReadWide(ref trees, colorSize);
        full = Huffman.ReadWide(ref trees, fullSize);
        types = Huffman.ReadWide(ref trees, typeSize);
        position = input.Position;
        if (total > source.Length - position)
            throw new InvalidDataException("The Smacker frame table exceeds the source.");
    }

    public bool Advance()
    {
        if (index == sizes.Length) return false;
        var frame = new Packet(source.Span.Slice(position, sizes[index]));
        var flagsForFrame = flags[index];
        position += sizes[index++];
        if ((flagsForFrame & 1) != 0) {
            var length = frame.Byte() * 4;
            ReadPalette(frame.Take(length - 1));
        }
        audioLength = 0;
        for (var track = 0; track < 7; track++) {
            if ((flagsForFrame & (2 << track)) == 0) continue;
            var length = frame.Int32();
            if (length < 4) throw new InvalidDataException("Invalid Smacker audio packet size.");
            var packet = frame.Take(length - 4);
            if (track == 0) ReadAudio(packet);
        }
        DecodeFrame(frame.Remaining);
        return true;
    }

    // libsmackerdec ReadPacket. Palette entries are kept, copied from the previous palette, or written as RGB6.
    private void ReadPalette(ReadOnlySpan<byte> data)
    {
        Span<byte> previous = stackalloc byte[768];
        palette.CopyTo(previous);
        var input = new Packet(data);
        for (var color = 0; color < 256;) {
            var code = input.Byte();
            if ((code & 0x80) != 0) {
                color += (code & 0x7f) + 1;
                if (color > 256) throw new InvalidDataException("Smacker palette skip exceeds 256 colors.");
            } else if ((code & 0x40) != 0) {
                var offset = input.Byte();
                var count = (code & 0x3f) + 1;
                if (offset + count > 256 || color + count > 256)
                    throw new InvalidDataException("Smacker palette copy exceeds 256 colors.");
                previous.Slice(offset * 3, count * 3).CopyTo(palette.AsSpan(color * 3));
                color += count;
            } else {
                palette[color * 3] = Expand(code);
                palette[color * 3 + 1] = Expand(input.Byte() & 63);
                palette[color * 3 + 2] = Expand(input.Byte() & 63);
                color++;
            }
        }

        static byte Expand(int color) => (byte)((color << 2) | (color >> 4));
    }

    // libsmackerdec DecodeFrame. Skip blocks retain the previous frame in place.
    private void DecodeFrame(ReadOnlySpan<byte> data)
    {
        var input = new Bits(data);
        map.Reset(); colors.Reset(); full.Reset(); types.Reset();
        var stride = Video.Width;
        var columns = stride / 4;
        var blocks = pixels.Length / 16;
        for (var block = 0; block < blocks;) {
            var type = types.Decode(ref input);
            var count = (type >> 2) & 63;
            var run = count < 59 ? count + 1 : 128 << (count - 59);
            var end = Math.Min(blocks, block + run);
            var kind = type & 3;
            if (kind == 2) {
                block = end;
                continue;
            }
            var mode = kind == 1 && version4 ? (input.Bit() ? 1 : input.Bit() ? 2 : 0) : 0;
            for (; block < end; block++) {
                var offset = (block / columns) * stride * 4 + (block % columns) * 4;
                switch (kind) {
                case 0:
                    var pair = colors.Decode(ref input);
                    var mask = map.Decode(ref input);
                    for (var row = 0; row < 4; row++, offset += stride) {
                        for (var col = 0; col < 4; col++, mask >>= 1)
                            pixels[offset + col] = (byte)((mask & 1) != 0 ? pair >> 8 : pair);
                    }
                    break;
                case 1:
                    FillFullBlock(ref input, offset, mode);
                    break;
                case 3:
                    for (var row = 0; row < 4; row++, offset += stride)
                        pixels.AsSpan(offset, 4).Fill((byte)(type >> 8));
                    break;
                }
            }
        }
    }

    private void FillFullBlock(ref Bits input, int offset, int mode)
    {
        var stride = Video.Width;
        for (var row = 0; row < 4;) {
            var right = full.Decode(ref input);
            var left = mode == 1 ? 0 : full.Decode(ref input);
            var rows = mode == 0 ? 1 : 2;
            for (var repeat = 0; repeat < rows; repeat++, row++, offset += stride) {
                if (mode == 1) {
                    pixels[offset] = pixels[offset + 1] = (byte)right;
                    pixels[offset + 2] = pixels[offset + 3] = (byte)(right >> 8);
                } else {
                    BinaryPrimitives.WriteUInt16LittleEndian(pixels.AsSpan(offset, 2), (ushort)left);
                    BinaryPrimitives.WriteUInt16LittleEndian(pixels.AsSpan(offset + 2, 2), (ushort)right);
                }
            }
        }
    }

    private ref struct Packet
    {
        private readonly ReadOnlySpan<byte> source;
        public Packet(ReadOnlySpan<byte> source) => this.source = source;
        public int Position { get; private set; }
        public ReadOnlySpan<byte> Remaining => source[Position..];
        public ReadOnlySpan<byte> Take(int length)
        {
            if ((uint)length > (uint)(source.Length - Position))
                throw new InvalidDataException("Truncated Smacker packet.");
            var result = source.Slice(Position, length);
            Position += length;
            return result;
        }
        public byte Byte() => Take(1)[0];
        public int Int32() => BinaryPrimitives.ReadInt32LittleEndian(Take(4));
    }
}
