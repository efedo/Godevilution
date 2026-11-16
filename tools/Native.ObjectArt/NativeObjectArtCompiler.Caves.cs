using Devilution.Client.PresentationAssets;

namespace Devilution.Tools.NativeObjectArt;

public static partial class NativeObjectArtCompiler
{
    public const string CavesCatalogFileName = "native-object-catalog-caves.json";
    public const string CavesPalettePath = "levels/l3data/l3_1.pal";

    // Native AddL3Objs uses l3doors; shared theme/DUN placements use the same vanilla object identities.
    // Reuse the accepted 2.6k table unchanged so that later family additions need no second object list.
    private static readonly ObjectFamily CavesFamily = new("caves", Enumerable.Range(Devilution.Domain.NativeDungeonFamilies.Caves.FirstDepth,
        Devilution.Domain.NativeDungeonFamilies.Caves.DepthCount).Select(depth => (uint)depth).ToArray(), CavesPalettePath, "Caves palette",
        CavesCatalogFileName, "sprites/caves",
        NativeObjectArtDefinitions.Vanilla.Select(value => new ExpectedObject(value.Id, value.Symbol, value.Stem,
            value.Delay, value.Length, value.Width, value.Animated)).ToArray(),
        NativeObjectArtDefinitions.Vanilla.GroupBy(value => value.Stem).Select(group => group.Max(value => value.MinimumFrames)).ToArray());
}
