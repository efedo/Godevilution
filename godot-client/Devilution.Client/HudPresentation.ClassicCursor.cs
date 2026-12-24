using Devilution.Client.PresentationAssets;
using Devilution.Protocol.V1;
using Godot;

namespace Devilution.Client;

/**
 * The Classic item cursor (inventory.cpp CheckInvItem / CheckInvCut / CheckInvPaste, qol/stash.cpp): a click lifts an
 * item onto the cursor and the next click places, swaps or drops it. The lifted item stays in its authoritative slot,
 * hidden, until the placement command is applied (see NativeItemCursor). Debug keeps select-then-move and drag.
 */
public partial class HudPresentation
{
    private readonly NativeItemCursor classicCursor = new();
    private Button? classicHiddenButton;
    private NativeItemIdentity? classicShownHeld;

    /** Queues a Classic item command and returns its client sequence, or zero when nothing was queued. */
    internal Func<Command, ulong>? ClassicItemCommand { get; set; }
    /** TryDropItem for the Classic cursor item; returns the queued sequence, or zero when nothing was sent. */
    internal Func<NativeLocatedItem, ulong>? ClassicDropRequested { get; set; }
    /** Plays one native sound by id (an item's placement sound when it goes back without a command). */
    internal event Action<string>? InterfaceSound;

    internal bool ClassicCursorActive => ClassicInterface && classicCursor.Active;
    internal NativeLocatedItem? ClassicHeldItem => ClassicInterface ? classicCursor.Held : null;

    private void InstallClassicCursor()
    {
        foreach (var button in nativeInventoryCells.Concat(nativeEquipmentButtons).Concat(combatBeltQuickUseButtons))
            button.GuiInput += input => HandleClassicItemInput(button, input);
    }

    internal void ObserveClassicItemReceipt(CommandResult receipt)
        => classicCursor.ObserveReceipt(receipt.ClientSequence,
            Devilution.Client.Protocol.AuthoritativeCommandAckValidator.IsAcceptedOrSuccessfulDuplicate(receipt));

    internal void RetryClassicItemCommand(ulong previous, ulong next) => classicCursor.Retry(previous, next);

    /** A world click while holding: TryDropItem. Returns true when the click belonged to the cursor. */
    internal bool TryClassicWorldDrop()
    {
        if (!ClassicCursorActive) return false;
        if (classicCursor.Held is { } held && ClassicDropRequested?.Invoke(held) is { } sequence and not 0)
            classicCursor.BeginPlacement(sequence, null, Now());
        return true;
    }

    private void HandleClassicItemInput(Control control, InputEvent input)
    {
        if (!ClassicInterface || input is not InputEventMouseButton { Pressed: true } mouse) return;
        if (mouse.ButtonIndex == MouseButton.Right) {
            // UseInvItem does nothing while the cursor carries an item.
            if (classicCursor.Active) control.AcceptEvent();
            return;
        }
        if (mouse.ButtonIndex != MouseButton.Left || NativeInventoryToolActive) return;
        ClassicInventoryClick(mouse.ShiftPressed, mouse.CtrlPressed);
        control.AcceptEvent();
    }

    private (int X, int Y)? ClassicLocalMouse(Control? panel)
    {
        if (panel is null || !panel.IsVisibleInTree()) return null;
        var point = panel.GetLocalMousePosition();
        return ((int)Math.Floor(point.X), (int)Math.Floor(point.Y));
    }

    /** CheckInvItem: paste when holding, Ctrl moves to an open stash, Shift moves automatically, otherwise cut. */
    private void ClassicInventoryClick(bool shift, bool ctrl)
    {
        if (!currentClientConnected || currentPlayer is not { Life: > 0, HeldItem: null } player || classicCursor.Waiting) return;
        var right = ClassicLocalMouse(nativeInventorySheet);
        var main = ClassicLocalMouse(nativePanel);
        if (classicCursor.Held is { } held) {
            var slot = NativeInvSlots.FindTargetSlot(right, main, (int)Math.Max(1, held.State.InventoryWidth),
                (int)Math.Max(1, held.State.InventoryHeight));
            ApplyClassicPaste(held, NativeCursorPaste.Plan(player, held, slot));
            return;
        }
        if (player.CombatMode > PlayerCombatMode.WalkSideways) return;
        CloseNativeGoldSplit();
        if (NativeInvSlots.FindSlotUnderCursor(right, main) is not { } cut
            || NativeItemCursor.ItemAtSlot(player, cut) is not { } item) return;
        if (ctrl && player.StashOpen) {
            if (NativeCursorPaste.TransferToStash(player, item, classicStashPage) is { } transfer) ClassicItemCommand?.Invoke(transfer);
            return;
        }
        if (shift) {
            if (NativeCursorPaste.AutomaticMove(player, item, out _) is { } automatic) ClassicItemCommand?.Invoke(automatic);
            return;
        }
        LiftClassicItem(item);
    }

    private void LiftClassicItem(NativeLocatedItem item)
    {
        ClearSelectedItem();
        classicCursor.Pick(item);
        InterfaceCue?.Invoke(NativeInterfaceCue.PickUp);
        RefreshClassicCursor();
    }

    private void ApplyClassicPaste(NativeLocatedItem held, NativePastePlan plan)
    {
        switch (plan.Outcome) {
        case NativePasteOutcome.PutBack:
            classicCursor.Clear();
            InterfaceSound?.Invoke(NativeInterfaceAudio.Placement(held.State));
            break;
        case NativePasteOutcome.Send when plan.Command is { } command:
            classicCursor.BeginPlacement(ClassicItemCommand?.Invoke(command) ?? 0, plan.Displaced, Now());
            break;
        default:
            // Ignore, CannotUse and Unsupported keep the item on the cursor, as a refused native paste does.
            return;
        }
        RefreshClassicCursor();
    }

    private static double Now() => Time.GetTicksMsec() / 1000.0;

    /** Resolves the cursor against the current snapshot; the server's own cursor item, if any, wins. */
    private ItemStateSnapshot? ObserveClassicCursor(PlayerSnapshot? player)
    {
        if (!ClassicInterface) {
            if (classicCursor.Active) classicCursor.Clear();
            return null;
        }
        var held = classicCursor.Observe(player, Now());
        if (held?.Identity != classicShownHeld) {
            classicShownHeld = held?.Identity;
            heldNativeNeedsRefresh = true;
        }
        return held?.State;
    }

    private void RefreshClassicCursor()
    {
        heldNativeNeedsRefresh = true;
        ApplyNativeHeldItem(currentPlayer);
        ApplyClassicCursorHiding();
    }

    /** The lifted item leaves its cell, as RemoveInvItem / RemoveEquipment / RemoveSpdBarItem do natively. */
    private void ApplyClassicCursorHiding()
    {
        if (!ClassicInterface && classicHiddenButton is null) return;
        Button? hidden = null;
        if (ClassicInterface && classicCursor.HiddenPlace is { } place) {
            hidden = place.Location switch {
                PlayerItemLocation.Inventory when place.Anchor >= 0 && place.Anchor < nativeInventoryCells.Count
                    => nativeInventoryCells[place.Anchor],
                PlayerItemLocation.Equipment when place.Slot < nativeEquipmentButtons.Count => nativeEquipmentButtons[(int)place.Slot],
                PlayerItemLocation.Belt when place.Slot < combatBeltQuickUseButtons.Count => combatBeltQuickUseButtons[(int)place.Slot],
                _ => null,
            };
        }
        if (!ReferenceEquals(hidden, classicHiddenButton)) {
            classicHiddenButton = hidden;
            nativePanel?.QueueRedraw();
            classicStashBoard?.QueueRedraw();
            if (twoHandedGhost is not null) twoHandedGhost.Visible = twoHandedGhost.Texture is not null && !TwoHandedGhostLifted();
        }
        foreach (var button in nativeInventoryCells.Concat(nativeEquipmentButtons).Concat(combatBeltQuickUseButtons))
            if (itemCellIcons.TryGetValue(button, out var icon)) {
                var visible = icon.Texture is not null && !ReferenceEquals(button, hidden);
                if (icon.Visible != visible) icon.Visible = visible;
            }
    }

    /** DrawInvBelt: the belt key over each usable item other than gold. */
    private void DrawClassicBeltKeys(CanvasItem canvas)
    {
        if (talk.Open) return;
        if (classicPainter is null || currentPlayer is not { } player) return;
        var hidden = classicCursor.HiddenPlace;
        foreach (var item in player.Belt) {
            if (item.Slot >= 8 || item.State is not { Deleted: false } state || !NativeItemRules.ShowsBeltKey(state)) continue;
            if (hidden is { Location: PlayerItemLocation.Belt } place && place.Slot == item.Slot) continue;
            var slot = NativeInvSlots.Rects[NativeInvSlots.BeltFirst + (int)item.Slot];
            classicPainter.DrawText(canvas, (item.Slot + 1).ToString(), new NativeUiRect(slot.X, slot.Y + 28 - 12, 28, 28),
                NativeUiFlags.ColorWhite | NativeUiFlags.AlignRight, NativeHudGeometry.PanelWidth, NativeHudGeometry.PanelHeight);
        }
    }
}
