namespace Devilution.Client.PresentationAssets;

/**
 * Bounded storage for hover outline masks: one per sprite frame, in an LRU of at most Capacity entries. The atlas masks
 * they are cut from stay with their textures (NativeAtlasOpacity), so an evicted frame is only cut again.
 */
internal sealed class NativeHoverMaskCache<TMask> where TMask : class
{
    private readonly Dictionary<(ulong Atlas, int X, int Y, int Width, int Height), LinkedListNode<((ulong, int, int, int, int) Key, TMask Mask)>> entries = [];
    private readonly LinkedList<((ulong, int, int, int, int) Key, TMask Mask)> order = [];

    public NativeHoverMaskCache(int capacity = 64)
        => Capacity = capacity > 0 ? capacity : throw new ArgumentOutOfRangeException(nameof(capacity));

    public int Capacity { get; }
    public int Count => entries.Count;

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
}
