namespace Devilution.Client.PresentationAssets;

/** Menu animation clocks from engine/ticks.cpp, diabloui.cpp, text_render.cpp and menu_framework.cpp. */
internal static class NativeMenuAnimation
{
    internal const int FocusFrames = 8;
    internal const int LogoFrames = 15;
    internal const int PentSpinFrames = 8;
    internal const uint DefaultFrameMilliseconds = 60;
    internal const uint PentSpinFrameMilliseconds = 50;
    internal const uint CaretBlinkMilliseconds = 500;
    internal const int GameMenuLogoMilliseconds = 25;

    /** GetAnimationFrame(frames, fps): despite the name, fps is milliseconds per frame. */
    internal static int Frame(ulong ticksMilliseconds, int frames, uint millisecondsPerFrame = DefaultFrameMilliseconds)
        => frames <= 0 ? 0 : (int)((uint)ticksMilliseconds / millisecondsPerFrame % (uint)frames);

    /** DrawSelector: the focus sprite list follows the item height. */
    internal static string FocusSheet(int itemHeight) => itemHeight switch {
        >= 42 => "ui_art/focus42",
        >= 30 => "ui_art/focus",
        _ => "ui_art/focus16",
    };

    /** DrawSelector: GetAnimationFrame(sprites.numSprites()) at the default 60 ms frame. */
    internal static int FocusFrame(ulong ticks, int frames = FocusFrames) => Frame(ticks, frames);

    /** PentSpn2Spin: shared by data/pentspn2 and the gmenu data/pentspin. */
    internal static int PentSpinFrame(ulong ticks) => Frame(ticks, PentSpinFrames, PentSpinFrameMilliseconds);

    /** DrawLine: the '|' caret is drawn when GetAnimationFrame(2, 500) != 0. */
    internal static bool CaretVisible(ulong ticks) => Frame(ticks, 2, CaretBlinkMilliseconds) != 0;

    /** UiUpdateFadePalette: 32 steps to full brightness, 256 means fully faded in. */
    internal static int FadeValue(ulong fadeStartTicks, ulong ticks)
        => Math.Min(256, (int)((ticks - Math.Min(ticks, fadeStartTicks)) / 2.083));

    /** UiCenterOffset (GetCenterOffset): width 0 means the whole 640-wide UI canvas. */
    internal static int CenterOffset(int spriteWidth, int boxWidth = 0)
        => ((boxWidth == 0 ? NativeMenuCanvasLayout.Width : boxWidth) - spriteWidth) / 2;
}

/**
 * StartUiFadeIn and UiUpdateFadePalette: a menu screen whose background art is loaded comes up from black. Loading is
 * LoadBackgroundArt or UiLoadBlackBackground, so a further step on the same background does not fade again.
 */
internal sealed class NativeMenuFade
{
    private string? background;
    private bool restart = true;
    private ulong start;

    /** A screen opened over the given background sheet; empty for the black background of a dialog. */
    public void Open(string sheet)
    {
        if (background == sheet) return;
        background = sheet;
        restart = true;
    }

    /** The menu was closed or covered, so its next frame loads the background again. */
    public void Restart() => restart = true;

    /** The black share over the screen in 1/256 steps: 256 on the first frame, 0 once faded in. */
    public int Darkness(ulong ticks)
    {
        if (restart) {
            restart = false;
            start = ticks;
        }
        return 256 - NativeMenuAnimation.FadeValue(start, ticks);
    }
}

/** gmenu_draw: the multi-frame logo advances once more than 25 ms have passed since the last advance. */
internal sealed class NativeGameMenuLogoClock
{
    private ulong lastTick;
    public int Frame { get; private set; }

    public void Reset() => Frame = 0;

    public int Advance(ulong ticks, int frames)
    {
        if (frames > 1 && (int)(ticks - lastTick) > NativeMenuAnimation.GameMenuLogoMilliseconds) {
            Frame = (Frame + 1) % frames;
            lastTick = ticks;
        }
        return Frame;
    }
}
