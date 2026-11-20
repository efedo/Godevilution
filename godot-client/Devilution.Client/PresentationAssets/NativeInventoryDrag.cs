using Devilution.Protocol.V1;

namespace Devilution.Client.PresentationAssets;

/** A drag refers to the exact admitted stack, even if another item takes its slot. */
internal readonly record struct NativeInventoryDrag(uint PlayerId, uint Level, PlayerItemLocation Location,
    uint Slot, uint Seed, uint StableItemId, uint CreateInfo, int ItemIndex)
{
    internal static NativeInventoryDrag? Begin(PlayerSnapshot player, PlayerItemLocation location, uint slot)
    {
        if (player is not { Life: > 0, HeldItem: null }) return null;
        if (location == PlayerItemLocation.Inventory && slot < player.Inventory.Count) {
            var item = player.Inventory[(int)slot];
            return For(item.State, item.ItemSeed);
        }
        if (location == PlayerItemLocation.Equipment) {
            foreach (var item in player.Equipment)
                if (item.Slot == slot) return For(item.State, item.ItemSeed);
        }
        return null;

        NativeInventoryDrag? For(ItemStateSnapshot? item, uint seed) => item is { Deleted: false }
            ? new(player.EntityId, player.LevelId, location, slot, seed, item.StableItemId, item.CreateInfo, item.ItemIndex)
            : null;
    }

    internal bool CanDrop(PlayerSnapshot player, PlayerItemLocation location, uint slot, int inventoryAnchor)
        => this == Begin(player, Location, Slot) && (location switch {
            PlayerItemLocation.Inventory => slot < 40
                && (Location != PlayerItemLocation.Inventory || slot != inventoryAnchor),
            PlayerItemLocation.Equipment => slot < NativeHudGeometry.Equipment.Length
                && (Location != PlayerItemLocation.Equipment || Slot != slot),
            _ => false,
        });

    internal PlayerItemReference Source()
        => new() { Location = Location, Slot = Slot, StableItemId = StableItemId };
}
