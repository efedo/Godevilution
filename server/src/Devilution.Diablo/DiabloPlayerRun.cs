namespace Devilution.Diablo;

/**
 * Hold-to-run, an addition to native play: a running walk step lasts half the native walk ticks
 * (8 become 4), so the character covers a tile twice as fast. Hosts decide whether it is allowed.
 */
public static class DiabloPlayerRun
{
    public static ulong StepTicks(int walkingFrames, bool running)
        => running ? (ulong)Math.Max(1, (walkingFrames + 1) / 2) : (ulong)walkingFrames;
}
