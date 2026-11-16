namespace Devilution.Client.PresentationAssets;

public enum NativeLightSourceKind { Player, Object, Monster, Missile, Portal, Terrain }
public readonly record struct NativeLightSource(NativeLightSourceKind Kind, int X, int Y, int Radius, int OffsetX = 0, int OffsetY = 0);

/** Vanilla LightManager tables and dLight accumulation, without palette/MPQ dependencies. */
public sealed class NativeDungeonLighting
{
    public const byte Darkness = 15;
    private static readonly byte[] Falloffs = MakeFalloffs();
    private static readonly byte[] Cones = MakeCones();
    private static readonly byte[] Tables = MakeLightTables();
    private static readonly byte[] HellTables = MakeHellLightTables();
    private static readonly float[] Luminances = MakeLuminances(hell: false), HellLuminances = MakeLuminances(hell: true);
    private readonly byte[] levels, old;
    public int Width { get; }
    public int Height { get; }
    public ReadOnlySpan<byte> Levels => levels;

    public NativeDungeonLighting(int width, int height)
    {
        if (width <= 0 || height <= 0 || (long)width * height > 131072) throw new ArgumentOutOfRangeException(nameof(width));
        Width = width; Height = height; levels = new byte[width * height]; old = new byte[levels.Length];
        levels.AsSpan().Fill(Darkness);
    }

    /** DoUnLight restores preLight; rebuilding all active sources is equivalent to ProcessLightList's minimum operation. */
    public bool Update(ReadOnlySpan<NativeLightSource> sources, bool town = false, ReadOnlySpan<byte> preLight = default)
    {
        levels.CopyTo(old, 0);
        if (town) levels.AsSpan().Clear();
        else {
            if (preLight.IsEmpty) levels.AsSpan().Fill(Darkness);
            else { if (preLight.Length != levels.Length) throw new ArgumentException("Incomplete native pre-light map.", nameof(preLight)); preLight.CopyTo(levels); }
            for (var i = 0; i < sources.Length; i++) DoLighting(sources[i]);
        }
        return !levels.AsSpan().SequenceEqual(old);
    }

    public byte At(int x, int y) => (uint)x < Width && (uint)y < Height ? levels[y * Width + x] : Darkness;
    public static byte Falloff(int radius, int distance)
    {
        if ((uint)radius > 15) throw new ArgumentOutOfRangeException(nameof(radius));
        return (uint)distance < 128 ? Falloffs[radius * 128 + distance] : Darkness;
    }
    public static byte Remap(byte shade, byte paletteIndex, bool hell = false) => (hell ? HellTables : Tables)[Math.Min(shade, Darkness) * 256 + paletteIndex];
    public static float Luminance(byte shade, bool hell = false) => (hell ? HellLuminances : Luminances)[Math.Min(shade, Darkness)];
    public static byte ShadeChannel(byte shade, byte channel, bool hell = false) => (byte)Math.Clamp((int)(channel * Luminance(shade, hell) + 0.5f), 0, 255);

    /** engine/lighting.cpp LightManager::DoLighting and RotateRadius, with bounds checked for off-map missile sources. */
    private void DoLighting(NativeLightSource source)
    {
        if ((uint)source.X >= Width || (uint)source.Y >= Height || (uint)source.Radius > 15
            || source.OffsetX is < -7 or > 7 || source.OffsetY is < -7 or > 7) return;
        var px = source.X; var py = source.Y; var ox = source.OffsetX; var oy = source.OffsetY;
        if (ox < 0) { ox += 8; px--; }
        if (oy < 0) { oy += 8; py--; }
        var distX = ox; var distY = oy; var lightX = 0; var lightY = 0; var blockX = 0; var blockY = 0;
        var minX = px - 15 < 0 ? px + 1 : 15; var maxX = px + 15 > Width ? Width - px : 15;
        var minY = py - 15 < 0 ? py + 1 : 15; var maxY = py + 15 > Height ? Height - py : 15;
        SetMinimum(px, py, 0);
        for (var quadrant = 0; quadrant < 4; quadrant++) {
            var yBound = quadrant is > 0 and < 3 ? maxY : minY;
            var xBound = quadrant < 2 ? maxX : minX;
            for (var y = 0; y < yBound; y++) for (var x = 1; x < xBound; x++) {
                var distance = Cones[(((ox * 8 + oy) * 16 + x + blockX) * 16) + y + blockY];
                if (distance >= 128) continue;
                var (dx, dy) = quadrant switch { 0 => (x, y), 1 => (y, -x), 2 => (-x, -y), _ => (-y, x) };
                SetMinimum(px + dx, py + dy, Falloffs[source.Radius * 128 + distance]);
            }
            (distX, distY) = (7 - distY, distX); (lightX, lightY) = (7 - lightY, lightX);
            ox = distX - lightX; oy = distY - lightY;
            blockX = ox < 0 ? 1 : 0; if (ox < 0) ox += 8;
            blockY = oy < 0 ? 1 : 0; if (oy < 0) oy += 8;
        }
    }
    private void SetMinimum(int x, int y, byte value)
    {
        if ((uint)x < Width && (uint)y < Height && value < levels[y * Width + x]) levels[y * Width + x] = value;
    }

    /** engine/lighting.cpp MakeLightTable: preserve float rounding and eight subdivisions per tile. */
    private static byte[] MakeFalloffs()
    {
        var table = new byte[16 * 128];
        for (var radius = 0; radius < 16; radius++) for (var distance = 0; distance < 128; distance++)
            table[radius * 128 + distance] = distance > (radius + 1) * 8 ? Darkness : (byte)(distance / ((radius + 1) * 8f) * 15f + 0.5f);
        return table;
    }
    private static byte[] MakeCones()
    {
        var table = new byte[8 * 8 * 16 * 16];
        for (var ox = 0; ox < 8; ox++) for (var oy = 0; oy < 8; oy++)
            for (var x = 0; x < 16; x++) for (var y = 0; y < 16; y++) {
                var a = 8 * x - ox; var b = 8 * y - oy;
                table[(((ox * 8 + oy) * 16 + x) * 16) + y] = (byte)Math.Sqrt(a * a + b * b);
            }
        return table;
    }
    private static byte[] MakeLightTables()
    {
        var tables = new byte[16 * 256];
        ReadOnlySpan<int> ramps = [16,16,16,16,16,16,16,16,8,8,8,8,16,16,16,16,16,16];
        for (var shade = 0; shade < 15; shade++) {
            var index = 0;
            foreach (var steps in ramps) {
                var start = index; var end = start + steps - 1; var shading = shade * steps / 16;
                for (var step = 0; step < steps; step++, index++) {
                    var color = start + step + shading;
                    tables[shade * 256 + index] = index == 0 || color > end || color == 255 ? (byte)0 : (byte)color;
                }
            }
        }
        return tables; // The native last row is explicitly all black.
    }
    /** engine/lighting.cpp MakeLightTable DTYPE_HELL: the lava/colour-cycle range is remapped even in fully lit cells. */
    private static byte[] MakeHellLightTables()
    {
        var tables = (byte[])Tables.Clone();
        for (var shade = 0; shade < 15; shade++) for (var step = 0; step < 16; step++) {
            var color = (byte)(240 / 15 * (15 - shade) / 16 * (step + 1));
            color = (byte)(1 + (color >> 4));
            tables[shade * 256 + step + 1] = color;
            tables[shade * 256 + 31 - step] = color;
        }
        return tables;
    }
    private static float[] MakeLuminances(bool hell)
    {
        // RGBA packs discard palette indices. Use the mean luminance of native ramp remapping,
        // treating each 8/16-colour ramp as linear, rather than altering the brightness setting.
        var palette = new float[256]; var cursor = 0;
        ReadOnlySpan<int> ramps = [16,16,16,16,16,16,16,16,8,8,8,8,16,16,16,16,16,16];
        foreach (var steps in ramps) for (var step = 0; step < steps; step++) palette[cursor++] = (steps - 1 - step) / (float)(steps - 1);
        palette[0] = 0; palette[255] = 0;
        var total = 0f; for (var i = 0; i < 256; i++) total += palette[i];
        var result = new float[16];
        for (byte shade = 0; shade < 16; shade++) {
            var sum = 0f; for (var i = 0; i < 256; i++) sum += palette[Remap(shade, (byte)i, hell)];
            result[shade] = sum / total;
        }
        if (!hell) result[0] = 1;
        result[15] = 0;
        return result;
    }
}
