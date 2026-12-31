using Devilution.Client.PresentationAssets;
using Devilution.Client.Protocol;
using Devilution.Protocol.V1;
using Godot;

namespace Devilution.Client;

/**
 * Classic text panels: the gold split prompt (control_gold.cpp), the quest log list (quests.cpp), the "Diablo Help"
 * screen (help.cpp) and the automap caption (DrawAutomapText). The Debug interface keeps its Godot controls.
 */
public partial class HudPresentation
{
    private NativeNumberInput? classicGoldInput;
    private readonly NativeQuestLog classicQuestLog = new();
    private NativeHelp? classicHelp;
    private Control? classicHelpCanvas;
    private string[]? classicDialogueLines;

    internal NativeAutomapSession? AutomapSession { get; set; }
    internal NativeQuestLog ClassicQuestLog => classicQuestLog;
    internal bool ClassicHelpOpen => classicHelp?.Open == true;
    internal NativeNumberInput? ClassicGoldInput => classicGoldInput;
    private bool ClassicQuestLogOpen => ClassicInterface && nativeQuestLog?.IsVisibleInTree() == true;

    private void BuildClassicText()
    {
        nativeGoldSplit!.Draw += DrawClassicGoldSplit;
        nativeQuestLog!.Draw += DrawClassicQuestLog;
        nativeQuestLog.GuiInput += ClassicQuestLogInput;
        nativeQuestLog.VisibilityChanged += () => {
            if (!ClassicInterface || !nativeQuestLog.Visible) return;
            foreach (var child in nativeQuestLog.GetChildren())
                if (child is CanvasItem item) item.Visible = false;
            nativeQuestLog.MouseFilter = Control.MouseFilterEnum.Stop;
            classicQuestLog.Start(nativeTownQuests);
        };
        nativeDialogueText!.GetParent<Control>().Draw += DrawClassicDialogue;
        nativeCharacterSheet!.Draw += DrawClassicCharacterSheet;
        nativeCharacterSheet.VisibilityChanged += StopInspectingWithCharacterSheet;
        nativeCharacterSheet.VisibilityChanged += () => {
            if (!ClassicInterface || !nativeCharacterSheet.Visible) return;
            foreach (var child in nativeCharacterSheet.GetChildren())
                if (child is Label label) label.Visible = false;
        };
        classicHelpCanvas = new Control {
            Name = "ClassicHelp", Visible = false, ZIndex = 7, MouseFilter = Control.MouseFilterEnum.Ignore,
            TextureFilter = CanvasItem.TextureFilterEnum.Nearest,
        };
        classicHelpCanvas.Draw += DrawClassicHelp;
        AddChild(classicHelpCanvas);
    }

    /** OpenGoldDrop(invIndex, max) for Classic: the native prompt replaces the Godot field and buttons. */
    private void OpenClassicGoldSplit(int max)
    {
        classicGoldInput = new NativeNumberInput(max);
        foreach (var child in nativeGoldSplit!.GetChildren())
            if (child is CanvasItem item) item.Visible = false;
        nativeGoldSplit.QueueRedraw();
    }

    /** DrawGoldSplit, relative to the golddrop box whose bottom-left is Inventory + (30, 178). */
    private void DrawClassicGoldSplit()
    {
        if (!ClassicInterface || classicPainter is not { } painter || classicGoldInput is not { } input || nativeGoldSplit is not { } box)
            return;
        painter.Palette = nativePalette;
        var top = 178 - (int)box.Size.Y + 1;
        int width = NativeHudGeometry.SideWidth, height = NativeHudGeometry.SideHeight;
        var wrapped = NativeUiTextLayout.WordWrap(NativeNumberInput.GoldSplitPrompt(input.Max), 200, painter.Metrics(12));
        painter.DrawText(box, wrapped, new NativeUiRect(31, 75 - top, 200, 50), NativeUiFlags.ColorWhitegold | NativeUiFlags.AlignCenter,
            width, height, lineHeight: 17);
        painter.DrawText(box, input.Text, new NativeUiRect(37, 128 - top, width - 67, height - 128),
            NativeUiFlags.ColorWhite | NativeUiFlags.PentaCursor, width, height, cursorPosition: input.Cursor, ticks: classicPentTicks);
    }

    /** control_drop_gold and the number input: Enter splits a non-zero amount, Escape closes. */
    private bool HandleClassicGoldKey(InputEventKey key)
    {
        if (classicGoldInput is not { } input || nativeGoldSplit?.Visible != true) return false;
        if (currentPlayer is not { Life: > 0 }) {
            CloseNativeGoldSplit();
            return true;
        }
        switch (key.Keycode) {
        case Key.Enter or Key.KpEnter:
            if (key.Echo) return true;
            if (input.Value != 0 && nativeGoldItem is { } source && currentClientConnected) {
                ClearSelectedItem();
                SplitGoldRequested?.Invoke(source, (uint)input.Value);
            }
            CloseNativeGoldSplit();
            return true;
        case Key.Escape: return false;
        case Key.Backspace: input.Backspace(); break;
        case Key.Delete: input.Delete(); break;
        case Key.Left: input.Left(); break;
        case Key.Right: input.Right(); break;
        case Key.Home: input.Home(); break;
        case Key.End: input.End(); break;
        default:
            if (key.Unicode is >= '0' and <= '9') input.Type(((char)key.Unicode).ToString());
            break;
        }
        nativeGoldSplit.QueueRedraw();
        // The text input owns every other key while the prompt is open.
        return true;
    }

    /** LoadText: the quest text word-wrapped at 543 pixels in the 30 pixel font; the Godot label is hidden. */
    private void PrepareClassicDialogue(string text)
    {
        classicDialogueLines = ClassicInterface && classicPainter is { } painter
            ? NativeUiTextLayout.WordWrap(text, NativeQuestTextScroll.TextArea.Width, painter.Metrics(30)).Split('\n') : null;
        nativeDialogueText!.Visible = classicDialogueLines is null;
        nativeDialogueText.GetParent<Control>().QueueRedraw();
    }

    /** DrawQTextContent: FontSize30 | ColorGold lines, 38 pixels apart, inside the clipped text window. */
    private void DrawClassicDialogue()
    {
        if (!ClassicInterface || classicPainter is not { } painter || classicDialogueLines is not { } lines
            || nativeDialogueText is not { } text) return;
        painter.Palette = nativePalette;
        var window = text.GetParent<Control>();
        var top = (int)text.Position.Y;
        var area = NativeQuestTextScroll.TextArea;
        for (var i = 0; i < lines.Length; i++) {
            var y = top + i * NativeQuestTextScroll.LineHeight;
            if (lines[i].Length == 0 || y + NativeQuestTextScroll.LineHeight <= 0 || y >= area.Height) continue;
            painter.DrawText(window, lines[i], new NativeUiRect(0, y, area.Width, NativeQuestTextScroll.LineHeight),
                NativeUiFlags.FontSize30 | NativeUiFlags.ColorGold, area.Width, area.Height);
        }
    }

    /** DrawChr's values with the native colours over the data/char art. */
    private void DrawClassicCharacterSheet()
    {
        if (!ClassicInterface || classicPainter is not { } painter || nativeCharacterSheet is not { } board
            || SheetPlayer is not { } player) return;
        painter.Palette = nativePalette;
        var className = player.CharacterClassId switch { 0 => "Warrior", 1 => "Rogue", 2 => "Sorcerer", _ => "" };
        var next = player.CharacterLevel >= 50 ? null : nativeUi?.Catalog?.NextLevelExperience(player.CharacterLevel);
        foreach (var value in NativeCharacterPanelText.Values(player, className, next is { } experience ? (ulong)experience : null))
            painter.DrawText(board, value.Text, value.Rect, value.Flags, NativeHudGeometry.SideWidth, NativeHudGeometry.SideHeight);
    }

    /** DrawQuestLog's list over the data/quest art. */
    private void DrawClassicQuestLog()
    {
        if (!ClassicInterface || classicPainter is not { } painter || nativeQuestLog is not { } board) return;
        painter.Palette = nativePalette;
        var metrics = painter.Metrics(12);
        var frame = NativeMenuAnimation.PentSpinFrame(classicPentTicks);
        for (var i = 0; i < classicQuestLog.Entries.Count; i++) {
            var quest = classicQuestLog.Entries[i];
            var title = nativeUi?.Catalog?.QuestTitle(quest.QuestId) ?? $"Quest {quest.QuestId}";
            var y = classicQuestLog.EntryY(i);
            // PrintQLString centres the title in 257 pixels and marks the selection with two pentagrams.
            var lineWidth = NativeUiTextLayout.LineWidth(title, metrics);
            var x = NativeQuestLog.InnerPanel.X + Math.Max((257 - lineWidth) / 2, 0);
            var marked = i == classicQuestLog.SelectedQuest;
            if (marked) painter.DrawClx(board, NativeMenuArt.PentSpn2, frame, new NativeClxAnchor(x - 20, y + 13));
            painter.DrawText(board, title, new NativeUiRect(x, y, 257, 0),
                i >= classicQuestLog.FirstFinishedQuest ? NativeUiFlags.ColorWhitegold : NativeUiFlags.ColorWhite,
                NativeHudGeometry.SideWidth, NativeHudGeometry.SideHeight);
            if (marked) painter.DrawClx(board, NativeMenuArt.PentSpn2, frame, new NativeClxAnchor(x + lineWidth + 7, y + 13));
        }
    }

    private ulong classicPentTicks;
    private int classicPentFrame = -1;
    private Vector2? classicQuestMouse;

    /**
     * Once per frame: the pentagram selectors and the gold prompt's cursor redraw only when their frame changes, and
     * the quest log follows the mouse (DrawQuestLog's QuestLogMouseToEntry) only when it moves.
     */
    private void AnimateClassicText()
    {
        if (!ClassicInterface) return;
        classicPentTicks = Time.GetTicksMsec();
        var frame = NativeMenuAnimation.PentSpinFrame(classicPentTicks);
        var spun = frame != classicPentFrame;
        classicPentFrame = frame;
        if (ClassicStoreActive && classicStore.IsOpen && (classicStore.Rescroll() | spun)) nativeTownStore!.QueueRedraw();
        if (spun && classicGoldInput is not null && nativeGoldSplit?.IsVisibleInTree() == true) nativeGoldSplit.QueueRedraw();
        if (!ClassicQuestLogOpen) {
            classicQuestMouse = null;
            return;
        }
        var mouse = ClientPointer.In(nativeQuestLog!);
        if (mouse != classicQuestMouse) {
            classicQuestMouse = mouse;
            if (classicQuestLog.MouseToEntry((int)Math.Floor(mouse.X), (int)Math.Floor(mouse.Y)) is >= 0 and var hovered
                && hovered != classicQuestLog.SelectedQuest) {
                classicQuestLog.SelectedQuest = hovered;
                spun = true;
            }
        }
        if (spun) nativeQuestLog.QueueRedraw();
    }

    private void ClassicQuestLogInput(InputEvent input)
    {
        if (!ClassicQuestLogOpen) return;
        if (input is not InputEventMouseButton { ButtonIndex: MouseButton.Left, Pressed: true } click) return;
        // QuestlogESC: a click on an active quest enters it.
        if (classicQuestLog.MouseToEntry((int)Math.Floor(click.Position.X), (int)Math.Floor(click.Position.Y)) >= 0) EnterClassicQuestLog();
        nativeQuestLog!.AcceptEvent();
    }

    /** QuestlogEnter: plays MenuSelect, opens the quest's text and closes the log. */
    private void EnterClassicQuestLog()
    {
        InterfaceCue?.Invoke(NativeInterfaceCue.Select);
        var quest = classicQuestLog.Enter();
        if (nativeLeftPanel!.Visible) {
            nativeQuestLog!.Hide();
            if (nativeCharacterSheet?.Visible != true) nativeLeftPanel.Hide();
            layoutDirty = true;
        }
        if (quest is not null && NativeTownDialogue.Speech(quest.MessageId) is { } speech) PlayNativeTownTopic(speech);
    }

    /** HelpKeyPressed for Classic: toggles the help screen. */
    internal void ToggleClassicHelp()
    {
        if (classicHelpCanvas is null || classicPainter is null) return;
        if (classicHelp?.Open == true) {
            CloseClassicHelp();
            return;
        }
        var metrics = classicPainter.Metrics(12);
        classicHelp ??= new NativeHelp(text => NativeUiTextLayout.WordWrap(text, NativeHelp.ContentTextWidth, metrics));
        ClosePanelsForHelp();
        CloseChatLog();
        classicHelp.Display();
        classicHelpCanvas.Show();
        layoutDirty = true;
    }

    private void CloseClassicHelp()
    {
        classicHelp?.Close();
        classicHelpCanvas?.Hide();
    }

    private void PlaceClassicHelp(Rect2 main, float scale)
    {
        if (classicHelpCanvas is null) return;
        classicHelpCanvas.Scale = new Vector2(scale, scale);
        classicHelpCanvas.Position = main.Position - new Vector2(0, NativeHudGeometry.SideHeight * scale);
        classicHelpCanvas.Size = new Vector2(NativeHudGeometry.PanelWidth, NativeHudGeometry.SideHeight);
    }

    /** DrawHelp. */
    private void DrawClassicHelp()
    {
        if (classicHelpCanvas is not { } canvas || classicPainter is not { } painter || classicHelp is not { Open: true } help) return;
        painter.Palette = nativePalette;
        const int width = NativeHudGeometry.PanelWidth, height = 480;
        painter.DrawClx(canvas, ClassicTextBox, 0, new NativeClxAnchor(24, 327));
        canvas.DrawRect(new Rect2(27, 28, 585, 297), new Color(0, 0, 0, 0.5f));
        painter.DrawText(canvas, NativeHelp.Title, new NativeUiRect(NativeHelp.PaddingLeft, NativeHelp.PaddingTop + NativeHelp.BlankLineHeight,
            NativeHelp.ContentTextWidth, NativeHelp.LineHeight), NativeUiFlags.ColorWhitegold | NativeUiFlags.AlignCenter, width, height);
        DrawClassicTextDivider(canvas, NativeHelp.HeaderHeight);
        for (var i = 0; i < NativeHelp.NumVisibleLines; i++) {
            if (help.Visible(i) is not { } line) continue;
            painter.DrawText(canvas, line.Text, new NativeUiRect(NativeHelp.PaddingLeft, NativeHelp.ContentY + i * NativeHelp.LineHeight,
                NativeHelp.ContentTextWidth, NativeHelp.LineHeight), line.Heading ? NativeUiFlags.ColorBlue : NativeUiFlags.ColorWhite,
                width, height, lineHeight: NativeHelp.LineHeight);
        }
        painter.DrawText(canvas, NativeHelp.Footer, new NativeUiRect(NativeHelp.PaddingLeft, NativeHelp.FooterY, NativeHelp.ContentTextWidth,
            NativeHelp.LineHeight), NativeUiFlags.ColorWhitegold | NativeUiFlags.AlignCenter, width, height);
        // DrawHelpSlider.
        const int x = NativeHelp.SliderX;
        painter.DrawClx(canvas, ClassicTextSlider, 11, new NativeClxAnchor(x, NativeHelp.SliderStart));
        var (trackEnd, thumb) = help.Slider();
        for (var y = NativeHelp.SliderStart + 12; y < trackEnd; y += 12)
            painter.DrawClx(canvas, ClassicTextSlider, 13, new NativeClxAnchor(x, y));
        painter.DrawClx(canvas, ClassicTextSlider, 10, new NativeClxAnchor(x, trackEnd));
        painter.DrawClx(canvas, ClassicTextSlider, 12, new NativeClxAnchor(x, thumb));
    }

    /** DrawSLine at full width. */
    private void DrawClassicTextDivider(Control canvas, int y)
    {
        if (nativeUi?.Frame(ClassicTextBox, 0, nativePalette) is not { } texture) return;
        var boxTop = 327 - texture.GetHeight() + 1;
        canvas.DrawTextureRectRegion(texture, new Rect2(26, y, 587, 3), new Rect2(2, 25 - boxTop, 587, 3));
    }

    /**
     * PressKey and the mouse wheel for the Classic text panels, in the native order: the gold prompt, the store,
     * the quest log, then help. Returns true when the input was consumed.
     */
    /** control_drop_gold: the open gold prompt takes every key but Esc, ahead of the game's key bindings. */
    internal bool HandleClassicGoldInput(InputEvent input)
        => ClassicInterface && HasNativeHud && Visible && input is InputEventKey { Pressed: true } key && HandleClassicGoldKey(key);

    internal bool HandleClassicTextInput(InputEvent input)
    {
        if (!ClassicInterface || !HasNativeHud || !Visible) return false;
        if (input is InputEventKey { Pressed: true } key) {
            if (HandleClassicGoldKey(key)) return true;
            if (HandleClassicStoreKey(key)) return true;
            if (ClassicQuestLogOpen) {
                switch (key.Keycode) {
                case Key.Up: if (classicQuestLog.Up()) InterfaceCue?.Invoke(NativeInterfaceCue.Focus); return true;
                case Key.Down: if (classicQuestLog.Down()) InterfaceCue?.Invoke(NativeInterfaceCue.Focus); return true;
                case Key.Enter or Key.KpEnter when !key.AltPressed && !key.Echo: EnterClassicQuestLog(); return true;
                }
            }
            if (ClassicHelpOpen) {
                switch (key.Keycode) {
                case Key.Up: classicHelp!.ScrollUp(); classicHelpCanvas!.QueueRedraw(); return true;
                case Key.Down: classicHelp!.ScrollDown(); classicHelpCanvas!.QueueRedraw(); return true;
                }
            }
            return HandleChatLogKey(key.Keycode);
        }
        if (input is not InputEventMouseButton { Pressed: true } wheel
            || wheel.ButtonIndex is not (MouseButton.WheelUp or MouseButton.WheelDown)) return false;
        var up = wheel.ButtonIndex == MouseButton.WheelUp;
        if (ClassicStoreActive && classicStore.IsOpen) {
            InterfaceCue?.Invoke(NativeInterfaceCue.Focus);
            if (up) classicStore.StoreUp();
            else classicStore.StoreDown();
            nativeTownStore!.QueueRedraw();
            return true;
        }
        if (ClassicQuestLogOpen) {
            if (up ? classicQuestLog.Up() : classicQuestLog.Down()) InterfaceCue?.Invoke(NativeInterfaceCue.Focus);
            return true;
        }
        if (ClassicHelpOpen) {
            if (up) classicHelp!.ScrollUp();
            else classicHelp!.ScrollDown();
            classicHelpCanvas!.QueueRedraw();
            return true;
        }
        if (HandleChatLogKey(up ? Key.Up : Key.Down)) return true;
        if (currentPlayer?.StashOpen != true || classicStashBoard?.IsVisibleInTree() != true) return false;
        // Stash.PreviousPage and NextPage.
        classicStashPage = up ? NativeInvSlots.PreviousPage(classicStashPage, 1) : NativeInvSlots.NextPage(classicStashPage, 1);
        classicStashBoard.QueueRedraw();
        return true;
    }

    /** DrawAutomapText on the automap canvas, at the screen's top-left. */
    private void DrawClassicAutomapText(Control canvas, PlayerSnapshot local, float scale)
    {
        if (classicPainter is not { } painter) return;
        painter.Palette = nativePalette;
        var lines = NativeAutomapText.Lines(MultiplayerSession, AutomapSession, local.LevelId,
            nativeWorldSnapshot?.Difficulty ?? GameDifficulty.Normal);
        var width = (int)(canvas.Size.X / scale);
        var height = (int)(canvas.Size.Y / scale);
        canvas.DrawSetTransform(Vector2.Zero, 0, new Vector2(scale, scale));
        for (var i = 0; i < lines.Count; i++)
            painter.DrawText(canvas, lines[i], new NativeUiRect(NativeAutomapText.X, NativeAutomapText.Y + i * NativeAutomapText.LineStep,
                width - NativeAutomapText.X, 0), NativeUiFlags.ColorWhite, width, height);
        canvas.DrawSetTransform(Vector2.Zero, 0, Vector2.One);
    }
}
