namespace Devilution.Client.PresentationAssets;

/** CPU counterpart of the optional shader's four taps; the native field and palette ramps are unchanged. */
public static class NativeSmoothLighting
{
    public static float Sample(ReadOnlySpan<byte> target, ReadOnlySpan<float> previous, ReadOnlySpan<byte> walls,
        int width, int height, double x, double y, float progress = 1)
    {
        if (!double.IsFinite(x) || !double.IsFinite(y) || x < -1 || y < -1 || x > width || y > height) return 15;
        var rx = (int)Math.Floor(x + 0.5); var ry = (int)Math.Floor(y + 0.5);
        if (!Inside(rx, ry, width, height)) return 15;
        var reference = At(target, previous, width, rx, ry, progress);
        // Keep wall surfaces at their owner. Exclude wall taps and normalize the connected open quad;
        // opposite open corners separated by two walls never share light. Off-map taps remain level 15.
        if (Wall(walls, width, height, rx, ry)) return reference;
        var bx = (int)Math.Floor(x); var by = (int)Math.Floor(y);
        var fx = (float)(x - bx); var fy = (float)(y - by);
        var wa = Wall(walls, width, height, bx, by); var wb = Wall(walls, width, height, bx + 1, by);
        var wc = Wall(walls, width, height, bx, by + 1); var wd = Wall(walls, width, height, bx + 1, by + 1);
        if (!wa && !wd && wb && wc || !wb && !wc && wa && wd) return reference;
        var a = Tap(target, previous, width, height, bx, by, wa, (1 - fx) * (1 - fy), progress);
        var b = Tap(target, previous, width, height, bx + 1, by, wb, fx * (1 - fy), progress);
        var c = Tap(target, previous, width, height, bx, by + 1, wc, (1 - fx) * fy, progress);
        var d = Tap(target, previous, width, height, bx + 1, by + 1, wd, fx * fy, progress);
        return (a.Value + b.Value + c.Value + d.Value) / Math.Max(a.Weight + b.Weight + c.Weight + d.Weight, 0.00001f);
    }

    /** The shader LUT is R8; interpolate those same adjacent luminances instead of rounding the level. */
    public static float Luminance(float level, int bias = 0)
    {
        var clamped = Math.Clamp(level + bias, 0, 15); var lo = (byte)MathF.Floor(clamped);
        var a = NativeDungeonLighting.ShadeChannel(lo, 255) / 255f;
        var b = NativeDungeonLighting.ShadeChannel((byte)Math.Min(lo + 1, 15), 255) / 255f;
        return Mix(a, b, clamped - lo);
    }

    private static (float Value, float Weight) Tap(ReadOnlySpan<byte> target, ReadOnlySpan<float> previous,
        int width, int height, int x, int y, bool blocked, float weight, float progress)
    {
        if (!Inside(x, y, width, height)) return (15 * weight, weight);
        return blocked ? (0, 0) : (At(target, previous, width, x, y, progress) * weight, weight);
    }
    private static float At(ReadOnlySpan<byte> target, ReadOnlySpan<float> previous, int width, int x, int y, float progress)
    {
        var i = y * width + x;
        return previous.IsEmpty ? target[i] : Mix(previous[i], target[i], progress);
    }
    private static bool Inside(int x, int y, int width, int height) => (uint)x < width && (uint)y < height;
    private static bool Wall(ReadOnlySpan<byte> walls, int width, int height, int x, int y)
        => !Inside(x, y, width, height) || !walls.IsEmpty && walls[y * width + x] != 0;
    internal static float Mix(float a, float b, float t) => a + (b - a) * t;
}

/** Retarget from the displayed map, so another source update cannot interrupt a blend with a pop. */
public sealed class NativeLightmapTransition
{
    private readonly float[] previous;
    private readonly byte[] target;
    private double start, lastTick;
    public ReadOnlySpan<float> Previous => previous;
    public ReadOnlySpan<byte> Target => target;

    public NativeLightmapTransition(int cells) { previous = new float[cells]; target = new byte[cells]; }
    public float Progress(double tick) => double.IsFinite(tick) ? (float)Math.Clamp(tick - start, 0, 1) : 1;

    public void Reset(ReadOnlySpan<byte> levels, double tick)
    {
        levels.CopyTo(target);
        for (var i = 0; i < target.Length; i++) previous[i] = target[i];
        lastTick = double.IsFinite(tick) ? tick : 0; start = lastTick - 1;
    }

    public void Retarget(ReadOnlySpan<byte> levels, double tick)
    {
        if (!double.IsFinite(tick) || tick < lastTick) { Reset(levels, tick); return; }
        var progress = Progress(tick);
        for (var i = 0; i < target.Length; i++) previous[i] = NativeSmoothLighting.Mix(previous[i], target[i], progress);
        levels.CopyTo(target); start = tick; lastTick = tick;
    }

    public bool Advance(double tick)
    {
        if (!double.IsFinite(tick) || tick < lastTick) { Reset(target, tick); return true; }
        lastTick = tick; return false;
    }
}
