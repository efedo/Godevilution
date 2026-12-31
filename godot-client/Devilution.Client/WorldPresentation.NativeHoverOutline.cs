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

    /** The outline of one sprite frame, cut from the masks its atlas kept when it was bound; no texture is read back. */
    private ImageTexture? HoverMask(Texture2D texture, Rect2 source)
    {
        var id = texture.GetRid().Id;
        var region = new Rect2I((Vector2I)source.Position, (Vector2I)source.Size);
        if (hoverMasks.TryGet(id, region.Position.X, region.Position.Y, region.Size.X, region.Size.Y, out var cached)) return cached;
        if (NativeWorldAtlasTexture.Opacity(texture)?.Outline(region.Position.X, region.Position.Y, region.Size.X, region.Size.Y)
            is not { } outline) return null;
        var mask = NativeWorldAtlasTexture.OutlineTexture(outline, region.Size.X, region.Size.Y);
        hoverMasks.Add(id, region.Position.X, region.Position.Y, region.Size.X, region.Size.Y, mask);
        return mask;
    }
}
