using Devilution.Client.PresentationAssets;
using Devilution.Diablo;
using Devilution.Tools.NativeMonsterArt;
using Xunit;

namespace Devilution.Client.Protocol.Tests;

public sealed class NativeHellQuestMonsterArtTests
{
    [Theory]
    [InlineData(13U, 8, 95)]
    [InlineData(14U, 7, 96)]
    public void CampaignImportsTheUniqueTranslationAndNativeBaseGraphic(uint depth, int uniqueId, int baseType)
    {
        var directory = new DirectoryInfo(AppContext.BaseDirectory);
        while (directory is not null && !File.Exists(Path.Combine(directory.FullName, "AGENTS.md")))
            directory = directory.Parent;
        var metadata = Path.Combine(directory!.FullName, "test", "fixtures", "native-open-metadata");
        string Read(string name) => File.ReadAllText(Path.Combine(metadata, name));
        var pool = AuthoritativeCathedralPopulationCatalog.LoadTsv(
            Read(AuthoritativeCathedralPopulationCatalog.MonsterTableName),
            Read(AuthoritativeCathedralPopulationCatalog.ObjectTableName));
        var uniques = AuthoritativeCathedralUniqueMonsterCatalog.Load(Read(AuthoritativeCathedralUniqueMonsterCatalog.TableName));
        NativeMonsterProfileBinding[] floors = [new(NativeMonsterArtFixture.Hash, depth, "hell")];
        var binding = new NativeMonsterUniqueBinding(uniqueId, baseType, "hell");
        Assert.DoesNotContain(binding, NativeMonsterArtProfiles.SelectPopulation(pool, uniques, floors).UniqueTypes);
        var campaign = NativeMonsterArtProfiles.SelectPopulation(pool, uniques, floors, hellQuests: true);
        Assert.Contains(binding, campaign.UniqueTypes);
        Assert.Contains(new NativeMonsterTypeBinding(baseType, "hell"), campaign.Types);
    }
}
