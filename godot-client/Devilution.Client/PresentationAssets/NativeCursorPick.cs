namespace Devilution.Client.PresentationAssets;

/** SelectionRegion (engine/displacement.hpp): which cursor offsets may select an entity on its tile. */
[Flags]
internal enum NativeSelectionRegion { None = 0, Bottom = 1, Middle = 2, Top = 4 }

/** A drawn sprite: its destination rectangle in world-presentation pixels and its atlas source region. */
internal readonly record struct NativePickSprite(double Left, double Top, double Width, double Height,
    int SourceX, int SourceY, int SourceWidth, int SourceHeight, NativeAtlasOpacity? Opacity)
{
    /** cursor.cpp checkSprite: inside the sprite rectangle and on an opaque pixel. */
    internal bool Hit(double x, double y)
    {
        if (Width <= 0 || Height <= 0 || SourceWidth <= 0 || SourceHeight <= 0
            || x < Left || y < Top || x >= Left + Width || y >= Top + Height) return false;
        if (Opacity is null) return true;
        var column = Math.Min(SourceWidth - 1, (int)Math.Floor((x - Left) * SourceWidth / Width));
        var row = Math.Min(SourceHeight - 1, (int)Math.Floor((y - Top) * SourceHeight / Height));
        return Opacity.IsOpaque(SourceX + column, SourceY + row);
    }
}

/** Extra dObject cells: AddSarcophagus marks the tile north of it, AddLargeFountain the three north-west cells. */
internal enum NativePickFootprint { Single, North, LargeFountain }

/** One selectable entity on its tile (dMonster, dPlayer, dObject or dItem), with its last drawn sprite. Dead is for players. */
internal readonly record struct NativePickCandidate(NativeHoverKind Kind, uint Id, int X, int Y,
    NativeSelectionRegion Region, NativePickSprite? Sprite = null, NativePickFootprint Footprint = NativePickFootprint.Single,
    bool Dead = false)
{
    /** FindObjectAtPosition with considerLargeObjects: the anchor tile or one of its negative footprint cells. */
    internal bool Occupies(int x, int y) => (x == X && y == Y) || Footprint switch {
        NativePickFootprint.North => x == X && y == Y - 1,
        NativePickFootprint.LargeFountain => (x == X && y == Y - 1) || (x == X - 1 && y == Y) || (x == X - 1 && y == Y - 1),
        _ => false,
    };
}

/**
 * cursor.cpp CheckCursorActions for monsters, players, objects and floor items: first TrySelectPixelBased over the
 * rendered sprites, then the tile rules TrySelectMonster, TrySelectPlayer, TrySelectObject and TrySelectItem.
 * The result carries the entity's anchor tile, which hover and commands target. Towners keep NativeTownerPicking.
 * Like native, callers skip picking when headless or scripted (cursor.cpp skips sprites for demos and headless
 * runs), so bots and journeys keep exact-tile clicks. Monster candidates stand on tiles the local player's vision
 * lights (IsTileLit). Region != None is canInteractWith.
 */
internal static class NativeCursorPick
{
    internal const NativeSelectionRegion BottomMiddle = NativeSelectionRegion.Bottom | NativeSelectionRegion.Middle;

    /** previousMonster is pcurstemp, the monster last selected: the tile rules keep it while it still matches. */
    internal static NativePickCandidate? Select(IReadOnlyList<NativePickCandidate> candidates, (int X, int Y) tile,
        bool flip, bool town, bool monsters, double x, double y, uint? previousMonster = null, bool resurrect = false)
    {
        if (PixelBased(candidates, tile, town, monsters, x, y) is { } pixel) return pixel;
        if (!town && monsters) {
            if (previousMonster is { } previous && Monster(candidates, tile, flip, previous) is { } kept) return kept;
            if (Monster(candidates, tile, flip) is { } monster) return monster;
        }
        return Player(candidates, tile, flip, resurrect) ?? Object(candidates, tile, flip) ?? Item(candidates, tile, flip);
    }

    /** TrySelectPixelBased: PointsInRectangle({-1,-1},{3,8}) searched backwards, so the last rendered sprite wins. */
    private static NativePickCandidate? PixelBased(IReadOnlyList<NativePickCandidate> candidates, (int X, int Y) tile,
        bool town, bool monsters, double x, double y)
    {
        for (var row = 6; row >= -1; row--)
            for (var column = 1; column >= -1; column--) {
                var adjacentX = tile.X + column + row / 2;
                var adjacentY = tile.Y - column + row / 2 + ((row & 1) != 0 ? 1 : 0);
                foreach (var kind in PixelOrder) {
                    if (kind == NativeHoverKind.Monster && (town || !monsters)) continue;
                    foreach (var candidate in candidates)
                        if (candidate.Kind == kind && candidate.X == adjacentX && candidate.Y == adjacentY
                            && (kind != NativeHoverKind.Object || candidate.Region != NativeSelectionRegion.None)
                            && candidate.Sprite is { } sprite && sprite.Hit(x, y)) return candidate;
                }
            }
        return null;
    }

    private static readonly NativeHoverKind[] PixelOrder =
        [NativeHoverKind.Monster, NativeHoverKind.Player, NativeHoverKind.Object, NativeHoverKind.Item];

    /** TrySelectMonster: every matching offset overwrites the previous one, so the last check wins. */
    private static NativePickCandidate? Monster(IReadOnlyList<NativePickCandidate> candidates, (int X, int Y) tile, bool flip,
        uint? only = null)
    {
        NativePickCandidate? selected = null;
        void Check(NativeSelectionRegion region, int dx, int dy)
        {
            if (Find(candidates, NativeHoverKind.Monster, tile.X + dx, tile.Y + dy) is { } monster && (monster.Region & region) != 0
                && (only is null || monster.Id == only))
                selected = monster;
        }
        if (!flip) Check(NativeSelectionRegion.Top, 2, 1);
        if (flip) Check(NativeSelectionRegion.Top, 1, 2);
        Check(NativeSelectionRegion.Top, 2, 2);
        if (!flip) Check(NativeSelectionRegion.Middle, 1, 0);
        if (flip) Check(NativeSelectionRegion.Middle, 0, 1);
        Check(NativeSelectionRegion.Bottom, 0, 0);
        Check(NativeSelectionRegion.Middle, 1, 1);
        return selected;
    }

    /**
     * TrySelectPlayer for other players: a living one on the flip neighbour, any on the tile itself (a dead one last),
     * with the Resurrect cursor a dead one on the nine tiles around it, then a living one on the south tile.
     */
    private static NativePickCandidate? Player(IReadOnlyList<NativePickCandidate> candidates, (int X, int Y) tile, bool flip,
        bool resurrect)
    {
        var selected = FindPlayer(candidates, tile.X + (flip ? 0 : 1), tile.Y + (flip ? 1 : 0), dead: false);
        selected = FindPlayer(candidates, tile.X, tile.Y, dead: false) ?? selected;
        selected = FindPlayer(candidates, tile.X, tile.Y, dead: true) ?? selected;
        if (resurrect)
            for (var x = -1; x < 2; x++)
                for (var y = -1; y < 2; y++)
                    selected = FindPlayer(candidates, tile.X + x, tile.Y + y, dead: true) ?? selected;
        return FindPlayer(candidates, tile.X + 1, tile.Y + 1, dead: false) ?? selected;
    }

    private static NativePickCandidate? FindPlayer(IReadOnlyList<NativePickCandidate> candidates, int x, int y, bool dead)
    {
        NativePickCandidate? found = null;
        // Dead players share a tile; native's loop keeps the last one.
        foreach (var candidate in candidates)
            if (candidate.Kind == NativeHoverKind.Player && candidate.Dead == dead && candidate.X == x && candidate.Y == y)
                found = candidate;
        return found;
    }

    /** TrySelectObject: the south tile (Middle), the tile itself (Bottom), then the flip-side south neighbour (Middle). */
    private static NativePickCandidate? Object(IReadOnlyList<NativePickCandidate> candidates, (int X, int Y) tile, bool flip)
    {
        var south = Find(candidates, NativeHoverKind.Object, tile.X + 1, tile.Y + 1);
        if (south is { } middle && (middle.Region & NativeSelectionRegion.Middle) != 0) return middle;
        var here = Find(candidates, NativeHoverKind.Object, tile.X, tile.Y);
        if (here is { } bottom && (bottom.Region & NativeSelectionRegion.Bottom) != 0) return bottom;
        var side = flip ? Find(candidates, NativeHoverKind.Object, tile.X, tile.Y + 1)
            : Find(candidates, NativeHoverKind.Object, tile.X + 1, tile.Y);
        return side is { } diagonal && (diagonal.Region & NativeSelectionRegion.Middle) != 0 ? diagonal : null;
    }

    /** TrySelectItem: every matching offset overwrites the previous one. */
    private static NativePickCandidate? Item(IReadOnlyList<NativePickCandidate> candidates, (int X, int Y) tile, bool flip)
    {
        NativePickCandidate? selected = null;
        void Check(NativeSelectionRegion region, int dx, int dy)
        {
            if (Find(candidates, NativeHoverKind.Item, tile.X + dx, tile.Y + dy) is { } item && (item.Region & region) != 0)
                selected = item;
        }
        if (!flip) Check(NativeSelectionRegion.Middle, 1, 0);
        if (flip) Check(NativeSelectionRegion.Middle, 0, 1);
        Check(NativeSelectionRegion.Bottom, 0, 0);
        Check(NativeSelectionRegion.Middle, 1, 1);
        return selected;
    }

    private static NativePickCandidate? Find(IReadOnlyList<NativePickCandidate> candidates, NativeHoverKind kind, int x, int y)
    {
        foreach (var candidate in candidates)
            if (candidate.Kind == kind && candidate.Occupies(x, y)) return candidate;
        return null;
    }

    internal static NativePickFootprint ObjectFootprint(uint nativeObjectId) => nativeObjectId switch {
        48 or 108 => NativePickFootprint.North,
        76 or 81 => NativePickFootprint.LargeFountain,
        _ => NativePickFootprint.Single,
    };

    /** Only interactive play picks by sprite; headless and scripted runs keep the exact tile. */
    internal static bool Enabled(bool headless, bool scripted) => !headless && !scripted;

    /** objdat.tsv selectionRegion by object ID (OBJ_*); objects not listed have none. */
    internal static NativeSelectionRegion ObjectRegion(uint nativeObjectId) => nativeObjectId switch {
        4 or 5 or 6 or 7 or 28 or 50 or 67 or 68 or 69 or 70 or 96 or 97 or 107 => NativeSelectionRegion.Bottom,
        1 or 2 or 20 or 21 or 22 or 25 or 41 or 42 or 43 or 48 or 52 or 57 or 58 or 59 or 60 or 61 or 62 or 63 or 64
            or 66 or 71 or 72 or 73 or 74 or 75 or 76 or 77 or 79 or 80 or 81 or 82 or 86 or 88 or 89 or 90 or 92
            or 94 or 95 or 99 or 100 or 101 or 102 or 103 or 105 or 106 or 108 => BottomMiddle,
        _ => NativeSelectionRegion.None,
    };

    /** monstdat.tsv selectionRegion by monster type (MT_*); unlisted types are Bottom and Middle, the golem none. */
    internal static NativeSelectionRegion MonsterRegion(uint? monsterType) => monsterType switch {
        38 or 39 or 40 or 41 or 81 or 82 or 83 or 84 => NativeSelectionRegion.Middle | NativeSelectionRegion.Top,
        50 or (>= 60 and <= 71) or (>= 76 and <= 79) or (>= 85 and <= 96) or (>= 105 and <= 108) or 110 or 111
            => BottomMiddle | NativeSelectionRegion.Top,
        109 => NativeSelectionRegion.None,
        _ => BottomMiddle,
    };
}
