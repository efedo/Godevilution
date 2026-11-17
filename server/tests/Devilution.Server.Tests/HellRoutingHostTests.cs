using Devilution.Data;
using Devilution.Diablo;
using Devilution.Server.Gameplay;
using Devilution.Tests;
using Xunit;

namespace Devilution.Server.Tests;

public sealed class HellRoutingHostTests
{
    [Theory] [InlineData(13U)] [InlineData(14U)] [InlineData(15U)] [InlineData(16U)] [Trait("Category", "Slow")]
    public void EveryHellFloorPublishesAndPreparesARestoreOnAFreshHost(uint depth)
        => CavesHostRestoreTests.Check(() => HellRoutingTestFixture.Activate(), () => HellRoutingTestFixture.Activate(), depth);

    [Fact(Explicit = true)] [Trait("Category", "Slow")]
    public void SetupBuiltProfileDescendsToL16AndPreparesAFreshHostWithoutArchiveAccess()
    {
        var profile = Environment.GetEnvironmentVariable("GODEVILUTION_NATIVE_HELL_PROFILE")
            ?? throw new InvalidDataException("Select a compiled private all-class Hell profile.");
        var packs = new[] { "content", "native_cathedral_population", "native_cathedral_runtime", "native_town_geometry",
            "native_catacombs_population", "native_caves_population", "native_hell_population" }
            .Select(n => ContentPackLoader.LoadManifestDirectory(Path.Combine(profile, n))).ToArray();
        var content = ComposedContent.Compose(new(packs[0].Id, packs[0].Version, packs));
        DiabloContentActivation Activate() => DiabloModule.Instance.CathedralNativeTownProgressionContentBootstrap.ActivateNativeTownClass(content, 0, 2588);
        CavesHostRestoreTests.Check(Activate, Activate, 16, requireNova: false);
    }

    [Fact]
    public void WarriorL16UsesNativeLevel30ExperienceEarnedStatsAndAFullHealingBelt()
    {
        var root = HellMetadataTestFixture.RepositoryRoot();
        var hero = NativeTestParticipant.Parse(File.ReadAllText(Path.Combine(root, "tools/native-test-heroes/warrior-l16.json")));
        var previousLevelThreshold = File.ReadLines(Path.Combine(root, "server/content/base/experience.tsv")).Skip(1)
            .Select(line => line.Split('\t')).Single(row => uint.Parse(row[0]) == hero.CharacterLevel - 1);
        Assert.Equal(30U, hero.CharacterLevel); Assert.Equal(uint.Parse(previousLevelThreshold[1]), hero.Experience);
        Assert.Equal(5 * ((int)hero.CharacterLevel - 1), hero.Strength - 30 + hero.Magic - 10 + hero.Dexterity - 20 + hero.Vitality - 25);
        Assert.Equal(Enumerable.Range(0, 8).Select(i => (uint)i), hero.Belt!.Keys.Order());
        Assert.All(hero.Belt.Values, value => Assert.Equal("potion_full_healing", value));
        var pack = ContentPackLoader.LoadManifestDirectory(Path.Combine(root, "server/content/base"));
        var activation = DiabloModule.Instance.ContentBootstrap.Activate(ComposedContent.Compose(new(pack.Id, pack.Version, [pack])));
        var player = activation.PlayerLoadouts.CreateTemplate("hell-hero", 0, null, null, null, 0,
            testStart: hero.ToTestStart(activation.Simulation.Items!)).CreatePlayer();
        Assert.Equal(30U, player.CharacterLevel);
        Assert.Equal(hero.Experience, player.Experience);
    }
}
