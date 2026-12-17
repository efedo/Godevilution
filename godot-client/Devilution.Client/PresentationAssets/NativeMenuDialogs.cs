namespace Devilution.Client.PresentationAssets;

/** Element sets of the native OK and yes/no dialogs, ready for NativeMenuNavigation. */
internal sealed record NativeMenuDialog(IReadOnlyList<NativeMenuElement> Elements, bool ItemsWraps, bool PlaysMenuSounds);

/** ok_dialog.cpp (UiSelOkDialog), yes_no_dialog.cpp (UiSelHeroYesNoDialog) and dialogs.cpp (UiOkDialog). */
internal static class NativeMenuDialogs
{
    internal const int MessageWidth = 400;
    private const int MessageBytes = 255;
    private const NativeUiFlags TitleFlags = NativeUiFlags.AlignCenter | NativeUiFlags.FontSize30 | NativeUiFlags.ColorUiSilver;
    private const NativeUiFlags BodyFlags = NativeUiFlags.FontSize24 | NativeUiFlags.ColorUiSilver;
    private const NativeUiFlags ChoiceFlags = NativeUiFlags.AlignCenter | NativeUiFlags.FontSize30 | NativeUiFlags.ColorUiGold;

    /** The body is word wrapped at 400 pixels in font 24 and kept to the 256-byte native buffer. */
    internal static string WrapBody(string body, NativeUiGlyphMetrics font24)
        => NativeTextInputState.TruncateUtf8(NativeUiTextLayout.WordWrap(body, MessageWidth, font24), MessageBytes);

    /** UiSelOkDialog: background is ui_art/mainmenu (or swmmenu) when requested, otherwise black. */
    internal static NativeMenuDialog SelOk(string? title, string wrappedBody, string? backgroundSheet, bool hasWidescreen,
        string okText = "OK")
    {
        var elements = new List<NativeMenuElement>();
        if (backgroundSheet is not null)
            elements.AddRange(NativeMenuCanvasLayout.Background(backgroundSheet, hasWidescreen));
        elements.Add(NativeMenuCanvasLayout.AddLogo());
        if (title is not null) {
            elements.Add(new NativeMenuArtText(title, new(24, 161, 590, 35), TitleFlags, 3));
            elements.Add(new NativeMenuArtText(wrappedBody, new(140, 210, 560, 168), BodyFlags));
        } else {
            elements.Add(new NativeMenuArtText(wrappedBody, new(140, 197, 560, 168), BodyFlags));
        }
        elements.Add(new NativeMenuList([new(okText, 0)], 1, 230, 390, 180, 35, ChoiceFlags));
        return new(elements, ItemsWraps: false, PlaysMenuSounds: true);
    }

    /** UiSelHeroYesNoDialog: Yes has value 0 and No value 1; the list wraps. */
    internal static NativeMenuDialog SelYesNo(string title, string wrappedBody, string yesText = "Yes", string noText = "No")
    {
        var elements = new List<NativeMenuElement> {
            NativeMenuCanvasLayout.AddLogo(),
            new NativeMenuArtText(title, new(24, 161, 590, 35), TitleFlags, 3),
            new NativeMenuArtText(wrappedBody, new(120, 236, MessageWidth, 168), BodyFlags),
            new NativeMenuList([new(yesText, 0), new(noText, 1)], 2, 230, 390, 180, 35, ChoiceFlags),
        };
        return new(elements, ItemsWraps: true, PlaysMenuSounds: true);
    }

    /** SelyesnoSelect: true when the chosen item has value 0. */
    internal static bool YesNoValue(NativeMenuList list, int selected) => list.Items[selected].Value == 0;

    /** LoadDialogSprite: small popups without a caption, large ones with it; red variants for errors. */
    internal static string PopupSheet(bool hasCaption, bool error, bool hasDvlLrpopup) => (hasCaption, error) switch {
        (false, true) => "ui_art/srpopup",
        (false, false) => "ui_art/spopup",
        (true, true) => hasDvlLrpopup ? "ui_art/dvl_lrpopup" : "ui_art/lrpopup",
        (true, false) => "ui_art/lpopup",
    };

    /** Text width of a popup: the sprite width minus 40. */
    internal static int PopupTextWidth(int popupWidth) => popupWidth - 40;

    /**
     * UiOkDialog Init: the popup sprite, dialog text, optional yellow caption and the OK button.
     * The loop ends on any Select or Back action and plays no menu sound.
     */
    internal static NativeMenuDialog OkPopup(string? caption, string wrappedText, string popupSheet, int popupWidth,
        int popupHeight, Action close, string okText = "OK")
    {
        var textWidth = PopupTextWidth(popupWidth);
        var w = NativeMenuButton.DialogButtonWidth;
        var h = NativeMenuButton.DialogButtonHeight;
        var elements = new List<NativeMenuElement>();
        if (string.IsNullOrEmpty(caption)) {
            elements.Add(new NativeMenuImage(popupSheet, new(180, 168, popupWidth, popupHeight)));
            elements.Add(new NativeMenuDialogText(wrappedText, new(200, 211, textWidth, 80), NativeUiFlags.AlignCenter | NativeUiFlags.ColorDialogWhite));
            elements.Add(new NativeMenuButton(okText, close, new(265, 265, w, h)));
        } else {
            elements.Add(new NativeMenuImage(popupSheet, new(127, 100, popupWidth, popupHeight)));
            elements.Add(new NativeMenuDialogText(caption, new(147, 110, textWidth, 20), NativeUiFlags.AlignCenter | NativeUiFlags.ColorYellow));
            elements.Add(new NativeMenuDialogText(wrappedText, new(147, 141, textWidth, 190), NativeUiFlags.AlignCenter | NativeUiFlags.ColorDialogWhite));
            elements.Add(new NativeMenuButton(okText, close, new(264, 335, w, h)));
        }
        return new(elements, ItemsWraps: false, PlaysMenuSounds: false);
    }
}

/** Native art a menu element needs. Missing art is reported, never replaced by a fallback here. */
internal static class NativeMenuArt
{
    internal const string ScrollBarBackground = "ui_art/sb_bg";
    internal const string ScrollBarThumb = "ui_art/sb_thumb";
    internal const string ScrollBarArrow = "ui_art/sb_arrow";
    internal const string ButtonClx = "ui_art/dvl_but_sml";
    internal const string ButtonPcx = "ui_art/but_sml";
    internal const string PentSpn2 = "data/pentspn2";

    internal static string FontSheet(NativeUiFlags flags) => $"fonts/{NativeUiFonts.Size(flags)}-00";

    /** frameCount returns 0 for a missing sheet. The result names every missing sheet once. */
    internal static IReadOnlyList<string> Missing(IEnumerable<NativeMenuElement> elements, Func<string, int> frameCount)
    {
        var missing = new List<string>();
        void Require(string sheet, int frames)
        {
            if (frameCount(sheet) < frames && !missing.Contains(sheet)) missing.Add(sheet);
        }
        foreach (var element in elements) {
            switch (element) {
            case NativeMenuImage image:
                Require(image.Sheet, Math.Max(image.Frames, image.Frame + 1));
                break;
            case NativeMenuArtText text:
                Require(FontSheet(text.Flags), 256);
                if (NativeUiFonts.Has(text.Flags, NativeUiFlags.PentaCursor)) Require(PentSpn2, NativeMenuAnimation.PentSpinFrames);
                break;
            case NativeMenuDialogText text:
                Require(FontSheet(text.DrawFlags), 256);
                break;
            case NativeMenuArtTextButton button:
                Require(FontSheet(button.Flags), 256);
                break;
            case NativeMenuButton:
                if (frameCount(ButtonClx) < 2 && frameCount(ButtonPcx) < 15 && !missing.Contains(ButtonClx))
                    missing.Add(ButtonClx);
                Require(FontSheet(NativeMenuButton.TextFlags), 256);
                break;
            case NativeMenuList list:
                Require(NativeMenuAnimation.FocusSheet(list.ItemHeight), NativeMenuAnimation.FocusFrames);
                Require(FontSheet(list.Flags), 256);
                break;
            case NativeMenuEdit edit:
                Require(NativeMenuAnimation.FocusSheet(edit.Rect.Height), NativeMenuAnimation.FocusFrames);
                Require(FontSheet(edit.Flags), 256);
                break;
            case NativeMenuScrollbar:
                Require(ScrollBarBackground, 1);
                Require(ScrollBarThumb, 1);
                Require(ScrollBarArrow, 4);
                break;
            }
        }
        return missing;
    }

    internal static IReadOnlyList<string> MissingGameMenu(Func<string, int> frameCount)
    {
        var missing = new List<string>();
        foreach (var (sheet, frames) in new[] {
            (NativeGameMenu.LogoSheet, 1), (NativeGameMenu.SpinnerSheet, NativeMenuAnimation.PentSpinFrames),
            (NativeGameMenu.OptionBarSheet, 1), (NativeGameMenu.OptionMarkerSheet, 1), ("fonts/46-00", 256),
        })
            if (frameCount(sheet) < frames) missing.Add(sheet);
        return missing;
    }
}
