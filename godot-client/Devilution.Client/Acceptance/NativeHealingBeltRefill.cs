using Devilution.Client.Protocol;
using Devilution.Protocol.V1;

namespace Devilution.Client.Acceptance;

/** Refill only on cleared ground, never instead of an emergency heal or during a server-owned action. */
internal static class NativeHealingBeltRefill
{
    internal static bool IsHealing(ItemStateSnapshot state) => !state.Deleted && (state.ItemActionKind is ItemActionKind.RestorePartialLife
        or ItemActionKind.RestoreFullLife or ItemActionKind.RestorePartialLifeAndMana or ItemActionKind.RestoreFullLifeAndMana);

    internal static int Supply(PlayerSnapshot player)
        => player.Inventory.Count(item => IsHealing(item.State)) + player.Belt.Count(item => IsHealing(item.State));

    internal static bool PreservedOnTransfer(PlayerSnapshot before, PlayerSnapshot after, HudBeltPlacement.Move move)
    {
        var potion = before.Inventory[(int)move.Source.Slot];
        return after.Belt.Any(item => item.Slot == move.Destination.Slot && item.ItemSeed == potion.ItemSeed
                && Equals(item.State, potion.State))
            && after.Inventory.Count == before.Inventory.Count - 1 && after.Gold == before.Gold
            && Supply(after) == Supply(before);
    }

    internal static HudBeltPlacement.Move? Next(Snapshot snapshot, bool commandsAdmitted, bool healingDue, bool continuing = false)
    {
        var player = snapshot.Players.Single();
        if (!commandsAdmitted || healingDue || player is not { Life: > 0 } || player.StashOpen || snapshot.ActiveStore is not null
            || !AuthoritativePlayerSettlement.IsSettled(player, 0)
            || (!continuing && player.Belt.Count(item => IsHealing(item.State)) > 2)) return null;
        bool Here(uint level) => AuthoritativeLevelVisibility.IsVisible(level, player.LevelId);
        var range = Math.Max(12, (int)player.LightRadius);
        bool Near(int x, int y) => Math.Max(Math.Abs((long)x - player.PositionX), Math.Abs((long)y - player.PositionY)) <= range;
        if (snapshot.Monsters.Any(monster => monster.Alive && !monster.IsPlayerMinion && !monster.SneakHidden && Here(monster.LevelId)
                && (Near(monster.PositionX, monster.PositionY) || monster.Moving && Near(monster.FuturePositionX, monster.FuturePositionY)))
            || snapshot.Projectiles.Any(missile => Here(missile.LevelId) && missile.SourceEntityId != player.EntityId)) return null;
        for (var index = 0; index < player.Inventory.Count; index++) {
            var state = player.Inventory[index].State;
            if (IsHealing(state) && HudBeltPlacement.Resolve(player,
                    new() { Location = PlayerItemLocation.Inventory, Slot = (uint)index, StableItemId = state.StableItemId }) is { } move) return move;
        }
        return null;
    }
}
