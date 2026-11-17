using Devilution.Engine;

namespace Devilution.Diablo;

public sealed partial class DiabloCombatCommandProcessor
{
    private const uint NativeSearchFlag = 1 << 8;
    private const uint NativeCanOpenDoorFlag = 1 << 9;

    private static bool IsNativeCavesActor(AuthoritativeCombatTarget monster)
        => IsNativeCatacombsActor(monster) && monster.NativeInitialization!.DungeonDepth is >= 9 and <= 12;

    private static bool NativeCavesStanding(AuthoritativeCombatTarget monster)
        => IsNativeStanding(monster) && monster.AvoidanceDelayTicks == 0 && monster.RhinoDelayTicks == 0
            && monster.SkeletonMeleeDelayTicks == 0 && !monster.GargoyleSpecialActive;

    /** monsters.cpp AiPlanPath, before the AI: only native Caves actors opt into the previously absent SEARCH path. */
    private bool NativeCavesAiPlanPath(AuthoritativeCombatTarget monster, AuthoritativePlayerState enemy,
        IReadOnlyList<AuthoritativePlayerState> players)
    {
        if (!IsNativeCavesActor(monster) || (monster.NativeInitialization!.InitialState.Flags & NativeSearchFlag) == 0
            || monster.ActiveForTicks == 0 || !NativeCavesStanding(monster)
            || monster.NativeAiVars is { Goal: not (NativeNormalGoal or NativeMoveGoal) }
            || monster.NativeSneak is { Retreat: true } || (monster.PositionX, monster.PositionY) == (1, 0)) return false;
        var vars = monster.NativeAiVars ?? InitialNativeAiVars;
        var clear = DeterministicGridLineTraversal.HasNativeLineClear(monster.PositionX, monster.PositionY,
            enemy.FuturePositionX, enemy.FuturePositionY,
            (x, y) => world.IsNativeMonsterTileWalkable(monster.LevelId, x, y) && NativeChargeTileSafe(monster, x, y));
        if (!clear || vars.PathCount is >= 5 and < 8) {
            if ((monster.NativeInitialization.InitialState.Flags & NativeCanOpenDoorFlag) != 0)
                NativeMonstCheckDoors(monster, players);
            vars = vars with { PathCount = unchecked((byte)(vars.PathCount + 1)) };
            monster.RestoreNativeAiVars(vars);
            if (vars.PathCount < 5) return false;
            if (NativeCavesAiPlanWalk(monster, enemy, players)) return true;
        }
        if (vars.PathCount != 0) monster.RestoreNativeAiVars(vars with { PathCount = 0 });
        return false;
    }

    /** monsters.cpp AiPlanWalk/IsTileAccessible: native A* (25 steps), optionally traversing closed doors, then RandomWalk. */
    private bool NativeCavesAiPlanWalk(AuthoritativeCombatTarget monster, AuthoritativePlayerState enemy,
        IReadOnlyList<AuthoritativePlayerState> players)
    {
        var canOpen = (monster.NativeInitialization!.InitialState.Flags & NativeCanOpenDoorFlag) != 0;
        bool Available(int x, int y)
            => !world.HasNativeActorMarker(monster.LevelId, x, y, players)
                && world.IsNativeMonsterTileWalkable(monster.LevelId, x, y, canOpen)
                && NativeChargeTileSafe(monster, x, y);
        bool CanStep(int sx, int sy, int x, int y)
            => sx == x || sy == y || NativeCavesNotSolid(monster.LevelId, sx, y) && NativeCavesNotSolid(monster.LevelId, x, sy);
        var path = AuthoritativeNativePlayerPathfinder.FindPath(monster.PositionX, monster.PositionY,
            enemy.FuturePositionX, enemy.FuturePositionY, 25, Available, CanStep);
        if (path.Length == 0) return false;
        ReadOnlySpan<int> facing = [0, 5, 3, 7, 1, 4, 6, 0, 2];
        var step = FindNativeRandomWalkStepFromRandom(monster, facing[path[0]], players);
        if (step is { } destination) monster.BeginMovement(destination.X, destination.Y);
        return true;
    }

    /** monsters.cpp IsRelativeMoveOK: the native asymmetric corner checks around a closed door, plus tile safety/occupancy. */
    private bool NativeCavesRelativeMoveOk(AuthoritativeCombatTarget monster, int direction, IReadOnlyList<AuthoritativePlayerState> players)
    {
        var x = monster.PositionX; var y = monster.PositionY;
        var delta = DirectionDisplacements[direction];
        if (!world.IsNativeMonsterTileWalkable(monster.LevelId, x + delta.X, y + delta.Y)
            || world.HasNativeActorMarker(monster.LevelId, x + delta.X, y + delta.Y, players)
            || !NativeChargeTileSafe(monster, x + delta.X, y + delta.Y)) return false;
        return direction switch {
            6 => NativeCavesNotSolid(monster.LevelId, x + 1, y),
            2 => NativeCavesNotSolid(monster.LevelId, x, y + 1),
            4 => NativeCavesNotSolid(monster.LevelId, x, y - 1) && NativeCavesNotSolid(monster.LevelId, x - 1, y),
            0 => NativeCavesNotSolid(monster.LevelId, x, y + 1) && NativeCavesNotSolid(monster.LevelId, x + 1, y),
            _ => true,
        };
    }

    /** monsters.cpp Monster::isDirOK checks the candidate before RandomWalk tries the next direction. */
    private bool NativeCavesIsDirOk(AuthoritativeCombatTarget monster, int direction, IReadOnlyList<AuthoritativePlayerState> players)
    {
        if (!NativeCavesRelativeMoveOk(monster, direction, players)) return false;
        var offset = DirectionDisplacements[direction];
        var x = monster.PositionX + offset.X; var y = monster.PositionY + offset.Y;
        if (monster.LeaderRelation == AuthoritativeMonsterLeaderRelation.Leashed) {
            return world.CombatTargets.TryGetValue(monster.LeaderEntityId, out var leader)
                && leader.LevelId == monster.LevelId
                && DeterministicGridMetrics.ChebyshevDistance(x, y, leader.FuturePositionX, leader.FuturePositionY) < 4;
        }
        if (monster.PackSize == 0) return true;
        var count = 0;
        foreach (var member in world.CombatTargets.Values)
            if (member.LevelId == monster.LevelId && member.LeaderEntityId == monster.EntityId
                && member.LeaderRelation == AuthoritativeMonsterLeaderRelation.Leashed
                && (member.HitPointsQ6 > 0 || member.DeathTicksRemaining > 0 || member.IsPetrified)
                && member.NativeAiVars is not { Charging: true }
                && DeterministicGridMetrics.ChebyshevDistance(x, y, member.PositionX, member.PositionY) < 4) count++;
        return count == monster.PackSize;
    }

    private bool NativeCavesNotSolid(uint levelId, int x, int y)
    {
        var geometry = world.FindLevelGeometry(levelId);
        if (geometry is null) return world.IsWalkable(levelId, x, y);
        return geometry.ContainsPosition(x, y) && (geometry.NativePieceLayer.Count == 0
            ? geometry.IsWalkable(x, y)
            : !geometry.NativePieceProperties.GetValueOrDefault(geometry.NativePieceLayer[y * geometry.Width + x])
                .HasFlag(AuthoritativeDunTileFlags.Solid));
    }

    /** AiAvoidance/RhinoAi call MonstCheckDoors while standing and awake but no longer visible. */
    private void CheckNativeCavesMeleeDoors(AuthoritativeCombatTarget monster, IReadOnlyList<AuthoritativePlayerState> players)
    {
        if (!IsNativeCavesActor(monster) || !NativeCavesStanding(monster) || monster.ActiveForTicks is <= 0 or >= NativeFullActiveWindow)
            return;
        if (monster.NativeAi is "GoatMelee" or "Rhino") NativeMonstCheckDoors(monster, players);
    }

}
