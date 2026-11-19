using System.Globalization;

namespace Devilution.Client.PresentationAssets;

/** Native MakeLightTable and the two vanilla dungeons that cycle colours. */
public static class NativeWorldPalette
{
    public const int FullBrightRow = 16;
    public const int InfravisionRow = 17;
    public const int RowsPerPhase = 18;
    public const string InfraTranslation = "plrgfx/infra.trn";
    private const int CycleLength = 31;

    public static int PhaseCount(NativeSceneLocation location) => location is NativeSceneLocation.Caves or NativeSceneLocation.Hell ? CycleLength : 1;

    public static string Path(NativeSceneLocation location, int variant)
        => location == NativeSceneLocation.Town ? NativeUiCatalogFormat.TownPalette
            : string.Create(CultureInfo.InvariantCulture, $"levels/l{(int)location}data/l{(int)location}_{variant}.pal");

    /** Stable visual fallback for older peers that do not publish the generation's palette roll. */
    public static int SelectVariant(uint level, IReadOnlyList<uint> generatedTiles)
    {
        var seed = unchecked((2166136261u ^ level) * 16777619);
        for (var i = 0; i < generatedTiles.Count; i++) seed = unchecked((seed ^ generatedTiles[i]) * 16777619);
        var next = unchecked((int)(seed * 0x015A4E35u + 1));
        return 1 + (int)((Math.Abs((long)next) >> 16) % 4);
    }

    /** Hell rotates light-table inputs; Caves rotates palette entries after translation. */
    public static byte ResolveIndex(NativeSceneLocation location, int row, byte index, int phase,
        ReadOnlySpan<byte> infravision = default)
        => DisplayIndex(location, FramebufferIndex(location, row, index, phase, infravision), phase);

    private static byte FramebufferIndex(NativeSceneLocation location, int row, byte index, int phase, ReadOnlySpan<byte> infravision)
    {
        if (row < FullBrightRow && location != NativeSceneLocation.Town) {
            var hell = location == NativeSceneLocation.Hell;
            index = NativeDungeonLighting.Remap((byte)row, hell ? Rotate(index, phase) : index, hell);
        } else if (row == InfravisionRow && infravision.Length == 256) {
            index = infravision[index];
        }
        return index;
    }

    public static byte DisplayIndex(NativeSceneLocation location, byte index, int phase)
        => location == NativeSceneLocation.Caves ? Rotate(index, phase) : index;

    public static byte[] BuildLookup(NativeSceneLocation location, ReadOnlySpan<byte> rgb, ReadOnlySpan<byte> infra)
    {
        if (rgb.Length != 768) throw new ArgumentException("A native palette contains 256 RGB triples.", nameof(rgb));
        var phases = PhaseCount(location);
        var pixels = new byte[phases * RowsPerPhase * 1024];
        for (var phase = 0; phase < phases; phase++)
            for (var row = 0; row < RowsPerPhase; row++)
                for (var index = 0; index < 256; index++) {
                    var framebuffer = FramebufferIndex(location, row, (byte)index, phase, infra);
                    var translated = DisplayIndex(location, framebuffer, phase);
                    var destination = pixels.AsSpan(((phase * RowsPerPhase + row) * 256 + index) * 4, 4);
                    rgb.Slice(translated * 3, 3).CopyTo(destination);
                    destination[3] = framebuffer;
                }
        return pixels;
    }

    private static byte Rotate(byte index, int phase)
        => index is >= 1 and <= CycleLength ? (byte)(1 + (index - 1 + phase) % CycleLength) : index;

}

/** diablo.cpp: cycles after completed game updates, and starts over on a level load. */
public sealed class NativeWorldPaletteCycle
{
    private uint? level;
    private uint phase;
    private ulong lastTick;
    public void Reset() => level = null;

    public int Advance(uint nextLevel, NativeSceneLocation location, ulong tick, bool enabled = true)
    {
        if (level != nextLevel || tick < lastTick) {
            level = nextLevel;
            phase = 0;
        } else if (enabled) {
            var count = (uint)NativeWorldPalette.PhaseCount(location);
            phase = (phase + (uint)((tick - lastTick) % count)) % count;
        }
        lastTick = tick;
        return (int)phase;
    }
}
