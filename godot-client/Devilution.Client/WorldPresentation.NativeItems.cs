using Devilution.Client.PresentationAssets;
using Devilution.Protocol.V1;
using Godot;

namespace Devilution.Client;

public partial class WorldPresentation
{
    private readonly NativeSpriteAssets nativeItemAssets = new("GODEVILUTION_NATIVE_ITEM_PACK", "items");
    private readonly NativeItemPresentation nativeItemPresentation = new();
    private readonly List<NativeSpriteDrawObservation> nativeItemDraws = [];
    private (string? Hash, uint Level)? nativeItemBinding;
    private object? nativeItemRows;
    private void ObserveNativeItemRows()
    {
        if (snapshot is null || ReferenceEquals(nativeItemRows, snapshot.WorldItems)) return;
        nativeItemRows = snapshot.WorldItems;
        nativeItemPresentation.ObserveSnapshot(snapshot.WorldItems, currentLevel.Id, snapshot.Tick);
    }
    internal IReadOnlyList<NativeSpriteDrawObservation> BorrowNativeItemDrawing() => nativeItemDraws;
    private void BindNativeItemArt(string? hash, uint level)
    {
        if (nativeItemBinding == (hash, level)) return;
        if (hash is null || nativeItemBinding?.Hash != hash) nativeItemPresentation.Reset();
        nativeItemBinding = (hash, level); nativeItemAssets.Bind(hash, level); nativeItemRows = null; nativeItemDraws.Clear();
    }
    private bool TryDrawNativeItem(WorldItemSnapshot item, Vector2 anchor)
    {
        var resolved = nativeItemPresentation.TryFloor(nativeItemAssets.Catalog, item, nativeItemAssets.Hash, NativeArtDepth,
            nativePlayerPresentationTick ?? snapshot!.Tick, out var selection);
        var native = resolved && nativeItemAssets.TryTexture(selection.Region.AtlasId, out _);
        if (native && nativeItemAssets.TryTexture(selection.Region.AtlasId, out var texture)) {
            var f = selection.Region;
            RecordWorldDraw(NativeWorldDrawKind.Item, anchor, true, item.EntityId, new Rect2(anchor.X + f.AnchorX, anchor.Y + f.AnchorY, f.Width, f.Height));
            NotePickSprite(NativeHoverKind.Item, item.EntityId, texture, new Rect2(anchor.X + f.AnchorX, anchor.Y + f.AnchorY, f.Width, f.Height), new Rect2(f.X, f.Y, f.Width, f.Height));
            DrawTextureRectRegion(texture, new Rect2(anchor.X + f.AnchorX, anchor.Y + f.AnchorY, f.Width, f.Height), new Rect2(f.X, f.Y, f.Width, f.Height));
        }
        if (recordDrawDiagnostics) {
            var size = nativeSceneViewport is { } viewport ? new Vector2(viewport.ViewportWidth, viewport.ViewportHeight) : GetViewportRect().Size;
            nativeItemDraws.Add(new(snapshot!.Tick, item.EntityId, currentLevel.Id, item.State?.HasNativeCursorGraphic == true ? item.State.NativeCursorGraphic : null,
                native, new Rect2(Vector2.Zero, size).HasPoint(anchor), native ? null : nativeItemAssets.Diagnostic));
        }
        return native;
    }
}
