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

    /** LoadRndLvlPal picks one of four palettes after generation; presentation derives its own
     * seed from generated megatiles so selecting a palette cannot advance authoritative RNG. */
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
    {
        if (row < FullBrightRow && location != NativeSceneLocation.Town) {
            var hell = location == NativeSceneLocation.Hell;
            index = NativeDungeonLighting.Remap((byte)row, hell ? Rotate(index, phase) : index, hell);
        } else if (row == InfravisionRow && infravision.Length == 256) {
            index = infravision[index];
        }
        return location == NativeSceneLocation.Caves ? Rotate(index, phase) : index;
    }

    public static byte[] BuildLookup(NativeSceneLocation location, ReadOnlySpan<byte> rgb, ReadOnlySpan<byte> infra)
    {
        if (rgb.Length != 768) throw new ArgumentException("A native palette contains 256 RGB triples.", nameof(rgb));
        var phases = PhaseCount(location);
        var pixels = new byte[phases * RowsPerPhase * 768];
        for (var phase = 0; phase < phases; phase++)
            for (var row = 0; row < RowsPerPhase; row++)
                for (var index = 0; index < 256; index++) {
                    var translated = ResolveIndex(location, row, (byte)index, phase, infra);
                    rgb.Slice(translated * 3, 3).CopyTo(pixels.AsSpan((phase * RowsPerPhase + row) * 768 + index * 3));
                }
        return pixels;
    }

    private static byte Rotate(byte index, int phase)
        => index is >= 1 and <= CycleLength ? (byte)(1 + (index - 1 + phase) % CycleLength) : index;

}

/** Colours advance on the presentation game clock, restarting when a level is loaded. */
public sealed class NativeWorldPaletteCycle
{
    private uint? level;
    private double firstTick;
    private double lastTick;
    public void Reset() => level = null;

    public int Advance(uint nextLevel, NativeSceneLocation location, double tick)
    {
        tick = Math.Floor(tick);
        if (level != nextLevel || tick < lastTick) {
            level = nextLevel;
            firstTick = tick;
        }
        lastTick = tick;
        return (int)((tick - firstTick) % NativeWorldPalette.PhaseCount(location));
    }
}
