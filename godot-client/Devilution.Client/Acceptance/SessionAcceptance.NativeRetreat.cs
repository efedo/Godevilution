using Devilution.Client.Protocol;
using Devilution.Protocol.V1;
using Godot;

namespace Devilution.Client.Acceptance;

public partial class SessionAcceptance
{
    /** Escapes and retained Hell revisits use short real walks that can replan around newly visible packs. */
    private async Task<bool> TravelNativeRetreatRouteAsync(Main main, uint destination, bool allowStairApproach = false)
    {
        using var escape = nativeCavesCombatRecovery.BeginEscape(true);
        var initial = main.ObservedSnapshot!;
        var initialPlayer = initial.Players.Single();
        var origin = initialPlayer.LevelId;
        var budget = NativeCavesCombatRecovery.SupportsLevel(origin)
            ? new NativeCavesCombatBudget(initial, NativeHealingSupply(initialPlayer), () => nativeCavesCombatRecovery.Progressed(origin))
            : null;
        var supplies = budget is null ? null : new NativeRetreatSupplies(budget, nativeCavesCombatRecovery);
        if (!NativeHellTravelPolicy.Applies(origin)) await OpenNativeWarriorCatacombsDoorsAsync(main, destination);
        GD.Print($"Native retreat L{origin}->L{destination}: taking short walk steps away from known packs.");
        var route = new NativeRetreatRoute();
        var progress = new NativeRetreatRoute.Progress(initialPlayer, route.Choose(initial, destination));
        ulong? combatTick = null; bool combatNeeded = false;
        bool NeedsCombat(Snapshot snapshot)
        {
            var player = snapshot.Players.Single();
            if (player.LevelId != origin) return false;
            if (combatTick == snapshot.Tick) return combatNeeded;
            combatTick = snapshot.Tick;
            var plan = route.Choose(snapshot, destination);
            var advanced = progress.Advanced(player, plan);
            var exhausted = budget?.Exhausted(snapshot, NativeHealingSupply(player), transitProgress: advanced) == true;
            return combatNeeded = route.NeedsDefense(snapshot, plan, exhausted);
        }
        bool ResupplyDue(Snapshot snapshot)
        {
            if (snapshot.Players.Single().LevelId != origin || supplies is null) return false;
            NeedsCombat(snapshot); // Credit settled movement before testing potion expenditure.
            return supplies.Due(snapshot);
        }
        uint? defending = null;
        async Task<bool> Resupply()
        {
            if (!ResupplyDue(main.ObservedSnapshot!)) return false;
            GD.Print($"Native L{origin} walking escape: taking a Town Portal restock detour before the healing reserve or no-progress budget is spent; "
                + DescribeNativeWarriorSurroundings(main));
            var restored = await supplies!.CheckAsync(() => main.ObservedSnapshot!, () => RestockViaNativeTownPortalAsync(main));
            combatTick = null;
            if (restored) defending = null;
            return restored;
        }
        bool Interrupt(Snapshot snapshot) => ResupplyDue(snapshot) || NeedsCombat(snapshot);
        async Task<bool> ClearBlocker()
        {
            if (NativePackWithdrawal.NeedsServerStop(main.ObservedSnapshot!.Players.Single()))
                await CancelNativeCavesRouteAsync(main, guard: null, stopShallowWalk: true);
            var fought = await NativeCavesExitDefense.ClearAsync(() => main.ObservedSnapshot!, true, true, async () => {
                await Resupply();
                await CheckNativeJourneySafetyAsync(main, adjacentOnly: true);
            }, async (target, attacks) => {
                if (defending != target)
                    GD.Print($"Native L{origin} exit blocked: focusing adjacent monster {target} until it dies or leaves the gap.");
                defending = target;
                // The walking guard may already be spent; the focused 24/128-attempt combat guard owns this breakout.
                var (_, used) = await AttackNativeWarriorTargetAsync(main, origin, target, attacks, adjacentOnly: true);
                return used;
            }, canWalk: budget is null ? snapshot => snapshot.Players.Single().LevelId != origin
                || route.Choose(snapshot, destination) is { } plan && !route.NeedsDefense(snapshot, plan) : null);
            combatTick = null;
            await Resupply();
            RequireBudget(); // Resupply is bounded too; an unavailable portal still keeps the original guard.
            return fought;
        }
        void RequireBudget()
        {
            var snapshot = main.ObservedSnapshot!;
            if (snapshot.Players.Single().LevelId == origin
                && budget?.Exhausted(snapshot, NativeHealingSupply(snapshot.Players.Single())) == true)
                throw new InvalidOperationException($"Native L{origin}: cannot disengage; {budget.Spent} potions spent without coming closer to the exit or damaging an enemy; "
                    + DescribeNativeWarriorSurroundings(main));
        }
        void CheckBudget()
        {
            if (!ResupplyDue(main.ObservedSnapshot!) && !NeedsCombat(main.ObservedSnapshot!)) RequireBudget();
        }
        var arrived = await route.WalkAsync(() => main.ObservedSnapshot!, async () => {
            await WaitForNativeDeepCombatAsync(main, "Native retreat action boundary", afterHealing: CheckBudget, interrupt: Interrupt);
            await Resupply();
            if (NeedsCombat(main.ObservedSnapshot!)) await ClearBlocker();
            CheckBudget();
        }, async step => {
            var before = main.ObservedSnapshot!;
            var sequence = main.ObservedLastQueuedSequence;
            await ClickNativePlayfieldAsync(main, step.X, step.Y, walk: true);
            await Until(() => main.ObservedLastQueuedSequence > sequence,
                "Native retreat click did not queue movement.", 5);
            Require(main.ObservedQueuedCommandMatchesIntent(sequence + 1)
                && main.ObservedLastQueuedIntent == Command.IntentOneofCase.MoveRequested,
                "Native retreat click queued a non-movement command.");
            var receipt = await WaitForNativeDeepCombatAsync(main, "Native retreat walk step", sequence + 1,
                reached: snapshot => Settled(main) || NativeRetreatRoute.NeedsReplan(snapshot, step, before), afterHealing: CheckBudget, interrupt: Interrupt);
            Require(receipt is not null, "Native retreat walk has no admitted receipt.");
            await Resupply();
            if (!AuthoritativeCommandAckValidator.IsAcceptedOrSuccessfulDuplicate(receipt!)) {
                Require(receipt!.Status == CommandStatus.Rejected
                    && receipt.RejectReason is CommandRejectReason.NotAllowed or CommandRejectReason.InvalidTarget or CommandRejectReason.TooLate,
                    $"Native retreat walk: {receipt.Status}/{receipt.RejectReason}.");
                // A blocked step fights one focused adjacent blocker, never another eight-swing route cycle.
                await ClearBlocker();
            } else if (NeedsCombat(main.ObservedSnapshot!)) {
                await ClearBlocker();
            } else if (NativeRetreatRoute.NeedsReplan(main.ObservedSnapshot!, step, before)) {
                await CancelNativeCavesRouteAsync(main, guard: null, stopShallowWalk: true);
                CheckBudget();
            }
        }, ClearBlocker, destination, allowStairApproach);
        return arrived.HasValue;
    }

    /** Prefer an accessible family warp; otherwise take the least exposed up stairs and remember the exact way back. */
    private async Task<IReadOnlyList<uint>> RetreatNativeWarriorToTownAsync(Main main, string directory)
    {
        using var escape = nativeCavesCombatRecovery.BeginEscape(true);
        var route = new NativeRetreatRoute();
        var levels = new List<uint>();
        for (var transitions = 0; transitions < 16; transitions++) {
            await WaitForNativeDeepCombatAsync(main, "Native Town retreat route choice");
            var snapshot = main.ObservedSnapshot!; var player = snapshot.Players.Single();
            if (player.LevelId == 0) { levels.Reverse(); return levels; }
            levels.Add(player.LevelId);
            var choice = route.Choose(snapshot, minimumLevel: NativeWarriorFirstFloor);
            // A fully boxed hero must finish the weakest blocker before choosing a reachable exit.
            if (choice is null && await NativeCavesExitDefense.ClearAsync(() => main.ObservedSnapshot!, true, true, () => CheckNativeJourneySafetyAsync(main, adjacentOnly: true), async (target, attacks) => {
                var (_, used) = await AttackNativeWarriorTargetAsync(main, player.LevelId, target, attacks, adjacentOnly: true);
                return used;
            })) choice = route.Choose(main.ObservedSnapshot!, minimumLevel: NativeWarriorFirstFloor);
            Require(choice is not null, $"Native Town retreat has no reachable warp or up stairs on L{player.LevelId}.");
            GD.Print($"Native Town retreat L{player.LevelId}->L{choice!.Exit.TargetLevelId}: "
                + $"{choice.Path.Count} walk steps, known-pack cost {choice.ThreatCost}.");
            await TravelNativeWarriorAsync(main, directory, choice.Exit.TargetLevelId, flee: true);
        }
        if (main.ObservedSnapshot!.Players.Single().LevelId == 0) { levels.Reverse(); return levels; }
        throw new InvalidOperationException("Native Town retreat exceeded 16 level transitions without reaching Town.");
    }
}
