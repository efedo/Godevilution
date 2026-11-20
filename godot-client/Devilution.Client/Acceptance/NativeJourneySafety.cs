using Devilution.Protocol.V1;

namespace Devilution.Client.Acceptance;

/** One potion/reserve decision for swings, pursuit, exploration, travel and their in-action waits. */
internal sealed class NativeJourneySafety
{
    internal enum Decision { Continue, Heal, Restock }
    internal enum TravelPause { None, Emergency, Pack, Heal, Restock }

    /** An adjacent threat can require a server walk cancellation even below the pack threshold. */
    internal static TravelPause ObserveTravel(Snapshot snapshot, NativeCavesTravelGuard? guard, Func<Decision> observeSafety)
    {
        var player = snapshot.Players.Single();
        if (NativeCavesExitDefense.InterruptShallowTravel(snapshot, player, NativeHealingBeltRefill.Supply(player)))
            return TravelPause.Emergency;
        if (guard?.Observe(snapshot, player) == true) return TravelPause.Pack;
        return observeSafety() switch {
            Decision.Heal => TravelPause.Heal,
            Decision.Restock => TravelPause.Restock,
            _ => TravelPause.None,
        };
    }

    private bool attackChecked;
    private int shallowObjectives;

    internal IDisposable? ProtectShallowReserve(bool protect = true)
    {
        if (!protect) return null;
        shallowObjectives++;
        return new ShallowObjective(this);
    }

    private sealed class ShallowObjective(NativeJourneySafety owner) : IDisposable
    {
        public void Dispose() => owner.shallowObjectives--;
    }

    internal static int WarriorReserve(uint level) => level switch {
        0 => 0, >= 13 => NativeHellTravelPolicy.EscapeReserve, >= 9 => 2, _ => 6,
    };

    internal Decision Observe(Snapshot snapshot, bool progressionFloor, bool escaping, int reserve = 0, uint? destination = null,
        bool adjacentOnly = false, bool warriorJourney = false)
    {
        var player = snapshot.Players.Single();
        if (player.Life <= 0)
            throw new InvalidOperationException($"Journey safety: the character died on L{player.LevelId} at tick {snapshot.Tick}.");
        attackChecked = true;
        var supply = NativeHealingBeltRefill.Supply(player);
        var deepFloor = NativeCavesCombatRecovery.SupportsLevel(player.LevelId);
        var protectShallowReserve = warriorJourney && shallowObjectives != 0 && player.LevelId != 0 && !deepFloor;
        // Protect objective approaches as well as their swings. General healing and escape can spend the shallow reserve.
        if (warriorJourney && (deepFloor || protectShallowReserve))
            reserve = Math.Max(reserve, WarriorReserve(player.LevelId));
        // A low-supply Caves arrival must resupply before entering Hell, while the Caves escape is still available.
        var hell = NativeHellTravelPolicy.Applies(player.LevelId) || destination.HasValue && NativeHellTravelPolicy.Applies(destination.Value);
        var protectedSupply = Math.Max(reserve, hell ? NativeHellTravelPolicy.EscapeReserve : 0);
        var mustDefend = adjacentOnly && (escaping || !deepFloor && !protectShallowReserve);
        if (!escaping && !mustDefend && protectedSupply > 0 && supply <= protectedSupply)
            return hell || protectShallowReserve || (long)player.Life * 5 < (long)player.LifeMaximum * 3
                ? Decision.Restock : Decision.Continue;
        if (supply > 0 && NativeRouteHealingPolicy.ThresholdReachedInSnapshot(snapshot, progressionFloor)) return Decision.Heal;
        if (escaping || !deepFloor && protectedSupply == 0) return Decision.Continue;
        // An explicit combat reserve can request recovery; a general shallow potion check cannot abort its Town route.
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
