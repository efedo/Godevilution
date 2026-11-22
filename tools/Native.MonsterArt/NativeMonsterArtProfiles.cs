using System.Text.Json;
using Devilution.Data;
using Devilution.Diablo;
using Devilution.Tools.NativePlayerArt;
using Devilution.Client.PresentationAssets;

namespace Devilution.Tools.NativeMonsterArt;

public readonly record struct NativeMonsterTypeBinding(int Type, string Location);
public readonly record struct NativeMonsterUniqueBinding(int UniqueType, int Type, string Location);
public sealed record NativeMonsterProfileSelection(IReadOnlyList<NativeMonsterProfileBinding> Bindings,
    IReadOnlyList<NativeMonsterTypeBinding> Types, IReadOnlyList<NativeMonsterUniqueBinding> UniqueTypes)
{
    internal IReadOnlyDictionary<int, AuthoritativeCathedralRawMonsterDefinition> Definitions { get; init; }
        = new Dictionary<int, AuthoritativeCathedralRawMonsterDefinition>();
}

/** Reads the verified profile's population pools, including uniques and the always-reserved Golem. */
public static partial class NativeMonsterArtProfiles
{
    public static NativeMonsterProfileSelection Load(IReadOnlyList<string> directories)
    {
        var verified = NativePlayerArtProfiles.LoadDirectories(directories);
        var bindings = verified.LevelBindings
            .Select(b => new NativeMonsterProfileBinding(b.ContentManifestHash, b.LevelId, b.Location)).ToArray();
        var types = new HashSet<NativeMonsterTypeBinding>(); var uniques = new HashSet<NativeMonsterUniqueBinding>();
        var definitions = new Dictionary<int, AuthoritativeCathedralRawMonsterDefinition>();
        foreach (var directory in directories) {
            var classFile = Path.Combine(directory, "cathedral-native-class-progression-playtest.json");
            if (!File.Exists(classFile)) classFile = Path.Combine(directory, "cathedral-native-depth-progression-playtest.json");
            using var document = JsonDocument.Parse(File.ReadAllBytes(classFile));
            var populationDirectory = document.RootElement.GetProperty("populationDirectory").GetString()!;
            var cathedralQuestPath = Path.Combine(directory, AuthoritativeCathedralQuestPieces.SidecarDirectory);
            IncludePack(Path.Combine(directory, populationDirectory), bindings.Where(b => b.LevelId is >= 1 and <= 4).Select(b => b.LevelId),
                cathedralQuests: verified.IncludesCathedralQuests && Directory.Exists(cathedralQuestPath)
                    ? AuthoritativeCathedralQuestPieces.LoadDirectory(cathedralQuestPath) : null);
            var catacombsPath = Path.Combine(directory, AuthoritativeCatacombsPopulationMetadata.ProfileSidecarDirectory);
            if (Directory.Exists(catacombsPath)) {
                var questPath = Path.Combine(directory, AuthoritativeCatacombsQuestAssets.DirectoryName);
                IncludePack(catacombsPath, bindings.Where(b => b.LevelId is >= 5 and <= 8).Select(b => b.LevelId),
                    catacombsQuests: Directory.Exists(questPath) ? AuthoritativeCatacombsQuestAssets.LoadDirectory(questPath) : null);
            }
            var cavesPath = Path.Combine(directory, AuthoritativeCavesPopulationMetadata.ProfileSidecarDirectory);
            if (Directory.Exists(cavesPath))
                IncludePack(cavesPath, bindings.Where(b => Devilution.Domain.NativeDungeonFamilies.Caves.Contains(b.LevelId)).Select(b => b.LevelId));
            var betrayer = false;
            var setPath = Path.Combine(directory, AuthoritativeSetLevelAssets.DirectoryName);
            if (Directory.Exists(setPath)) {
                var sets = AuthoritativeSetLevelAssets.LoadDirectory(setPath);
                foreach (var (type, depth) in sets.MonsterArt())
                    types.Add(new(type, Devilution.Domain.NativeDungeonFamilies.Location((uint)depth)));
                uniques.Add(new(1, 50, "cathedral"));
                betrayer = sets.BetrayerTiming is not null;
                if (betrayer) IncludeBetrayer("cathedral");
            }
            var hellPath = Path.Combine(directory, AuthoritativeHellPopulationMetadata.ProfileSidecarDirectory);
            if (Directory.Exists(hellPath))
                IncludePack(hellPath, bindings.Where(b => Devilution.Domain.NativeDungeonFamilies.Hell.Contains(b.LevelId)).Select(b => b.LevelId),
                    hellQuests: File.Exists(Path.Combine(directory, AuthoritativeCathedralQuestPieces.SidecarDirectory, NativeCampaignContent.HellSpeechTable)));
            if (betrayer) IncludeBetrayer("hell");
        }
        // GetLevelMTypes/InitGolems reserve this type even though its ordinary availability is Never.
        foreach (var location in bindings.Select(b => b.Location).Distinct())
            types.Add(new(AuthoritativeCathedralPopulationParameters.GolemNativeType, location));
        return new(bindings, types.OrderBy(b => b.Type).ThenBy(b => b.Location, StringComparer.Ordinal).ToArray(),
            uniques.OrderBy(b => b.UniqueType).ThenBy(b => b.Location, StringComparer.Ordinal).ToArray()) { Definitions = definitions };

        void IncludeBetrayer(string location)
        {
            types.Add(new(AuthoritativeBetrayer.LazarusType, location));
            types.Add(new(AuthoritativeBetrayer.GuardType, location));
            uniques.Add(new(AuthoritativeBetrayer.Lazarus, AuthoritativeBetrayer.LazarusType, location));
            uniques.Add(new(AuthoritativeBetrayer.RedVex, AuthoritativeBetrayer.GuardType, location));
            uniques.Add(new(AuthoritativeBetrayer.BlackJade, AuthoritativeBetrayer.GuardType, location));
        }

        void IncludePack(string directory, IEnumerable<uint> levels, AuthoritativeCathedralQuestPieces? cathedralQuests = null,
            AuthoritativeCatacombsQuestAssets? catacombsQuests = null, bool hellQuests = false)
        {
            var tables = ContentPackLoader.LoadManifestDirectory(directory).Tables;
            TsvTable Table(string name)
            {
                var matches = tables.Where(t => Path.GetFileName(t.SourcePath) == name).ToArray();
                if (matches.Length != 1) throw new InvalidDataException($"Native monster profile requires one population table: {name}");
                return TsvTable.Parse(name, matches[0].ToCanonicalTsv());
            }
            var pool = AuthoritativeCathedralPopulationCatalog.LoadTables(Table(AuthoritativeCathedralPopulationCatalog.MonsterTableName),
                Table(AuthoritativeCathedralPopulationCatalog.ObjectTableName));
            var uniquePool = AuthoritativeCathedralUniqueMonsterCatalog.LoadTable(Table(AuthoritativeCathedralUniqueMonsterCatalog.TableName));
            foreach (var row in pool.Monsters) {
                if (definitions.TryGetValue(row.NativeMonsterId, out var existing)
                    && (existing.Width != row.Width || existing.HasSpecial != row.HasSpecial
                        || !existing.Frames.SequenceEqual(row.Frames) || !existing.Rates.SequenceEqual(row.Rates)))
                    throw new InvalidDataException("Native profile families disagree on monster animation metadata.");
                definitions[row.NativeMonsterId] = row;
            }
            var selected = SelectPopulation(pool, uniquePool, levels.Distinct()
                .Select(level => new NativeMonsterProfileBinding("", level, Devilution.Domain.NativeDungeonFamilies.Location(level))).ToArray(),
                cathedralQuests, catacombsQuests, hellQuests);
            types.UnionWith(selected.Types);
            uniques.UnionWith(selected.UniqueTypes);
        }
    }
}
