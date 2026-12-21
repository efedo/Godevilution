using Devilution.Client.PresentationAssets;
using Devilution.Client.Protocol;
using Godot;

namespace Devilution.Client;

public partial class HudPresentation
{
    private long nativeTextStarted;
    private double? nativeTextDuration;
    private bool nativeShopBehindDialogue;
    private NativeTownSpeech? nativeTopicNarration;
    internal NativeTownSpeech? NativeTopicNarration => nativeTopicNarration;
    internal Func<string, double?>? NativeSpeechDuration;
    internal event Action<string>? NativeSpeakTopicSelected;

    private void BuildNativeDialogue()
    {
        var panel = new Control {
            Name = "NativeDialogue", Size = new Vector2(591, 303), Visible = false, ZIndex = 8,
            TextureFilter = CanvasItem.TextureFilterEnum.Nearest,
        };
        nativeDialogue = panel;
        panel.VisibilityChanged += () => {
            if (panel.Visible) return;
            if (nativeShopBehindDialogue) {
                nativeShopBehindDialogue = false;
                nativeTownStore?.Show();
                layoutDirty = true;
                hudChanges.Invalidate();
            }
            nativeTopicNarration = null;
            NativeDialogueDismissed?.Invoke();
        };
        // A press on the text box stops the text like a press elsewhere; the store behind it comes back on Hide.
        panel.GuiInput += input => {
            if (input is not InputEventMouseButton click || !NativeQuestTextScroll.ClickStops((int)click.ButtonIndex, click.Pressed))
                return;
            panel.AcceptEvent();
            panel.Hide();
        };
        panel.Draw += () => {
            DrawNativeFrame(panel, "data/textbox", 0, Vector2.Zero);
            panel.DrawRect(new Rect2(3, 3, 585, 297), new Color(0, 0, 0, 0.5f));
        };

        var window = new Control { ClipContents = true, MouseFilter = Control.MouseFilterEnum.Ignore };
        Place(window, NativeQuestTextScroll.TextArea);
        panel.AddChild(window);
        var text = new Label {
            Name = "NativeDialogueText", AutowrapMode = TextServer.AutowrapMode.WordSmart, ClipText = true,
            MouseFilter = Control.MouseFilterEnum.Ignore, Modulate = new Color("f0cc70"),
        };
        nativeDialogueText = text;
        text.AddThemeFontSizeOverride("font_size", 30);
        text.AddThemeConstantOverride("line_spacing", 0);
        Place(text, new(0, 0, NativeQuestTextScroll.TextArea.Width, 0));
        window.AddChild(text);
        // Native closes quest text on a click anywhere. Keep a named click target for the capture driver.
        var close = new Button { Name = "CloseNativeDialogue", Flat = true, TooltipText = Tip("Close dialogue"),
            FocusMode = Control.FocusModeEnum.None };
        Place(close, new(240, 282, 111, 16));
        close.Pressed += panel.Hide;
        panel.AddChild(close);
        AddChild(panel);
    }

    private void ShowNativeDialogue(string text, double? duration = null, NativeTownSpeech? topic = null)
    {
        if (nativeDialogue is null) return;
        if (nativeTownStore?.Visible == true) {
            nativeShopBehindDialogue = true;
            nativeTownStore.Hide();
        }
        nativeTopicNarration = topic;
        nativeDialogueText!.Text = text;
        PrepareClassicDialogue(text);
        if (nativeUi?.Font(30, nativePalette) is { } font)
            nativeDialogueText.AddThemeFontOverride("font", font);
        nativeDialogueText.Position = new Vector2(0, NativeQuestTextScroll.TextArea.Height);
        nativeTextStarted = System.Environment.TickCount64;
        nativeTextDuration = duration;
        nativeDialogue.Show();
        layoutDirty = true;
    }

    internal bool NativeQuestTextOpen => nativeDialogue?.IsVisibleInTree() == true;

    internal bool NativeDialogueTextPaints => nativeDialogue?.IsVisibleInTree() == true
        && nativeDialogueText is { } text && NativeQuestTextScroll.HasVisibleText((int)text.Position.Y, NativeDialogueLineCount(text));

    private int NativeDialogueLineCount(Label text) => ClassicInterface && classicDialogueLines is { } lines ? lines.Length : text.GetLineCount();

    private void UpdateNativeDialogueScroll()
    {
        if (nativeDialogue?.IsVisibleInTree() != true || nativeDialogueText is not { } text) return;
        var lines = Math.Max(1, NativeDialogueLineCount(text));
        var size = new Vector2(NativeQuestTextScroll.TextArea.Width, lines * NativeQuestTextScroll.LineHeight);
        if (text.Size != size) text.Size = size;
        var delay = NativeQuestTextScroll.MillisecondsPerPixel(lines, nativeTextDuration);
        var top = NativeQuestTextScroll.Top(System.Environment.TickCount64 - nativeTextStarted, delay);
        if (NativeQuestTextScroll.Finished(top, lines)) nativeDialogue.Hide();
        else if (top != text.Position.Y) {
            text.Position = new Vector2(0, top);
            if (ClassicInterface) text.GetParent<Control>().QueueRedraw();
        }
    }

    private void PlayNativeTownTopic(NativeTownSpeech speech)
    {
        NativeSpeakTopicSelected?.Invoke(speech.Symbol);
        if (speech.Scroll)
            ShowNativeDialogue(speech.Text, NativeSpeechDuration?.Invoke(speech.Symbol), speech);
    }
}
