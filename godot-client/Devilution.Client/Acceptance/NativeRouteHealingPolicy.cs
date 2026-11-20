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
        if (NativeHellTravelPolicy.Applies(player.LevelId))
            return (long)player.Life * 100 <= (long)player.LifeMaximum * (closeThreat ? 65 : 50);
        // Deep-dungeon poison and overlapping missiles can spend the old one-third margin during
        // a swing, inventory selection and the clock-gated command lead. Earlier floors keep it.
        if (NativeCavesCombatRecovery.SupportsLevel(player.LevelId))
            return (long)player.Life * 4 <= (long)player.LifeMaximum * 3;
        return progressionCombatFloor
            ? (long)player.Life * 100 <= (long)player.LifeMaximum * 90
            : (long)player.Life * 3 <= (long)player.LifeMaximum * 2;
    }

    internal static bool ThresholdReachedInSnapshot(Snapshot snapshot, bool progressionCombatFloor)
    {
        var player = snapshot.Players.Single();
        var closeThreat = snapshot.Monsters.Any(monster => monster.Alive && !monster.IsPlayerMinion
            && !monster.SneakHidden && (monster.LevelId == player.LevelId || monster.LevelId == 0)
            && Math.Max(Math.Abs((long)monster.PositionX - player.PositionX), Math.Abs((long)monster.PositionY - player.PositionY)) <= 1);
        // Several independent puddles can drain a quarter of maximum life during command admission.
        var acidPressure = player.LevelId is > 0 and <= 8 && player.Life > 0
            && (long)player.Life * 5 <= (long)player.LifeMaximum * 4
            && NativeMeleePursuit.AcidAt(snapshot, player.LevelId, player.PositionX, player.PositionY) >= 2;
        return acidPressure || ThresholdReached(player, progressionCombatFloor, closeThreat);
    }
}
