#if DEVILUTION_CLIENT_PRESENTATION
namespace Devilution.Client.Protocol;
#else
namespace Devilution.Diablo;
#endif

/** Native objdat movement flags/footprints, shared with prediction without a simulation dependency. */
internal static class NativeObjectCollision
{
    // objects.cpp SetupObject copies ObjectDataFlags::Solid; opening never clears it (BreakBarrel does).
    internal static bool IsNativeSolid(uint type) => type is
        0 or 3 or 4 or 5 or 6 or 7 or 9 or 11 or 12 or 13 or 14
        or 20 or 21 or 22 or 23 or 24 or 25 or 26 or 27 or 28 or 29 or 30 or 31 or 32 or 33 or 34 or 35
        or 41 or 48 or 50 or 51 or 52 or 55 or 56 or 57 or 58
        or 61 or 62 or 63 or 64 or 65 or 66 or 67 or 68 or 69 or 70 or 71 or 72 or 73
        or 76 or 77 or 78 or 79 or 80 or 81 or 82 or 83 or 86 or 87 or 88 or 89 or 90 or 91 or 92 or 93 or 94
        or 95 or 96 or 97 or 98 or 99 or 100 or 101 or 102 or 103 or 104 or 107 or 108;

    internal static bool IsSolid(uint type, bool activated, bool destroyed, bool activateOnOccupancy)
    {
        if (destroyed || activateOnOccupancy || activated && type is 57 or 58) return false;
        // Zero means no native type in older authored data. Repeatable doors own their collision separately.
        if (type == 0 || type > 108 || type is 1 or 2 or 42 or 43 or 74 or 75 or 105 or 106) return !activated;
        return IsNativeSolid(type);
    }

    // AddSarcophagus/AddLargeFountain/AddMushPatch reserve negative object markers above/left of the anchor.
    internal static (int Width, int Height) Footprint(uint type) => type switch {
        48 or 108 => (1, 2),
        76 or 81 or 94 => (2, 2),
        _ => (1, 1),
    };

    internal static bool Contains(uint type, int ownerX, int ownerY, int x, int y)
    {
        var size = Footprint(type);
        var dx = (long)ownerX - x; var dy = (long)ownerY - y;
        return dx >= 0 && dx < size.Width && dy >= 0 && dy < size.Height;
    }
}
