namespace Devilution.Client.PresentationAssets;

/** The level-up button of control_panel.cpp (IsLevelUpButtonVisible, DrawLevelButton, CheckLevelButton). */
internal static class NativeLevelButton
{
    /** LevelButtonRect, relative to the main panel. */
    internal static readonly NativeUiRect Rect = new(40, -39, 41, 22);
    /** DrawLevelButton's "Level Up" rectangle: width 120 and height 0, 23 pixels above the button. */
    internal static readonly NativeUiRect TextRect = new(0, Rect.Y - 23, 120, 0);
    internal const NativeUiFlags TextFlags = NativeUiFlags.ColorWhite | NativeUiFlags.AlignCenter | NativeUiFlags.KerningFitSpacing;
    internal const string Text = "Level Up";
    internal const string Sheet = "data/charbut";

    /** pChrButtons frame: 2 while held down, else 1. */
    internal static int Frame(bool down) => down ? 2 : 1;

    /**
     * IsLevelUpButtonVisible: hidden by the speedbook, the open character sheet, no unspent points, a store
     * or stash, and an open quest log whose left panel covers the point 74 pixels above the main panel.
     */
    internal static bool Visible(uint statPoints, bool speedbookOpen, bool characterSheetOpen, bool storeOrStashOpen,
        bool questLogOpen, NativeUiRect leftPanel, NativeUiRect mainPanel)
    {
        if (speedbookOpen || characterSheetOpen || statPoints == 0) return false;
        if (storeOrStashOpen) return false;
        return !(questLogOpen && leftPanel.Contains(mainPanel.X, mainPanel.Y - 74));
    }
}
