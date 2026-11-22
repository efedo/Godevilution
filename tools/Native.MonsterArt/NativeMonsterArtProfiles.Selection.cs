using Devilution.Diablo;

namespace Devilution.Tools.NativeMonsterArt;

public static partial class NativeMonsterArtProfiles
{
    /** GetLevelMTypes/PlaceUniques: all possible pool entries, eligible uniques, and the reserved Golem. */
    internal static NativeMonsterProfileSelection SelectPopulation(AuthoritativeCathedralPopulationCatalog pool,
        AuthoritativeCathedralUniqueMonsterCatalog uniques, IReadOnlyList<Devilution.Client.PresentationAssets.NativeMonsterProfileBinding> bindings,
        bool cathedralQuests = false, AuthoritativeCatacombsQuestAssets? catacombsQuests = null, bool hellQuests = false)
    {
        var types = new HashSet<NativeMonsterTypeBinding>();
        var uniqueTypes = new HashSet<NativeMonsterUniqueBinding>();
        foreach (var binding in bindings) {
            var level = binding.LevelId; var location = binding.Location;
            types.Add(new(AuthoritativeCathedralPopulationParameters.GolemNativeType, location));
            if (level == 0) continue;
            // monsters.cpp GetLevelMTypes: L16 bypasses ordinary availability (Diablo is Never).
            // InitMonsters still calls PlaceUniqueMonsters afterwards: Sir Gorash uses the loaded Blood Knight.
            var eligible = level == 16 ? new HashSet<int> { 108, 96, 110 } // MT_ADVOCATE, MT_RBLACK, MT_DIABLO
                : pool.Monsters.Where(row => row.Availability != AuthoritativeCathedralMonsterAvailability.Never
                    && level >= row.MinDungeonLevel && level <= row.MaxDungeonLevel).Select(row => row.NativeMonsterId).ToHashSet();
            foreach (var type in eligible) types.Add(new(type, location));
            if (cathedralQuests && level is 2 or 4) {
                foreach (var row in uniques.Definitions.Where(row => level == 2
                    ? row.NativeUniqueId == 9 : row.NativeUniqueId is 0 or 3)) {
                    types.Add(new(row.MonsterType, location));
                    uniqueTypes.Add(new(row.NativeUniqueId, row.MonsterType, location));
                }
                if (level == 4) {
                    types.Add(new(12, location)); // banner1.dun, MT_RFALLSD
                    types.Add(new(31, location)); // banner1.dun, MT_UNSEEN
                }
            }
            if (catacombsQuests is not null && level is >= 5 and <= 8) {
                foreach (var type in catacombsQuests.MapMonsterTypes((int)level)) types.Add(new(type, location));
                if (level == 8) {
                    var zhar = uniques.Definitions.Single(row => row.NativeUniqueId == AuthoritativeCatacombsQuestAssets.ZharUnique);
                    types.Add(new(zhar.MonsterType, location));
                    uniqueTypes.Add(new(zhar.NativeUniqueId, zhar.MonsterType, location));
                }
            }
            if (hellQuests && level is 13 or 14) {
                var row = uniques.Definitions.Single(value => AuthoritativeHellQuests.IsSideQuestUnique(level, value.NativeUniqueId));
                types.Add(new(row.MonsterType, location));
                uniqueTypes.Add(new(row.NativeUniqueId, row.MonsterType, location));
            }
            // PlaceUniqueMonsters skips a row unless GetLevelMTypes could include its base type.
            // Unused rows such as Soulslash/MT_UNRAV have no archive art and can never spawn.
            foreach (var row in uniques.Definitions)
                if (level == row.DungeonLevel && eligible.Contains(row.MonsterType)
                    && !AuthoritativeCathedralUniqueMonsterCatalog.QuestOnlyNativeIds.Contains(row.NativeUniqueId)) {
                    types.Add(new(row.MonsterType, location)); uniqueTypes.Add(new(row.NativeUniqueId, row.MonsterType, location));
                }
        }
        return new(bindings, types.OrderBy(value => value.Type).ThenBy(value => value.Location, StringComparer.Ordinal).ToArray(),
            uniqueTypes.OrderBy(value => value.UniqueType).ThenBy(value => value.Location, StringComparer.Ordinal).ToArray()) {
                Definitions = pool.Monsters.ToDictionary(value => value.NativeMonsterId),
            };
    }
}
