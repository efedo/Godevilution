using Point = Devilution.Client.PresentationAssets.MapPoint;

namespace Devilution.Client.PresentationAssets;

internal sealed partial class NativeAutomapPainter
{
    private void DrawDiamond(Point center, byte color)
    {
        DrawMapLineNE(center + AmOffset(-16, -8), AmLine(8), color);
        DrawMapLineSE(center + AmOffset(-16, -8), AmLine(8), color);
        DrawMapLineSE(center + AmOffset(0, -16), AmLine(8), color);
        DrawMapLineNE(center + AmOffset(0, 0), AmLine(8), color);
    }

    /**
     * @brief Draws a bright diamond and a line, orientation depending on the tileset.
     */
    private void DrawMapVerticalDoor(Point center, NativeMapTile neTile, byte colorBright, byte colorDim)
    {
        int lWidthOffset;
        int lHeightOffset;
        int dWidthOffset;
        int dHeightOffset;
        int length;

        switch (family) {
        case 1:
        case 6:
            lWidthOffset = -8;
            lHeightOffset = -4;

            dWidthOffset = -16;
            dHeightOffset = 8;

            length = 4;
            break;
        case 2:
            lWidthOffset = -24;
            lHeightOffset = 4;

            dWidthOffset = 0;
            dHeightOffset = 0;

            length = 8;
            break;
        case 3:
            lWidthOffset = -8;
            lHeightOffset = 12;

            dWidthOffset = 16;
            dHeightOffset = 8;

            length = 8;
            break;
        default:
            throw new InvalidOperationException("Unsupported automap family.");
        }
        if (!neTile.Has(NativeMapFlags.VerticalPassage) || family != 1)
            DrawMapLineNE(center + AmOffset(lWidthOffset, lHeightOffset), AmLine(length), colorDim);
        DrawDiamond(center + AmOffset(dWidthOffset, dHeightOffset), colorBright);
    }

    /**
     * @brief Draws a bright diamond and a line, orientation depending on the tileset.
     */
    private void DrawMapHorizontalDoor(Point center, NativeMapTile nwTile, byte colorBright, byte colorDim)
    {
        int lWidthOffset;
        int lHeightOffset;
        int dWidthOffset;
        int dHeightOffset;
        int length;

        switch (family) {
        case 1:
        case 6:
            lWidthOffset = 0;
            lHeightOffset = -8;

            dWidthOffset = 16;
            dHeightOffset = 8;

            length = 4;
            break;
        case 2:
            lWidthOffset = 8;
            lHeightOffset = -4;

            dWidthOffset = 0;
            dHeightOffset = 0;

            length = 8;
            break;
        case 3:
            lWidthOffset = -8;
            lHeightOffset = 4;

            dWidthOffset = -16;
            dHeightOffset = 8;

            length = 8;
            break;
        default:
            throw new InvalidOperationException("Unsupported automap family.");
        }
        if (!nwTile.Has(NativeMapFlags.HorizontalPassage) || family != 1)
            DrawMapLineSE(center + AmOffset(lWidthOffset, lHeightOffset), AmLine(length), colorDim);
        DrawDiamond(center + AmOffset(dWidthOffset, dHeightOffset), colorBright);
    }

    /**
     * @brief Draw 16 individual pixels equally spaced apart, used to communicate OOB area to the player.
     */
    private void DrawDirt(Point center, NativeMapTile nwTile, NativeMapTile neTile, byte color)
    {
        SetMapPixel(center + AmOffset(-24, 4), color);
        SetMapPixel(center + AmOffset(-16, 0), color);
        SetMapPixel(center + AmOffset(-16, 8), color);
        SetMapPixel(center + AmOffset(-8, -4), color);
        SetMapPixel(center + AmOffset(-8, 4), color);
        SetMapPixel(center + AmOffset(-8, 12), color);
        // Prevent the top dirt pixel from appearing inside arch diamonds
        if (!nwTile.Has(NativeMapFlags.HorizontalArch | NativeMapFlags.HorizontalGrate)
            && !neTile.Has(NativeMapFlags.VerticalArch | NativeMapFlags.VerticalGrate))
            SetMapPixel(center + AmOffset(0, -8), color);
        SetMapPixel(center, color);
        SetMapPixel(center + AmOffset(0, 8), color);
        SetMapPixel(center + AmOffset(0, 16), color);
        SetMapPixel(center + AmOffset(8, -4), color);
        SetMapPixel(center + AmOffset(8, 4), color);
        SetMapPixel(center + AmOffset(8, 12), color);
        SetMapPixel(center + AmOffset(16, 0), color);
        SetMapPixel(center + AmOffset(16, 8), color);
        SetMapPixel(center + AmOffset(24, 4), color);
    }

    private void DrawBridge(Point center, byte color)
    {
        SetMapPixel(center, color);

        SetMapPixel(center + AmOffset(8, -4), color);
        SetMapPixel(center + AmOffset(8, 4), color);

        SetMapPixel(center + AmOffset(16, 0), color);
        SetMapPixel(center + AmOffset(16, 8), color);

        SetMapPixel(center + AmOffset(24, 4), color);
    }

    private void DrawRiverRightIn(Point center, byte color)
    {
        SetMapPixel(center + AmOffset(-16, 8), color);

        SetMapPixel(center + AmOffset(-8, 4), color);
        SetMapPixel(center + AmOffset(-8, 12), color);

        SetMapPixel(center, color);
        SetMapPixel(center + AmOffset(0, 8), color);
        SetMapPixel(center + AmOffset(0, 16), color);

        SetMapPixel(center + AmOffset(8, 4), color);
        SetMapPixel(center + AmOffset(8, 12), color);

        SetMapPixel(center + AmOffset(16, 0), color);
        SetMapPixel(center + AmOffset(16, 8), color);

        SetMapPixel(center + AmOffset(24, 4), color);
    }

    private void DrawRiverCornerSouth(Point center, byte color)
    {
        SetMapPixel(center + AmOffset(0, 16), color);
    }

    private void DrawRiverCornerNorth(Point center, byte color)
    {
        SetMapPixel(center + AmOffset(-8, -4), color);
        SetMapPixel(center + AmOffset(0, -8), color);
        SetMapPixel(center + AmOffset(8, -4), color);
    }

    private void DrawRiverLeftOut(Point center, byte color)
    {
        SetMapPixel(center + AmOffset(-24, 4), color);

        SetMapPixel(center + AmOffset(-16, 0), color);
        SetMapPixel(center + AmOffset(-16, 8), color);

        SetMapPixel(center + AmOffset(-8, 4), color);
        SetMapPixel(center + AmOffset(-8, 12), color);

        SetMapPixel(center, color);
        SetMapPixel(center + AmOffset(0, 8), color);

        SetMapPixel(center + AmOffset(8, -4), color);
        SetMapPixel(center + AmOffset(8, 4), color);
        SetMapPixel(center + AmOffset(8, 12), color);

        SetMapPixel(center + AmOffset(16, 0), color);
        SetMapPixel(center + AmOffset(16, 8), color);

        SetMapPixel(center + AmOffset(24, 4), color);
    }

    private void DrawRiverLeftIn(Point center, byte color)
    {
        SetMapPixel(center + AmOffset(-16, 0), color);
        SetMapPixel(center + AmOffset(-16, 8), color);

        SetMapPixel(center + AmOffset(-8, -4), color);
        SetMapPixel(center + AmOffset(-8, 4), color);
        SetMapPixel(center + AmOffset(-8, 12), color);

        SetMapPixel(center + AmOffset(0, -8), color);
        SetMapPixel(center, color);
        SetMapPixel(center + AmOffset(0, 8), color);
        SetMapPixel(center + AmOffset(0, 16), color);

        SetMapPixel(center + AmOffset(8, -4), color);
        SetMapPixel(center + AmOffset(8, 4), color);
        SetMapPixel(center + AmOffset(8, 12), color);
    }

    private void DrawRiverCornerWest(Point center, byte color)
    {
        SetMapPixel(center + AmOffset(-24, 4), color);
        SetMapPixel(center + AmOffset(-16, 0), color);
    }

    private void DrawRiverCornerEast(Point center, byte color)
    {
        SetMapPixel(center + AmOffset(16, 0), color);
        SetMapPixel(center + AmOffset(16, 8), color);
        SetMapPixel(center + AmOffset(24, 4), color);
    }

    private void DrawRiverRightOut(Point center, byte color)
    {
        SetMapPixel(center + AmOffset(-8, 4), color);
        SetMapPixel(center + AmOffset(-8, 12), color);

        SetMapPixel(center, color);
        SetMapPixel(center + AmOffset(0, 8), color);
        SetMapPixel(center + AmOffset(0, 16), color);

        SetMapPixel(center + AmOffset(8, -4), color);
        SetMapPixel(center + AmOffset(8, 4), color);
        SetMapPixel(center + AmOffset(8, 12), color);

        SetMapPixel(center + AmOffset(16, 0), color);
        SetMapPixel(center + AmOffset(16, 8), color);

        SetMapPixel(center + AmOffset(24, 4), color);
    }

    private void DrawRiver(Point center, byte color)
    {
        SetMapPixel(center + AmOffset(-16, 8), color);

        SetMapPixel(center + AmOffset(-8, 4), color);
        SetMapPixel(center + AmOffset(-8, 12), color);

        SetMapPixel(center, color);
        SetMapPixel(center + AmOffset(0, 8), color);
        SetMapPixel(center + AmOffset(0, 16), color);

        SetMapPixel(center + AmOffset(8, -4), color);
        SetMapPixel(center + AmOffset(8, 4), color);
        SetMapPixel(center + AmOffset(8, 12), color);

        SetMapPixel(center + AmOffset(16, 0), color);
        SetMapPixel(center + AmOffset(16, 8), color);

        SetMapPixel(center + AmOffset(24, 4), color);
    }

    private void DrawRiverForkIn(Point center, byte color)
    {
        SetMapPixel(center + AmOffset(-16, 0), color);
        SetMapPixel(center + AmOffset(-16, 8), color);

        SetMapPixel(center + AmOffset(-8, -4), color);
        SetMapPixel(center + AmOffset(-8, 4), color);
        SetMapPixel(center + AmOffset(-8, 16), color);

        SetMapPixel(center + AmOffset(0, -8), color);
        SetMapPixel(center, color);
        SetMapPixel(center + AmOffset(0, 8), color);
        SetMapPixel(center + AmOffset(0, 16), color);

        SetMapPixel(center + AmOffset(8, -4), color);
        SetMapPixel(center + AmOffset(8, 4), color);
        SetMapPixel(center + AmOffset(8, 12), color);

        SetMapPixel(center + AmOffset(16, 0), color);
        SetMapPixel(center + AmOffset(16, 8), color);

        SetMapPixel(center + AmOffset(24, 4), color);
    }

    private void DrawRiverForkOut(Point center, byte color)
    {
        SetMapPixel(center + AmOffset(-24, 4), color);

        SetMapPixel(center + AmOffset(-16, 0), color);
        SetMapPixel(center + AmOffset(-16, 8), color);

        SetMapPixel(center + AmOffset(-8, 12), color);

        SetMapPixel(center + AmOffset(0, 16), color);

        SetMapPixel(center + AmOffset(8, 12), color);
    }

    private void DrawLavaRiver(Point center, byte color, bool hasBridge, Direction TDir1, Direction TDir2)
    {
        // First row (y = 0)
        if ((Direction.NorthWest == TDir1 || Direction.NorthWest == TDir2)) {
            if (!(hasBridge && (TDir1 == Direction.NorthWest))) {
                SetMapPixel(center + AmOffset(-8, -4), color);
                SetMapPixel(center + AmOffset(-16, 0), color);
            }
        }

        // Second row (y = 1)
        if ((Direction.NorthEast == TDir1 || Direction.NorthEast == TDir2)) {
            if (!(hasBridge && (Direction.NorthEast == TDir1 || Direction.NorthEast == TDir2)))
                SetMapPixel(center + AmOffset(8, -4), color);
        }
        if ((Direction.NorthWest == TDir1 || Direction.NorthWest == TDir2) || (Direction.NorthEast == TDir1 || Direction.NorthEast == TDir2)) {
            SetMapPixel(center + AmOffset(0, 0), color);
        }
        if ((Direction.SouthWest == TDir1 || Direction.SouthWest == TDir2) || (Direction.NorthWest == TDir1 || Direction.NorthWest == TDir2)) {
            SetMapPixel(center + AmOffset(-8, 4), color);
        }
        if ((Direction.SouthWest == TDir1 || Direction.SouthWest == TDir2)) {
            SetMapPixel(center + AmOffset(-16, 8), color);
        }

        // Third row (y = 2)
        if ((Direction.NorthEast == TDir1 || Direction.NorthEast == TDir2)) {
            if (!(hasBridge && (Direction.NorthEast == TDir1 || Direction.NorthEast == TDir2)))
                SetMapPixel(center + AmOffset(16, 0), color);
        }
        if ((Direction.NorthEast == TDir1 || Direction.NorthEast == TDir2) || (Direction.SouthEast == TDir1 || Direction.SouthEast == TDir2)) {
            SetMapPixel(center + AmOffset(8, 4), color);
        }
        if ((Direction.SouthWest == TDir1 || Direction.SouthWest == TDir2) || (Direction.SouthEast == TDir1 || Direction.SouthEast == TDir2)) {
            SetMapPixel(center + AmOffset(0, 8), color);
        }
        if ((Direction.SouthWest == TDir1 || Direction.SouthWest == TDir2)) {
            SetMapPixel(center + AmOffset(-8, 12), color);
        }

        // Fourth row (y = 3)
        if ((Direction.SouthEast == TDir1 || Direction.SouthEast == TDir2)) {
            SetMapPixel(center + AmOffset(16, 8), color);
            SetMapPixel(center + AmOffset(8, 12), color);
        }
    }

    private void DrawLava(Point center, byte color, Direction TDir)
    {
        if ((TDir == Direction.NorthWest || TDir == Direction.North || TDir == Direction.NorthEast || TDir == Direction.NoDirection)) {
            SetMapPixel(center + AmOffset(0, -8), color); // north corner
        }
        if ((TDir != Direction.South && TDir != Direction.SouthEast && TDir != Direction.East)) {
            SetMapPixel(center + AmOffset(-8, -4), color); // northwest edge
            SetMapPixel(center + AmOffset(-16, 0), color);             // northwest edge
        }
        if ((TDir == Direction.SouthWest || TDir == Direction.West || TDir == Direction.NorthWest || TDir == Direction.NoDirection)) {
            SetMapPixel(center + AmOffset(-24, 4), color); // west corner
        }
        if ((TDir == Direction.South || TDir == Direction.SouthWest || TDir == Direction.West || TDir == Direction.NorthWest || TDir == Direction.SouthEast || TDir == Direction.NoDirection)) {
            SetMapPixel(center + AmOffset(-16, 8), color);             // southwest edge
            SetMapPixel(center + AmOffset(-8, 12), color); // southwest edge
        }
        if ((TDir == Direction.South || TDir == Direction.SouthWest || TDir == Direction.SouthEast || TDir == Direction.NoDirection)) {
            SetMapPixel(center + AmOffset(0, 16), color); // south corner
        }
        if ((TDir == Direction.South || TDir == Direction.SouthWest || TDir == Direction.NorthEast || TDir == Direction.East || TDir == Direction.SouthEast || TDir == Direction.NoDirection)) {
            SetMapPixel(center + AmOffset(16, 8), color);             // southeast edge
            SetMapPixel(center + AmOffset(8, 12), color); // southeast edge
        }
        if ((TDir == Direction.NorthEast || TDir == Direction.East || TDir == Direction.SouthEast || TDir == Direction.NoDirection)) {
            SetMapPixel(center + AmOffset(24, 4), color); // east corner
        }
        if ((TDir != Direction.South && TDir != Direction.SouthWest && TDir != Direction.West)) {
            SetMapPixel(center + AmOffset(8, -4), color); // northeast edge
            SetMapPixel(center + AmOffset(16, 0), color);             // northeast edge
        }
        if (TDir != Direction.South) {
            SetMapPixel(center + AmOffset(0, 0), color); // north center
        }
        if (TDir != Direction.East) {
            SetMapPixel(center + AmOffset(-8, 4), color); // west center
        }
        if (TDir != Direction.West) {
            SetMapPixel(center + AmOffset(8, 4), color); // east center
        }
        if (TDir != Direction.North) {
            SetMapPixel(center + AmOffset(0, 8), color); // south center
        }
    }

    /**
     * @brief Draw 4 south-east facing lines, used to communicate trigger locations to the player.
     */
    private void DrawStairs(Point center, byte color)
    {
        const int NumStairSteps = 4;
        Point offset = AmOffset(-8, 4);
        int w = -8;
        int h = -4;

        if ((family == 2 || family == 4)) {
            w = -8;
            h = -12;
        }

        // Initial point based on the 'center' position.
        Point p = center + AmOffset(w, h);

        for (int i = 0; i < NumStairSteps; ++i) {
            DrawMapLineSE(p, AmLine(16), color);
            p += offset;
        }
    }
    /**
     * @brief Redraws the bright line of the door diamond that gets overwritten by later drawn lines.
     */
    private void FixHorizontalDoor(Point center, NativeMapTile nwTile, byte colorBright)
    {
        if (family != 2 && nwTile.Has(NativeMapFlags.HorizontalDoor)) {
            DrawMapLineNE(center + AmOffset(-16, -8), AmLine(8), colorBright);
        }
    }

    /**
     * @brief Redraws the bright line of the door diamond that gets overwritten by later drawn lines.
     */
    private void FixVerticalDoor(Point center, NativeMapTile neTile, byte colorBright)
    {
        if (family != 2 && neTile.Has(NativeMapFlags.VerticalDoor)) {
            DrawMapLineSE(center + AmOffset(0, -16), AmLine(8), colorBright);
        }
    }

    /**
     * @brief Draw half-tile length lines to connect walls to any walls to the north-west and/or north-east
     */
    private void DrawWallConnections(Point center, NativeMapTile tile, NativeMapTile nwTile, NativeMapTile neTile, byte colorBright, byte colorDim)
    {
        if (tile.Has(NativeMapFlags.HorizontalDoor) && nwTile.Has(NativeMapFlags.HorizontalDoor)) {
            //  fix missing lower half of the line connecting door pairs in Lazarus' level
            DrawMapLineSE(center + AmOffset(0, -8), AmLine(4), colorDim);
        }
        if ((nwTile.Type == NativeMapType.HorizontalWallLava || nwTile.Type == NativeMapType.Horizontal || nwTile.Type == NativeMapType.HorizontalDiamond || nwTile.Type == NativeMapType.FenceHorizontal || nwTile.Type == NativeMapType.Cross || nwTile.Type == NativeMapType.CaveVerticalWoodCross || nwTile.Type == NativeMapType.CaveRightCorner)) {
            DrawMapLineSE(center + AmOffset(-8, -12), AmLine(4), colorDim);
            FixHorizontalDoor(center, nwTile, colorBright);
        }
        if ((neTile.Type == NativeMapType.VerticalWallLava || neTile.Type == NativeMapType.Vertical || neTile.Type == NativeMapType.VerticalDiamond || neTile.Type == NativeMapType.FenceVertical || neTile.Type == NativeMapType.Cross || neTile.Type == NativeMapType.CaveHorizontalWoodCross || neTile.Type == NativeMapType.CaveLeftCorner)) {
            DrawMapLineNE(center + AmOffset(0, -8), AmLine(4), colorDim);
            FixVerticalDoor(center, neTile, colorBright);
        }
    }

    /**
     * @brief Draws a dotted line to represent a wall grate.
     */
    private void DrawMapVerticalGrate(Point center, byte colorDim)
    {
        Point pos1 = center + AmOffset(-16, 0) + AmOffset(4, -2);
        Point pos2 = center + AmOffset(-16, 0);
        Point pos3 = center + AmOffset(-16, 0) + AmOffset(-4, 2);

        SetMapPixel(pos1 + new Point(0, 1), 0);
        SetMapPixel(pos2 + new Point(0, 1), 0);
        SetMapPixel(pos3 + new Point(0, 1), 0);
        SetMapPixel(pos1, colorDim);
        SetMapPixel(pos2, colorDim);
        SetMapPixel(pos3, colorDim);
    }

    /**
     * @brief Draws a dotted line to represent a wall grate.
     */
    private void DrawMapHorizontalGrate(Point center, byte colorDim)
    {
        Point pos1 = center + AmOffset(16, 0) + AmOffset(-4, -2);
        Point pos2 = center + AmOffset(16, 0);
        Point pos3 = center + AmOffset(16, 0) + AmOffset(4, 2);

        SetMapPixel(pos1 + new Point(0, 1), 0);
        SetMapPixel(pos2 + new Point(0, 1), 0);
        SetMapPixel(pos3 + new Point(0, 1), 0);
        SetMapPixel(pos1, colorDim);
        SetMapPixel(pos2, colorDim);
        SetMapPixel(pos3, colorDim);
    }

    /**
     * Left-facing obstacle
     */
    private void DrawHorizontal(Point center, NativeMapTile tile, NativeMapTile nwTile, NativeMapTile neTile, NativeMapTile seTile, byte colorBright, byte colorDim)
    {
        int w = 0;
        int h = -8;
        int l = 12;

        // Draw a diamond in the top tile
        if (neTile.Has(NativeMapFlags.VerticalArch | NativeMapFlags.VerticalGrate)                                                                           // NE tile has an arch, so add a diamond for visual consistency
            || nwTile.Has(NativeMapFlags.HorizontalArch | NativeMapFlags.HorizontalGrate)                                                                    // NW tile has an arch, so add a diamond for visual consistency
            || tile.Has(NativeMapFlags.VerticalArch | NativeMapFlags.HorizontalArch | NativeMapFlags.VerticalGrate | NativeMapFlags.HorizontalGrate) // Current tile has an arch, add a diamond
            || tile.Type == NativeMapType.HorizontalDiamond) {                                                                                                         // wall ending in hell that should end with a diamond
            w = 8;
            h = -4;
            l = 8; // shorten line to avoid overdraw
            DrawDiamond(center, colorDim);
            FixHorizontalDoor(center, nwTile, colorBright);
            FixVerticalDoor(center, neTile, colorBright);
        }
        // Shorten line to avoid overdraw
        if ((family == 3 || family == 5)
            && (tile.Type == NativeMapType.CaveVerticalCross || tile.Type == NativeMapType.CaveVerticalWoodCross)
            && !((seTile.Type == NativeMapType.Horizontal || seTile.Type == NativeMapType.CaveVerticalCross || seTile.Type == NativeMapType.CaveVerticalWoodCross || seTile.Type == NativeMapType.Corner))) {
            l = 8;
        }
        // Draw the wall line if the wall is solid
        if (!tile.Has(NativeMapFlags.HorizontalPassage)) {
            DrawMapLineSE(center + AmOffset(w, h), AmLine(l), colorDim);
            return;
        }
        // Draw door or grate
        if (tile.Has(NativeMapFlags.HorizontalDoor)) {
            DrawMapHorizontalDoor(center, nwTile, colorBright, colorDim);
        } else if (tile.Has(NativeMapFlags.HorizontalGrate)) {
            DrawMapHorizontalGrate(center, colorDim);
        }
    }

    /**
     * Right-facing obstacle
     */
    private void DrawVertical(Point center, NativeMapTile tile, NativeMapTile nwTile, NativeMapTile neTile, NativeMapTile swTile, byte colorBright, byte colorDim)
    {
        int w = -24;
        int h = 4;
        int l = 12;

        // Draw a diamond in the top tile
        if (neTile.Has(NativeMapFlags.VerticalArch | NativeMapFlags.VerticalGrate)                                                                           // NE tile has an arch, so add a diamond for visual consistency
            || nwTile.Has(NativeMapFlags.HorizontalArch | NativeMapFlags.HorizontalGrate)                                                                    // NW tile has an arch, so add a diamond for visual consistency
            || tile.Has(NativeMapFlags.VerticalArch | NativeMapFlags.HorizontalArch | NativeMapFlags.VerticalGrate | NativeMapFlags.HorizontalGrate) // Current tile has an arch, add a diamond
            || tile.Type == NativeMapType.VerticalDiamond) {                                                                                                           // wall ending in hell that should end with a diamond
            l = 8;                                                                                                                                      // shorten line to avoid overdraw
            DrawDiamond(center, colorDim);
            FixVerticalDoor(center, nwTile, colorBright);
            FixVerticalDoor(center, neTile, colorBright);
        }
        // Shorten line to avoid overdraw and adjust offset to match
        if ((family == 3 || family == 5)
            && (tile.Type == NativeMapType.CaveHorizontalCross || tile.Type == NativeMapType.CaveHorizontalWoodCross)
            && !((swTile.Type == NativeMapType.Vertical || swTile.Type == NativeMapType.CaveHorizontalCross || swTile.Type == NativeMapType.CaveHorizontalWoodCross || swTile.Type == NativeMapType.Corner))) {
            w = -16;
            h = 0;
            l = 8;
        }
        // Draw the wall line if the wall is solid
        if (!tile.Has(NativeMapFlags.VerticalPassage)) {
            DrawMapLineNE(center + AmOffset(w, h), AmLine(l), colorDim);
            return;
        }
        // Draw door or grate
        if (tile.Has(NativeMapFlags.VerticalDoor)) {
            DrawMapVerticalDoor(center, neTile, colorBright, colorDim);
        } else if (tile.Has(NativeMapFlags.VerticalGrate)) {
            DrawMapVerticalGrate(center, colorDim);
        }
    }

    /**
     * @brief Draw half-tile length lines to connect walls to any walls to the south-west and/or south-east
     * (For caves the horizontal/vertical flags are swapped)
     */
    private void DrawCaveWallConnections(Point center, NativeMapTile swTile, NativeMapTile seTile, byte colorDim)
    {
        if ((swTile.Type == NativeMapType.CaveVerticalWallLava || swTile.Type == NativeMapType.CaveVertical || swTile.Type == NativeMapType.CaveVerticalWood || swTile.Type == NativeMapType.CaveCross || swTile.Type == NativeMapType.CaveWoodCross || swTile.Type == NativeMapType.CaveRightWoodCross || swTile.Type == NativeMapType.CaveLeftWoodCross || swTile.Type == NativeMapType.CaveRightCorner)) {
            DrawMapLineNE(center + AmOffset(-8, 12), AmLine(4), colorDim);
        }
        if ((seTile.Type == NativeMapType.CaveHorizontalWallLava || seTile.Type == NativeMapType.CaveHorizontal || seTile.Type == NativeMapType.CaveHorizontalWood || seTile.Type == NativeMapType.CaveCross || seTile.Type == NativeMapType.CaveWoodCross || seTile.Type == NativeMapType.CaveRightWoodCross || seTile.Type == NativeMapType.CaveLeftWoodCross || seTile.Type == NativeMapType.CaveLeftCorner)) {
            DrawMapLineSE(center + AmOffset(0, 8), AmLine(4), colorDim);
        }
    }
    private void DrawCaveHorizontalDirt(Point center, NativeMapTile tile, NativeMapTile swTile, byte colorDim)
    {
        if (swTile.Has(NativeMapFlags.Dirt) || (family != 0 && (tile.Type != NativeMapType.CaveHorizontalWood && tile.Type != NativeMapType.CaveHorizontalWoodCross && tile.Type != NativeMapType.CaveWoodCross && tile.Type != NativeMapType.CaveLeftWoodCross))) {
            SetMapPixel(center + AmOffset(-24, 4), colorDim);
            SetMapPixel(center + AmOffset(-16, 8), colorDim);
            SetMapPixel(center + AmOffset(-8, 12), colorDim);
            SetMapPixel(center + AmOffset(0, 16), colorDim);
        }
    }

    /**
     * For caves the horizontal/vertical flags are swapped
     */
    private void DrawCaveHorizontal(Point center, NativeMapTile tile, NativeMapTile nwTile, NativeMapTile swTile, byte colorBright, byte colorDim)
    {
        if (tile.Has(NativeMapFlags.VerticalDoor)) {
            DrawMapHorizontalDoor(center, nwTile, colorBright, colorDim);
        } else {
            int w;
            int h;
            int l;

            if ((tile.Type == NativeMapType.CaveHorizontalCross || tile.Type == NativeMapType.CaveHorizontalWoodCross)) {
                w = -16;
                h = 0;
                l = 8;
            } else {
                w = -24;
                h = -4;
                l = 12;
            }
            DrawCaveHorizontalDirt(center, tile, swTile, colorDim);
            DrawMapLineSE(center + AmOffset(w, h), AmLine(l), colorDim);
        }
    }

    private void DrawCaveVerticalDirt(Point center, NativeMapTile tile, NativeMapTile seTile, byte colorDim)
    {
        if (seTile.Has(NativeMapFlags.Dirt) || (family != 0 && (tile.Type != NativeMapType.CaveVerticalWood && tile.Type != NativeMapType.CaveVerticalWoodCross && tile.Type != NativeMapType.CaveWoodCross && tile.Type != NativeMapType.CaveRightWoodCross))) {
            SetMapPixel(center + AmOffset(0, 16), colorDim);
            SetMapPixel(center + AmOffset(8, 12), colorDim);
            SetMapPixel(center + AmOffset(16, 8), colorDim);
            SetMapPixel(center + AmOffset(24, 4), colorDim);
        }
    }

    /**
     * For caves the horizontal/vertical flags are swapped
     */
    private void DrawCaveVertical(Point center, NativeMapTile tile, NativeMapTile neTile, NativeMapTile seTile, byte colorBright, byte colorDim)
    {
        if (tile.Has(NativeMapFlags.HorizontalDoor)) {
            DrawMapVerticalDoor(center, neTile, colorBright, colorDim);
        } else {
            int l;

            if ((tile.Type == NativeMapType.CaveVerticalCross || tile.Type == NativeMapType.CaveVerticalWoodCross)) {
                l = 8;
            } else {
                l = 12;
            }
            DrawCaveVerticalDirt(center, tile, seTile, colorDim);
            DrawMapLineNE(center + AmOffset(0, 8), AmLine(l), colorDim);
        }
    }

    private void DrawCaveLeftCorner(Point center, byte colorDim)
    {
        DrawMapLineSE(center + AmOffset(-24, -4), AmLine(4), colorDim);
        DrawMapLineNE(center + AmOffset(-24, 4), AmLine(4), colorDim);
    }

    private void DrawCaveRightCorner(Point center, byte colorDim)
    {
        DrawMapLineSE(center + AmOffset(16, 0), AmLine(4), colorDim);
        DrawMapLineNE(center + AmOffset(16, 0), AmLine(4), colorDim);
    }

    private void DrawMapEllipse(Point from, int radius, byte colorIndex)
    {
        int a = radius;
        int b = radius / 2;

        int x = 0;
        int y = b;

        // Offset ellipse so the center of the ellipse is the center of our megatile on the x plane
        from = new Point(from.X - radius, from.Y);

        // Initial point
        SetMapPixel(new Point(from.X, from.Y + b), colorIndex);
        SetMapPixel(new Point(from.X, from.Y - b), colorIndex);

        // Initialize the parameters
        int p1 = (b * b) - (a * a * b) + ((a * a) / 4);

        // Region 1
        while ((b * b * x) < (a * a * y)) {
            x++;
            if (p1 < 0) {
                p1 += (2 * b * b * x) + (b * b);
            } else {
                y--;
                p1 += (2 * b * b * x) - (2 * a * a * y) + (b * b);
            }

            SetMapPixel(new Point(from.X + x, from.Y + y), colorIndex);
            SetMapPixel(new Point(from.X - x, from.Y + y), colorIndex);
            SetMapPixel(new Point(from.X + x, from.Y - y), colorIndex);
            SetMapPixel(new Point(from.X - x, from.Y - y), colorIndex);
        }

        // Initialize the second parameter for Region 2
        int p2 = (b * b * ((x + 1) * (x + 1))) + (a * a * ((y - 1) * (y - 1))) - (a * a * b * b);

        // Region 2
        while (y > 0) {
            y--;
            if (p2 > 0) {
                p2 += (-2 * a * a * y) + (a * a);
            } else {
                x++;
                p2 += (2 * b * b * x) - (2 * a * a * y) + (a * a);
            }

            SetMapPixel(new Point(from.X + x, from.Y + y), colorIndex);
            SetMapPixel(new Point(from.X - x, from.Y + y), colorIndex);
            SetMapPixel(new Point(from.X + x, from.Y - y), colorIndex);
            SetMapPixel(new Point(from.X - x, from.Y - y), colorIndex);
        }
    }

    private void DrawMapStar(Point from, int radius, byte color)
    {
        const int scaleFactor = 128;
        Span<Point> anchors = stackalloc Point[5];

        // Offset star so the center of the star is the center of our megatile on the x plane
        from = new Point(from.X - radius, from.Y);

        anchors[0] = new Point(from.X - (121 * radius / scaleFactor), from.Y + (19 * radius / scaleFactor)); // Left Point
        anchors[1] = new Point(from.X + (121 * radius / scaleFactor), from.Y + (19 * radius / scaleFactor)); // Right Point
        anchors[2] = new Point(from.X, from.Y + (64 * radius / scaleFactor));                                // Bottom Point
        anchors[3] = new Point(from.X - (75 * radius / scaleFactor), from.Y - (51 * radius / scaleFactor));  // Top Left Point
        anchors[4] = new Point(from.X + (75 * radius / scaleFactor), from.Y - (51 * radius / scaleFactor));  // Top Right Point

        // Draw lines between the anchors to form a star
        DrawMapFreeLine(anchors[3], anchors[1], color); // Connect Top Left -> Right
        DrawMapFreeLine(anchors[1], anchors[0], color); // Connect Right -> Left
        DrawMapFreeLine(anchors[0], anchors[4], color); // Connect Left -> Top Right
        DrawMapFreeLine(anchors[4], anchors[2], color); // Connect Top Right -> Bottom
        DrawMapFreeLine(anchors[2], anchors[3], color); // Connect Bottom -> Top Left
    }
}
