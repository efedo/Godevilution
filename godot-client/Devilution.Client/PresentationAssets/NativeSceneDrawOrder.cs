using Devilution.Protocol.V1;

namespace Devilution.Client.PresentationAssets;

/** DrawDungeon's in-cell phases, between the cell microtiles and the special overlay. */
public enum NativeSceneActorPhase
{
    BackgroundMissile, Corpse, BackgroundObject, Item, DeadPlayer, Player, Monster, Missile, Object, ForegroundItem,
}

public static class NativeSceneDrawOrder
{
    public static NativeSceneActorPhase Object(ObjectSnapshot value)
    {
        // SetupPresentationObjectFlags, OperateDoor and BreakBarrel.
        var pre = value.CathedralDoor?.PreDraw == true
            || value.NativeObjectId is 42 or 43 or 74 or 75 && value.MissilePassable
            || value.NativeObjectId is 30 or 59 or 60 or 62 or 63 or 67 or 84 or 85
            || value.NativeObjectId is 57 or 58 && (value.Activated || value.Destroyed);
        return pre ? NativeSceneActorPhase.BackgroundObject : NativeSceneActorPhase.Object;
    }

    public static NativeSceneActorPhase Player(PlayerSnapshot value)
        => value.Life > 0 ? NativeSceneActorPhase.Player : NativeSceneActorPhase.DeadPlayer;

    // ProcessStoneCurse draws the live cursor in DrawDungeon's foreground missile phase.
    public static NativeSceneActorPhase Corpse(CorpseSnapshot value)
        => value.NativeShatter is null ? NativeSceneActorPhase.Corpse : NativeSceneActorPhase.Missile;

    // Vanilla ordinary generated/dropped items use !_iPostDraw. The elevated Magic Rock,
    // quest rewards and expansion items using _iPostDraw are outside the routed profile.
    public static NativeSceneActorPhase Item(bool postDraw)
        => postDraw ? NativeSceneActorPhase.ForegroundItem : NativeSceneActorPhase.Item;

    /** DrawTileContent emits the east cell before the current wall and skips its normal draw. */
    public static int ContentRank(int rank, bool precedingWallDrawsThisCell)
        => precedingWallDrawsThisCell ? (rank - 1) * 2 : rank * 2 + 1;

    /** targetBufferPosition is the left edge of a tile; the native lookahead adds one full tile. */
    public static int EastLookaheadLimit(double originX, int viewportWidth)
        => (int)Math.Floor((viewportWidth - originX - 32) / 32);

    /** DrawTileContent's east lookahead. The floor pass keeps its original order. */
    public static bool DrawEastFirst(int x, int y, int width,
        Func<int, int, bool> isWall, Func<int, int, bool> isSolid)
        => x + 1 < width && y > 0
            && isWall(x, y)
            && (isWall(x + 1, y) || x > 0 && isWall(x - 1, y))
            && !isSolid(x + 1, y - 1) && !isSolid(x, y - 1);
}

public enum NativeWallMask { Solid, Transparent, Left, Right }

public static class NativeWallTransparency
{
    /** DrawCell's first microtile pair and opaque foliage exceptions. */
    public static NativeWallMask Mask(byte sol, NativeSceneTileType type, int slot, bool foliage)
    {
        if ((sol & 0x08) == 0 || foliage) return NativeWallMask.Solid;
        if (slot >= 2) return NativeWallMask.Transparent;
        if (slot == 0) return type switch {
            NativeSceneTileType.LeftTriangle => NativeWallMask.Solid,
            NativeSceneTileType.LeftTrapezoid or NativeSceneTileType.TransparentSquare =>
                (sol & 0x10) != 0 ? NativeWallMask.Left : NativeWallMask.Solid,
            _ => NativeWallMask.Transparent,
        };
        return type switch {
            NativeSceneTileType.RightTriangle => NativeWallMask.Solid,
            NativeSceneTileType.RightTrapezoid or NativeSceneTileType.TransparentSquare =>
                (sol & 0x20) != 0 ? NativeWallMask.Right : NativeWallMask.Solid,
            _ => NativeWallMask.Transparent,
        };
    }

    /** dun_render.cpp InitPrefix is measured upwards from the bottom microtile scanline. */
    public static bool Blends(NativeWallMask mask, int column, int rowFromBottom) => mask switch {
        NativeWallMask.Transparent => true,
        NativeWallMask.Left => column < 2 * rowFromBottom - 32,
        NativeWallMask.Right => column >= 64 - 2 * rowFromBottom,
        _ => false,
    };
}
