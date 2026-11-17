#if DEVILUTION_DOMAIN
namespace Devilution.Domain;
#else
namespace Devilution.Protocol;
#endif

/** Original-Diablo family identities; declaration does not install generation or content. */
public enum NativeDungeonFamily { Cathedral, Catacombs, Caves, Hell }

/** Native InitL1/2/3/4Triggers piece ids and the existing stable route-id convention. */
public sealed record NativeDungeonFamilyDescriptor(
    NativeDungeonFamily Family, int FirstDepth, int LastDepth, int LevelType,
    NativeDungeonFamily? PreviousFamily, string Location, string MetadataSource,
    ushort UpStairPiece, ushort DownStairPiece, ushort TownWarpPiece,
    uint DownWarpIdBase, uint UpWarpIdBase, uint TownWarpDownId, uint TownWarpUpId,
    bool Available)
{
    public int DepthCount => LastDepth - FirstDepth + 1;
    public bool Contains(int depth) => depth >= FirstDepth && depth <= LastDepth;
    public bool Contains(uint depth) => depth >= FirstDepth && depth <= LastDepth;
    public IEnumerable<int> Depths => Enumerable.Range(FirstDepth, DepthCount);
}

/** Shared server/client availability. Enable a family only with its generator, policies and content. */
public static class NativeDungeonFamilies
{
    public const string CathedralMetadataSource = "native_cathedral_population/";
    public const string CatacombsMetadataDirectory = "native_catacombs_population";
    public const int CathedralFirstDepth = 1, CathedralLastDepth = 4;
    public const int CatacombsFirstDepth = 5, CatacombsLastDepth = 8;
    public const int CavesFirstDepth = 9, CavesLastDepth = 12;
    public const int HellFirstDepth = 13, HellLastDepth = 16;
    public static readonly NativeDungeonFamilyDescriptor Cathedral = new(NativeDungeonFamily.Cathedral,
        CathedralFirstDepth, CathedralLastDepth, 1, null, "cathedral", CathedralMetadataSource,
        128, 114, 0, 1001, 1099, 0, 0, true);
    public static readonly NativeDungeonFamilyDescriptor Catacombs = new(NativeDungeonFamily.Catacombs,
        CatacombsFirstDepth, CatacombsLastDepth, 2, NativeDungeonFamily.Cathedral, "catacombs", CatacombsMetadataDirectory + "/",
        266, 270, 558, 1001, 1099, 1201, 1202, true);
    public static readonly NativeDungeonFamilyDescriptor Caves = new(NativeDungeonFamily.Caves,
        CavesFirstDepth, CavesLastDepth, 3, NativeDungeonFamily.Catacombs, "caves", "native_caves_population/",
        170, 167, 548, 1001, 1099, 1203, 1204, true);
    public static readonly NativeDungeonFamilyDescriptor Hell = new(NativeDungeonFamily.Hell,
        HellFirstDepth, HellLastDepth, 4, NativeDungeonFamily.Caves, "hell", "native_hell_population/",
        82, 119, 421, 1001, 1099, 1205, 1206, false);
    public static IReadOnlyList<NativeDungeonFamilyDescriptor> All { get; } = Array.AsReadOnly(new[] { Cathedral, Catacombs, Caves, Hell });
    public static int MaximumAvailableDepth {
        get { for (var i = All.Count - 1; i >= 0; i--) if (All[i].Available) return All[i].LastDepth; return 0; }
    }
    public static int MaximumPopulationDepth {
        get { for (var i = All.Count - 1; i >= 0; i--) if (SupportsPopulation(All[i].FirstDepth)) return All[i].LastDepth; return 0; }
    }
    public static NativeDungeonFamilyDescriptor For(NativeDungeonFamily family)
    {
        for (var i = 0; i < All.Count; i++) if (All[i].Family == family) return All[i];
        throw new ArgumentOutOfRangeException(nameof(family));
    }
    public static NativeDungeonFamilyDescriptor? At(int depth)
    {
        for (var i = 0; i < All.Count; i++) if (All[i].Contains(depth)) return All[i];
        return null;
    }
    public static NativeDungeonFamilyDescriptor? At(uint depth) => depth <= int.MaxValue ? At((int)depth) : null;
    /** Population/restore may be installed before a family becomes routable. */
    public static bool SupportsPopulation(int depth) => At(depth) is { } family
        && (family.Available || family.Family == NativeDungeonFamily.Hell);
    public static bool SupportsPopulation(uint depth) => depth <= int.MaxValue && SupportsPopulation((int)depth);
    public static bool SupportsNovaChestTraps(int depth) => Caves.Contains(depth) || Hell.Contains(depth);
    public static bool SupportsNovaChestTraps(uint depth) => depth <= int.MaxValue && SupportsNovaChestTraps((int)depth);
    public static bool IsAvailable(int depth) => At(depth)?.Available == true;
    public static bool IsAvailable(uint depth) => At(depth)?.Available == true;
    public static bool IsAvailableLocation(string? location)
    {
        if (location == "town") return true;
        for (var i = 0; i < All.Count; i++) if (All[i].Available && All[i].Location == location) return true;
        return false;
    }
    public static string Location(uint depth) => depth == 0 ? "town" : At(depth)?.Location ?? "catacombs";
}
