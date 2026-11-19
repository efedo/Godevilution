// SPDX-License-Identifier: LGPL-2.1-or-later
// Bit-order and Huffman history follow libsmackerdec (Barry Duncan, 2011)
// and FFmpeg's smacker.c (Konstantin Shishkov, 2006).
namespace Godevilution.Tools.Setup;

internal sealed partial class SmackerDecoder
{
    private ref struct Bits
    {
        private readonly ReadOnlySpan<byte> bytes;
        private int position;
        public Bits(ReadOnlySpan<byte> bytes) => this.bytes = bytes;

        public int Read(int count)
        {
            if (position > bytes.Length * 8 - count)
                throw new InvalidDataException("Truncated Smacker bit stream.");
            var value = 0;
            for (var shift = 0; shift < count;) {
                var offset = position & 7;
                var take = Math.Min(count - shift, 8 - offset);
                value |= ((bytes[position >> 3] >> offset) & ((1 << take) - 1)) << shift;
                shift += take;
                position += take;
            }
            return value;
        }

        public bool Bit() => Read(1) != 0;
    }

    /** Smacker's flattened trees store a right-child index at branches and RGB/fill/delta codes at leaves. */
    private sealed class Huffman(int[] nodes, int[]? history = null)
    {
        public static Huffman ReadSmall(ref Bits input)
        {
            if (!input.Bit()) return new([0]);
            var nodes = new List<int>();
            ReadNode(ref input, nodes, 511, 0, null, null);
            input.Bit(); // Closing tag.
            return new(nodes.ToArray());
        }

        public static Huffman ReadWide(ref Bits input, int size)
        {
            if (size is < 0 or > 512 * 1024)
                throw new InvalidDataException("Smacker Huffman table is outside its size bound.");
            if (!input.Bit()) return new([0]);
            var lo = ReadSmall(ref input);
            var hi = ReadSmall(ref input);
            var first = input.Read(16);
            var second = input.Read(16);
            var third = input.Read(16);
            var nodes = new List<int>();
            ReadNode(ref input, nodes, 2 * ((size + 3) / 4 + 3) - 1, 0, lo, hi);
            input.Bit(); // Closing tag.

            int[] history = [-1, -1, -1];
            for (var i = 0; i < nodes.Count; i++) {
                var slot = nodes[i] == first ? 0 : nodes[i] == second ? 1 : nodes[i] == third ? 2 : -1;
                if (slot < 0) continue;
                history[slot] = i;
                nodes[i] = 0;
            }
            for (var i = 0; i < history.Length; i++) {
                if (history[i] >= 0) continue;
                history[i] = nodes.Count;
                nodes.Add(0);
            }
            return new(nodes.ToArray(), history);
        }

        private static void ReadNode(ref Bits input, List<int> nodes, int limit, int depth, Huffman? lo, Huffman? hi)
        {
            if (nodes.Count >= limit || depth > 256)
                throw new InvalidDataException("Smacker Huffman table exceeds its declared size or depth.");
            if (!input.Bit()) {
                nodes.Add(lo is null ? input.Read(8) : lo.Decode(ref input) | (hi!.Decode(ref input) << 8));
                return;
            }
            var branch = nodes.Count;
            nodes.Add(0);
            ReadNode(ref input, nodes, limit, depth + 1, lo, hi);
            nodes[branch] = ~nodes.Count;
            ReadNode(ref input, nodes, limit, depth + 1, lo, hi);
        }

        public void Reset()
        {
            if (history is not null)
                nodes[history[0]] = nodes[history[1]] = nodes[history[2]] = 0;
        }

        public int Decode(ref Bits input)
        {
            var index = 0;
            while (nodes[index] < 0)
                index = input.Bit() ? ~nodes[index] : index + 1;
            var value = nodes[index];
            if (history is not null && value != nodes[history[0]]) {
                nodes[history[2]] = nodes[history[1]];
                nodes[history[1]] = nodes[history[0]];
                nodes[history[0]] = value;
            }
            return value;
        }
    }
}
