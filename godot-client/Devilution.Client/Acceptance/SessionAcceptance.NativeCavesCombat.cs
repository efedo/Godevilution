using Devilution.Protocol.V1;
using Godot;

namespace Devilution.Client.Acceptance;

public partial class SessionAcceptance
{
    private Task<CommandResult?> WaitForNativeDeepCombatAsync(Main main, string context, ulong expectedIntent = 0,
        Func<Snapshot, bool>? reached = null, double seconds = 10, Action? afterHealing = null)
    {
        var clock = System.Diagnostics.Stopwatch.StartNew();
        var initial = main.ObservedSnapshot!;
        var tick = initial.Tick;
        var watchdog = new NativeCavesCombatBudget(initial, NativeHealingSupply(initial.Players.Single()));
        return NativeDeepCombatWait.WaitAsync(() => ObserveNativeCommandBoundary(main), Frame,
            () => UseNativeHealingPotionIfNeeded(main), player => NativeCavesCombatRecovery.SupportsLevel(player.LevelId)
                && NativeRouteHealingPolicy.ThresholdReached(player, progressionCombatFloor: false)
                && NativeHealingPotionAvailable(player), state => AcceptanceTickBudget.StageExpired(seconds, clock.Elapsed.TotalSeconds,
                    main.ObservedIdentity?.TickRateHz, tick, state.Snapshot?.Tick), context, expectedIntent, reached, () => {
                        afterHealing?.Invoke();
                        var after = main.ObservedSnapshot!;
                        if (watchdog.Exhausted(after, NativeHealingSupply(after.Players.Single())))
                            throw new NativeWarriorRetreatException($"Native deep-floor wait spent {watchdog.Spent} potions without damage or a kill: {context}; "
                                + DescribeNativeWarriorSurroundings(main));
                    }, onAdmitted: () => RequireNativeHellEscapeReserve(main));
    }

    private void RequireNativeHellEscapeReserve(Main main)
    {
        var player = main.ObservedSnapshot!.Players.Single();
        var supply = NativeHealingSupply(player);
        if (NativeHellTravelPolicy.MustRegroup(player, supply, nativeCavesCombatRecovery.IsEscaping))
            throw new NativeWarriorRetreatException($"Hell escape reserve reached: {supply} healing items remain; "
                + DescribeNativeWarriorSurroundings(main));
    }

    private async Task EngageNativeCavesPackAsync(Main main, NativeCavesPackEncounter encounter)
    {
        var initial = main.ObservedSnapshot!;
        var player = initial.Players.Single();
        if (player.LevelId != encounter.Level) return;
        var budget = nativeCavesCombatRecovery.ClearingBudget(initial, player, NativeHealingSupply(player));
        void CheckHealingBudget()
        {
            var snapshot = main.ObservedSnapshot!;
            if (snapshot.Players.Single().LevelId == encounter.Level
                && budget.Exhausted(snapshot, NativeHealingSupply(snapshot.Players.Single())))
                throw new NativeWarriorRetreatException($"native pack edge approach spent {budget.Spent} potions without damage or a kill; "
                    + DescribeNativeWarriorSurroundings(main));
        }
        CheckHealingBudget();
        var waitClock = System.Diagnostics.Stopwatch.StartNew();
        var waitTick = initial.Tick;
        await encounter.EngageAsync(() => main.ObservedSnapshot!, async () => {
            GD.Print($"Native L{encounter.Level} pack: waiting briefly at cleared ({player.PositionX},{player.PositionY}) for followers.");
            await WaitForNativeDeepCombatAsync(main, "Native pack follower wait", reached: snapshot =>
                encounter.FollowerWaitComplete(snapshot, waitTick, waitClock.Elapsed.TotalSeconds), afterHealing: CheckHealingBudget);
        }, async contact => {
            CheckHealingBudget();
            var snapshot = main.ObservedSnapshot!;
            var actor = snapshot.Players.Single();
            var step = FindNativeClassApproachStep(main, snapshot, actor, DepthGeometry(main, actor.LevelId),
                (x, y) => x == contact.X && y == contact.Y);
            if (step is null) return false;
            Require(IsRenderedWorldTileVisible(main, step.Value.X, step.Value.Y), "The native pack approach step left the viewport.");
            GD.Print($"Native L{encounter.Level} pack did not follow: approaching observed edge at ({contact.X},{contact.Y}) from ({actor.PositionX},{actor.PositionY}).");
            var sequence = main.ObservedLastQueuedSequence;
            await Click(main.ObservedTileScreenPosition(step.Value.X, step.Value.Y), walk: true);
            var receipt = await WaitForNativeDeepCombatAsync(main, "Native pack edge approach", sequence + 1, afterHealing: CheckHealingBudget);
            Require(receipt is not null && Devilution.Client.Protocol.AuthoritativeCommandAckValidator.IsAcceptedOrSuccessfulDuplicate(receipt),
                $"Native pack edge approach: {receipt?.Status}/{receipt?.RejectReason}.");
            return true;
        }, async target => {
            GD.Print($"Native L{encounter.Level} pack: engaging visible edge monster {target} from cleared ground.");
            await AttackNativeWarriorTargetAsync(main, encounter.Level, target, NativeWarriorAttacksPerFloor, reserve: 2, cavesBudget: budget);
        }, () => NativeHealingSupply(main.ObservedSnapshot!.Players.Single()), budget);
    }

    /** Cancel the server-owned long walk with ordinary manual input, not only the client route UI. */
    private async Task CancelNativeCavesRouteAsync(Main main, NativeCavesTravelGuard? guard, bool stopShallowWalk = false)
    {
        var player = main.ObservedSnapshot!.Players.Single();
        if (!stopShallowWalk && !NativeCavesCombatRecovery.SupportsLevel(player.LevelId)) {
            await StopNativeTravelAsync(main);
            return;
        }
        using var escape = nativeCavesCombatRecovery.BeginEscape(true);
        // CancelTravel stops the client route only. A real current-tile click also replaces
        // the server's pending long walk when there is no safe observed retreat cell.
        var point = guard?.Retreat ?? (X: player.PositionX, Y: player.PositionY);
        GD.Print($"Native pack ahead on L{player.LevelId}: pulling back from "
            + $"({player.PositionX},{player.PositionY}) to cleared ({point.X},{point.Y}) before fighting.");
        var position = main.ObservedTileScreenPosition(point.X, point.Y);
        Input.ParseInputEvent(new InputEventMouseMotion { Position = position, GlobalPosition = position });
        await Frame();
        // Hover can dispatch the route's next move. Capture the cursor immediately before
        // the manual press cancels travel, and reproject after its moving camera frame.
        position = main.ObservedTileScreenPosition(point.X, point.Y);
        Require(GetViewport().GetVisibleRect().HasPoint(position), "The cleared retreat cell left the viewport.");
        Input.ParseInputEvent(new InputEventMouseMotion { Position = position, GlobalPosition = position });
        var sequence = main.ObservedLastQueuedSequence;
        Input.ParseInputEvent(new InputEventMouseButton {
            ButtonIndex = MouseButton.Left, Position = position, GlobalPosition = position, Pressed = true, CtrlPressed = true,
        });
        try { await Frame(); }
        finally {
            Input.ParseInputEvent(new InputEventMouseButton {
                ButtonIndex = MouseButton.Left, Position = position, GlobalPosition = position, Pressed = false, CtrlPressed = true,
            });
        }
        await Frame();
        Require(main.ObservedQueuedCommandMatchesIntent(sequence + 1)
                && main.ObservedLastQueuedIntent == Command.IntentOneofCase.MoveRequested,
            "Pack withdrawal did not queue ordinary movement.");
        var receipt = await WaitForNativeDeepCombatAsync(main, "Withdraw from the native pack toward cleared ground", sequence + 1);
        Require(receipt is not null && Devilution.Client.Protocol.AuthoritativeCommandAckValidator.IsAcceptedOrSuccessfulDuplicate(receipt),
            $"Native pack withdrawal: {receipt?.Status}/{receipt?.RejectReason}.");
    }
}
