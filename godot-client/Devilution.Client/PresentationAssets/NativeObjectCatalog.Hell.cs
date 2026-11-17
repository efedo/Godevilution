namespace Devilution.Client.PresentationAssets;

public sealed partial class NativeObjectCatalog
{
    public const string HellLocation = "hell";
    private static readonly FamilySpec Hell = CreateHellSpec();

    private static FamilySpec CreateHellSpec()
    {
        var objects = NativeObjectArtDefinitions.Vanilla;
        var stems = objects.Select(value => value.Stem).Distinct().ToArray();
        return new(HellLocation, Enumerable.Range(Devilution.Protocol.NativeDungeonFamilies.Hell.FirstDepth,
            Devilution.Protocol.NativeDungeonFamilies.Hell.DepthCount).Select(depth => (uint)depth).ToArray(), "levels/l4data/l4_1.pal", "sprites/hell", stems,
            stems.Select(stem => objects.First(value => value.Stem == stem).Width).ToArray(),
            stems.Select(stem => objects.Where(value => value.Stem == stem).Max(value => value.MinimumFrames)).ToArray(),
            objects.Select(value => (value.Id, Array.IndexOf(stems, value.Stem), value.Delay, value.Length, value.Width, value.Animated)).ToArray());
    }
}
