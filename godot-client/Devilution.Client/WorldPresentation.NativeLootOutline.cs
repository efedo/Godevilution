using Devilution.Client.PresentationAssets;
using Devilution.Client.Protocol;
using Devilution.Protocol.V1;
using Godot;

namespace Devilution.Client;

public partial class WorldPresentation
{
    private readonly Dictionary<NativeSpriteFrame, ImageTexture> lootOutlines = [];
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

    private void DrawNativeLootOutline(WorldItemSnapshot item, Texture2D atlas, NativeSpriteFrame region, Vector2 position)
    {
        if (nativeLootPalette is null || nativeLootPaletteId is null || item.State is not { } state
            || snapshot?.Players.FirstOrDefault()?.ActiveStoreId != 0 || !outlineNativeLoot && item.EntityId != nativeLootHover) return;
        if (!lootOutlines.TryGetValue(region, out var outline)) {
            var diffuse = atlas is CanvasTexture indexed ? indexed.DiffuseTexture : atlas;
            using var atlasImage = diffuse.GetImage();
            using var image = atlasImage.GetRegion(new Rect2I(region.X, region.Y, region.Width, region.Height));
            if (image.GetFormat() != Image.Format.Rgba8) image.Convert(Image.Format.Rgba8);
            using var mask = Image.CreateFromData(region.Width + 2, region.Height + 2, false, Image.Format.Rgba8,
                NativeItemHighlight.Outline(image.GetData(), region.Width, region.Height));
            outline = ImageTexture.CreateFromImage(mask);
            lootOutlines.Add(region, outline);
        }
        DrawTextureRect(outline, new Rect2(position - Vector2.One, outline.GetSize()), false,
            nativeLootPalette.PaletteColor(nativeLootPaletteId, NativeItemHighlight.ColorIndex(state)));
    }
}
