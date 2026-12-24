using Devilution.Client.Protocol;
using Devilution.Protocol.V1;
using Point = Devilution.Client.PresentationAssets.MapPoint;

namespace Devilution.Client.PresentationAssets;

internal sealed partial class NativeAutomapPainter
{
    /** The marker colour of a native player id (NativePlayerIds). */
    internal static byte PlayerIdColor(int playerId) => playerId switch {
        1 => 145, 2 => 137, 3 => 129, _ => 153,
    };

    internal static byte PlayerColor(uint entityId) => PlayerIdColor(NativePlayerIds.Preferred(entityId));

    /** GetOffsetForWalking uses the presented walk progress at 64x32 tile scale. */
    internal static Point PlayerWalkOffset(PlayerSnapshot player, ClientPresentationPosition position)
    {
        var dx = position.X - player.PositionX;
        var dy = position.Y - player.PositionY;
        return new((int)((dx - dy) * 32), (int)((dx + dy) * 16));
    }

    internal Point ScaleWalking(Point offset) => new(offset.X * scale / 100 / 2, offset.Y * scale / 100 / 2);

    internal Point PlayerMarkerOrigin(Point screen, Point viewer, Point tile, Point pan, Point walking, Point viewerWalking)
    {
        var px = tile.X - 2 * pan.X - viewer.X;
        var py = tile.Y - 2 * pan.Y - viewer.Y;
        var offset = ScaleWalking(new(walking.X - viewerWalking.X, walking.Y - viewerWalking.Y));
        // GetAutomapScreen's HalfTileDown and DrawAutomapPlr's HalfTileUp cancel.
        return screen + offset + new Point((px - py) * AmLine(16), (px + py) * AmLine(8));
    }

    /** DrawAutomapPlr uses native three-stroke arrow shapes and per-slot indexed colors. */
    internal void DrawPlayerMarker(Point center, PlayerDirection direction, int playerId)
    {
        var color = PlayerIdColor(playerId);
        Point point;
        switch (direction) {
        case PlayerDirection.North:
            point = center + AmOffset(0, -16);
            Axis(point, 0, 1, AmLine(16));
            Diagonal(point + AmOffset(-4, 8), 1, -1, AmLine(4), true);
            Diagonal(point + AmOffset(4, 8), -1, -1, AmLine(4), true);
            break;
        case PlayerDirection.NorthEast:
            point = center + AmOffset(16, -8);
            Axis(point + AmOffset(-8, 0), 1, 0, AmLine(8));
            Diagonal(point + AmOffset(-16, 8), 1, -1, AmLine(8));
            Diagonal(point, -1, 1, AmLine(4), true);
            break;
        case PlayerDirection.East:
            point = center + AmOffset(16, 0);
            Diagonal(point, -1, -1, AmLine(4));
            Axis(point + AmOffset(-16, 0), 1, 0, AmLine(16));
            Diagonal(point, -1, 1, AmLine(4));
            break;
        case PlayerDirection.SouthEast:
            point = center + AmOffset(16, 8);
            Diagonal(point, -1, -1, AmLine(4), true);
            Diagonal(point + AmOffset(-16, -8), 1, 1, AmLine(8));
            Axis(point + AmOffset(-8, 0) + new Point(-1, 0), 1, 0, AmLine(8) + 1);
            break;
        case PlayerDirection.South:
            point = center + AmOffset(0, 16);
            Axis(point + AmOffset(0, -16), 0, 1, AmLine(16));
            Diagonal(point + AmOffset(4, -8), -1, 1, AmLine(4), true);
            Diagonal(point + AmOffset(-4, -8), 1, 1, AmLine(4), true);
            break;
        case PlayerDirection.SouthWest:
            point = center + AmOffset(-16, 8);
            Diagonal(point, 1, -1, AmLine(4), true);
            Diagonal(point + AmOffset(16, -8), -1, 1, AmLine(8));
            Axis(point, 1, 0, AmLine(8) + 1);
            break;
        case PlayerDirection.West:
            point = center + AmOffset(-16, 0);
            Diagonal(point, 1, -1, AmLine(4));
            Axis(point, 1, 0, AmLine(16) + 1);
            Diagonal(point, 1, 1, AmLine(4));
            break;
        case PlayerDirection.NorthWest:
            point = center + AmOffset(-16, -8);
            Diagonal(point + AmOffset(16, 8), -1, -1, AmLine(8));
            Axis(point, 1, 0, AmLine(8) + 1);
            Diagonal(point, 1, 1, AmLine(4), true);
            break;
        }

        void Axis(Point from, int dx, int dy, int length)
        {
            for (var i = 0; i < length; i++, from += new Point(dx, dy)) SetMapPixel(from, color);
        }

        // automap_render.cpp DrawMapLine and DrawMapLineSteep use two pixels plus a shadow per step.
        void Diagonal(Point from, int dx, int dy, int length, bool steep = false)
        {
            var first = steep ? new Point(0, dy) : new Point(dx, 0);
            var step = steep ? new Point(dx, 2 * dy) : new Point(2 * dx, dy);
            for (var i = 0; i < length; i++, from += step) {
                Pixel(from);
                Pixel(from + first);
            }
            Pixel(from);
        }

        void Pixel(Point position)
        {
            SetMapPixel(position + new Point(0, 1), 0);
            SetMapPixel(position, color);
        }
    }
}
