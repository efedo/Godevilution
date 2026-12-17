using Devilution.Client.Protocol;
using Devilution.Protocol.V1;

namespace Devilution.Client.Acceptance;

internal sealed class NativeWarriorRetreatException(string message) : InvalidOperationException(message);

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
        var safety = observeSafety();
        if (safety == Decision.Restock) return TravelPause.Restock;
        if (guard?.Observe(snapshot, player) == true) return TravelPause.Pack;
        return safety == Decision.Heal ? TravelPause.Heal : TravelPause.None;
    }

    /** Retry pre-command approaches and ongoing fights. A completed operation must never be replayed by recovery. */
    internal static async Task FinishObjectiveAsync(Func<Task> objective, Func<bool> canRetreat,
        Func<NativeWarriorRetreatException, Task> restock, int maximumRetreats)
    {
        for (var retreats = 0; ; retreats++) {
            try {
                await objective();
                return;
            } catch (NativeWarriorRetreatException request) when (retreats < maximumRetreats && canRetreat()) {
                await restock(request);
            }
        }
    }

    internal enum QuestFightRecovery { None, ShallowRegroup, DeepRestock, TownPortal }

    /**
     * The restock a quest fight takes when safety asks for a retreat. Lazarus's lair has no exit before his
     * death, so only a Town Portal leaves it; a deep floor restocks only when its caller opts in.
     */
    internal static QuestFightRecovery ForQuestFight(uint level, bool shallowQuest, bool escaping, bool deepRestock)
        => escaping || level == 0 ? QuestFightRecovery.None
            : shallowQuest && level <= 8 ? QuestFightRecovery.ShallowRegroup
            : NativeCavesCombatRecovery.SupportsLevel(level) ? deepRestock ? QuestFightRecovery.DeepRestock : QuestFightRecovery.None
            : NativeHellTravelPolicy.AppliesToCombat(level) ? QuestFightRecovery.TownPortal : QuestFightRecovery.None;

    /**
     * A lair walk replayed after a Town Portal restock is done once the hero stands on its goal, or, for the middle
     * circle, once UpdateCircle has phased the hero (Variable1 4): a phased circle must not be walked again.
     */
    internal static bool LairWalkDone((int X, int Y) hero, (int X, int Y) goal, bool circle, int questVariable1)
        => hero == goal || circle && questVariable1 >= 4;

    /** These quest stages start in Town and walk through L1-L8, like the Cathedral and Catacombs section journeys. */
    internal static bool IsShallowQuestStage(string? stage) => stage?.ToLowerInvariant() is "cathedral" or "catacombs" or "setlevels";

    /** A shallow quest keeps the section Warrior's reserve on L1-L8. A set level has no Town Portal return, so it keeps none. */
    internal static bool IsWarriorJourney(bool sectionJourney, bool shallowQuest, uint level)
        => sectionJourney || shallowQuest && level is > 0 and <= 8;

    /** A refused talk changes nothing. The Town approach reports it as a timeout, so its receipt must be read too. */
    internal static bool TownTalkRefused(InvalidOperationException failure, CommandResult? receipt)
        => failure.Message.Contains("NotAllowed", StringComparison.Ordinal)
            || receipt is { Status: CommandStatus.Rejected, RejectReason: CommandRejectReason.NotAllowed };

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
        var hell = NativeHellTravelPolicy.AppliesToCombat(player.LevelId) || destination.HasValue && NativeHellTravelPolicy.Applies(destination.Value);
        var protectedSupply = Math.Max(reserve, hell ? NativeHellTravelPolicy.EscapeReserve : 0);
        var mustDefend = adjacentOnly && (escaping || !deepFloor && !protectShallowReserve);
        if (!escaping && protectShallowReserve
            && (destination > player.LevelId && NeedsEarlyShallowRestock(snapshot, player, supply, protectedSupply)
                || supply <= protectedSupply + NativeCavesCombatBudget.PotionsWithoutProgress
                    && (long)player.Life * 10 <= (long)player.LifeMaximum * 9
                    && NativeRouteHealingPolicy.UnderAcidVolley(snapshot, player)))
            return Decision.Restock;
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

    /** A corner still permits a Town escape. Keep extra heals for the attackers already in reach of that corner. */
    private static bool NeedsEarlyShallowRestock(Snapshot snapshot, PlayerSnapshot player, int supply, int reserve)
    {
        if ((long)player.Life * 4 > (long)player.LifeMaximum * 3 || supply <= reserve
            || snapshot.LevelGeometry.FirstOrDefault(level => level.LevelId == player.LevelId) is not { } geometry)
            return false;
        var threats = 0;
        var adjacent = 0;
        foreach (var monster in snapshot.Monsters) {
            if (!monster.Alive || monster.IsPlayerMinion || monster.SneakHidden || monster.LevelId != player.LevelId)
                continue;
            var distance = Math.Max(Math.Abs(monster.PositionX - player.PositionX), Math.Abs(monster.PositionY - player.PositionY));
            if (distance > 2 || !AuthoritativeMonsterPresentationVisibility.IsVisible(monster, player.LevelId, geometry,
                    player.PositionX, player.PositionY, player.LightRadius)) continue;
            threats++;
            if (distance <= 1) adjacent++;
        }
        return threats >= 3 && adjacent <= 1 && supply <= reserve + threats + 1;
    }

    /** Shared world input fences every Warrior loop: a second swing cannot bypass a safety consultation. */
    internal void RequireAttackCheck()
    {
        if (!attackChecked) throw new InvalidOperationException("Native combat attempted another swing without consulting journey safety.");
        attackChecked = false;
    }
}
