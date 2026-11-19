using Devilution.Client.PresentationAssets;
using Devilution.Client.Protocol;
using Godot;

namespace Devilution.Client;

public partial class WorldPresentation
{
    private readonly NativeSceneVisibility nativeVisibility = new();
    private static readonly StringName WallMaskParameter = "native_wall_mask";
    private const string NativeTransparencyShader = """
        instance uniform int native_wall_mask = 0;
        void native_blend_wall(inout vec4 color) {
            if (native_wall_mask == 0) { return; }
            if (native_wall_mask == 1) { color.a *= 0.5; return; }
            vec2 bottom = native_light_origin + vec2((native_light_cell.x - native_light_cell.y) * 32.0,
                (native_light_cell.x + native_light_cell.y) * 16.0 + 15.0);
            vec2 pixel = native_canvas_position - bottom;
            float row = floor(1.0 - pixel.y);
            float column = floor(pixel.x);
            if (native_wall_mask == 2 ? column + 32.0 < 2.0 * row - 32.0 : column >= 64.0 - 2.0 * row) {
                color.a *= 0.5;
            }
        }
        """;

    private void RefreshRetainedTransparency(RetainedCell cell)
    {
        if (cell.WallCanvases is null && cell.SpecialCanvas is null) return;
        var blend = nativeVisibility.IsTransparent(cell.X, cell.Y);
        if (cell.Blended == blend) return;
        cell.Blended = blend;
        if (cell.SpecialCanvas is { } special) special.SetInstanceShaderParameter(WallMaskParameter, blend ? 1 : 0);
        if (cell.WallCanvases is { } walls)
            for (var i = 0; i < walls.Length; i++)
                walls[i]?.SetInstanceShaderParameter(WallMaskParameter, blend ? i + 1 : 0);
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
