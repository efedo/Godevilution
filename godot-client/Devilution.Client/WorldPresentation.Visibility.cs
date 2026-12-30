using Devilution.Client.PresentationAssets;
using Devilution.Client.Protocol;
using Godot;

namespace Devilution.Client;

public partial class WorldPresentation
{
    private readonly NativeSceneVisibility nativeVisibility = new();
    private static readonly StringName WallMaskParameter = "native_wall_mask";
    private void RefreshRetainedTransparency(RetainedCell cell)
    {
        if (cell.WallCanvases is null && cell.SpecialCanvas is null) return;
        var blend = nativeVisibility.IsTransparent(cell.X, cell.Y);
        var indexed = blend && indexedWorldRoot is not null;
        if (cell.Blended == blend && cell.IndexedBlend == indexed) return;
        cell.Blended = blend;
        cell.IndexedBlend = indexed;
        var copyMode = indexed ? BackBufferCopy.CopyModeEnum.Rect : BackBufferCopy.CopyModeEnum.Disabled;
        if (cell.SpecialCopy is { } specialCopy) specialCopy.CopyMode = copyMode;
        if (cell.WallCopies is { } copies)
            foreach (var copy in copies)
                if (copy is not null) copy.CopyMode = copyMode;
        if (cell.SpecialCanvas is { } special) special.SetInstanceShaderParameter(WallMaskParameter, blend ? 1 : 0);
        if (cell.WallCanvases is { } walls)
            for (var i = 0; i < walls.Length; i++)
                walls[i]?.SetInstanceShaderParameter(WallMaskParameter, blend ? i + 1 : 0);
    }

    private static void RefitWallCopies(RetainedCell cell)
    {
        for (var i = 0; i < cell.WallBackdrops.Length; i++)
            cell.WallBackdrops[i].Fit(CopyBounds(cell.Content, (NativeWallMask)(i + 1)));
        cell.SpecialBackdrop.Fit(CopyBounds(cell.Specials));
    }

    /** Opaque cells copy nothing, so only see-through ones follow the camera. */
    private static void PlaceWallCopies(RetainedCell cell, Vector2 scroll)
    {
        if (!cell.IndexedBlend) return;
        if (cell.WallCopies is { } copies)
            for (var i = 0; i < copies.Length; i++)
                if (copies[i] is { } copy && cell.WallBackdrops[i].Place(scroll, out var screen)) copy.Rect = screen;
        if (cell.SpecialCopy is { } special && cell.SpecialBackdrop.Place(scroll, out var arch)) special.Rect = arch;
    }

    private static Rect2 CopyBounds(List<RetainedRaster> rasters, NativeWallMask? mask = null)
    {
        Rect2? bounds = null;
        foreach (var raster in rasters) {
            if (mask is not null && mask != raster.Mask) continue;
            bounds = bounds?.Merge(raster.Destination) ?? raster.Destination;
        }
        return bounds?.Grow(1) ?? default;
    }

    private static void QueueRetainedContent(RetainedCell cell)
    {
        cell.ContentCanvas?.QueueRedraw();
        if (cell.WallCanvases is { } walls)
            foreach (var wall in walls) wall?.QueueRedraw();
    }

    private int RetainedContentRank(int x, int y, int floorRank)
        => NativeSceneDrawOrder.ContentRank(floorRank,
            x > 0 && y + 1 < currentLevel.Height && x - y - 2 <= retainedEastLimit
                && retainedEastLookahead[(y + 1) * currentLevel.Width + x - 1]);

    private bool ReorderRetainedContent()
    {
        var changed = false;
        foreach (var cell in retainedCells.Values) {
            var rank = RetainedContentRank(cell.X, cell.Y, cell.Rank);
            changed |= rank != cell.ContentRank;
            cell.ContentRank = rank;
        }
        if (!changed) return false;
        retainedContentOrder.Clear();
        foreach (var cell in retainedCells.Values)
            if (cell.ContentCanvas is { } canvas) retainedContentOrder.Add(cell.ContentRank, canvas);
        for (var i = 0; i < retainedContentOrder.Count; i++) {
            var canvas = retainedContentOrder.Values[i];
            if (canvas.GetIndex() != i) retainedContentLayer!.MoveChild(canvas, i);
        }
        return true;
    }

    // DrawTileContent checks SOL rather than player pathing, and counts dSpecial as wall.
    private byte NativeRenderSol(int x, int y)
        => (uint)x < currentLevel.Width && (uint)y < currentLevel.Height
            && nativeSceneFamily?.TryGetDPiece(currentLevel.NativePieceLayer[y * currentLevel.Width + x], out var piece) == true
            ? piece.SolFlags : (byte)0;

    private bool IsNativeRenderSolid(int x, int y) => (NativeRenderSol(x, y) & 1) != 0;

    private bool IsNativeRenderWall(int x, int y)
        => (NativeRenderSol(x, y) & 5) != 0 || currentLevel.NativeSpecialLayer.Count != 0
            && (uint)x < currentLevel.Width && (uint)y < currentLevel.Height
            && currentLevel.NativeSpecialLayer[y * currentLevel.Width + x] != 0;
}
