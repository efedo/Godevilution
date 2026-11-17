using Devilution.Data;
using Devilution.Diablo;
using Devilution.Server.Stores;
using Devilution.Tests;
using Xunit;

namespace Devilution.Server.Tests;

public sealed class LegacyNativeEnemyMemoryCheckpointTests
{
    private static readonly Lazy<ComposedContent> CathedralContent = new(() => LegacyContent(false));
    private static readonly Lazy<ComposedContent> TownContent = new(() => LegacyContent(true));

    // These formats used class-bound Cathedral profiles, before the all-class
    // start table and Catacombs/Caves population sidecars.
    private static ComposedContent LegacyContent(bool town)
    {
        var packs = new List<ContentPack>();
        foreach (var pack in CavesRunTestFixture.Content.Manifest.Packs) {
            var tables = pack.Tables.Where(table => !table.SourcePath.StartsWith("native_catacombs", StringComparison.Ordinal)
                && !table.SourcePath.StartsWith("native_caves", StringComparison.Ordinal)
                && (town || !table.SourcePath.StartsWith("native_town_geometry/", StringComparison.Ordinal)))
                .Select(table => {
                    if (!table.SourcePath.EndsWith(AuthoritativeCathedralNativeCharacterStart.TableName, StringComparison.Ordinal)) return table;
                    var lines = table.ToCanonicalTsv().Split('\n', StringSplitOptions.RemoveEmptyEntries);
                    return TsvTable.Parse(table.SourcePath, lines[0] + "\n" + lines.Single(line => line.StartsWith(town ? "0\t" : "1\t", StringComparison.Ordinal)) + "\n");
                }).ToArray();
            if (tables.Length > 0) packs.Add(new(pack.Id, pack.Version, tables, schema: pack.Schema));
        }
        return ComposedContent.Compose(new(packs[0].Id, packs[0].Version, packs));
    }

    [Theory]
    [Trait("Category", "Slow")]
    [InlineData(5)] [InlineData(6)] [InlineData(7)] [InlineData(8)]
    [InlineData(9)] [InlineData(10)] [InlineData(11)] [InlineData(12)]
    public void RestoredCathedralSessionsOnlyPersistEnemyMemoryInSupportedFormats(int version)
    {
        DiabloContentActivation Activate()
        {
            var boot = new DiabloContentBootstrap(DiabloSimulationFactory.Instance);
            var content = (version == 11 ? TownContent : CathedralContent).Value;
            return version switch {
                9 => boot.ActivateNativeProgression(content, 2588),
                10 => boot.ActivateNativeDepthProgression(content, 2588),
                11 => boot.ActivateNativeTownProgression(content, 2588),
                12 => CavesRunTestFixture.Activate(1),
                _ => boot.ActivateNativePopulation(content, 2588),
            };
        }
        var initial = Activate();
        var start = (from y in Enumerable.Range(16, 80)
                     from x in Enumerable.Range(16, 80)
                     where initial.Simulation.WorldState.IsWalkable(1, x, y)
                     select (X: x, Y: y)).First();
        var runtime = initial.Simulation.CreateRuntime(initial.PlayerLoadouts.CreateTemplate("legacy",
            initial.NativeCharacterStart!.ClassId, null, null, null, 1,
            startingPositionX: start.X, startingPositionY: start.Y));
        runtime.Write("legacy", player => player.EntityId = 0x70000001);
        var saved = initial.Simulation.CaptureCohortState(runtime);
        if (version < 9) saved = saved with {
            FormatVersion = version,
            NativeSarcophagi = version >= 6 ? initial.Simulation.WorldState.CaptureNativeSarcophagi() : null,
            NativeBarrels = version >= 7 ? initial.Simulation.WorldState.CaptureNativeBarrels() : null,
            NativeTraps = version >= 8 ? initial.Simulation.WorldState.CaptureNativeTraps() : null,
        };
        Assert.Equal(version, saved.FormatVersion);
        var codec = new DiabloCohortCodec();
        var bytes = codec.Serialize(saved);
        var fresh = Activate();
        var candidate = fresh.CohortCandidateFactory!(codec.Deserialize(bytes));
        var restored = candidate.CreateRuntime();
        var world = candidate.Simulation.WorldState;
        var actor = world.CombatTargets.Values.First(monster => monster.NativeInitialization is not null
            && monster.LevelId == 1 && monster.HitPoints > 0 && !monster.IsPlayerMinion);
        var adjacent = new[] { (1, 0), (-1, 0), (0, 1), (0, -1) }
            .Select(offset => (X: actor.PositionX + offset.Item1, Y: actor.PositionY + offset.Item2))
            .First(cell => world.IsWalkable(1, cell.X, cell.Y)
                && !world.IsOccupied(1, cell.X, cell.Y, [], actor.EntityId));
        restored.Write("legacy", player => { player.PositionX = adjacent.X; player.PositionY = adjacent.Y; });
        restored.AdvanceTo(1);
        var captured = candidate.Simulation.CaptureCohortState(restored);
        if (version < 12)
            Assert.All(captured.CombatTargets, target => Assert.Null(target.Monster.NativeAiVars));
        else
            Assert.Equal(new AuthoritativeCathedralPopulationPoint(adjacent.X, adjacent.Y),
                captured.CombatTargets.Single(target => target.Monster.EntityId == actor.EntityId).Monster.NativeAiVars!.LastSeenEnemy);
        var updated = codec.Serialize(captured);
        Assert.Equal(updated, codec.Serialize(codec.Deserialize(updated)));
        var again = Activate().CohortCandidateFactory!(codec.Deserialize(updated));
        var recaptured = again.Simulation.CaptureCohortState(again.CreateRuntime());
        Assert.Equal(captured.CombatTargets.Single(target => target.Monster.EntityId == actor.EntityId).Monster.NativeAiVars,
            recaptured.CombatTargets.Single(target => target.Monster.EntityId == actor.EntityId).Monster.NativeAiVars);
    }
}
