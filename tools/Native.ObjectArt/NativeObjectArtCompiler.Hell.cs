using Devilution.Client.PresentationAssets;

namespace Devilution.Tools.NativeObjectArt;

public static partial class NativeObjectArtCompiler
{
    public const string HellCatalogFileName = "native-object-catalog-hell.json";
    public const string HellPalettePath = "levels/l4data/l4_1.pal";

    // AddL4Goodies and the Diablo DUN quadrants use the shared vanilla object identities (no L4 doors).
    // Reuse the accepted 2.6k table unchanged so that later family additions need no second object list.
    private static readonly ObjectFamily HellFamily = new("hell", Enumerable.Range(Devilution.Domain.NativeDungeonFamilies.Hell.FirstDepth,
        Devilution.Domain.NativeDungeonFamilies.Hell.DepthCount).Select(depth => (uint)depth).ToArray(), HellPalettePath, "Hell palette",
        HellCatalogFileName, "sprites/hell",
        NativeObjectArtDefinitions.Vanilla.Select(value => new ExpectedObject(value.Id, value.Symbol, value.Stem,
            value.Delay, value.Length, value.Width, value.Animated)).ToArray(),
        NativeObjectArtDefinitions.Vanilla.GroupBy(value => value.Stem).Select(group => group.Max(value => value.MinimumFrames)).ToArray());
}
