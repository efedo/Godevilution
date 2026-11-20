namespace Devilution.Client.PresentationAssets;

internal static class NativeQuestTextScroll
{
    internal static readonly NativeUiRect TextArea = new(24, 22, 543, 260);
    internal const int LineHeight = 38;

    // minitext.cpp::CalculateTextSpeed leaves two lines after the voice finishes.
    internal static int MillisecondsPerPixel(int lines, double? durationSeconds)
    {
        lines = Math.Max(1, lines);
        var duration = durationSeconds is > 0 ? durationSeconds.Value * 1000 : lines * 3000.0;
        return Math.Max(1, (int)(duration / (LineHeight * (lines + 5))));
    }

    internal static int Top(long elapsedMilliseconds, int msPerPixel)
        => TextArea.Height - (int)Math.Min(int.MaxValue, Math.Max(0, elapsedMilliseconds) / msPerPixel);

    internal static bool Finished(int top, int lines) => top <= -lines * LineHeight;
    internal static bool HasVisibleText(int top, int lines)
        => top <= TextArea.Height - LineHeight && !Finished(top, lines);
}
