using Devilution.Data;
using Devilution.Diablo;
using Godevilution.Tools.Archive;

namespace Godevilution.Tools;

public static partial class NativeSourceExport
{
    /** L3 DRLG uses compiled-in minisets; the quest-disabled profile never reads anvil.dun. Palettes are retained for 2.7g. */
    public static IReadOnlyList<TsvTable> CreateCavesTables(MpqArchive archive, string assetsRoot, AuthoritativeCathedralPopulationMetadata cathedral)
    {
        var palettes = AuthoritativeCavesPopulationMetadata.PalettePaths.ToDictionary(p => p, p => archive.ReadFile(p));
        var text = Path.Combine(assetsRoot, "txtdata"); var story = File.ReadAllBytes(Path.Combine(text, "text", "textdat.tsv"));
        return AuthoritativeCavesPopulationMetadata.CreateTables(archive.ReadFile(AuthoritativeCavesPopulationMetadata.TilPath),
            archive.ReadFile(AuthoritativeCavesPopulationMetadata.SolPath), archive.ReadFile(AuthoritativeCavesPopulationMetadata.AutomapPath),
            palettes, cathedral.ToContentPack().Tables, NativeSourceRuleExport.CavesDepthRules(text), NativeSourceRuleExport.CavesStoryMessages(text), story.Length, Sha256(story));
    }
}
