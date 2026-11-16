using System.Text;
using System.Text.Json;
using Devilution.Data;
using Devilution.Diablo;
using Devilution.Tools.NativeMonsterArt;
using Devilution.Tools.NativePlayerArt;
using Xunit;

namespace Devilution.Client.Protocol.Tests;

public sealed class NativeMonsterProfileTests
{
    [Fact]
    public void ReadsAvailabilityAndLevelRangesFromTheCompiledProfileAndAddsOnlyEligibleUniquesAndGolem()
    {
        using var fixture = new NativeMonsterArtFixture();
        var root = Path.Combine(fixture.Root, "profile"); Directory.CreateDirectory(root);
        void Pack(string directory, string id, Dictionary<string, string> tables)
        {
            var target = Path.Combine(root, directory); Directory.CreateDirectory(target);
            File.WriteAllText(Path.Combine(target, "content-pack.json"), JsonSerializer.Serialize(new { formatVersion = 1, id, version = "1.0.0" }));
            foreach (var (path, text) in tables) {
                var file = Path.Combine(target, path); Directory.CreateDirectory(Path.GetDirectoryName(file)!); File.WriteAllText(file, text);
            }
        }
        var monsterColumns = AuthoritativeCathedralPopulationCatalog.MonsterColumns;
        var monsterText = new StringBuilder(string.Join('\t', monsterColumns) + "\n");
        for (var id = 0; id < 138; id++) {
            var values = monsterColumns.ToDictionary(c => c, _ => "0"); values["native_monster_id"] = id.ToString();
            values["is_skeleton"] = id is >= 8 and <= 11 or >= 20 and <= 27 ? "1" : "0";
            values["availability"] = id is 0 or 1 or 2 ? "1" : "0"; values["min_dungeon_level"] = id == 1 ? "5" : "1";
            values["max_dungeon_level"] = id == 1 ? "8" : "3"; values["width"] = "64";
            values["minimum_hit_points"] = "1"; values["maximum_hit_points"] = "2";
            for (var i = 0; i < 6; i++) { values[$"frame_{i}"] = "1"; values[$"rate_{i}"] = "1"; }
            monsterText.AppendLine(string.Join('\t', monsterColumns.Select(c => values[c])));
        }
        var objectText = new StringBuilder(string.Join('\t', AuthoritativeCathedralPopulationCatalog.ObjectColumns) + "\n");
        for (var id = 0; id < 109; id++) objectText.AppendLine($"{id}\t0\t1\t1\t64\t0");
        var uniqueText = new StringBuilder(string.Join('\t', AuthoritativeCathedralUniqueMonsterCatalog.Columns) + "\n");
        for (var id = 0; id < 100; id++) {
            var values = AuthoritativeCathedralUniqueMonsterCatalog.Columns.ToDictionary(c => c, _ => "0");
            values["native_unique_id"] = id.ToString(); values["monster_type"] = id == 1 ? "2" : "0";
            values["dungeon_level"] = id is 0 or 1 ? "3" : "16"; values["maximum_hit_points"] = "1";
            uniqueText.AppendLine(string.Join('\t', AuthoritativeCathedralUniqueMonsterCatalog.Columns.Select(c => values[c])));
        }
        Pack("content", "godevilution.cathedral-doors-playtest", new() { ["levels.tsv"] = "level_id\tlevel_symbol\n0\ttown\n1\tcathedral\n2\tcathedral_depth_2\n3\tcathedral_depth_3\n4\tcathedral_depth_4\n" });
        Pack("population", "godevilution.cathedral-native-population-metadata", new() {
            ["population/" + AuthoritativeCathedralPopulationCatalog.MonsterTableName] = monsterText.ToString(),
            ["population/" + AuthoritativeCathedralPopulationCatalog.ObjectTableName] = objectText.ToString(),
            ["population/" + AuthoritativeCathedralUniqueMonsterCatalog.TableName] = uniqueText.ToString(),
        });
        Pack("runtime", "godevilution.cathedral-native-runtime", new() { ["native_cathedral_runtime/native-character-start.tsv"] =
            "class_id\tclass_symbol\thero_base_life_maximum\thero_base_mana_maximum\thero_light_radius\thero_idle_frames\n0\twarrior\t4480\t640\t10\t10\n" });
        var content = ContentPackLoader.LoadManifestDirectory(Path.Combine(root, "content"));
        var population = ContentPackLoader.LoadManifestDirectory(Path.Combine(root, "population"));
        var runtime = ContentPackLoader.LoadManifestDirectory(Path.Combine(root, "runtime"));
        var hash = new ContentManifest(content.Id, content.Version, [content, population, runtime]).Sha256;
        File.WriteAllText(Path.Combine(root, "cathedral-native-class-progression-playtest.json"), JsonSerializer.Serialize(new {
            formatVersion = 4, adapterId = NativePlayerArtProfiles.ClassProgressionAdapterId,
            contentDirectory = "content", contentId = content.Id, contentVersion = content.Version, contentManifestHash = hash,
            populationDirectory = "population", populationPackId = population.Id, populationPackVersion = population.Version,
            runtimeDirectory = "runtime", runtimePackId = runtime.Id, runtimePackVersion = runtime.Version, nativeDepth = 4, heroClassSymbol = "warrior",
        }));
        var selected = NativeMonsterArtProfiles.Load([root]);
        Assert.Equal(new[] { 0, 2, 109 }, selected.Types.Select(t => t.Type).Distinct().Order());
        Assert.DoesNotContain(selected.Types, t => t.Type == 1); // The available type only belongs on L5-L8.
        Assert.Equal(1, Assert.Single(selected.UniqueTypes).UniqueType); // Quest-only unique zero is suppressed by the profile policy.
        Assert.Equal(5, selected.Bindings.Count);
        Assert.All(selected.Bindings, b => Assert.Equal(hash, b.ContentManifestHash));
        Assert.Contains(selected.Types, t => t.Type == 109 && t.Location == "town");
        var inconsistent = selected with { Types = [new(0, "cathedral")], UniqueTypes = [] };
        var mismatch = Assert.Throws<InvalidDataException>(() => NativeMonsterArtCompiler.Import(fixture.Options(), inconsistent));
        Assert.Contains("disagrees with the compiled population", mismatch.Message);

        // An unverified directory cannot supply a replacement population pool.
        Assert.Throws<DirectoryNotFoundException>(() => NativeMonsterArtProfiles.Load([Path.Combine(root, "not-a-profile")]));
    }
}
