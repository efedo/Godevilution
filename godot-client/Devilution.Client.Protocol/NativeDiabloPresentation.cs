using Devilution.Protocol;
using Devilution.Protocol.V1;

namespace Devilution.Client.Protocol;

public static class NativeDiabloPresentation
{
    public const uint Level = 16, MonsterType = 110;
    public const int DeathRadius = 8;

    public static MonsterSnapshot? DyingBoss(Snapshot snapshot, uint level)
    {
        if (level != Level || snapshot.NativeDiabloEndingTick == 0) return null;
        for (var index = 0; index < snapshot.Monsters.Count; index++) {
            var boss = snapshot.Monsters[index];
            if (boss.LevelId == level && boss.HasNativeMonsterType && boss.NativeMonsterType == MonsterType && !boss.Alive)
                return boss;
        }
        return null;
    }

    // monsters.cpp MonsterDeath walks each camera axis one cell toward Diablo on each update.
    public static ClientPresentationPosition? Camera(Snapshot? snapshot, PlayerSnapshot? player)
    {
        if (snapshot is null || player is null || DyingBoss(snapshot, player.LevelId) is not { } boss) return null;
        var remaining = snapshot.NativeDiabloEndingTick > snapshot.Tick ? snapshot.NativeDiabloEndingTick - snapshot.Tick : 0;
        var steps = (int)(AuthoritativeNativeDiabloVictoryState.DeathUpdates - Math.Min(remaining, AuthoritativeNativeDiabloVictoryState.DeathUpdates));
        return new(Step(player.PositionX, boss.PositionX, steps), Step(player.PositionY, boss.PositionY, steps));
    }

    private static int Step(int origin, int target, int steps) => origin + Math.Clamp(target - origin, -steps, steps);
}
