using Devilution.Client.Protocol;
using Devilution.Protocol.V1;
using Godot;

namespace Devilution.Client.Acceptance;

public partial class SessionAcceptance
{
    /** Use short real walks when a long native path would cross unseen blockers or known packs. */
    private async Task<bool> TravelNativeRetreatRouteAsync(Main main, uint destination, bool allowStairApproach = false, bool escaping = true)
    {
        using var escape = nativeCavesCombatRecovery.BeginEscape(escaping);
        var initial = main.ObservedSnapshot!;
        var initialPlayer = initial.Players.Single();
        var origin = initialPlayer.LevelId;
        var searchStairs = NativeHellTravelPolicy.Applies(origin) && destination > origin;
        var budget = NativeCavesCombatRecovery.SupportsLevel(origin)
            ? new NativeCavesCombatBudget(initial, NativeHealingSupply(initialPlayer), () => nativeCavesCombatRecovery.Progressed(origin))
            : null;
        var supplies = budget is null ? null : new NativeRetreatSupplies(budget, nativeCavesCombatRecovery);
        if (!NativeHellTravelPolicy.Applies(origin)) await OpenNativeWarriorCatacombsDoorsAsync(main, destination);
        GD.Print($"Native transit L{origin}->L{destination}: taking short walks around known packs.");
        var route = new NativeRetreatRoute();
        var progress = new NativeRetreatRoute.Progress(initialPlayer);
        NativeRetreatRoute.Plan? Plan(Snapshot snapshot) => route.Choose(snapshot, destination, approachBlockedStair: searchStairs);
        ulong? combatTick = null; bool combatNeeded = false;
        (int X, int Y)? lastPlannedFrom = null;
        bool NeedsCombat(Snapshot snapshot)
        {
            var player = snapshot.Players.Single();
            if (player.LevelId != origin) return false;
            if (combatTick == snapshot.Tick) return combatNeeded;
            combatTick = snapshot.Tick;
            var position = (player.PositionX, player.PositionY);
            // During the same tile's animation, only a new blocker warrants another full stair search.
            if (searchStairs && lastPlannedFrom == position && NativeCavesExitDefense.Target(snapshot, player, routeBlocked: true) is null) {
                budget?.Exhausted(snapshot, NativeHealingSupply(player));
                return combatNeeded = false;
            }
            lastPlannedFrom = position;
            var plan = Plan(snapshot);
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
            }, canWalk: budget is null || searchStairs ? snapshot => snapshot.Players.Single().LevelId != origin
                || Plan(snapshot) is { } plan && !route.NeedsDefense(snapshot, plan) : null);
            combatTick = null;
            await Resupply();
            RequireBudget(); // Resupply is bounded too; an unavailable portal still keeps the original guard.
            return fought;
        }
        void RequireBudget()
        {
            var snapshot = main.ObservedSnapshot!;
            if (snapshot.Players.Single().LevelId != origin
                || budget?.Exhausted(snapshot, NativeHealingSupply(snapshot.Players.Single())) != true) return;
            var message = $"Native L{origin}: {budget.Spent} potions spent without progress toward L{destination} or damaging an enemy; "
                + DescribeNativeWarriorSurroundings(main);
            if (!escaping) throw new NativeWarriorRetreatException(message);
            throw new InvalidOperationException(message);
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
            var intent = checked(NativeLastQueuedSequence(main) + 1);
            await ClickNativePlayfieldAsync(main, step.X, step.Y, walk: true);
            await Until(() => main.ObservedLastQueuedSequence > sequence,
                "Native retreat click did not queue movement.", 5);
            Require(main.ObservedQueuedCommandMatchesIntent(intent)
                && main.ObservedLastQueuedIntent == Command.IntentOneofCase.MoveRequested,
                "Native retreat click queued a non-movement command.");
            var receipt = await WaitForNativeDeepCombatAsync(main, "Native retreat walk step", intent,
                reached: snapshot => Settled(main) || !route.Committed && NativeRetreatRoute.NeedsReplan(snapshot, step, before), afterHealing: CheckBudget,
                interrupt: Interrupt, returnOnRejection: searchStairs);
            Require(receipt is not null, "Native retreat walk has no admitted receipt.");
            await Resupply();
            if (!AuthoritativeCommandAckValidator.IsAcceptedOrSuccessfulDuplicate(receipt!)) {
                Require(receipt!.Status == CommandStatus.Rejected
                    && receipt.RejectReason is CommandRejectReason.NotAllowed or CommandRejectReason.InvalidTarget or CommandRejectReason.TooLate,
                    $"Native retreat walk: {receipt.Status}/{receipt.RejectReason}.");
                // Stair search tries another reachable first step before committing to a blocker fight.
                if (!searchStairs) await ClearBlocker();
            } else if (NeedsCombat(main.ObservedSnapshot!)) {
                await ClearBlocker();
            } else if (!route.Committed && NativeRetreatRoute.NeedsReplan(main.ObservedSnapshot!, step, before)) {
                await CancelNativeCavesRouteAsync(main, guard: null, stopShallowWalk: true);
                CheckBudget();
            }
        }, ClearBlocker, destination, allowStairApproach, approachBlockedStair: searchStairs,
            waitForPassage: tick => WaitForNativeDeepCombatAsync(main, "Native occupied stair approach",
                reached: snapshot => snapshot.Tick > tick, afterHealing: CheckBudget));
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
            // Visible actors may still seal every exit; choose the exit whose terrain route is closest and let transit close in.
            choice ??= route.Choose(main.ObservedSnapshot!, minimumLevel: NativeWarriorFirstFloor, approachBlockedStair: true);
            Require(choice is not null, $"Native Town retreat has no reachable warp or up stairs on L{player.LevelId}.");
            GD.Print($"Native Town retreat L{player.LevelId}->L{choice!.Exit.TargetLevelId}: "
                + $"{choice.Path.Count} walk steps, known-pack cost {choice.ThreatCost}.");
            await TravelNativeWarriorAsync(main, directory, choice.Exit.TargetLevelId, flee: true);
        }
        if (main.ObservedSnapshot!.Players.Single().LevelId == 0) { levels.Reverse(); return levels; }
        throw new InvalidOperationException("Native Town retreat exceeded 16 level transitions without reaching Town.");
    }
}
