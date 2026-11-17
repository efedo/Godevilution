using Devilution.Data;
using Devilution.Diablo;
using Godevilution.Tools.Archive;

namespace Godevilution.Tools;

public static partial class NativeSourceExport
{
    /** L4 geometry, palette and complete native set-piece words are detached once during setup. */
    public static IReadOnlyList<TsvTable> CreateHellTables(MpqArchive archive, string assetsRoot, AuthoritativeCathedralPopulationMetadata cathedral)
    {
        var palettes = AuthoritativeHellPopulationMetadata.PalettePaths.ToDictionary(p => p, p => archive.ReadFile(p));
        return AuthoritativeHellPopulationMetadata.CreateTables(archive.ReadFile(AuthoritativeHellPopulationMetadata.TilPath),
            archive.ReadFile(AuthoritativeHellPopulationMetadata.SolPath), archive.ReadFile(AuthoritativeHellPopulationMetadata.AutomapPath),
            palettes, cathedral.ToContentPack().Tables, NativeSourceRuleExport.HellDepthRules(Path.Combine(assetsRoot, "txtdata")),
            AuthoritativeHellSetPieceCatalog.SourcePaths.ToDictionary(p => p, p => archive.ReadFile(p)));
    }
}
