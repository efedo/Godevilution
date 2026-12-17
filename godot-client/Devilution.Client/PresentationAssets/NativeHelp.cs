namespace Devilution.Client.PresentationAssets;

/** help.cpp: the "Diablo Help" text, wrapped at 565 pixels, and its paging. */
internal sealed class NativeHelp
{
    internal const int PaddingTop = 32, PaddingLeft = 32, PanelHeight = 297, ContentTextWidth = 565;
    internal const int LineHeight = 14, BlankLineHeight = 12, DividerLineMarginY = BlankLineHeight / 2;
    internal const int HeaderHeight = PaddingTop + LineHeight + 2 * BlankLineHeight + DividerLineMarginY;
    internal const int ContentPaddingY = BlankLineHeight;
    internal const int ContentsTextHeight = PanelHeight - HeaderHeight - DividerLineMarginY - 2 * ContentPaddingY - BlankLineHeight;
    internal const int NumVisibleLines = (ContentsTextHeight - 1) / LineHeight + 1;
    internal const int ContentY = HeaderHeight + DividerLineMarginY + ContentPaddingY;
    internal const int FooterY = ContentY + ContentsTextHeight + ContentPaddingY + BlankLineHeight;
    internal const int SliderX = ContentTextWidth + 36, SliderStart = HeaderHeight + LineHeight + 3, SliderEnd = PaddingTop + PanelHeight - 12;
    internal const string Title = "Diablo Help", Footer = "Press ESC to end or the arrow keys to scroll.";

    internal static readonly string[] Text = [
        "$Keyboard Shortcuts:",
        "F1:    Open Help Screen",
        "Esc:   Display Main Menu",
        "Tab:   Display Auto-map",
        "Space: Hide all info screens",
        "S: Open Speedbook",
        "B: Open Spellbook",
        "I: Open Inventory screen",
        "C: Open Character screen",
        "Q: Open Quest log",
        "F: Reduce screen brightness",
        "G: Increase screen brightness",
        "Z: Zoom Game Screen",
        "+ / -: Zoom Automap",
        "1 - 8: Use Belt item",
        "F5, F6, F7, F8:     Set hotkey for skill or spell",
        "Shift + Left Mouse Button: Attack without moving",
        "Shift + Left Mouse Button (on character screen): Assign all stat points",
        "Shift + Left Mouse Button (on inventory): Move item to belt or equip/unequip item",
        "Shift + Left Mouse Button (on belt): Move item to inventory",
        "",
        "$Movement:",
        "If you hold the mouse button down while moving, the character will continue to move in that direction.",
        "",
        "$Combat:",
        "Holding down the shift key and then left-clicking allows the character to attack without moving.",
        "",
        "$Auto-map:",
        "To access the auto-map, click the 'MAP' button on the Information Bar or press 'TAB' on the keyboard. Zooming in and out of the map is done with the + and - keys. Scrolling the map uses the arrow keys.",
        "",
        "$Picking up Objects:",
        "Useable items that are small in size, such as potions or scrolls, are automatically placed in your 'belt' located at the top of the Interface bar . When an item is placed in the belt, a small number appears in that box. Items may be used by either pressing the corresponding number or right-clicking on the item.",
        "",
        "$Gold:",
        "You can select a specific amount of gold to drop by right-clicking on a pile of gold in your inventory.",
        "",
        "$Skills & Spells:",
        "You can access your list of skills and spells by left-clicking on the 'SPELLS' button in the interface bar. Memorized spells and those available through staffs are listed here. Left-clicking on the spell you wish to cast will ready the spell. A readied spell may be cast by simply right-clicking in the play area.",
        "",
        "$Using the Speedbook for Spells:",
        "Left-clicking on the 'readied spell' button will open the 'Speedbook' which allows you to select a skill or spell for immediate use. To use a readied skill or spell, simply right-click in the main play area.",
        "Shift + Left-clicking on the 'select current spell' button will clear the readied spell.",
        "",
        "$Setting Spell Hotkeys:",
        "You can assign up to four Hotkeys for skills, spells or scrolls. Start by opening the 'speedbook' as described in the section above. Press the F5, F6, F7 or F8 keys after highlighting the spell you wish to assign.",
        "",
        "$Spell Books:",
        "Reading more than one book increases your knowledge of that spell, allowing you to cast the spell more effectively."
    ];

    private readonly List<string> lines = [];

    /** InitHelp: every paragraph word-wrapped at ContentTextWidth and split into lines. */
    internal NativeHelp(Func<string, string> wrap)
    {
        foreach (var paragraph in Text)
            lines.AddRange(wrap(paragraph).Split('\n'));
    }

    internal IReadOnlyList<string> Lines => lines;
    internal int SkipLines { get; private set; }
    internal bool Open { get; private set; }

    /** DisplayHelp. */
    internal void Display()
    {
        SkipLines = 0;
        Open = true;
    }

    internal void Close() => Open = false;

    internal void ScrollUp()
    {
        if (SkipLines > 0) SkipLines--;
    }

    internal void ScrollDown()
    {
        if (SkipLines + NumVisibleLines < lines.Count) SkipLines++;
    }

    /** The visible line i: its text without the heading marker, and whether it is a blue "$" heading. */
    internal (string Text, bool Heading)? Visible(int i)
    {
        var index = i + SkipLines;
        if (index >= lines.Count || lines[index].Length == 0) return null;
        return lines[index][0] == '$' ? (lines[index][1..], true) : (lines[index], false);
    }

    /** DrawHelpSlider: the bottom of the track cells and the thumb's bottom edge. */
    internal (int TrackEnd, int Thumb) Slider()
    {
        var start = SliderStart + 12;
        var current = start;
        while (current < SliderEnd) current += 12;
        var range = lines.Count - NumVisibleLines;
        var length = current - 12 - start;
        return (current, start + (range > 0 ? SkipLines * length / range : 0));
    }
}
