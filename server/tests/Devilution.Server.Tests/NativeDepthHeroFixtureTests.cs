using Devilution.Data;
using Devilution.Diablo;
using Devilution.Server.Gameplay;
using Devilution.Tests;
using Xunit;

namespace Devilution.Server.Tests;

public sealed class NativeDepthHeroFixtureTests
{
    [Theory]
    [InlineData("warrior-l12.json", 24U, 40, 146, 64, 74)]
    [InlineData("warrior-l16.json", 30U, 70, 218, 70, 80)]
    public void DeepHeroesUseEarnedStatsUsablePlainEquipmentAndNativeMeleeChances(
        string file, uint level, int vitality, int life, int slayerChance, int bloodClawChance)
    {
        var root = HellMetadataTestFixture.RepositoryRoot();
        var hero = NativeTestParticipant.Parse(File.ReadAllText(Path.Combine(root, "tools/native-test-heroes", file)));
        var pack = ContentPackLoader.LoadManifestDirectory(Path.Combine(root, "server/content/base"));
        var activation = DiabloModule.Instance.ContentBootstrap.Activate(ComposedContent.Compose(new(pack.Id, pack.Version, [pack])));
        var player = activation.PlayerLoadouts.CreateTemplate("hero", 0, null, null, null, 0,
            testStart: hero.ToTestStart(activation.Simulation.Items!)).CreatePlayer();
        Assert.Equal(level, player.CharacterLevel);
        var threshold = File.ReadLines(Path.Combine(root, "server/content/base/experience.tsv")).Skip(1)
            .Select(line => line.Split('\t')).Single(row => uint.Parse(row[0]) == level - 1);
        Assert.Equal(uint.Parse(threshold[1]), player.Experience);
        Assert.Equal(5 * ((int)level - 1), hero.Strength - 30 + hero.Magic - 10 + hero.Dexterity - 20 + hero.Vitality - 25);
        Assert.Equal((90, 60, vitality), (player.Attributes.Strength.Current, player.Attributes.Dexterity.Current, player.Attributes.Vitality.Current));
        Assert.Equal(life * 64, player.LifeMaximum);
        Assert.All(player.Equipment, item => Assert.True(item.State.StatFlag));
        Assert.All(player.Equipment, item => Assert.Equal(0, item.State.Magical));
        var toHit = (int)level + hero.Dexterity / 2 + 70;
        Assert.Equal(slayerChance, Math.Clamp(toHit - 60, 5, 95));
        Assert.Equal(bloodClawChance, Math.Clamp(toHit - 50, 5, 95));
    }
}
