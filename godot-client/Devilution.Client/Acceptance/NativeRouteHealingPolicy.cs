using Devilution.Client.Protocol;
using Devilution.Protocol;
using Devilution.Protocol.V1;

namespace Devilution.Client.Acceptance;

/** Leaves time for real inventory selection and command admission under Caves/Hell missile damage. */
internal static class NativeRouteHealingPolicy
{
    internal static bool ThresholdReached(PlayerSnapshot player, bool progressionCombatFloor, bool closeThreat = false)
    {
        if (player.Life <= 0 || player.LifeMaximum <= 0)
            return false;
        // Full heals at 75% waste three quarters of the potion against resisted Blood Stars.
        // A close attacker retains more headroom for the real inventory/command lead.
        if (NativeHellTravelPolicy.AppliesToCombat(player.LevelId))
            return (long)player.Life * 100 <= (long)player.LifeMaximum * (closeThreat ? 65 : 50);
        // Deep-dungeon poison and overlapping missiles can spend the old one-third margin during
        // a swing, inventory selection and the clock-gated command lead. Earlier floors keep it.
        if (NativeCavesCombatRecovery.SupportsLevel(player.LevelId))
            return (long)player.Life * 4 <= (long)player.LifeMaximum * 3;
        return progressionCombatFloor
            ? (long)player.Life * 100 <= (long)player.LifeMaximum * 90
            : (long)player.Life * 3 <= (long)player.LifeMaximum * 2;
    }

    internal readonly record struct AcidPressure(int Ground, int Incoming)
    {
        internal bool Volley => Incoming > 0 && Ground + Incoming >= 2;
        internal bool RequiresSidestep => Ground != 0 || Incoming >= 2;
    }

    internal static AcidPressure AcidAt(Snapshot snapshot, PlayerSnapshot player, (int X, int Y) tile)
    {
        if (player.LevelId is 0 or > 8) return default;
        var geometry = snapshot.LevelGeometry.FirstOrDefault(level => level.LevelId == player.LevelId);
        var ground = NativeMeleePursuit.AcidAt(snapshot, player.LevelId, tile.X, tile.Y);
        var incoming = snapshot.Projectiles.Count(missile => AimedAcidAt(missile, tile, player.LevelId)
            && AuthoritativeNativeVisionVisibility.IsVisible(missile.LevelId, missile.PositionX, missile.PositionY,
                player.LevelId, geometry, player.PositionX, player.PositionY, player.LightRadius));
        return new(ground, incoming);
    }

    private static bool AimedAcidAt(ProjectileSnapshot missile, (int X, int Y) tile, uint depth)
        => missile.LevelId == depth && (AuthoritativeProjectileBehavior)missile.Behavior == AuthoritativeProjectileBehavior.Acid
            && (missile.TargetX, missile.TargetY) == tile;

    internal static bool UnderAcidVolley(Snapshot snapshot, PlayerSnapshot player)
    {
        var current = (player.PositionX, player.PositionY);
        var (x, y) = AuthoritativePlayerPositionProjection.Resolve(player);
        return AcidAt(snapshot, player, current).Volley || (x, y) != current && AcidAt(snapshot, player, (x, y)).Volley;
    }

    internal static bool ThresholdReachedInSnapshot(Snapshot snapshot, bool progressionCombatFloor)
    {
        var player = snapshot.Players.Single();
        var adjacentThreats = 0;
        var activeSwing = false;
        foreach (var monster in snapshot.Monsters) {
            if (!monster.Alive || monster.IsPlayerMinion || monster.SneakHidden
                || monster.LevelId != player.LevelId && monster.LevelId != 0
                || Math.Max(Math.Abs((long)monster.PositionX - player.PositionX), Math.Abs((long)monster.PositionY - player.PositionY)) > 1)
                continue;
            adjacentThreats++;
            activeSwing |= monster.Animation?.Graphic == MonsterGraphic.Attack;
        }
        // Start inventory input before the aimed missiles become overlapping puddles during command admission.
        var acidPressure = player.LevelId is > 0 and <= 8 && player.Life > 0 && player.LifeMaximum > 0
            && ((long)player.Life * 10 <= (long)player.LifeMaximum * 9 && UnderAcidVolley(snapshot, player)
                || (long)player.Life * 5 <= (long)player.LifeMaximum * 4
                    && NativeMeleePursuit.AcidAt(snapshot, player.LevelId, player.PositionX, player.PositionY) >= 2);
        // A pack already swinging in melee can spend the shallow potion's
        // command lead. Quiet/closing packs retain the ordinary 2/3 threshold.
        var meleePressure = player.LevelId is > 0 and <= 8 && player.Life > 0 && activeSwing && adjacentThreats >= 3
            && (long)player.Life * 4 <= (long)player.LifeMaximum * 3;
        return acidPressure || meleePressure || HellPackPressure(player, adjacentThreats)
            || ThresholdReached(player, progressionCombatFloor, adjacentThreats != 0);
    }

    /**
     * Two or more Hell melee attackers can take most of the Warrior's life inside one potion command
     * lead (Betrayer L14: 61% to dead; Diablo L14: five adjacent attackers, full to 0.4%). A potion applied
     * after death is refused, as natively, so the margin grows with the number of attackers in reach.
     */
    internal static bool HellPackPressure(PlayerSnapshot player, int adjacentThreats)
        => NativeHellTravelPolicy.AppliesToCombat(player.LevelId) && player.Life > 0 && player.LifeMaximum > 0
            && adjacentThreats >= 2
            && (long)player.Life * 100 <= (long)player.LifeMaximum * (adjacentThreats >= 3 ? 85 : 75);

    /**
     * Whether a quick-use consumed the clicked potion, or an identical one. A scroll is consumed at its
     * effect frame (inventory.cpp ConsumeScroll), so a Town Portal cast can compact the inventory between
     * the click and admission; the stale slot's stable-id guard then admits the next identical potion.
     */
    internal static bool ConsumedHealingItem(PlayerSnapshot before, PlayerSnapshot after, uint stableItemId, uint itemSeed)
    {
        var exactBefore = ExactItems(before, stableItemId, itemSeed);
        var exactAfter = ExactItems(after, stableItemId, itemSeed);
        if (exactAfter == exactBefore - 1) return true;
        return exactAfter == exactBefore && HealingItemsOfType(after, stableItemId) == HealingItemsOfType(before, stableItemId) - 1;
    }

    internal static int HealingItemsOfType(PlayerSnapshot player, uint stableItemId)
        => player.Inventory.Count(item => item.State.StableItemId == stableItemId)
            + player.Belt.Count(item => item.State.StableItemId == stableItemId);

    private static int ExactItems(PlayerSnapshot player, uint stableItemId, uint itemSeed)
        => player.Inventory.Count(item => item.State.StableItemId == stableItemId && item.ItemSeed == itemSeed)
            + player.Belt.Count(item => item.State.StableItemId == stableItemId && item.ItemSeed == itemSeed);
}
