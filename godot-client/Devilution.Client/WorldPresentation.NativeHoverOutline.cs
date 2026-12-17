using Devilution.Client.PresentationAssets;
using Godot;

namespace Devilution.Client;

/**
 * ClxDrawOutlineSkipColorZero for the monster, towner, object or player under the cursor (world_renderer.cpp).
 * The sprite draw records its atlas region; the actor's unlit child canvas then draws the four-neighbour border
 * of that region's opaque pixels in the target's palette colour. Items keep their prebaked drop outlines.
 */
public partial class WorldPresentation
{
    private const int HoverMaskCacheLimit = 32, HoverAtlasCacheLimit = 4;
    private NativeHoverTarget nativeHoverOutline = NativeHoverTarget.None;
    private Color nativeHoverOutlineColor;
    private (Texture2D Texture, Rect2 Destination, Rect2 Source)? nativeHoverSprite;
    private readonly Dictionary<(ulong Texture, Rect2 Source), ImageTexture> hoverMasks = [];
    private readonly Dictionary<ulong, Image> hoverAtlases = [];

    internal NativeHoverTarget NativeHoverOutline => nativeHoverOutline;

    internal void SetNativeHoverOutline(NativeHoverTarget target, Color color)
    {
        if (target.Kind is NativeHoverKind.Item) target = NativeHoverTarget.None;
        if (nativeHoverOutline == target && nativeHoverOutlineColor == color) return;
        nativeHoverOutline = target;
        nativeHoverOutlineColor = color;
        nativeHoverSprite = null;
        QueueRedraw();
    }

    private bool ShowsNativeHoverOutline(NativeHoverKind kind, uint id)
        => nativeHoverOutline.Kind == kind && nativeHoverOutline.Id == id;

    private void NoteNativeHoverSprite(NativeHoverKind kind, uint id, Texture2D texture, Rect2 destination, Rect2 source)
    {
        if (ShowsNativeHoverOutline(kind, id)) nativeHoverSprite = (texture, destination, source);
    }

    private void DrawNativeHoverOutline()
    {
        if (nativeHoverSprite is not { } sprite || sprite.Source.Size.X <= 0 || sprite.Source.Size.Y <= 0
            || HoverMask(sprite.Texture, sprite.Source) is not { } mask) return;
        var pixel = sprite.Destination.Size / sprite.Source.Size;
        DrawTextureRect(mask, new Rect2(sprite.Destination.Position - pixel, sprite.Destination.Size + 2 * pixel), false,
            nativeHoverOutlineColor);
    }

    private ImageTexture? HoverMask(Texture2D texture, Rect2 source)
    {
        var diffuse = texture is CanvasTexture { DiffuseTexture: { } inner } ? inner : texture;
        var key = (diffuse.GetRid().Id, source);
        if (hoverMasks.TryGetValue(key, out var cached)) return cached;
        if (!hoverAtlases.TryGetValue(key.Id, out var atlas)) {
            if (hoverAtlases.Count >= HoverAtlasCacheLimit) hoverAtlases.Clear();
            atlas = diffuse.GetImage();
            if (atlas is null) return null;
            if (atlas.IsCompressed()) atlas.Decompress();
            atlas.Convert(Image.Format.Rgba8);
            hoverAtlases[key.Id] = atlas;
        }
        var region = new Rect2I((Vector2I)source.Position, (Vector2I)source.Size);
        if (!new Rect2I(Vector2I.Zero, atlas.GetSize()).Encloses(region)) return null;
        using var part = atlas.GetRegion(region);
        var rgba = part.GetData();
        var opacity = new byte[region.Size.X * region.Size.Y];
        for (var i = 0; i < opacity.Length; i++) opacity[i] = rgba[i * 4 + 3];
        var outline = NativeItemOutlineRaster.Mask(opacity, opacity, region.Size.X, region.Size.Y);
        var pixels = new byte[outline.Length * 4];
        for (var i = 0; i < outline.Length; i++) {
            if (outline[i] == 0) continue;
            pixels[i * 4] = pixels[i * 4 + 1] = pixels[i * 4 + 2] = 255;
            pixels[i * 4 + 3] = 255;
        }
        using var image = Image.CreateFromData(region.Size.X + 2, region.Size.Y + 2, false, Image.Format.Rgba8, pixels);
        if (hoverMasks.Count >= HoverMaskCacheLimit) hoverMasks.Clear();
        var mask = ImageTexture.CreateFromImage(image);
        hoverMasks[key] = mask;
        return mask;
    }
}
