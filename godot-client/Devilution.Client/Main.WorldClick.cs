using Devilution.Client.PresentationAssets;
using Devilution.Client.Protocol;
using Godot;

namespace Devilution.Client;

/** What a world click points at: cursPosition and the monster under the cursor (cursor.cpp CheckCursorActions). */
public partial class Main
{
    private ((int X, int Y) Tile, uint Id)? nativeClickMonster;
    // The player-only cursor a left click walks with (CURSOR_HEALOTHER, CURSOR_RESURRECT); it selects no monster or item.
    private NativePointerMode? clickCursor;

    private uint? NativeClickMonsterAt(MapPoint tile)
        => clickCursor is not null ? null : nativeClickMonster is { } picked && picked.Tile == (tile.X, tile.Y) ? picked.Id
            : AuthoritativeTargetSelector.SelectMonsterTarget(model.Snapshot, model.Snapshot?.Players.FirstOrDefault()?.EntityId ?? 0,
                tile.X, tile.Y);

    /** The entity a click on this tile attacks. */
    private uint? ClickCombatTarget(Vector2I target) => clickCursor is not null ? null : world?.CombatTargetEntityIdAt(target);

    private MapPoint ResolveNativeWorldClickTile(Vector2 pointer, Vector2I target)
    {
        if (!spellSourceArmed && world?.NativeTownerTileAt(pointer) is { } resident
            && (model.QuestTownerInteractionAt(resident.X, resident.Y) is not null
                || model.TownerGreetingAt(resident.X, resident.Y) is not null))
            return new(resident.X, resident.Y);
        // Native cursPosition: the tile of the monster, player, object or item the cursor selected.
        nativeClickMonster = null;
        if (!spellSourceArmed && world?.TryNativeCursorPick(pointer, clickCursor, out var pick) == true && pick is { } selected) {
            if (selected.Kind == NativeHoverKind.Monster) nativeClickMonster = ((selected.X, selected.Y), selected.Id);
            return new(selected.X, selected.Y);
        }
        // DisplayTriggerInfo's cursPosition: a click on stairs or an entrance walks to the trigger. Scripted runs
        // keep the exact tile they aim at.
        if (!spellSourceArmed && HumanPlay && hud?.ClassicTriggerTile is { } trigger) return trigger;
        return new(target.X, target.Y);
    }
}
