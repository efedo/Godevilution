namespace Devilution.Client.PresentationAssets;

/**
 * The screen and its stacked dialogs on a NativeMenuCanvas. Input reaches the top layer only while the canvas is
 * visible in the tree: a hidden owner (the session menu layer) must neither select nor escape a stale screen.
 */
internal sealed class NativeMenuLayers
{
    private readonly List<(IReadOnlyList<NativeMenuElement> Elements, NativeMenuNavigation Navigation, string Palette)> layers = [];

    public int Count => layers.Count;
    public (IReadOnlyList<NativeMenuElement> Elements, NativeMenuNavigation Navigation, string Palette) this[int index] => layers[index];
    public NativeMenuNavigation? Navigation => layers.Count > 0 ? layers[^1].Navigation : null;

    public void Clear() => layers.Clear();

    public void Push(IReadOnlyList<NativeMenuElement> elements, NativeMenuNavigation navigation, string palette)
        => layers.Add((elements, navigation, palette));

    /** Returns whether a layer remains. */
    public bool Pop()
    {
        if (layers.Count > 0) layers.RemoveAt(layers.Count - 1);
        return layers.Count > 0;
    }

    /** The navigation that receives input, or null while the canvas is hidden or empty. */
    public NativeMenuNavigation? InputTarget(bool visibleInTree) => visibleInTree ? Navigation : null;
}
