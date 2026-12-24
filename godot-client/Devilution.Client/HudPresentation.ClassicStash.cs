using Devilution.Client.PresentationAssets;
using Devilution.Client.Protocol;
using Devilution.Protocol.V1;
using Godot;

namespace Devilution.Client;

/**
 * The Classic stash panel (qol/stash.cpp DrawStash, CheckStashItem, CheckStashButtonPress/Release and the gold
 * withdrawal dialog) on the left panel, beside the inventory, while the server reports the stash open.
 */
public partial class HudPresentation
{
    private const string ClassicStashArt = "data/stash", ClassicStashButtons = "data/stashnavbtns";
    private Control? classicStashBoard;
    private uint classicStashPage;
    private int classicStashPressed = -1;
    private bool classicStashShown, classicStashClosing, classicWithdrawOpen;
    private string classicWithdrawText = "";

    internal bool ClassicStashVisible => classicStashBoard?.IsVisibleInTree() == true;
    internal uint ClassicStashPage => classicStashPage;

    private void BuildClassicStash()
    {
        if (nativeLeftPanel is null) return;
        // The stash takes clicks and the withdrawal keys, so it stops the mouse and can hold focus.
        classicStashBoard = new Control {
            Name = "NativeStashSheet", Visible = false, FocusMode = Control.FocusModeEnum.Click,
            Size = new Vector2(NativeHudGeometry.SideWidth, NativeHudGeometry.SideHeight),
            TextureFilter = CanvasItem.TextureFilterEnum.Nearest,
        };
        classicStashBoard.Draw += DrawClassicStash;
        classicStashBoard.GuiInput += HandleClassicStashInput;
        nativeLeftPanel.AddChild(classicStashBoard);
    }

    /** IsStashOpen with invflag: the stash on the left, the inventory on the right. */
    private void UpdateClassicStash(PlayerSnapshot? player)
    {
        if (classicStashBoard is null) return;
        var open = ClassicInterface && player is { StashOpen: true };
        if (!open) classicStashClosing = false;
        if (open == classicStashShown) return;
        classicStashShown = open;
        classicStashPressed = -1;
        classicWithdrawOpen = false;
        if (open) {
            nativeCharacterSheet!.Visible = false;
            nativeQuestLog!.Visible = false;
            classicStashBoard.Visible = true;
            nativeLeftPanel!.Visible = true;
            if (nativeInventorySheet?.IsVisibleInTree() != true) ShowNativeRightSheet(nativeInventorySheet!);
        } else {
            classicStashBoard.Visible = false;
            if (nativeCharacterSheet?.Visible != true && nativeQuestLog?.Visible != true) nativeLeftPanel!.Visible = false;
        }
        layoutDirty = true;
        hudChanges.Invalidate();
    }

    /**
     * CloseStash: a held item is put on the ground first; a stash item simply stays in the stash. With no free tile
     * the server-backed native client keeps the stash open, and so does this.
     */
    private void CloseClassicStash()
    {
        if (!ClassicInterface || currentPlayer is not { StashOpen: true } || classicStashClosing) return;
        classicWithdrawOpen = false;
        if (classicCursor.Held is { } held) {
            if (held.Place.Location == PlayerItemLocation.Stash) {
                classicCursor.Clear();
                RefreshClassicCursor();
            } else if (ClassicDropRequested?.Invoke(held) is { } sequence and not 0) {
                classicCursor.BeginPlacement(sequence, null, Now());
                RefreshClassicCursor();
            } else {
                return;
            }
        }
        classicStashClosing = true;
        CloseStashRequested?.Invoke();
        if (classicStashBoard is not null) classicStashBoard.Visible = false;
    }

    private void HandleClassicStashInput(InputEvent input)
    {
        if (!ClassicInterface || classicStashBoard is null) return;
        if (input is InputEventKey { Pressed: true } key && classicWithdrawOpen) {
            HandleClassicWithdrawKey(key);
            classicStashBoard.AcceptEvent();
            return;
        }
        if (input is not InputEventMouseButton mouse) return;
        var point = classicStashBoard.GetLocalMousePosition();
        int x = (int)Math.Floor(point.X), y = (int)Math.Floor(point.Y);
        classicStashBoard.AcceptEvent();
        if (mouse.ButtonIndex == MouseButton.Left && !mouse.Pressed) {
            ReleaseClassicStashButton(x, y);
            return;
        }
        if (!mouse.Pressed || currentPlayer is not { Life: > 0, StashOpen: true, HeldItem: null } player
            || !currentClientConnected || classicCursor.Waiting) return;
        if (mouse.ButtonIndex == MouseButton.Right) {
            if (!classicCursor.Active && NativeInvSlots.StashCellUnder(x, y) is { } used
                && NativeItemCursor.StashItemAt(player, classicStashPage, used) is { } usable)
                HandleNativeItemUse(usable.Reference, usable.Identity.Seed, usable.State);
            return;
        }
        if (mouse.ButtonIndex != MouseButton.Left) return;
        for (var i = 0; i < NativeInvSlots.StashButtons.Length; i++)
            if (NativeInvSlots.StashButtons[i].Contains(x, y)) {
                classicStashPressed = i;
                classicStashBoard.QueueRedraw();
                return;
            }
        ClassicStashClick(player, x, y, mouse.ShiftPressed, mouse.CtrlPressed);
    }

    /** CheckStashItem: paste when holding, Ctrl moves to the inventory, otherwise cut (Shift: to the belt). */
    private void ClassicStashClick(PlayerSnapshot player, int x, int y, bool shift, bool ctrl)
    {
        if (classicCursor.Held is { } held) {
            if (NativeItemRules.IsGold(held.State)) {
                ApplyClassicPaste(held, NativeCursorPaste.PlanStash(player, held, classicStashPage, 0));
                return;
            }
            if (NativeInvSlots.FindStashTarget(x, y, (int)Math.Max(1, held.State.InventoryWidth),
                    (int)Math.Max(1, held.State.InventoryHeight)) is { } target)
                ApplyClassicPaste(held, NativeCursorPaste.PlanStash(player, held, classicStashPage, target));
            return;
        }
        classicWithdrawOpen = false;
        if (NativeInvSlots.StashCellUnder(x, y) is not { } cell
            || NativeItemCursor.StashItemAt(player, classicStashPage, cell) is not { } item) return;
        if (ctrl) {
            if (NativeCursorPaste.TransferToInventory(player, item) is { } transfer) ClassicItemCommand?.Invoke(transfer);
            return;
        }
        if (shift) {
            if (!NativeItemRules.CanBePlacedOnBelt(item.State)) return;
            for (uint belt = 0; belt < 8; belt++)
                if (!player.Belt.Any(entry => entry.Slot == belt)) {
                    ClassicItemCommand?.Invoke(new Command { MoveItemRequested = new MoveItemRequested {
                        Item = item.Reference, Destination = new() { Location = PlayerItemLocation.Belt, Slot = belt },
                    } });
                    return;
                }
            return;
        }
        LiftClassicItem(item);
    }

    /** CheckStashButtonRelease: the action runs only when released over the pressed button. */
    private void ReleaseClassicStashButton(int x, int y)
    {
        var pressed = classicStashPressed;
        if (pressed < 0) return;
        classicStashPressed = -1;
        if (NativeInvSlots.StashButtons[pressed].Contains(x, y)) {
            switch (pressed) {
            case 0: classicStashPage = NativeInvSlots.PreviousPage(classicStashPage, 10); break;
            case 1: classicStashPage = NativeInvSlots.PreviousPage(classicStashPage, 1); break;
            case 2: StartClassicWithdraw(); break;
            case 3: classicStashPage = NativeInvSlots.NextPage(classicStashPage, 1); break;
            case 4: classicStashPage = NativeInvSlots.NextPage(classicStashPage, 10); break;
            }
        }
        classicStashBoard?.QueueRedraw();
    }

    private void StartClassicWithdraw()
    {
        CloseNativeGoldSplit();
        classicWithdrawOpen = true;
        classicWithdrawText = "";
        classicStashBoard?.GrabFocus();
    }

    private void HandleClassicWithdrawKey(InputEventKey key)
    {
        if (currentPlayer is not { Life: > 0 } player) {
            classicWithdrawOpen = false;
            return;
        }
        switch (key.Keycode) {
        case Key.Enter or Key.KpEnter:
            if (uint.TryParse(classicWithdrawText, out var amount) && amount != 0)
                ClassicItemCommand?.Invoke(new Command { WithdrawStashGoldRequested = new WithdrawStashGoldRequested { Amount = amount } });
            classicWithdrawOpen = false;
            break;
        case Key.Escape:
            classicWithdrawOpen = false;
            break;
        case Key.Backspace:
            if (classicWithdrawText.Length > 0) classicWithdrawText = classicWithdrawText[..^1];
            break;
        default:
            var digit = key.Unicode is >= '0' and <= '9' ? (char)key.Unicode : '\0';
            if (digit != '\0' && classicWithdrawText.Length < 20)
                classicWithdrawText = NativeItemRules.ClampWithdrawText((classicWithdrawText + digit).TrimStart('0'),
                    Math.Min(NativeItemRules.RoomForGold(player), (int)Math.Min(int.MaxValue, player.StashGold)));
            break;
        }
        classicStashBoard?.QueueRedraw();
    }

    private void DrawClassicStash()
    {
        if (classicStashBoard is not { } board || classicPainter is null) return;
        DrawNativeFrame(board, ClassicStashArt, 0, Vector2.Zero);
        if (classicStashPressed >= 0) {
            var button = NativeInvSlots.StashButtons[classicStashPressed];
            DrawNativeFrame(board, ClassicStashButtons, classicStashPressed, new Vector2(button.X, button.Y));
        }
        if (currentPlayer is { StashOpen: true } player) {
            var hidden = classicCursor.HiddenPlace;
            foreach (var entry in player.Stash) {
                if (entry.Page != classicStashPage || entry.Item?.State is not { Deleted: false } state || entry.Cell >= 100) continue;
                if (hidden is { Location: PlayerItemLocation.Stash } place && place.Page == entry.Page && place.Slot == entry.Cell) continue;
                if (NativeDrawnIcon(state) is not { } icon) continue;
                // DrawItem anchors the sprite at the bottom-left cell, 27 pixels below its cell coordinate.
                var cell = NativeInvSlots.StashCell((int)entry.Cell % 10, (int)entry.Cell / 10);
                var cellsHigh = (int)Math.Max(1, state.InventoryHeight);
                var bottom = cell.Y + (cellsHigh - 1) * 29 + 27;
                board.DrawTexture(icon, new Vector2(cell.X, bottom - icon.GetHeight() + 1));
            }
            const NativeUiFlags style = NativeUiFlags.VerticalCenter | NativeUiFlags.ColorWhite;
            classicPainter.DrawText(board, (classicStashPage + 1).ToString(), new NativeUiRect(132, 0, 57, 13),
                NativeUiFlags.AlignCenter | style, NativeHudGeometry.SideWidth, NativeHudGeometry.SideHeight);
            classicPainter.DrawText(board, NativeInfoBox.FormatInteger((int)Math.Min(int.MaxValue, player.StashGold)),
                new NativeUiRect(122, 19, 107, 13), NativeUiFlags.AlignRight | style, NativeHudGeometry.SideWidth, NativeHudGeometry.SideHeight);
        }
        if (!classicWithdrawOpen) return;
        // DrawGoldWithdraw: the golddrop box is drawn bottom-left anchored at (30, 178).
        const int dialogX = 30;
        var boxHeight = classicPainter.FrameSize("ctrlpan/golddrop", 0).Height;
        DrawNativeFrame(board, "ctrlpan/golddrop", 0, new Vector2(dialogX, 178 - boxHeight + 1));
        var wrapped = NativeUiTextLayout.WordWrap("How many gold pieces do you want to withdraw?", 200, classicPainter.Metrics(12));
        classicPainter.DrawText(board, wrapped, new NativeUiRect(dialogX + 31, 75, 200, 50),
            NativeUiFlags.ColorWhitegold | NativeUiFlags.AlignCenter, NativeHudGeometry.SideWidth, NativeHudGeometry.SideHeight,
            lineHeight: 17);
        classicPainter.DrawText(board, classicWithdrawText, new NativeUiRect(dialogX + 37, 128,
                NativeHudGeometry.SideWidth - dialogX - 37, NativeHudGeometry.SideHeight - 128),
            NativeUiFlags.ColorWhite | NativeUiFlags.PentaCursor, NativeHudGeometry.SideWidth, NativeHudGeometry.SideHeight,
            cursorPosition: classicWithdrawText.Length, ticks: Time.GetTicksMsec());
        board.QueueRedraw();
    }

    /** CheckStashHLight: the stash item under the cursor. */
    private NativeInfoBoxText? ClassicStashInfo(PlayerSnapshot player)
    {
        if (classicStashBoard is not { } board || !board.IsVisibleInTree()) return null;
        var point = board.GetLocalMousePosition();
        return NativeInvSlots.StashCellUnder((int)Math.Floor(point.X), (int)Math.Floor(point.Y)) is { } cell
            && NativeItemCursor.StashItemAt(player, classicStashPage, cell) is { } item
            ? NativeInfoBox.CarriedItem(item.State, infoOptions.FloatingItemInfo) : null;
    }
}
