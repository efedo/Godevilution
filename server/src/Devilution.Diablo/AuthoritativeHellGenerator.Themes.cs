namespace Devilution.Diablo;

public static partial class AuthoritativeHellGenerator
{
    private sealed partial class GenerationState
    {
        /** dungeon_common.cpp DRLG_PlaceThemeRooms(7,10,6,8,true). */
        private void PlaceThemeRooms()
        {
            for (var y = 0; y < 40; y++) for (var x = 0; x < 40; x++) {
                if (GetMega(x, y) != 6 || !random.FlipCoin(8)) continue;
                var size = GetSizeForThemeRoom(new(x, y), 6, 7, 10);
                if (size is null) continue;
                var width = 5 + random.GenerateRnd(random.GenerateRnd(size.Value.Width - 5 + 1));
                if (width < 5 || width > 8) width = 5;
                var height = 5 + random.GenerateRnd(random.GenerateRnd(size.Value.Height - 5 + 1));
                if (height < 5 || height > 8) height = 5;
                var room = new NativeRect(x + 1, y + 1, width, height);
                for (var yy = 16 + room.Y * 2 + 1; yy <= 16 + room.Y * 2 + 1 + (height - 1) * 2 - 1; yy++)
                    for (var xx = 16 + room.X * 2 + 1; xx <= 16 + room.X * 2 + 1 + (width - 1) * 2 - 1; xx++)
                        SetTransparency(xx, yy, unchecked((sbyte)nextTransparencyValue));
                IncrementTransparencyValue();
                CreateThemeRoom(room); themes.Add(new(room.X, room.Y, width, height, unchecked((sbyte)(nextTransparencyValue - 1))));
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

        /** dungeon_common.cpp CreateThemeRoom, DTYPE_HELL. */
        private void CreateThemeRoom(NativeRect room)
        {
            var right = room.X + room.Width; var bottom = room.Y + room.Height;
            for (var y = room.Y; y < bottom; y++) for (var x = room.X; x < right; x++)
                SetMega(x, y, y == room.Y || y == bottom - 1 ? 2 : x == room.X || x == right - 1 ? 1 : 6);
            SetMega(room.X, room.Y, 9); SetMega(right - 1, room.Y, 16);
            SetMega(room.X, bottom - 1, 15); SetMega(right - 1, bottom - 1, 12);
            if (random.FlipCoin()) {
                var y = (room.Y + bottom) / 2;
                SetMega(right - 1, y - 1, 53); SetMega(right - 1, y, 6); SetMega(right - 1, y + 1, 52); SetMega(right - 2, y - 1, 54);
            } else {
                var x = (room.X + right) / 2;
                SetMega(x - 1, bottom - 1, 57); SetMega(x, bottom - 1, 6); SetMega(x + 1, bottom - 1, 56);
                SetMega(x, bottom - 2, 59); SetMega(x - 1, bottom - 2, 58);
            }
        }
        private bool IsNearThemeRoom(NativePoint p)
        {
            foreach (var room in themes)
                if (new NativeRect(room.X - 2, room.Y - 2, room.Width + 5, room.Height + 5).Contains(p.X, p.Y)) return true;
            return false;
        }
    }
    private readonly record struct NativeSize(int Width, int Height);
}
