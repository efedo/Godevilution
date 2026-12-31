using Devilution.Client.Protocol;
using Devilution.Protocol.V1;
using Godot;

namespace Devilution.Client;

/** Held walking with the left mouse button or WASD. */
public partial class Main
{
    private bool heldMouseWalk;
    private Vector2I? lastHeldWalkTarget;
    private readonly HeldWalkCadence heldWalkCadence = new();
    // Held actions follow the last pointer event, not the OS cursor: synthetic input never moves the
    // real cursor in a visible window, while real mouse movement always delivers motion events.
    private Vector2? lastPointerPosition;

    private Vector2 PointerPosition(Viewport viewport) => lastPointerPosition ?? ClientPointer.In(viewport);

    private Vector2I HeldScreenWalkDirection(ClientAction? pressed = null)
    {
        var (x, y) = clientBindings.Walk(pressed);
        return new Vector2I(x, y);
    }

    private void BeginHeldMouseWalk(Vector2I target)
    {
        heldMouseWalk = true;
        lastHeldWalkTarget = target;
        if (model.Snapshot?.Players.FirstOrDefault() is { } player)
            heldWalkCadence.Submitted(AuthoritativePlayerPositionProjection.Resolve(player));
    }

    /**
     * Keeps walking while the walk button or a WASD key stays held, like DevilutionX's
     * repeated click-walk. A standing player takes one key step, so walls still answer;
     * a walking player's native path is retargeted from its next tile without a pause.
     */
    private void UpdateHeldWalk(double delta)
    {
        heldWalkCadence.Advance(delta);
        if (!Input.IsMouseButtonPressed(MouseButton.Left))
            heldMouseWalk = false;
        if (UpdateSpeedbookPad()) return;
        if (NativeScreensBlockGameplay || NativeMenuScreenOpen || OptionsOpen || SessionMenuBlocksGameInput
            || hud?.NativeTownStoreVisible == true || client?.IsConnected != true
            || model.Snapshot?.Players.FirstOrDefault() is not { Life: > 0, ActiveStoreId: 0 } player
            || GetViewport().GuiGetFocusOwner() is LineEdit or TextEdit)
            return;
        UpdateHeldSpell(player);
        if (waitingCast is not null) return;
        // A held stand-ground attack repeats instead of walking; the Stand ground binding also stops key walking.
        if (UpdateHeldCellAttack(player) || clientBindings.Held(ClientAction.StandGround)) return;
        var reserved = AuthoritativePlayerPositionProjection.Resolve(player);
        if (!heldWalkCadence.Due(reserved)) return;
        var settled = AuthoritativePlayerSettlement.IsSettled(player, 0);
        var direction = HeldScreenWalkDirection();
        if (direction != Vector2I.Zero) {
            heldWalkCadence.Submitted(reserved);
            if (settled && !client.SupportsTargetCellPathing) {
                Queue(new Command { MoveRequested = new MoveRequested { DirectionX = direction.X, DirectionY = direction.Y } }, direction);
                return;
            }
            var ahead = new Vector2I(reserved.X + direction.X, reserved.Y + direction.Y);
            if (settled || ahead != lastHeldWalkTarget) {
                lastHeldWalkTarget = ahead;
                QueueMoveTo(ahead);
            }
            return;
        }
        if (!heldMouseWalk || world is null || StandGroundHeld)
            return;
        var cursor = PointerPosition(GetViewport());
        if (!IsWorldPointer(cursor))
            return;
        var target = world.ScreenToTile(cursor);
        if (target == lastHeldWalkTarget || (target.X == player.PositionX && target.Y == player.PositionY))
            return;
        lastHeldWalkTarget = target;
        heldWalkCadence.Submitted(reserved);
        QueueMoveTo(target);
    }

    /** G brightens and Shift+G darkens by one native step. */
    private void AdjustBrightness(int direction)
    {
        ApplyBrightness(NativeBrightness.Adjust(screenBrightness.Brightness, direction));
        hud?.SetStatus($"Brightness {screenBrightness.Brightness} (G brighter, Shift+G darker)");
    }
}
