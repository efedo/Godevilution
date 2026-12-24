using Devilution.Client.PresentationAssets;
using Devilution.Protocol.V1;
using Godot;

namespace Devilution.Client;

/**
 * Multiplayer chat. Classic draws the native talk panel (control_chat.cpp), the chat lines above the main panel
 * (player_messages.cpp) and DevilutionX's L chat log (chatlog.cpp). Debug shows the same messages and the line
 * being typed in a plain label. Chat is presentation only and never enters the authoritative state.
 */
public partial class HudPresentation
{
    private const string TalkPanelSheet = "ctrlpan/talkpanl", TalkButtonSheet = "ctrlpan/talkbutt";

    /** DrawChatBox's DrawPanelBox copies: talkpanl source rectangle (with its 16 rows of padding) and panel target. */
    private static readonly (NativeUiRect Source, Vector2 Target)[] TalkPanelBoxes = BuildTalkPanelBoxes();

    private readonly NativeChatPanel talk = new();
    private readonly NativePlayerMessages playerMessages = new();
    private NativeChatLog? chatLog;
    private Control? classicChatLogCanvas;
    private Label? debugChat;
    private bool chatAvailable;
    private bool playerMessagesShown;

    /** Raised with a message to send; Main queues it on the connection. */
    internal event Action<ChatSend>? ChatRequested;

    internal bool TalkOpen => talk.Open;
    internal bool ChatLogOpen => chatLog?.Open == true;

    /** IsChatAvailable: a multiplayer game on a host that relays chat. Closing it resets the panel. */
    internal bool ChatAvailable
    {
        get => chatAvailable;
        set {
            if (chatAvailable == value) return;
            chatAvailable = value;
            if (!value && talk.Open) ResetTalk();
            if (!value) talk.ResetWhispers();
        }
    }

    private static (NativeUiRect, Vector2)[] BuildTalkPanelBoxes()
    {
        var boxes = new List<(NativeUiRect, Vector2)> { (new(175, 20, 294, 5), new(175, 4)) };
        for (int off = 0, i = 293; i > 283; off++, i--)
            boxes.Add((new(off / 2 + 175, off + 25, i, 1), new(off / 2 + 175, off + 9)));
        boxes.Add((new(185, 35, 274, 30), new(185, 19)));
        boxes.Add((new(180, 65, 284, 5), new(180, 49)));
        for (var i = 0; i < 10; i++)
            boxes.Add((new(180, i + 70, i + 284, 1), new(180, i + 54)));
        boxes.Add((new(170, 80, 310, 55), new(170, 64)));
        return boxes.ToArray();
    }

    private void BuildClassicChat()
    {
        if (classicPainter is null) return;
        var metrics = classicPainter.Metrics(12);
        chatLog = new NativeChatLog(text => NativeUiTextLayout.WordWrap(text, NativeChatLog.ContentTextWidth, metrics));
        classicChatLogCanvas = new Control {
            Name = "ClassicChatLog", Visible = false, ZIndex = 7, MouseFilter = Control.MouseFilterEnum.Ignore,
            TextureFilter = CanvasItem.TextureFilterEnum.Nearest,
        };
        classicChatLogCanvas.Draw += DrawClassicChatLog;
        AddChild(classicChatLogCanvas);
        nativePanel!.GuiInput += HandleTalkPanelPointer;
    }

    /** TypeChatMessage (Enter, or the panel's talk button). */
    internal bool StartTalk()
    {
        if (!ChatAvailable) return false;
        if (!talk.Open) talk.Start();
        ChatPlayers();
        RefreshChat();
        return true;
    }

    private void ToggleTalk()
    {
        if (talk.Open) ResetTalk();
        else StartTalk();
    }

    private void ResetTalk()
    {
        talk.Reset();
        RefreshChat();
    }

    /**
     * CheckKeypress and the talk text input. While the panel is open every key press is consumed, so no game key
     * fires; Enter sends the message.
     */
    internal bool HandleTalkKey(InputEventKey key, Func<string?> readClipboard, Action<string> writeClipboard)
    {
        if (!talk.Open || !key.Pressed) return false;
        var (_, sent) = talk.Press(key.Keycode, key.Unicode, key.CtrlPressed || key.MetaPressed, key.AltPressed, key.ShiftPressed,
            key.Echo, readClipboard, writeClipboard);
        // ResetChatMessage: CheckChatCommand runs first, and a command is never sent.
        if (sent is not null && NativeChatCommands.Check(sent) is { } result) {
            if (ClassicInterface) ShowDiabloMessage(result);
            else AddEventMessage(result, NativeUiFlags.ColorWhite, Time.GetTicksMsec());
        } else if (sent is not null) {
            ChatRequested?.Invoke(talk.Send(sent, ChatPlayers().ToDictionary(pair => pair.Key, pair => pair.Value.EntityId)));
        }
        RefreshChat();
        return true;
    }

    /** The other players by native player id; also sets the local id, which has no button. */
    private Dictionary<int, PlayerSnapshot> ChatPlayers()
    {
        var result = new Dictionary<int, PlayerSnapshot>();
        var players = nativeWorldSnapshot?.Players;
        if (players is null || players.Count == 0) return result;
        var ids = NativePlayerIds.Assign(players.Select(player => player.EntityId));
        talk.LocalPlayerId = ids.GetValueOrDefault(players[0].EntityId);
        foreach (var other in players.Skip(1))
            if (ids.TryGetValue(other.EntityId, out var id)) result[id] = other;
        return result;
    }

    /** OnString/SendPlrMsg for a relayed message; a refusal is reported to the sender. */
    internal void ReceiveChat(ChatMessage message, Snapshot? snapshot)
    {
        var now = Time.GetTicksMsec();
        if (message.RejectReason != ChatRejectReason.Unspecified) {
            var reason = message.RejectReason switch {
                ChatRejectReason.TooLong => "Message not sent: too long.",
                ChatRejectReason.RateLimited => "Message not sent: too many messages.",
                _ => "Message not sent: invalid text.",
            };
            AddEventMessage(reason, NativeUiFlags.ColorRed, now);
            return;
        }
        var players = snapshot?.Players;
        var sender = players?.FirstOrDefault(player => player.EntityId == message.SenderEntityId);
        var name = sender is { CharacterName.Length: > 0 } ? sender.CharacterName : $"Player {message.SenderEntityId}";
        var level = sender?.CharacterLevel ?? 0;
        var local = players?.Count > 0 && players[0].EntityId == message.SenderEntityId;
        playerMessages.Player(name, level, message.Text, now);
        chatLog?.Add(message.Text, (name, level, local), NativeUiFlags.ColorWhite, DateTime.Now);
        RefreshChat();
    }

    /** The V key's GameInfo action: the project name and version as a message. */
    internal void ShowGameInfo(string text) => AddEventMessage(text, NativeUiFlags.ColorWhite, Time.GetTicksMsec());

    private void AddEventMessage(string text, NativeUiFlags style, ulong now)
    {
        playerMessages.Event(text, style, now);
        chatLog?.Add(text, null, style, DateTime.Now);
        RefreshChat();
    }

    /** ToggleChatLog: Classic only. Opening it closes the other panels, as help does. */
    internal bool ToggleChatLog()
    {
        if (!ClassicInterface || chatLog is null || classicChatLogCanvas is null) return false;
        if (!chatLog.Open) {
            ClosePanelsForHelp();
            CloseClassicHelp();
        }
        chatLog.Toggle();
        classicChatLogCanvas.Visible = chatLog.Open;
        classicChatLogCanvas.QueueRedraw();
        RefreshChat();
        return true;
    }

    private void CloseChatLog()
    {
        chatLog?.Close();
        if (classicChatLogCanvas is not null) classicChatLogCanvas.Visible = false;
    }

    /** The chat log's arrow, Page Up/Down and wheel keys, as PressKey routes them. */
    private bool HandleChatLogKey(Key key)
    {
        if (chatLog?.Open != true) return false;
        switch (key) {
        case Key.Up: chatLog.ScrollUp(); break;
        case Key.Down: chatLog.ScrollDown(); break;
        case Key.Pageup: chatLog.ScrollTop(); break;
        case Key.Pagedown: chatLog.ScrollBottom(); break;
        default: return false;
        }
        classicChatLogCanvas?.QueueRedraw();
        return true;
    }

    /** CheckMuteButton and CheckMuteButtonUp on the panel. */
    private void HandleTalkPanelPointer(InputEvent input)
    {
        if (!ClassicInterface || !talk.Open || input is not InputEventMouseButton { ButtonIndex: MouseButton.Left } mouse) return;
        var (x, y) = ((int)mouse.Position.X, (int)mouse.Position.Y);
        var handled = mouse.Pressed ? talk.MouseDown(x, y) : talk.MouseUp(x, y);
        if (!handled) return;
        nativePanel!.QueueRedraw();
        nativePanel.AcceptEvent();
    }

    private void PlaceClassicChatLog(Rect2 main, float scale)
    {
        if (classicChatLogCanvas is null) return;
        classicChatLogCanvas.Scale = new Vector2(scale, scale);
        classicChatLogCanvas.Position = main.Position - new Vector2(0, NativeHudGeometry.SideHeight * scale);
        classicChatLogCanvas.Size = new Vector2(NativeHudGeometry.PanelWidth, NativeHudGeometry.SideHeight);
    }

    /** Per frame: redraw while messages are on screen and when the last one expires. */
    internal void UpdateChat()
    {
        if (!ClassicInterface || !HasNativeHud) {
            UpdateDebugChat();
            return;
        }
        if (debugChat is not null) debugChat.Visible = false;
        if (chatLog?.Open == true && classicChatLogCanvas is not null) {
            classicChatLogCanvas.Visible = true;
            classicChatLogCanvas.QueueRedraw();
        }
        UpdatePartyPanel();
        var shown = playerMessages.Visible(Time.GetTicksMsec(), talk.Open).Any();
        if (shown || playerMessagesShown) classicOverlay?.QueueRedraw();
        playerMessagesShown = shown;
    }

    private void RefreshChat()
    {
        // DrawInvBelt returns while ChatFlag: the talk panel covers the belt.
        combatBeltQuickUseRow.Visible = !(ClassicInterface && HasNativeHud && talk.Open);
        nativePanel?.QueueRedraw();
        classicOverlay?.QueueRedraw();
        classicChatLogCanvas?.QueueRedraw();
        UpdateDebugChat();
    }

    private void UpdateDebugChat()
    {
        if (ClassicInterface && HasNativeHud) return;
        var now = Time.GetTicksMsec();
        var lines = playerMessages.Visible(now, talk.Open).Reverse().Select(message => message.Text).ToList();
        if (talk.Open) lines.Add($"Say: {talk.Input.Value}_");
        if (lines.Count == 0) {
            if (debugChat is not null) debugChat.Visible = false;
            return;
        }
        if (debugChat is null) {
            debugChat = new Label {
                Name = "DebugChat", MouseFilter = Control.MouseFilterEnum.Ignore, ZIndex = 5,
                VerticalAlignment = VerticalAlignment.Bottom, AutowrapMode = TextServer.AutowrapMode.WordSmart,
            };
            debugChat.AddThemeColorOverride("font_shadow_color", Colors.Black);
            AddChild(debugChat);
        }
        var size = GetViewport().GetVisibleRect().Size;
        debugChat.Position = new Vector2(12, 0);
        debugChat.Size = new Vector2(Math.Min(560, size.X - 24), Math.Max(0, PlayArea.End.Y > 0 ? PlayArea.End.Y - 8 : size.Y - 160));
        var text = string.Join('\n', lines);
        if (debugChat.Text != text) debugChat.Text = text;
        debugChat.Visible = true;
    }

    /** DrawChatBox, over the main panel. */
    private void DrawClassicTalk(CanvasItem canvas)
    {
        if (classicPainter is not { } painter) return;
        foreach (var (source, target) in TalkPanelBoxes)
            DrawNativePart(canvas, TalkPanelSheet, 0, source, target);
        painter.Palette = nativePalette;
        int width = NativeHudGeometry.PanelWidth, height = NativeHudGeometry.PanelHeight;
        var input = talk.Input;
        painter.DrawText(canvas, input.Value, new NativeUiRect(200, 10, 250, 39), NativeUiFlags.ColorWhite | NativeUiFlags.PentaCursor,
            width, height, lineHeight: 13, cursorPosition: input.Cursor, highlightBegin: input.SelectionBegin,
            highlightEnd: input.SelectionEnd, ticks: classicPentTicks);
        var others = ChatPlayers();
        for (var slot = 0; slot < NativeChatPanel.OtherPlayerSlots; slot++) {
            var position = new NativeClxAnchor(172, 84 + NativeChatPanel.ButtonPitch * slot);
            var down = talk.ButtonDown(slot);
            // The unpressed voice button is part of the panel art.
            if (talk.Whisper(slot)) {
                if (down) painter.DrawClx(canvas, TalkButtonSheet, slot == 0 ? 2 : 3, position);
            } else {
                painter.DrawClx(canvas, TalkButtonSheet, (slot == 0 ? 0 : 1) + (down ? 4 : 0), position);
            }
            if (others.TryGetValue(talk.SlotPlayer(slot), out var other))
                painter.DrawText(canvas, other.CharacterName, new NativeUiRect(246, 70 + NativeChatPanel.ButtonPitch * slot, 204, 0),
                    other.HostileMode ? NativeUiFlags.ColorRed : NativeUiFlags.ColorWhitegold, width, height);
        }
    }

    /** DrawPlrMsg on the overlay above the main panel; hidden while the chat log is open. */
    private void DrawClassicPlayerMessages(CanvasItem canvas, int width, int height)
    {
        if (classicPainter is not { } painter || chatLog?.Open == true) return;
        var rightOpen = nativeRightPanel?.Visible == true || sidePanel?.Visible == true;
        if (NativePlayerMessages.Area(width, talk.Open, nativeLeftPanel?.Visible == true, rightOpen) is not var (x, textWidth)) return;
        var metrics = painter.Metrics(12);
        var y = height - NativePlayerMessages.BottomOffset;
        foreach (var message in playerMessages.Visible(Time.GetTicksMsec(), talk.Open)) {
            var text = NativeUiTextLayout.WordWrap(message.Text, textWidth, metrics);
            var lines = 1 + text.Count(c => c == '\n');
            y -= NativePlayerMessages.LineHeight * lines;
            canvas.DrawRect(new Rect2(x - 3, y, textWidth + 6, NativePlayerMessages.LineHeight * lines), new Color(0, 0, 0, 0.5f));
            var rect = new NativeUiRect(x, y, textWidth, 0);
            painter.DrawText(canvas, text, rect, message.Style, width, height, lineHeight: NativePlayerMessages.LineHeight);
            // DrawStringWithColors: the gold prefix is drawn over the start of the first line.
            if (message.PrefixLength > 0)
                painter.DrawText(canvas, message.Text[..message.PrefixLength], rect, NativeUiFlags.ColorWhitegold, width, height,
                    lineHeight: NativePlayerMessages.LineHeight);
        }
    }

    /** DrawChatLog in the help screen's box. */
    private void DrawClassicChatLog()
    {
        if (classicChatLogCanvas is not { } canvas || classicPainter is not { } painter || chatLog is not { Open: true } log) return;
        painter.Palette = nativePalette;
        const int width = NativeHudGeometry.PanelWidth, height = 480;
        painter.DrawClx(canvas, ClassicTextBox, 0, new NativeClxAnchor(24, 327));
        canvas.DrawRect(new Rect2(27, 28, 585, 297), new Color(0, 0, 0, 0.5f));
        var header = new NativeUiRect(NativeHelp.PaddingLeft, NativeHelp.PaddingTop + NativeHelp.BlankLineHeight,
            NativeChatLog.ContentTextWidth, NativeHelp.LineHeight);
        log.ObserveDrawn();
        painter.DrawText(canvas, NativeChatLog.Title(log.MessageCounter), header,
            (log.Unread ? NativeUiFlags.ColorRed : NativeUiFlags.ColorWhitegold) | NativeUiFlags.AlignCenter, width, height);
        painter.DrawText(canvas, NativeChatLog.Clock(DateTime.Now), header, NativeUiFlags.ColorWhitegold, width, height);
        DrawClassicTextDivider(canvas, NativeHelp.HeaderHeight);
        var metrics = painter.Metrics(12);
        for (var i = 0; i < NativeHelp.NumVisibleLines; i++) {
            if (log.Visible(i) is not { } segments) break;
            var x = NativeHelp.PaddingLeft;
            var y = NativeHelp.ContentY + i * NativeHelp.LineHeight;
            foreach (var segment in segments) {
                painter.DrawText(canvas, segment.Text, new NativeUiRect(x, y, NativeChatLog.ContentTextWidth - (x - NativeHelp.PaddingLeft),
                    NativeHelp.LineHeight), segment.Color, width, height, lineHeight: NativeHelp.LineHeight);
                x += NativeUiTextLayout.LineWidth(segment.Text, metrics);
            }
        }
        painter.DrawText(canvas, NativeChatLog.Footer, new NativeUiRect(NativeHelp.PaddingLeft, NativeHelp.FooterY,
            NativeChatLog.ContentTextWidth, NativeHelp.LineHeight), NativeUiFlags.ColorWhitegold | NativeUiFlags.AlignCenter, width, height);
    }
}
