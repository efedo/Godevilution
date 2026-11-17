using Devilution.Protocol.V1;
using Godot;

namespace Devilution.Client.Acceptance;

public partial class SessionAcceptance
{
    /** Cancel the server-owned long walk with ordinary manual input, not only the client route UI. */
    private async Task CancelNativeCavesRouteAsync(Main main, NativeCavesTravelGuard? guard)
    {
        if (guard?.Retreat is not { } point) {
            await StopNativeTravelAsync(main);
            return;
        }
        var player = main.ObservedSnapshot!.Players.Single();
        GD.Print($"Native Caves pack ahead on L{player.LevelId}: pulling back from "
            + $"({player.PositionX},{player.PositionY}) to cleared ({point.X},{point.Y}) before fighting.");
        var position = main.ObservedTileScreenPosition(point.X, point.Y);
        Input.ParseInputEvent(new InputEventMouseMotion { Position = position, GlobalPosition = position });
        await Frame();
        // Hover can dispatch the route's next move. Capture the cursor immediately before
        // the manual press cancels travel, and reproject after its moving camera frame.
        position = main.ObservedTileScreenPosition(point.X, point.Y);
        Require(GetViewport().GetVisibleRect().HasPoint(position), "The cleared Caves retreat cell left the viewport.");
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
            "Caves pack withdrawal did not queue ordinary movement.");
        await AcceptedAndSettled(main, sequence, "Withdraw from the Caves pack toward cleared ground");
    }
}
