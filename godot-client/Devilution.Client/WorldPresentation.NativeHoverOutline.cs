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
    private NativeHoverTarget nativeHoverOutline = NativeHoverTarget.None;
    private Color nativeHoverOutlineColor;
    private int nativeHoverOutlineIndex;
    private (Texture2D Texture, Rect2 Destination, Rect2 Source)? nativeHoverSprite;
    private readonly NativeHoverMaskCache<ImageTexture> hoverMasks = new();

    internal NativeHoverTarget NativeHoverOutline => nativeHoverOutline;

    internal void SetNativeHoverOutline(NativeHoverTarget target, int paletteIndex, Color color)
    {
        if (target.Kind is NativeHoverKind.Item) target = NativeHoverTarget.None;
        if (nativeHoverOutline == target && nativeHoverOutlineColor == color && nativeHoverOutlineIndex == paletteIndex) return;
        nativeHoverOutline = target;
        nativeHoverOutlineColor = color;
        nativeHoverOutlineIndex = paletteIndex;
        nativeHoverSprite = null;
        QueueRedraw();
    }

    private bool ShowsNativeHoverOutline(NativeHoverKind kind, uint id)
        => nativeHoverOutline.Kind == kind && nativeHoverOutline.Id == id;

    private void NoteNativeHoverSprite(NativeHoverKind kind, uint id, Texture2D texture, Rect2 destination, Rect2 source)
    {
        NotePickSprite(kind, id, texture, destination, source);
        if (ShowsNativeHoverOutline(kind, id)) nativeHoverSprite = (texture, destination, source);
    }

    private void DrawNativeHoverOutline()
    {
        if (nativeHoverSprite is not { } sprite || sprite.Source.Size.X <= 0 || sprite.Source.Size.Y <= 0
            || HoverMask(sprite.Texture, sprite.Source) is not { } mask) return;
        var pixel = sprite.Destination.Size / sprite.Source.Size;
        DrawTextureRect(mask, new Rect2(sprite.Destination.Position - pixel, sprite.Destination.Size + 2 * pixel), false,
            OutlineInk(nativeHoverOutlineIndex, nativeHoverOutlineColor));
    }

    /** An outline in the indexed dungeon viewport writes its palette index; elsewhere its palette colour. */
    private Color OutlineInk(int paletteIndex, Color color)
    {
        var (r, g, b, a) = NativeOutlineInk.Ink(indexedWorldRoot is not null, paletteIndex, (color.R, color.G, color.B));
        return new Color(r, g, b, a);
    }

    private ImageTexture? HoverMask(Texture2D texture, Rect2 source)
    {
        var canvas = texture as CanvasTexture;
        var diffuse = canvas is { DiffuseTexture: { } inner } ? inner : texture;
        var id = diffuse.GetRid().Id;
        var region = new Rect2I((Vector2I)source.Position, (Vector2I)source.Size);
        if (hoverMasks.TryGet(id, region.Position.X, region.Position.Y, region.Size.X, region.Size.Y, out var cached)) return cached;
        if (!hoverMasks.HasAtlas(id) && !KeepHoverAtlas(id, diffuse, canvas?.SpecularTexture)) return null;
        if (hoverMasks.Outline(id, region.Position.X, region.Position.Y, region.Size.X, region.Size.Y) is not { } outline) return null;
        var pixels = new byte[outline.Length * 4];
        for (var i = 0; i < outline.Length; i++)
            if (outline[i] != 0) pixels[i * 4] = pixels[i * 4 + 1] = pixels[i * 4 + 2] = pixels[i * 4 + 3] = 255;
        using var image = Image.CreateFromData(region.Size.X + 2, region.Size.Y + 2, false, Image.Format.Rgba8, pixels);
        var mask = ImageTexture.CreateFromImage(image);
        hoverMasks.Add(id, region.Position.X, region.Position.Y, region.Size.X, region.Size.Y, mask);
        return mask;
    }

    /** Reads the atlas back once, keeps its visibility bytes and drops the images (index 0 is skipped when known). */
    private bool KeepHoverAtlas(ulong id, Texture2D diffuse, Texture2D? indexTexture)
    {
        using var atlas = diffuse.GetImage();
        if (atlas is null) return false;
        if (atlas.IsCompressed()) atlas.Decompress();
        atlas.Convert(Image.Format.Rgba8);
        var size = atlas.GetSize();
        var rgba = atlas.GetData();
        var alpha = new byte[size.X * size.Y];
        for (var i = 0; i < alpha.Length; i++) alpha[i] = rgba[i * 4 + 3];
        byte[] indices = [];
        if (indexTexture?.GetImage() is { } indexImage) {
            using (indexImage) {
                if (indexImage.GetSize() == size) {
                    indexImage.Convert(Image.Format.R8);
                    indices = indexImage.GetData();
                }
            }
        }
        hoverMasks.SetAtlas(id, size.X, size.Y, alpha, indices);
        return true;
    }
}
