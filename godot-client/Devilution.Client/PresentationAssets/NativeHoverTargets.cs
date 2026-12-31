namespace Devilution.Client.PresentationAssets;

internal enum NativeHoverKind { None, Towner, Monster, Player, Object, Item }

/** One entity under the cursor; Id is the entity ID, or the resident slot for a towner. */
internal readonly record struct NativeHoverTarget(NativeHoverKind Kind, uint Id)
{
    internal static readonly NativeHoverTarget None = new(NativeHoverKind.None, 0);
}

/** The world-hover order of cursor.cpp CheckCursorActions and the outline colours of world_renderer.cpp. */
internal static class NativeHoverTargets
{
    // PAL16_* ramp starts from engine/gfx/palette.h.
    private const int Beige = 160, Blue = 176, Yellow = 192, Orange = 208, Red = 224;
    internal const int PlayerOutline1 = Orange + 7, PlayerOutline2 = Yellow + 7, PlayerOutline3 = Red + 7, PlayerOutline4 = Blue + 7;
    internal const int ObjectOutline = Yellow + 2, TownerOutline = Beige + 6, MonsterOutline = Red + 9;

    /**
     * CheckCursorActions: the identify cursor selects nothing; in town a towner wins, elsewhere a monster. The
     * player-only cursors (Heal Other, Resurrect) prefer a player to a towner and never take a monster. Then players,
     * objects and floor items. Candidates are the resolved entities at the cursor, null when there is none.
     */
    internal static NativeHoverTarget Select(bool town, bool identifyCursor, bool playerOnlySpell,
        uint? towner, uint? monster, uint? player, uint? worldObject, uint? item)
    {
        if (identifyCursor) return NativeHoverTarget.None;
        if (town) {
            if (towner is { } residentSlot && !(playerOnlySpell && player is not null)) return new(NativeHoverKind.Towner, residentSlot);
        } else if (!playerOnlySpell && monster is { } monsterId) {
            return new(NativeHoverKind.Monster, monsterId);
        }
        if (player is { } playerId) return new(NativeHoverKind.Player, playerId);
        if (worldObject is { } objectId) return new(NativeHoverKind.Object, objectId);
        if (item is { } itemId) return new(NativeHoverKind.Item, itemId);
        return NativeHoverTarget.None;
    }

    /** GetPlayerOutlineColor by player slot; out-of-range slots use the first colour. Items keep their own colours. */
    internal static int? OutlineColor(NativeHoverKind kind, int playerSlot = 0) => kind switch {
        NativeHoverKind.Monster => MonsterOutline,
        NativeHoverKind.Towner => TownerOutline,
        NativeHoverKind.Object => ObjectOutline,
        NativeHoverKind.Player => playerSlot switch {
            1 => PlayerOutline2, 2 => PlayerOutline3, 3 => PlayerOutline4, _ => PlayerOutline1,
        },
        _ => null,
    };

    /**
     * TrySelectPlayer without the flip test: another living player on the tile, or one tile south-east of it,
     * wins in native order (the later check overrides). Dead players are selectable only on the tile itself.
     */
    internal static uint? SelectPlayer(IEnumerable<(uint EntityId, int X, int Y, bool Alive)> others, int tileX, int tileY)
    {
        uint? selected = null;
        foreach (var other in others)
            if (other.X == tileX && other.Y == tileY) selected = other.EntityId;
        foreach (var other in others)
            if (other.Alive && other.X == tileX + 1 && other.Y == tileY + 1) selected = other.EntityId;
        return selected;
    }
}
