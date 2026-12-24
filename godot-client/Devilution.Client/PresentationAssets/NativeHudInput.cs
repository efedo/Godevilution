using Devilution.Client.Protocol;
using Devilution.Protocol.V1;

namespace Devilution.Client.PresentationAssets;

internal readonly record struct NativeHudService(uint StoreId, bool StashOpen)
{
    internal int? Page => StoreId != 0 ? 2 : StashOpen ? 3 : null;
    internal Command.IntentOneofCase CloseIntent => Page switch {
        2 => Command.IntentOneofCase.CloseStoreRequested,
        3 => Command.IntentOneofCase.CloseStashRequested,
        _ => Command.IntentOneofCase.None,
    };

    internal bool DismissesPage(NativeHudService next, int page)
        => Page == page && next.Page is null;
}

internal readonly record struct NativeLootLabelHit(MapPoint Tile, uint EntityId);

internal static class NativeHudInput
{
    internal static bool ZoomsMap(bool open, bool keypad, bool editingText, bool modified)
        => open && keypad && !editingText && !modified;

    /** A label names its item explicitly. Native cursor.cpp's tile fallback checks monsters before floor items. */
    internal static (MapPoint Tile, uint? Pickup, uint? Attack) WorldClick(NativeLootLabelHit? label,
        Func<MapPoint> resolveWorldTile, Func<MapPoint, uint?> itemAt, Func<MapPoint, uint?>? nativeMonsterAt = null)
    {
        if (label is { } hit) return (hit.Tile, hit.EntityId, null);
        var tile = resolveWorldTile();
        return nativeMonsterAt?.Invoke(tile) is { } monster ? (tile, null, monster) : (tile, itemAt(tile), null);
    }

    internal static bool BeltPressUsesItem(bool nativeHud) => !nativeHud;

    /**
     * UseInvItem returns at once while the cursor carries an item, so a belt key never uses an item, least of all the
     * belt item lifted onto the Classic cursor, which the host still keeps in its slot until it is placed.
     */
    internal static bool BeltKeyBlockedByCursor(NativeLocatedItem? classicHeld, PlayerSnapshot? player)
        => classicHeld is not null || player?.HeldItem is not null;

    internal static PlayerItemReference? BeltTransferSource(PlayerSnapshot player, PlayerItemReference? selected, uint destination)
        => selected is not null && player.HeldItem is null && destination < 8
            && !(selected.Location == PlayerItemLocation.Belt && selected.Slot == destination)
            && AuthoritativeItemActionRules.IsServiceTarget(player, selected, player.StashOpen)
            ? selected : null;
}

/** Identifying consumes the explicitly read scroll when the server processes the chosen target. */
internal sealed record NativeIdentifyScroll(PlayerItemReference Reference, uint Seed, uint CreateInfo)
{
    internal static NativeIdentifyScroll? Arm(PlayerItemReference reference, uint seed, ItemStateSnapshot item)
        => item.ItemActionKind == ItemActionKind.Identify
            && reference.Location is PlayerItemLocation.Inventory or PlayerItemLocation.Belt
            ? new(reference.Clone(), seed, item.CreateInfo) : null;

    internal bool IsCurrent(PlayerSnapshot? player)
    {
        if (player is not { Life: > 0, HeldItem: null, ActiveStoreId: 0 })
            return false;
        var inventory = Reference.Location == PlayerItemLocation.Inventory && Reference.Slot < player.Inventory.Count
            ? player.Inventory[(int)Reference.Slot] : null;
        var belt = Reference.Location == PlayerItemLocation.Belt
            ? player.Belt.FirstOrDefault(item => item.Slot == Reference.Slot) : null;
        var state = inventory?.State ?? belt?.State;
        return state?.ItemActionKind == ItemActionKind.Identify && state.StableItemId == Reference.StableItemId
            && state.CreateInfo == CreateInfo && (inventory?.ItemSeed ?? belt?.ItemSeed) == Seed;
    }

    internal static IdentifyItemRequested Request(PlayerItemReference target, ItemServiceSourceKind source, PlayerItemReference? scroll)
        => new() {
            InventoryIndex = target.Location == PlayerItemLocation.Inventory ? target.Slot : 0,
            Item = target,
            Source = source,
            SourceItem = scroll,
        };
}
