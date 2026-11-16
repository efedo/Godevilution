namespace Devilution.Client.PresentationAssets;

public sealed partial class NativeObjectCatalog
{
    public const string CavesLocation = "caves";
    private static readonly FamilySpec Caves = CreateCavesSpec();

    private static FamilySpec CreateCavesSpec()
    {
        var objects = NativeObjectArtDefinitions.Vanilla;
        var stems = objects.Select(value => value.Stem).Distinct().ToArray();
        return new(CavesLocation, Enumerable.Range(Devilution.Protocol.NativeDungeonFamilies.Caves.FirstDepth,
            Devilution.Protocol.NativeDungeonFamilies.Caves.DepthCount).Select(depth => (uint)depth).ToArray(), "levels/l3data/l3_1.pal", "sprites/caves", stems,
            stems.Select(stem => objects.First(value => value.Stem == stem).Width).ToArray(),
            stems.Select(stem => objects.Where(value => value.Stem == stem).Max(value => value.MinimumFrames)).ToArray(),
            objects.Select(value => (value.Id, Array.IndexOf(stems, value.Stem), value.Delay, value.Length, value.Width, value.Animated)).ToArray());
    }
}
