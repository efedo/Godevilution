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
                    });
    }

    /** Cancel the server-owned long walk with ordinary manual input, not only the client route UI. */
    private async Task CancelNativeCavesRouteAsync(Main main, NativeCavesTravelGuard? guard)
    {
        var player = main.ObservedSnapshot!.Players.Single();
        if (!NativeCavesCombatRecovery.SupportsLevel(player.LevelId)) {
            await StopNativeTravelAsync(main);
            return;
        }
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
