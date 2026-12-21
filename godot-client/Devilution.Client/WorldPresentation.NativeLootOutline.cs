using Devilution.Client.PresentationAssets;
using Devilution.Client.Protocol;
using Devilution.Protocol.V1;
using Godot;

namespace Devilution.Client;

public partial class WorldPresentation
{
    private uint? nativeLootHover;
    private bool outlineNativeLoot;
    private NativeUiAssets? nativeLootPalette;
    private string? nativeLootPaletteId;

    internal void SetNativeLootOutline(uint? entityId, bool outlineAll, NativeUiAssets colors, string palette)
    {
        if (nativeLootHover == entityId && outlineNativeLoot == outlineAll && nativeLootPaletteId == palette) return;
        nativeLootHover = entityId;
        outlineNativeLoot = outlineAll;
        nativeLootPalette = colors;
        nativeLootPaletteId = palette;
        QueueRedraw();
    }

    internal uint? NativeLootAt(Vector2I target, PlayerSnapshot local, LevelGeometrySnapshot? geometry)
    {
        if (snapshot is null) return null;
        uint? matched = null;
        foreach (var item in snapshot.WorldItems) {
            if (item.PositionX != target.X || item.PositionY != target.Y || matched <= item.EntityId) continue;
            if (AuthoritativeWorldItemPresentationVisibility.IsVisible(item, local.LevelId, geometry,
                    local.PositionX, local.PositionY, local.LightRadius)) matched = item.EntityId;
        }
        return matched;
    }

    private bool ShowsNativeLootOutline(WorldItemSnapshot item)
        => nativeLootPalette is not null && nativeLootPaletteId is not null && item.State is not null
            && snapshot?.Players.FirstOrDefault()?.ActiveStoreId == 0
            && (outlineNativeLoot || item.EntityId == nativeLootHover);

    private void DrawNativeLootOutline(WorldItemSnapshot item)
    {
        var catalog = nativeItemAssets.Catalog;
        var hash = nativeItemAssets.Hash;
        var level = NativeArtDepth;
        if (!ShowsNativeLootOutline(item) || snapshot is null || catalog is null
            || !nativeItemPresentation.TryFloor(catalog, item, hash, level, nativePlayerPresentationTick ?? snapshot.Tick, out var selection)
            || !catalog.TryGetClip("drop-outline", selection.Clip.Id, hash, level, out var outline)
            || selection.Region.Frame >= outline.Frames.Count) return;
        var frame = outline.Frames[selection.Region.Frame];
        if (!nativeItemAssets.TryTexture(frame.AtlasId, out var texture)) return;
        var anchor = PositionFor(item.EntityId, item.PositionX, item.PositionY);
        var index = NativeItemHighlight.ColorIndex(item.State);
        var color = OutlineInk(index, nativeLootPalette!.PaletteColor(nativeLootPaletteId!, index));
        DrawTextureRectRegion(texture,
            new Rect2(anchor.X + frame.AnchorX, anchor.Y + frame.AnchorY, frame.Width, frame.Height),
            new Rect2(frame.X, frame.Y, frame.Width, frame.Height), color);
    }
}
