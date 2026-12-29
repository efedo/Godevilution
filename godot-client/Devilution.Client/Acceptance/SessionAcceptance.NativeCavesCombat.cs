using Devilution.Protocol.V1;
using Godot;

namespace Devilution.Client.Acceptance;

public partial class SessionAcceptance
{
    private Task<CommandResult?> WaitForNativeDeepCombatAsync(Main main, string context, ulong expectedIntent = 0,
        Func<Snapshot, bool>? reached = null, double seconds = 10, Action? afterHealing = null, Func<Snapshot, bool>? interrupt = null,
        int reserve = 0, bool adjacentOnly = false, bool returnOnRejection = false)
    {
        var clock = System.Diagnostics.Stopwatch.StartNew();
        var initial = main.ObservedSnapshot!;
        var tick = initial.Tick;
        var watchdog = NativeCavesCombatRecovery.SupportsLevel(initial.Players.Single().LevelId)
            ? new NativeCavesCombatBudget(initial, NativeHealingSupply(initial.Players.Single())) : null;
        var safety = NativeJourneySafety.Decision.Continue;
        return NativeDeepCombatWait.WaitAsync(() => ObserveNativeCommandBoundary(main), Frame,
            () => CheckNativeJourneySafetyAsync(main, reserve, adjacentOnly: adjacentOnly), _ => safety == NativeJourneySafety.Decision.Heal, state => AcceptanceTickBudget.StageExpired(seconds, clock.Elapsed.TotalSeconds,
                    main.ObservedIdentity?.TickRateHz, tick, state.Snapshot?.Tick), context, expectedIntent, reached, () => {
                        afterHealing?.Invoke();
                        var after = main.ObservedSnapshot!;
                        if (watchdog?.Exhausted(after, NativeHealingSupply(after.Players.Single())) == true)
                            throw new NativeWarriorRetreatException($"Native deep-floor wait spent {watchdog.Spent} potions without damage or a kill: {context}; "
                                + DescribeNativeWarriorSurroundings(main));
                    }, onAdmitted: () => RequireNativeJourneyReserve(main, safety), interrupt: interrupt,
                    consult: state => safety = ObserveNativeJourneySafety(main, state.Snapshot, reserve, adjacentOnly: adjacentOnly),
                    returnOnRejection: returnOnRejection);
    }

    private void RequireNativeHellEscapeReserve(Main main)
    {
        RequireNativeJourneyReserve(main, ObserveNativeJourneySafety(main));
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
            var intent = checked(NativeLastQueuedSequence(main) + 1);
            await ClickNativePlayfieldAsync(main, step.Value.X, step.Value.Y, walk: true);
            var receipt = await WaitForNativeDeepCombatAsync(main, "Native pack edge approach", intent, afterHealing: CheckHealingBudget);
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
        var origin = player.LevelId;
        var worldArea = (Control)main.FindChild("WorldArea", true, false);
        for (var rejection = 0; rejection < 3; rejection++) {
            var expected = await NativePackWithdrawal.QueueAsync(
                () => new(ObserveNativeCommandBoundary(main), main.ObservedLastQueuedIntent, main.ObservedLastQueuedIntentSequence), async () => {
                    // Stop automatic route input before hover can submit another stair walk.
                    await StopNativeTravelAsync(main);
                    await WaitForNativeCommandBoundaryAsync(main, "Native pack withdrawal command admission", settlePlayer: false);
                }, async fallback => {
                    await PrepareNativeDepthWorldInputAsync(main);
                    (int X, int Y) Point()
                    {
                        var scene = main.ObservedSnapshot!;
                        var current = scene.Players.Single();
                        var future = Devilution.Client.Protocol.AuthoritativePlayerPositionProjection.Resolve(current);
                        return NativePackWithdrawal.VisiblePoint(fallback ? null : guard?.RetreatFrom(scene, current), (future.X, future.Y),
                            cell => {
                                var screen = main.ObservedTileScreenPosition(cell.X, cell.Y);
                                return worldArea.GetGlobalRect().Grow(-4).HasPoint(screen) && main.IsWorldPointer(screen);
                            });
                    }
                    var point = Point();
                    Input.ParseInputEvent(new InputEventMouseMotion { Position = main.ObservedTileScreenPosition(point.X, point.Y) });
                    await Frame();
                    // Both the camera and admitted player can change during hover; validate the world, not the window.
                    point = Point();
                    var position = NativePlayfieldPoint(main, point.X, point.Y);
                    GD.Print($"Native pack withdrawal L{origin}: manual move to ({point.X},{point.Y}), visible-stop retry={fallback}.");
                    Input.ParseInputEvent(new InputEventMouseMotion { Position = position, GlobalPosition = position });
                    var sequence = NativeLastQueuedSequence(main);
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
                    return sequence;
                }, Frame);
            if (expected is null) return; // The old walk stopped or its stair transition completed during cancellation.
            var receipt = await WaitForNativeDeepCombatAsync(main, "Native pack withdrawal receipt", expected.Value, reached: _ => true);
            if (receipt is not null && Devilution.Client.Protocol.AuthoritativeCommandAckValidator.IsAcceptedOrSuccessfulDuplicate(receipt)) {
                await WaitForNativeDeepCombatAsync(main, "Withdraw from the native pack toward cleared ground");
                return;
            }
            if (main.ObservedSnapshot!.Players.Single().LevelId != origin) return;
            Require(receipt is { Status: CommandStatus.Rejected, RejectReason: CommandRejectReason.NotAllowed or CommandRejectReason.InvalidTarget or CommandRejectReason.TooLate },
                $"Native pack withdrawal: {receipt?.Status}/{receipt?.RejectReason}.");
            GD.Print($"Native pack withdrawal refused ({receipt!.RejectReason}); retry {rejection + 1}/3 from the fresh reserved tile.");
            guard = null;
        }
        throw new InvalidOperationException($"Native pack withdrawal stayed rejected after 3 attempts; {ObserveNativeCommandBoundary(main).Describe()}.");
    }
}
