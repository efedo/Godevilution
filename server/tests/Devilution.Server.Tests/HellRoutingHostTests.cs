using Devilution.Data;
using Devilution.Diablo;
using Devilution.Server.Gameplay;
using Devilution.Client.Protocol;
using Devilution.Server.Host;
using Devilution.Server.Snapshots;
using Devilution.Server.Protocol;
using Devilution.Server.Stores;
using Google.Protobuf;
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

    [Fact] [Trait("Category", "Slow")]
    public void WarriorL16UsesEarnedStatsMagicEquipmentAndKeepsThemThroughHostRestore()
    {
        var root = HellMetadataTestFixture.RepositoryRoot();
        var hero = NativeTestParticipant.Parse(File.ReadAllText(Path.Combine(root, "tools/native-test-heroes/warrior-l16.json")));
        var previousLevelThreshold = File.ReadLines(Path.Combine(root, "server/content/base/experience.tsv")).Skip(1)
            .Select(line => line.Split('\t')).Single(row => uint.Parse(row[0]) == hero.CharacterLevel - 1);
        Assert.Equal(32U, hero.CharacterLevel); Assert.Equal(uint.Parse(previousLevelThreshold[1]), hero.Experience);
        Assert.Equal(5 * ((int)hero.CharacterLevel - 1), hero.Strength - 30 + hero.Magic - 10 + hero.Dexterity - 20 + hero.Vitality - 25);
        Assert.Equal(Enumerable.Range(0, 8).Select(i => (uint)i), hero.Belt!.Keys.Order());
        Assert.All(hero.Belt.Values, value => Assert.Equal("potion_full_healing", value));
        var activation = HellRoutingTestFixture.Activate();
        const string session = "hell-hero";
        var template = activation.PlayerLoadouts.CreateTemplate(session, 0, null, null, null, 0,
            startingPositionX: 75, startingPositionY: 68,
            testStart: hero.ToTestStart(activation.Simulation.Items!, activation));
        var runtime = activation.Simulation.CreateRuntime(template);
        runtime.Write(session, value => value.EntityId = 17);
        var player = runtime.Read(session, value => value);
        Assert.Equal(32U, player.CharacterLevel);
        Assert.Equal(hero.Experience, player.Experience);
        var cohort = activation.Simulation.CaptureCohortState(runtime);
        var codec = new DiabloCohortCodec();
        var serialized = codec.Serialize(cohort);
        var module = new AuthoritativeModuleCohortState("devilution.diablo", 1, cohort.Tick,
            [new(session, player.EntityId)], serialized);
        var fresh = HellRoutingTestFixture.Activate();
        var host = new StoreSimulationExecutor(fresh, (id, _) => fresh.PlayerLoadouts.CreateTemplate(id, 0, null, null, null, 0));
        using (var prepared = host.PrepareCohortRestore(module)) host.CommitCohortRestore(prepared);
        Assert.Equal(serialized, host.CaptureCohortState().SerializedState);
        var wire = host.CreateSnapshot(session, player.EntityId, cohort.Tick);
        var decoded = Devilution.Protocol.V1.Snapshot.Parser.ParseFrom(wire.ToByteArray());
        AuthoritativeSnapshotValidator.Validate(decoded);
        var client = new AuthoritativeClientModel();
        client.Apply(new AuthoritativeClientMessage(Snapshot: decoded));
        var resumed = Assert.Single(client.Snapshot!.Players);
        Assert.Equal(242 * 64, resumed.LifeMaximum);
        Assert.Equal(4, resumed.Equipment.Count(item => item.State.Magical == 1));
    }
}
