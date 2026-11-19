using System.Text.Json;
using Devilution.Diablo;
using Devilution.Engine;
using Devilution.Server.Gameplay;
using Devilution.Server.Host;
using Devilution.Tests;
using Xunit;

namespace Devilution.Server.Tests;

public sealed class NativeHeroTownWarpFixtureTests
{
    [Theory] [Trait("Category", "Slow")]
    [InlineData("warrior-l4.json", 0, 1U)] [InlineData("warrior-l8.json", 1, 5U)]
    [InlineData("warrior-l12.json", 3, 9U)] [InlineData("warrior-l16.json", 7, 13U)]
    public void SavedHeroFlagsReachRealFactoryPublicationAndExactFreshHostRestore(string file, int bits, uint sectionStart)
    {
        var definition = File.ReadAllText(Path.Combine(HellMetadataTestFixture.RepositoryRoot(), "tools/native-test-heroes", file));
        Assert.Equal((AuthoritativeTownWarpUnlocks)bits, NativeTestParticipant.Parse(definition).TownWarpUnlocks);
        var adapter = Create(definition);
        adapter.InitializeParticipant("section", new(0) { EntityId = 17 });
        var first = adapter.CreateSnapshot("section", 17, 0);
        var town = first.LevelGeometry.Single(level => level.LevelId == 0);
        Assert.Contains(town.WarpTriggers, route => route.TargetLevelId == sectionStart && route.Available);
        foreach (var (depth, bit) in new[] { (5U, 1), (9U, 2), (13U, 4) })
            Assert.Equal((bits & bit) != 0, town.WarpTriggers.Any(route => route.TargetLevelId == depth && route.Available));
        var cohort = (IAuthoritativeGameCohortAdapter)adapter;
        var saved = cohort.CaptureCohortState();
        // Restore must use the saved Town owner, not overwrite it with the destination fixture's flags.
        var fresh = Create(JsonSerializer.Serialize(NativeTestParticipant.Parse(definition) with { TownWarpUnlocks = AuthoritativeTownWarpUnlocks.None }));
        var restore = (IAuthoritativeGameCohortAdapter)fresh;
        using (var candidate = restore.PrepareCohortRestore(saved)) restore.CommitCohortRestore(candidate);
        Assert.Equal(saved.SerializedState, restore.CaptureCohortState().SerializedState);
        Assert.Equal(first, fresh.CreateSnapshot("section", 17, 0));
    }

    [Theory] [InlineData(8)] [InlineData(128)] [InlineData(255)]
    public void UnsupportedNativeWarpBitsAreRejectedAtHeroLoad(int flags)
    {
        var json = JsonSerializer.Serialize(new { ClassSymbol = "warrior", CharacterLevel = 1, Strength = 30, Magic = 10,
            Dexterity = 20, Vitality = 25, TownWarpUnlocks = flags });
        Assert.Throws<InvalidDataException>(() => NativeTestParticipant.Parse(json));
    }

    private static IAuthoritativeGameHostAdapter Create(string definition)
    {
        var factory = new DiabloAuthoritativeGameHostAdapterFactory(DiabloAuthoritativeGameHostAdapterFactory.CathedralNativeAllClassTownId);
        var start = new AuthoritativePlayerStartConfiguration(null, null, null) {
            StartingLevelId = 0, TestParticipantDefinition = definition,
        };
        var runtime = new GameplayRulesetRuntime<IAuthoritativeGameHostAdapter>(HellRoutingTestFixture.Content.Manifest,
            factory.CreateBuiltInModules(), new Clock(), (content, registry) => factory.Activate(registry, content, start));
        return runtime.Active.Target;
    }
    private sealed class Clock : IAuthoritativeClock { public ulong CurrentTick => 0; }
}
