using Devilution.Protocol.V1;

namespace Devilution.Client.Acceptance;

/** Reads a quest's native unique monster. Fights on the way to an objective can kill it before the stage asks for it. */
internal static class NativeQuestUniqueState
{
    internal static MonsterSnapshot? Live(Snapshot snapshot, uint level, uint unique)
        => snapshot.Monsters.SingleOrDefault(value => value.LevelId == level && value.Alive
            && value.HasNativeUniqueType && value.NativeUniqueType == unique);

    /**
     * The server completes the quest at death but adds the corpse only when the dying monster is replaced, so a
     * completed quest counts only together with the dying row. Completion alone does not show that the unique existed.
     */
    internal static bool Defeated(Snapshot snapshot, uint level, uint unique, uint quest)
        => Live(snapshot, level, unique) is null
            && (snapshot.Corpses.Any(value => value.LevelId == level && value.HasNativeUniqueType && value.NativeUniqueType == unique)
                || snapshot.Quests.Any(value => value.QuestId == quest && value.Completed)
                    && snapshot.Monsters.Any(value => value.LevelId == level && !value.Alive
                        && value.HasNativeUniqueType && value.NativeUniqueType == unique));

    internal static MonsterSnapshot Require(Snapshot snapshot, uint level, uint unique, uint quest)
        => Live(snapshot, level, unique) ?? throw new InvalidOperationException(DescribeMissing(snapshot, level, unique, quest));

    internal static string DescribeMissing(Snapshot snapshot, uint level, uint unique, uint quest)
    {
        var state = snapshot.Quests.FirstOrDefault(value => value.QuestId == quest);
        var others = string.Join(", ", snapshot.Monsters.Where(value => value.HasNativeUniqueType)
            .Select(value => $"{value.NativeUniqueType}@L{value.LevelId}:hp{value.HitPoints}"));
        return $"Quest {quest} unique {unique} is not alive on L{level} at tick {snapshot.Tick}: "
            + $"hero on L{snapshot.Players.FirstOrDefault()?.LevelId}; defeated={Defeated(snapshot, level, unique, quest)}; "
            + $"quest variable={state?.Variable1}, completed={state?.Completed}; "
            + $"{snapshot.Monsters.Count(value => value.LevelId == level)} monsters published on the floor; uniques [{others}].";
    }
}
