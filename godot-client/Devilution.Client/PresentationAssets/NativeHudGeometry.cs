namespace Devilution.Client.PresentationAssets;

internal readonly record struct NativeUiRect(int X, int Y, int Width, int Height)
{
    internal NativeUiRect At(int x, int y) => this with { X = x, Y = y };
    internal int Right => X + Width;
    internal int Bottom => Y + Height;

    /** How much of a sprite's side shows before the clip edge. Positions above the panel are negative, so no int subtraction. */
    internal static int ClipLength(int length, int start, int clip) => (int)Math.Clamp((long)clip - start, 0, length);
    internal bool Contains(float x, float y) => x >= X && x < Right && y >= Y && y < Bottom;
}

/** Window-relative coordinates from control_panel.cpp, control_flasks.cpp and inventory.cpp. */
internal static class NativeHudGeometry
{
    internal const int PanelWidth = 640, PanelHeight = 128, SideWidth = 320, SideHeight = 352;
    internal const int PanelPadding = 16, SlotSize = 29;
    internal static readonly NativeUiRect Belt = new(205, 5, 8 * SlotSize, SlotSize);
    internal static readonly NativeUiRect Spell = new(565, 64, 56, 56);
    internal static readonly NativeUiRect Info = new(177, 62, 286, 60);
    internal static readonly NativeUiRect[] Buttons = [
        new(9, 9, 71, 20), new(9, 35, 71, 20), new(9, 75, 71, 20), new(9, 101, 71, 20),
        new(560, 9, 71, 20), new(560, 35, 71, 20), new(87, 91, 33, 32), new(527, 91, 33, 32),
    ];
    internal static readonly NativeUiRect[] Equipment = [
        new(132, 2, 58, 59), new(47, 177, 28, 29), new(248, 177, 28, 29), new(205, 32, 28, 29),
        new(17, 75, 58, 86), new(248, 75, 58, 87), new(132, 75, 58, 87),
    ];
    internal static readonly NativeUiRect[] StatButtons = [
        new(137, 138, 41, 22), new(137, 166, 41, 22), new(137, 195, 41, 22), new(137, 223, 41, 22),
    ];

    internal static (NativeUiRect Main, NativeUiRect Left, NativeUiRect Right) Calculate(int width, int height)
    {
        var sideInset = Math.Max(0, (width - 2 * SideWidth - PanelWidth) / 2);
        var sideY = (height - SideHeight - PanelHeight) / 2;
        return (new((width - PanelWidth) / 2, height - PanelHeight, PanelWidth, PanelHeight),
            new(sideInset, sideY, SideWidth, SideHeight), new(width - SideWidth - sideInset, sideY, SideWidth, SideHeight));
    }

    internal static NativeUiRect Viewport(int width, int height, bool leftOpen, bool rightOpen)
    {
        // CalculatePanelAreas and CanPanelsCoverView: at wide resolutions the
        // control panel overlays the world instead of reserving a whole strip.
        var viewportHeight = width <= PanelWidth ? height - PanelHeight : height;
        if (width > PanelWidth || height > SideHeight + PanelHeight || leftOpen == rightOpen)
            return new(0, 0, width, viewportHeight);
        return new(leftOpen ? width / 2 : 0, 0, width / 2, viewportHeight);
    }

    internal static int? DurabilityStart(NativeUiRect main, NativeUiRect left, NativeUiRect right, bool leftOpen, bool rightOpen)
    {
        var roomBetween = right.X - left.Right >= 16 + 4 * 32 + 3 * 8 + 16;
        var roomUnder = main.Y - right.Bottom >= 16 + 32 + 16;
        if (!roomBetween && !roomUnder && leftOpen && rightOpen) return null;
        var shift = !roomUnder && rightOpen ? Math.Max(0, main.Right - right.X) : 0;
        return main.Width - 32 - 16 - shift;
    }

    internal static bool CoversFlaskDome(NativeUiRect main, float x, float y)
        => new NativeUiRect(main.X + 107, main.Y - 13, 62, 13).Contains(x,y)
            || new NativeUiRect(main.X + 475, main.Y - 13, 62, 13).Contains(x,y);

    internal static NativeUiRect InventoryCell(int cell)
        => new(17 + cell % 10 * SlotSize, 222 + cell / 10 * SlotSize, SlotSize, SlotSize);

    internal static string InventorySheet(uint classId) => classId switch {
        1 or 4 => "data/inv/inv_rog",
        2 or 3 => "data/inv/inv_sor",
        _ => "data/inv/inv",
    };

    internal static string? ReconnectInfo(bool hasWorld, bool? connected, bool leaving)
        => hasWorld && connected == false && !leaving
            ? "Connection lost - reconnecting. Gameplay input disabled."
            : null;

    /** Player::UpdateHitPointPercentage / UpdateManaPercentage use the Q6 ratio directly. */
    internal static (int LowerEmpty, int UpperEmpty) FlaskRows(int current, int maximum)
    {
        var fill = maximum <= 0 ? 0 : (int)Math.Clamp((long)current * 81 / maximum, 0, 81);
        return (69 - Math.Min(fill, 69), Math.Clamp(81 - fill, 0, 13));
    }

    internal static int DurabilityGoldRows(int height, int durability) => height * Math.Clamp(durability - 2, 0, 3) / 3;

    // SpellITbl in spell_icons.cpp. The displayed spell ID is already the native one.
    private static readonly byte[] SpellIcons = [
        26, 0, 1, 2, 3, 4, 5, 6, 7, 8, 27, 12, 11, 17, 15, 13, 17, 18, 10,
        19, 14, 20, 22, 23, 24, 21, 25, 28, 36, 37, 38, 41, 40, 39, 9, 35, 29,
        50, 50, 49, 45, 46, 42, 44, 47, 48, 43, 34, 34, 34, 34, 34,
    ];

    /** By native SpellID. */
    internal static int SpellFrame(uint spellId, int count)
    {
        var frame = spellId < SpellIcons.Length ? SpellIcons[spellId] : 26;
        return frame < count ? frame : 26;
    }
}

internal enum NativePointerMode
{
    Hidden = 0, Hand = 1, Identify = 2, Repair = 3, Recharge = 4, Disarm = 5, Oil = 6,
    Telekinesis = 7, Resurrect = 8, Teleport = 9, HealOther = 10, Busy = 11, Menu = 12,
}

internal static class NativeCursorSelection
{
    internal static (string Sheet, int Frame)? Sprite(NativePointerMode mode) => mode switch {
        NativePointerMode.Hidden => null,
        NativePointerMode.Menu => ("ui_art/cursor", 0),
        _ => ("data/inv/objcurs", (int)mode - 1),
    };

    // Ordinary readied spells keep the hand; these native spells enter an explicit cursor mode.
    internal static NativePointerMode ForSpell(uint id) => id switch {
        5 => NativePointerMode.Identify, 23 => NativePointerMode.Teleport, 26 => NativePointerMode.Repair,
        27 => NativePointerMode.Recharge, 28 => NativePointerMode.Disarm, 32 => NativePointerMode.Resurrect,
        33 => NativePointerMode.Telekinesis, 34 => NativePointerMode.HealOther, _ => NativePointerMode.Hand,
    };
}
