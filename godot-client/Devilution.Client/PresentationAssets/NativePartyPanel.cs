namespace Devilution.Client.PresentationAssets;

/** One friendly party member as DrawPartyMember reads it. */
internal readonly record struct NativePartyMember(uint EntityId, string Name, uint ClassId, bool InTown, int Life, int LifeMaximum,
    int Mana, int ManaMaximum, bool ManaShield, bool Unarmed);

/** Where DrawPartyMember puts one portrait: the frame's top-left corner, the name line and the native player id. */
internal readonly record struct NativePartyPortrait(NativePartyMember Member, int DisplayId, int X, int Y);

/**
 * DevilutionX partypanel.cpp (a DevilutionX addition, not in the original game): the portraits of the other friendly
 * players down the left edge, each a textslid frame with life and mana bars, the stand frame of the hero facing
 * south, the player's colour tag from monstertags and the name. A right click on a portrait inspects that player.
 */
internal static class NativePartyPanel
{
    internal const int PanelX = 8, PanelY = 8;
    internal const int HealthBarHeight = 7, ManaBarHeight = 7, FrameGap = 15, FrameBorderSize = 3, FrameSpriteSize = 12;
    internal const int FrameSections = 4;
    internal const int PortraitSize = FrameSections * FrameSpriteSize;
    internal const int MaximumPlayers = 4;
    internal const string FrameSheet = "data/textslid", TagSheet = "data/monstertags";
    // engine/gfx/palette.h: PAL8_BLUE 128, PAL8_RED 136, PAL8_YELLOW 144, PAL16_BLUE 176, PAL16_GRAY 240.
    internal const int FrameBackgroundColor = 176 + 14, BarBackgroundColor = 240 + 10;
    internal const int LifeColor = 136 + 4, ManaShieldColor = 144 + 5, ManaColor = 128 + 3, DeadTintColor = 136 + 4;

    /** ClassSpriteOffsets for warrior, rogue and sorcerer: in town, in a dungeon, dead and unarmed. */
    private static readonly (int X, int Y)[,] ClassSpriteOffsets = {
        { (-4, -18), (6, -21), (-6, -50) },
        { (-2, -18), (1, -20), (-8, -35) },
        { (-2, -16), (3, -20), (0, -50) },
    };

    /** PartySidePanelOpen starts true; Y flips it. */
    internal static bool Visible(bool option, bool sideOpen, bool multiplayer, bool friendly, bool characterSheet, bool store,
        bool stash)
        => option && sideOpen && multiplayer && friendly && !characterSheet && !store && !stash;

    /** The bar length: the value's share of the portrait width, rounded. */
    internal static int Ticks(int current, int maximum)
        => maximum > 0 ? Math.Clamp((current * PortraitSize + maximum / 2) / maximum, 0, PortraitSize) : 0;

    internal static (int X, int Y) SpriteOffset(uint classId, bool inTown, bool deadUnarmed)
    {
        var row = (int)Math.Min(classId, 2);
        return ClassSpriteOffsets[row, deadUnarmed ? 2 : inTown ? 0 : 1];
    }

    /** portraitPos inside the frame subregion: the sprite centred on the portrait, moved by the class offset. */
    internal static (int X, int Y) PortraitPosition(NativePartyMember member, int spriteWidth)
    {
        var (x, y) = SpriteOffset(member.ClassId, member.InTown, member.Life <= 0 && member.Unarmed);
        return (-(spriteWidth / 2) + PortraitSize / 2 + x, y);
    }

    /** The tag position inside the frame subregion for a tag of the given width. */
    internal static (int X, int Y) TagPosition(int tagWidth) => (PortraitSize - (tagWidth + tagWidth / 2), 0);

    /**
     * The portrait positions: down from PanelPos, 20 px past each name line, and a new column once a portrait would
     * reach the main panel, as wide as the longest name so far. The ids are NativePlayerIds over all players; a
     * member without one is not drawn.
     */
    internal static List<NativePartyPortrait> Layout(IReadOnlyDictionary<uint, int> playerIds, IReadOnlyList<NativePartyMember> members,
        int mainPanelY, bool automap, Func<string, int> nameWidth)
    {
        var ids = members.Select(member => playerIds.TryGetValue(member.EntityId, out var id) ? id : -1).ToArray();
        var top = PanelY + (automap ? FrameGap * 4 : 0);
        var x = PanelX;
        var y = top;
        var longest = PortraitSize;
        var portraits = new List<NativePartyPortrait>();
        for (var i = 0; i < members.Count; i++) {
            if (ids[i] < 0) continue;
            portraits.Add(new(members[i], ids[i], x, y));
            y += HealthBarHeight + PortraitSize + ManaBarHeight + FrameGap + 5;
            longest = Math.Max(longest, nameWidth(members[i].Name));
            if (y >= mainPanelY - PortraitSize - 10) {
                y = top;
                x += longest + FrameGap / 2;
            }
        }
        return portraits;
    }

    /** PortraitIdUnderCursor: the first 48 pixels square of the portrait, from the life bar down. */
    internal static NativePartyMember? Hovered(IEnumerable<NativePartyPortrait> portraits, int x, int y)
        => At(portraits, x, y, 0, 0, PortraitSize);

    /** DidRightClickPartyPortrait: the inside of the frame, as PortraitFrameRects holds it. */
    internal static NativePartyMember? Clicked(IEnumerable<NativePartyPortrait> portraits, int x, int y)
        => At(portraits, x, y, FrameBorderSize, HealthBarHeight + FrameBorderSize, PortraitSize - 2 * FrameBorderSize);

    private static NativePartyMember? At(IEnumerable<NativePartyPortrait> portraits, int x, int y, int left, int top, int size)
    {
        foreach (var portrait in portraits)
            if (x >= portrait.X + left && x < portrait.X + left + size && y >= portrait.Y + top && y < portrait.Y + top + size)
                return portrait.Member;
        return null;
    }

    /** DrawMemberFrame: the textslid sprite for a cell of the 4x4 border, or -1 for the open middle. */
    internal static int FrameSprite(int x, int y)
    {
        const int last = FrameSections - 1;
        return (x, y) switch {
            (0, 0) => 0,
            (0, last) => 1,
            (last, last) => 2,
            (last, 0) => 3,
            (_, 0) => 4,
            (0, _) => 5,
            (_, last) => 6,
            (last, _) => 7,
            _ => -1,
        };
    }
}
