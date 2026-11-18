using Devilution.Protocol.V1;

namespace Devilution.Client.Acceptance;

/** One potion/reserve decision for swings, pursuit, exploration, travel and their in-action waits. */
internal sealed class NativeJourneySafety
{
    internal enum Decision { Continue, Heal, Restock }
    private bool attackChecked;

    internal static int WarriorReserve(uint level) => level switch {
        0 => 0, >= 13 => NativeHellTravelPolicy.EscapeReserve, >= 9 => 2, >= 5 => 6, _ => 2,
    };

    internal Decision Observe(Snapshot snapshot, bool progressionFloor, bool escaping, int reserve = 0, uint? destination = null, bool adjacentOnly = false)
    {
        var player = snapshot.Players.Single();
        if (player.Life <= 0)
            throw new InvalidOperationException($"Journey safety: the character died on L{player.LevelId} at tick {snapshot.Tick}.");
        attackChecked = true;
        var supply = player.Inventory.Count(item => NativeHealingBeltRefill.IsHealing(item.State))
            + player.Belt.Count(item => NativeHealingBeltRefill.IsHealing(item.State));
        // A low-supply Caves arrival must resupply before entering Hell, while the Caves escape is still available.
        var hell = NativeHellTravelPolicy.Applies(player.LevelId) || destination.HasValue && NativeHellTravelPolicy.Applies(destination.Value);
        var protectedSupply = Math.Max(reserve, hell ? NativeHellTravelPolicy.EscapeReserve : 0);
        var mustDefend = adjacentOnly && (escaping || !NativeCavesCombatRecovery.SupportsLevel(player.LevelId));
        if (!escaping && !mustDefend && protectedSupply > 0 && supply <= protectedSupply) {
            // Preserve shallow healthy fighting; its reserved potions belong to the walk out once hurt.
            return hell || (long)player.Life * 5 < (long)player.LifeMaximum * 3 ? Decision.Restock : Decision.Continue;
        }
        if (supply > 0 && NativeRouteHealingPolicy.ThresholdReachedInSnapshot(snapshot, progressionFloor)) return Decision.Heal;
        if (escaping) return Decision.Continue; // An active escape must finish, not recursively request another Town trip.
        var adjacent = snapshot.Monsters.Count(monster => monster.Alive && !monster.IsPlayerMinion && !monster.SneakHidden
            && Devilution.Client.Protocol.AuthoritativeLevelVisibility.IsVisible(monster.LevelId, player.LevelId)
            && Math.Max(Math.Abs((long)monster.PositionX - player.PositionX), Math.Abs((long)monster.PositionY - player.PositionY)) <= 1);
        return NativeCavesExitDefense.MustRetreat(player, adjacent, supply, protectedSupply, adjacentOnly, escaping)
            ? Decision.Restock : Decision.Continue;
    }

    /** Shared world input fences every Warrior loop: a second swing cannot bypass a safety consultation. */
    internal void RequireAttackCheck()
    {
        if (!attackChecked) throw new InvalidOperationException("Native combat attempted another swing without consulting journey safety.");
        attackChecked = false;
    }
}
