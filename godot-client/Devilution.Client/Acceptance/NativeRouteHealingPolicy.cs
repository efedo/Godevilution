using Devilution.Protocol;
using Devilution.Protocol.V1;

namespace Devilution.Client.Acceptance;

/** Leaves time for real inventory selection and command admission under Caves/Hell missile damage. */
internal static class NativeRouteHealingPolicy
{
    internal static bool ThresholdReached(PlayerSnapshot player, bool progressionCombatFloor)
    {
        if (player.Life <= 0 || player.LifeMaximum <= 0)
            return false;
        // Deep-dungeon poison and overlapping missiles can spend the old one-third margin during
        // a swing, inventory selection and the clock-gated command lead. Earlier floors keep it.
        if (NativeCavesCombatRecovery.SupportsLevel(player.LevelId))
            return (long)player.Life * 4 <= (long)player.LifeMaximum * 3;
        return progressionCombatFloor
            ? (long)player.Life * 100 <= (long)player.LifeMaximum * 90
            : (long)player.Life * 3 <= (long)player.LifeMaximum * 2;
    }
}
