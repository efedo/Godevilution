namespace Devilution.Client.PresentationAssets;

/** What the Classic mouse wheel turns. */
internal enum NativeWheelTarget { None, Panel, Automap, QuickSpells }

/** SDL_MOUSEWHEEL in diablo.cpp: stores, the quest log and the stash scroll, Ctrl zooms the automap, else quick spells. */
internal static class NativeWheel
{
    internal static NativeWheelTarget Route(bool classic, bool wheelPressed, bool blocked, bool panelScrolls, bool ctrl)
        => !classic || !wheelPressed || blocked ? NativeWheelTarget.None
            : panelScrolls ? NativeWheelTarget.Panel : ctrl ? NativeWheelTarget.Automap : NativeWheelTarget.QuickSpells;
}
