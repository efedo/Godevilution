namespace Devilution.Client.PresentationAssets;

/** palette_blending.cpp GenerateBlendedLookupTable. Entries are native framebuffer indices. */
internal sealed class NativeWallPaletteBlend
{
    private readonly NearestPalette search;
    public byte[] Indices { get; private set; } = new byte[256 * 256];

    public NativeWallPaletteBlend(NativeSceneLocation location, ReadOnlySpan<byte> palette)
    {
        if (palette.Length != 768) throw new ArgumentException("A native palette contains 256 RGB triples.", nameof(palette));
        search = new NearestPalette(palette.ToArray(), location == NativeSceneLocation.Caves);
        for (var left = 0; left < 256; left++) {
            Indices[left * 256 + left] = (byte)left;
            for (var right = left + 1; right < 256; right++)
                WriteBlend(palette, left, right);
        }
    }

    internal void RotateCavesAxes(int phase)
    {
        if (phase == 0) return;
        var previous = Indices;
        Indices = new byte[previous.Length];
        for (var y = 0; y < 256; y++)
            for (var x = 0; x < 256; x++)
                Indices[y * 256 + x] = Resolve(previous, NativeSceneLocation.Caves, (byte)x, (byte)y, phase);
    }

    // UpdateBlendedLookupTableSingleColor uses the original nearest-color tree.
    internal void ReplaceColor(ReadOnlySpan<byte> logical, int index)
    {
        Indices[index * 256 + index] = (byte)index;
        for (var other = 0; other < 256; other++)
            if (other != index)
                WriteBlend(logical, index, other);
    }

    private void WriteBlend(ReadOnlySpan<byte> palette, int left, int right)
    {
        var a = left * 3;
        var b = right * 3;
        var color = search.Find((palette[a] + palette[b]) / 2,
            (palette[a + 1] + palette[b + 1]) / 2, (palette[a + 2] + palette[b + 2]) / 2);
        Indices[left * 256 + right] = Indices[right * 256 + left] = color;
    }

    // palette.cpp CycleColors rotates both lookup axes, leaving the stored output indices alone.
    public static byte Resolve(ReadOnlySpan<byte> table, NativeSceneLocation location, byte front, byte behind, int phase)
        => table[NativeWorldPalette.DisplayIndex(location, behind, phase) * 256
            + NativeWorldPalette.DisplayIndex(location, front, phase)];

    /** PaletteKdTree's five RGB subdivisions, lower median + 1, and first-visited tie rule. */
    private sealed class NearestPalette
    {
        private const int FirstLeaf = 31;
        private readonly byte[] palette;
        private readonly byte[] pivots = new byte[FirstLeaf];
        private readonly byte[][] leaves = new byte[32][];

        public NearestPalette(byte[] palette, bool excludeCavesCycle)
        {
            this.palette = palette;
            var indices = Enumerable.Range(0, 256).Where(i => !excludeCavesCycle || i is < 1 or > 31)
                .Select(i => (byte)i).ToArray();
            Split(indices, 0, 0);
        }

        private void Split(byte[] indices, int node, int depth)
        {
            if (node >= FirstLeaf) {
                leaves[node - FirstLeaf] = indices;
                return;
            }
            var axis = depth % 3;
            // The native median counts the original ascending palette order inside each split.
            Span<int> counts = stackalloc int[256];
            counts.Clear();
            foreach (var index in indices) counts[palette[index * 3 + axis]]++;
            var target = (indices.Length + 1) / 2;
            var sum = 0;
            var pivot = 0;
            for (; sum < target; pivot++) sum += counts[pivot];
            pivots[node] = unchecked((byte)pivot);
            Split(indices.Where(index => palette[index * 3 + axis] < pivots[node]).ToArray(), node * 2 + 1, depth + 1);
            Split(indices.Where(index => palette[index * 3 + axis] >= pivots[node]).ToArray(), node * 2 + 2, depth + 1);
        }

        public byte Find(int r, int g, int b)
        {
            var bestDistance = int.MaxValue;
            byte best = 0;
            Visit(0, 0, r, g, b, ref bestDistance, ref best);
            return best;
        }

        private void Visit(int node, int depth, int r, int g, int b, ref int bestDistance, ref byte best)
        {
            if (node >= FirstLeaf) {
                foreach (var index in leaves[node - FirstLeaf]) {
                    var at = index * 3;
                    var distance = Square(r - palette[at]) + Square(g - palette[at + 1]) + Square(b - palette[at + 2]);
                    if (distance >= bestDistance) continue;
                    best = index;
                    bestDistance = distance;
                }
                return;
            }
            var coordinate = (depth % 3) switch { 0 => r, 1 => g, _ => b };
            var delta = coordinate - pivots[node];
            var left = node * 2 + 1;
            var right = left + 1;
            Visit(delta < 0 ? left : right, depth + 1, r, g, b, ref bestDistance, ref best);
            if (Square(delta) < bestDistance)
                Visit(delta < 0 ? right : left, depth + 1, r, g, b, ref bestDistance, ref best);
        }

        private static int Square(int value) => value * value;
    }
}
