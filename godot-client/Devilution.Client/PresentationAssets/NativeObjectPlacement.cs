using Devilution.Client.Protocol;

namespace Devilution.Client.PresentationAssets;

/** Native object centering uses nominal CEL width; raster spill remains in its culling footprint. */
public static class NativeObjectPlacement
{
    public static NativeScenePixelBounds ResolveBounds(double drawTileX, double drawTileY,
        NativeObjectFrame frame, int drawTileMinusOwnerX = 0, int drawTileMinusOwnerY = 0)
    {
        ArgumentNullException.ThrowIfNull(frame);
        // DrawObject receives the tile's left edge; our callers pass its bottom-center anchor.
        // Object::getRenderingOffset then subtracts native worldToScreen(owner - drawTile).
        return new NativeScenePixelBounds(
            drawTileX - NativeSceneViewport.HalfTileWidth + 32d * (drawTileMinusOwnerY - drawTileMinusOwnerX) - (frame.NativeWidth - 64) / 2d,
            drawTileY - 16d * (drawTileMinusOwnerX + drawTileMinusOwnerY) - frame.Height + 1,
            frame.Width, frame.Height);
    }
}
