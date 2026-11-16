namespace Devilution.Diablo;

public static partial class AuthoritativeCavesGenerator
{
    private sealed partial class GenerationState
    {
        /** dungeon_common.cpp: DRLG_PlaceThemeRooms(5,10,7,0,false), including the Caves fine transparency rectangle. */
        private void PlaceThemeRooms()
        {
            themes.Clear();
            for (var y = 0; y < MegaHeight; y++)
                for (var x = 0; x < MegaWidth; x++) {
                    if (GetMega(x, y) != 7 || !random.FlipCoin(0)) continue;
                    var size = GetSizeForThemeRoom(new(x, y), 7, 5, 10);
                    if (size is null) continue;
                    var room = new NativeRect(x + 1, y + 1, size.Value.Width, size.Value.Height);
                    var first = World(new(room.X + 1, room.Y + 1), 0, 0);
                    for (var yy = first.Y; yy <= first.Y + room.Height * 2 - 5; yy++)
                        for (var xx = first.X; xx <= first.X + room.Width * 2 - 5; xx++)
                            transparency[yy * FineWidth + xx] = unchecked((byte)nextTransparencyValue);
                    nextTransparencyValue = unchecked((sbyte)(nextTransparencyValue + 1));
                    var value = unchecked((sbyte)(nextTransparencyValue - 1));
                    CreateThemeRoom(room);
                    themes.Add(new(room.X, room.Y, room.Width, room.Height, value));
                }
        }

        /** dungeon_common.cpp: GetSizeForThemeRoom; preserve its AND bounds quirk and the ordered width/height shrinking. */
        private NativeSize? GetSizeForThemeRoom(NativePoint origin, byte floor, int minimumSize, int maximumSize)
        {
            if (origin.X + maximumSize > MegaWidth && origin.Y + maximumSize > MegaHeight) return null;
            if (IsNearThemeRoom(origin)) return null;
            var maxWidth = Math.Min(maximumSize, MegaWidth - origin.X);
            var maxHeight = Math.Min(maximumSize, MegaHeight - origin.Y);
            var roomWidth = maxWidth;
            var roomHeight = maxHeight;
            for (var i = 0; i < maximumSize; i++) {
                var width = i < roomHeight ? i : 0;
                if (i < maxHeight)
                    while (width < roomWidth && GetMega(origin.X + width, origin.Y + i) == floor) width++;
                var height = i < roomWidth ? i : 0;
                if (i < maxWidth)
                    while (height < roomHeight && GetMega(origin.X + i, origin.Y + height) == floor) height++;
                if (width < minimumSize || height < minimumSize) {
                    if (i < minimumSize) return null;
                    break;
                }
                roomWidth = Math.Min(roomWidth, width); roomHeight = Math.Min(roomHeight, height);
            }
            return new(roomWidth - 2, roomHeight - 2);
        }

        /** dungeon_common.cpp: CreateThemeRoom's Caves branch; the door orientation consumes one native FlipCoin. */
        private void CreateThemeRoom(NativeRect room)
        {
            var right = room.X + room.Width; var bottom = room.Y + room.Height;
            for (var y = room.Y; y < bottom; y++)
                for (var x = room.X; x < right; x++)
                    SetMega(x, y, y == room.Y || y == bottom - 1 ? 134 : x == room.X || x == right - 1 ? 137 : 7);
            SetMega(room.X, room.Y, 150); SetMega(right - 1, room.Y, 151);
            SetMega(room.X, bottom - 1, 152); SetMega(right - 1, bottom - 1, 138);
            if (random.FlipCoin(2)) SetMega(right - 1, (room.Y + bottom) / 2, 147);
            else SetMega((room.X + right) / 2, bottom - 1, 146);
        }
        private bool IsNearThemeRoom(NativePoint p)
        {
            foreach (var room in themes)
                if (new NativeRect(room.X - 2, room.Y - 2, room.Width + 5, room.Height + 5).Contains(p.X, p.Y)) return true;
            return false;
        }
        private bool AdvanceFenceRandomAndNotNearTheme(int x, int y)
        {
            random.Discard(1);
            return !IsNearThemeRoom(new(x, y));
        }
    }
}
