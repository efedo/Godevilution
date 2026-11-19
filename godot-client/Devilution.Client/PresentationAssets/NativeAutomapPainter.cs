using Point = Devilution.Client.PresentationAssets.MapPoint;

namespace Devilution.Client.PresentationAssets;

internal readonly record struct NativeMapStroke(MapPoint From, MapPoint To, byte Color);

/** The tile shapes and dispatch order from legacy-native/ui/automap.cpp. */
internal sealed partial class NativeAutomapPainter(List<NativeMapStroke> strokes, int family, int scale)
{
    private const byte MapColorsBright = 144, MapColorsDim = 200, MapColorsItem = 129;
    private const byte MapColorsLava = 154, MapColorsPentagramOpen = 138;

    private enum Direction { NorthWest, North, NorthEast, East, SouthEast, South, SouthWest, West, NoDirection }

    private Point AmOffset(int x, int y) => new(x * scale / 100, y * scale / 100);
    private int AmLine(int length) => length * scale / 100;
    private void SetMapPixel(Point point, byte color) => strokes.Add(new(point, point, color));
    private void DrawMapFreeLine(Point from, Point to, byte color) => strokes.Add(new(from, to, color));
    private void DrawMapLineNE(Point from, int length, byte color) => DrawMapFreeLine(from, from + new Point(2 * length, -length), color);
    private void DrawMapLineSE(Point from, int length, byte color) => DrawMapFreeLine(from, from + new Point(2 * length, length), color);
    private void DrawMapLineNW(Point from, int length, byte color) => DrawMapFreeLine(from, from + new Point(-2 * length, -length), color);
    private void DrawMapLineSW(Point from, int length, byte color) => DrawMapFreeLine(from, from + new Point(-2 * length, length), color);
    private void DrawMapLineNS(Point from, int length, byte color) => DrawMapFreeLine(from, from + new Point(0, length), color);
    private void DrawMapLineWE(Point from, int length, byte color) => DrawMapFreeLine(from, from + new Point(length, 0), color);

    internal void DrawTile(NativeAutomapView view, Point center, Point map)
    {
        var (colorBright, colorDim) = view.Discovery(Math.Clamp(map.X, 0, 39), Math.Clamp(map.Y, 0, 39)) switch {
            NativeMapDiscovery.Shrine => ((byte)243, (byte)251),
            NativeMapDiscovery.Party => ((byte)162, (byte)170),
            _ => (MapColorsBright, MapColorsDim),
        };

        bool noConnect = false;
        NativeMapTile tile = view.VisibleTile(map.X, map.Y);
        NativeMapTile nwTile = view.VisibleTile(map.X - 1, map.Y);
        NativeMapTile neTile = view.VisibleTile(map.X, map.Y - 1);


        // If the tile is an arch, grate, or diamond, we draw a diamond and therefore don't want connection lines
        if (tile.Has(NativeMapFlags.HorizontalArch | NativeMapFlags.VerticalArch | NativeMapFlags.HorizontalGrate | NativeMapFlags.VerticalGrate)
            || nwTile.Has(NativeMapFlags.HorizontalArch | NativeMapFlags.HorizontalGrate)
            || neTile.Has(NativeMapFlags.VerticalArch | NativeMapFlags.VerticalGrate)
            || tile.Type == NativeMapType.Diamond) {
            noConnect = true;
        }

        // These tilesets have doors where the connection lines would be drawn
        if ((family == 2 || family == 3) && (tile.Has(NativeMapFlags.HorizontalDoor) || tile.Has(NativeMapFlags.VerticalDoor)))
            noConnect = true;

        NativeMapTile swTile = view.VisibleTile(map.X, map.Y + 1);
        NativeMapTile sTile = view.VisibleTile(map.X + 1, map.Y + 1);
        NativeMapTile seTile = view.VisibleTile(map.X + 1, map.Y);
        NativeMapTile nTile = view.VisibleTile(map.X - 1, map.Y - 1);
        NativeMapTile wTile = view.VisibleTile(map.X - 1, map.Y + 1);
        NativeMapTile eTile = view.VisibleTile(map.X + 1, map.Y - 1);

        if ((family == 0 && tile.Has(NativeMapFlags.Dirt))
            || (tile.Has(NativeMapFlags.Dirt)
                && (tile.Type != NativeMapType.None
                    || swTile.Type != NativeMapType.None
                    || sTile.Type != NativeMapType.None
                    || seTile.Type != NativeMapType.None
                    || (nwTile.Type == NativeMapType.CaveCross || nwTile.Type == NativeMapType.CaveVertical || nwTile.Type == NativeMapType.CaveVerticalCross || nwTile.Type == NativeMapType.CaveVerticalWallLava || nwTile.Type == NativeMapType.CaveLeftWoodCross)
                    || (nTile.Type == NativeMapType.CaveCross)
                    || (neTile.Type == NativeMapType.CaveCross || neTile.Type == NativeMapType.CaveHorizontal || neTile.Type == NativeMapType.CaveHorizontalCross || neTile.Type == NativeMapType.CaveHorizontalWallLava || neTile.Type == NativeMapType.CaveRightWoodCross)
                    || (wTile.Type == NativeMapType.CaveVerticalCross)
                    || (eTile.Type == NativeMapType.CaveHorizontalCross)))) {
            DrawDirt(center, nwTile, neTile, colorDim);
        }

        if (tile.Has(NativeMapFlags.Stairs)) {
            DrawStairs(center, colorBright);
        }

        if (!noConnect) {
            if ((family == 0 || family == 3 || family == 5)) {
                DrawCaveWallConnections(center, swTile, seTile, colorDim);
            }
            DrawWallConnections(center, tile, nwTile, neTile, colorBright, colorDim);
        }

        const byte lavaColor = MapColorsLava;

        switch (tile.Type) {
        case NativeMapType.Diamond: // stand-alone column or other unpassable object
            DrawDiamond(center, colorDim);
            break;
        case NativeMapType.Vertical:
        case NativeMapType.FenceVertical:
        case NativeMapType.VerticalDiamond:
            DrawVertical(center, tile, nwTile, neTile, swTile, colorBright, colorDim);
            break;
        case NativeMapType.Horizontal:
        case NativeMapType.FenceHorizontal:
        case NativeMapType.HorizontalDiamond:
            DrawHorizontal(center, tile, nwTile, neTile, seTile, colorBright, colorDim);
            break;
        case NativeMapType.Cross:
            DrawVertical(center, tile, nwTile, neTile, swTile, colorBright, colorDim);
            DrawHorizontal(center, tile, nwTile, neTile, seTile, colorBright, colorDim);
            break;
        case NativeMapType.CaveHorizontalCross:
        case NativeMapType.CaveHorizontalWoodCross:
            DrawVertical(center, tile, nwTile, neTile, swTile, colorBright, colorDim);
            DrawCaveHorizontal(center, tile, nwTile, swTile, colorBright, colorDim);
            break;
        case NativeMapType.CaveVerticalCross:
        case NativeMapType.CaveVerticalWoodCross:
            DrawHorizontal(center, tile, nwTile, neTile, seTile, colorBright, colorDim);
            DrawCaveVertical(center, tile, neTile, seTile, colorBright, colorDim);
            break;
        case NativeMapType.CaveHorizontal:
        case NativeMapType.CaveHorizontalWood:
            DrawCaveHorizontal(center, tile, nwTile, swTile, colorBright, colorDim);
            break;
        case NativeMapType.CaveVertical:
        case NativeMapType.CaveVerticalWood:
            DrawCaveVertical(center, tile, neTile, seTile, colorBright, colorDim);
            break;
        case NativeMapType.CaveCross:
            // Add the missing dirt pixel
            SetMapPixel(center + AmOffset(0, 16), colorDim);
            goto case NativeMapType.CaveWoodCross;
        case NativeMapType.CaveWoodCross:
        case NativeMapType.CaveRightWoodCross:
        case NativeMapType.CaveLeftWoodCross:
            DrawCaveHorizontal(center, tile, nwTile, swTile, colorBright, colorDim);
            DrawCaveVertical(center, tile, neTile, seTile, colorBright, colorDim);
            break;
        case NativeMapType.CaveLeftCorner:
            DrawCaveLeftCorner(center, colorDim);
            break;
        case NativeMapType.CaveRightCorner:
            DrawCaveRightCorner(center, colorDim);
            break;
        case NativeMapType.Corner:
            break;
        case NativeMapType.CaveBottomCorner:
            // Add the missing dirt pixel
            // BUGFIX: A tile in poisoned water supply isn't drawing this pixel
            SetMapPixel(center + AmOffset(0, 16), colorDim);
            break;
        case NativeMapType.None:
            break;
        case NativeMapType.Bridge:
            DrawBridge(center, MapColorsItem);
            break;
        case NativeMapType.River:
            DrawRiver(center, MapColorsItem);
            break;
        case NativeMapType.RiverCornerEast:
            DrawRiverCornerEast(center, MapColorsItem);
            break;
        case NativeMapType.RiverCornerNorth:
            DrawRiverCornerNorth(center, MapColorsItem);
            break;
        case NativeMapType.RiverCornerSouth:
            DrawRiverCornerSouth(center, MapColorsItem);
            break;
        case NativeMapType.RiverCornerWest:
            DrawRiverCornerWest(center, MapColorsItem);
            break;
        case NativeMapType.RiverForkIn:
            DrawRiverForkIn(center, MapColorsItem);
            break;
        case NativeMapType.RiverForkOut:
            DrawRiverForkOut(center, MapColorsItem);
            break;
        case NativeMapType.RiverLeftIn:
            DrawRiverLeftIn(center, MapColorsItem);
            break;
        case NativeMapType.RiverLeftOut:
            DrawRiverLeftOut(center, MapColorsItem);
            break;
        case NativeMapType.RiverRightIn:
            DrawRiverRightIn(center, MapColorsItem);
            break;
        case NativeMapType.RiverRightOut:
            DrawRiverRightOut(center, MapColorsItem);
            break;
        case NativeMapType.HorizontalLavaThin:
            DrawLavaRiver(center, lavaColor, false, Direction.NorthWest, Direction.SouthEast);
            break;
        case NativeMapType.VerticalLavaThin:
            DrawLavaRiver(center, lavaColor, false, Direction.NorthEast, Direction.SouthWest);
            break;
        case NativeMapType.BendSouthLavaThin:
            DrawLavaRiver(center, lavaColor, false, Direction.SouthWest, Direction.SouthEast);
            break;
        case NativeMapType.BendWestLavaThin:
            DrawLavaRiver(center, lavaColor, false, Direction.NorthWest, Direction.SouthWest);
            break;
        case NativeMapType.BendEastLavaThin:
            DrawLavaRiver(center, lavaColor, false, Direction.NorthEast, Direction.SouthEast);
            break;
        case NativeMapType.BendNorthLavaThin:
            DrawLavaRiver(center, lavaColor, false, Direction.NorthWest, Direction.NorthEast);
            break;
        case NativeMapType.VerticalWallLava:
            DrawVertical(center, tile, nwTile, neTile, swTile, colorBright, colorDim);
            DrawLavaRiver(center, lavaColor, false, Direction.SouthEast, Direction.NoDirection);
            break;
        case NativeMapType.HorizontalWallLava:
            DrawHorizontal(center, tile, nwTile, neTile, swTile, colorBright, colorDim);
            DrawLavaRiver(center, lavaColor, false, Direction.SouthWest, Direction.NoDirection);
            break;
        case NativeMapType.SELava:
            DrawLava(center, lavaColor, Direction.SouthEast);
            break;
        case NativeMapType.SWLava:
            DrawLava(center, lavaColor, Direction.SouthWest);
            break;
        case NativeMapType.NELava:
            DrawLava(center, lavaColor, Direction.NorthEast);
            break;
        case NativeMapType.NWLava:
            DrawLava(center, lavaColor, Direction.NorthWest);
            break;
        case NativeMapType.SLava:
            DrawLava(center, lavaColor, Direction.South);
            break;
        case NativeMapType.WLava:
            DrawLava(center, lavaColor, Direction.West);
            break;
        case NativeMapType.ELava:
            DrawLava(center, lavaColor, Direction.East);
            break;
        case NativeMapType.NLava:
            DrawLava(center, lavaColor, Direction.North);
            break;
        case NativeMapType.Lava:
            DrawLava(center, lavaColor, Direction.NoDirection);
            break;
        case NativeMapType.CaveHorizontalWallLava:
            DrawCaveHorizontal(center, tile, nwTile, swTile, colorBright, colorDim);
            DrawLavaRiver(center, lavaColor, false, Direction.NorthEast, Direction.NoDirection);
            break;
        case NativeMapType.CaveVerticalWallLava:
            DrawCaveVertical(center, tile, neTile, seTile, colorBright, colorDim);
            DrawLavaRiver(center, lavaColor, false, Direction.NorthWest, Direction.NoDirection);
            break;
        case NativeMapType.HorizontalBridgeLava:
            DrawLavaRiver(center, lavaColor, true, Direction.NorthWest, Direction.SouthEast);
            break;
        case NativeMapType.VerticalBridgeLava:
            DrawLavaRiver(center, lavaColor, true, Direction.NorthEast, Direction.SouthWest);
            break;
        case NativeMapType.PentagramClosed:
            // Functions are called twice to integrate shadow. Shadows are not drawn inside these functions to avoid shadows being drawn on top of normal pixels.
            DrawMapEllipse(center + new Point(0, 1), AmLine(64), 0); // shadow
            DrawMapStar(center + new Point(0, 1), AmLine(64), 0);    // shadow
            DrawMapEllipse(center, AmLine(64), colorDim);
            DrawMapStar(center, AmLine(64), colorDim);
            break;
        case NativeMapType.PentagramOpen:
            // Functions are called twice to integrate shadow. Shadows are not drawn inside these functions to avoid shadows being drawn on top of normal pixels.
            DrawMapEllipse(center + new Point(0, 1), AmLine(64), 0); // shadow
            DrawMapStar(center + new Point(0, 1), AmLine(64), 0);    // shadow
            DrawMapEllipse(center, AmLine(64), MapColorsPentagramOpen);
            DrawMapStar(center, AmLine(64), MapColorsPentagramOpen);
            break;
        }
    }
}
