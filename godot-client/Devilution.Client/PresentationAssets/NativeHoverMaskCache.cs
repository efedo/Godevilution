namespace Devilution.Client.PresentationAssets;

/**
 * Bounded storage for hover outline masks. Per-frame masks live in an LRU of at most Capacity entries.
 * Only the most recent atlas is kept, and only as a one-byte visibility map: the read-back RGBA image is
 * dropped as soon as the map is built. Visible means opaque and not palette index 0 (ClxDrawOutlineSkipColorZero).
 */
internal sealed class NativeHoverMaskCache<TMask> where TMask : class
{
    private readonly Dictionary<(ulong Atlas, int X, int Y, int Width, int Height), LinkedListNode<((ulong, int, int, int, int) Key, TMask Mask)>> entries = [];
    private readonly LinkedList<((ulong, int, int, int, int) Key, TMask Mask)> order = [];
    private (ulong Atlas, int Width, int Height, byte[] Visible)? atlas;

    public NativeHoverMaskCache(int capacity = 64)
        => Capacity = capacity > 0 ? capacity : throw new ArgumentOutOfRangeException(nameof(capacity));

    public int Capacity { get; }
    public int Count => entries.Count;
    public ulong? CachedAtlas => atlas?.Atlas;

    public bool TryGet(ulong atlasId, int x, int y, int width, int height, out TMask mask)
    {
        if (entries.TryGetValue((atlasId, x, y, width, height), out var node)) {
            order.Remove(node);
            order.AddFirst(node);
            mask = node.Value.Mask;
            return true;
        }
        mask = null!;
        return false;
    }

    public void Add(ulong atlasId, int x, int y, int width, int height, TMask mask)
    {
        var key = (atlasId, x, y, width, height);
        if (entries.Remove(key, out var old)) order.Remove(old);
        while (entries.Count >= Capacity && order.Last is { } last) {
            entries.Remove(last.Value.Key);
            order.RemoveLast();
        }
        entries[key] = order.AddFirst((key, mask));
    }

    public bool HasAtlas(ulong atlasId) => atlas?.Atlas == atlasId;

    /** Keeps one atlas as visibility bytes; any previously kept atlas is released. */
    public void SetAtlas(ulong atlasId, int width, int height, ReadOnlySpan<byte> alpha, ReadOnlySpan<byte> indices)
    {
        if (alpha.Length != checked(width * height) || (!indices.IsEmpty && indices.Length != alpha.Length))
            throw new ArgumentException("Invalid atlas raster.");
        var visible = new byte[alpha.Length];
        for (var i = 0; i < visible.Length; i++)
            visible[i] = (byte)(alpha[i] != 0 && (indices.IsEmpty || indices[i] != 0) ? 255 : 0);
        atlas = (atlasId, width, height, visible);
    }

    /** The outline (width+2 by height+2) of the kept atlas region, or null when the region is not inside it. */
    public byte[]? Outline(ulong atlasId, int x, int y, int width, int height)
    {
        if (atlas is not { } kept || kept.Atlas != atlasId || width <= 0 || height <= 0 || x < 0 || y < 0
            || x + width > kept.Width || y + height > kept.Height) return null;
        var region = new byte[width * height];
        for (var row = 0; row < height; row++)
            Array.Copy(kept.Visible, (y + row) * kept.Width + x, region, row * width, width);
        return NativeItemOutlineRaster.Mask(region, region, width, height);
    }
}
