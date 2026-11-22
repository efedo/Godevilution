namespace Devilution.Diablo;

public sealed partial class DiabloCombatCommandProcessor
{
    // Cathedral cohort formats 5-11 cannot persist NativeAiVars. Keep their
    // compatibility controller until the run has the format-12 owner contract.
    private bool CanRememberNativeEnemyPosition(AuthoritativeCombatTarget monster)
        => OwnsNativeMonsterTiming(monster) && !monster.IsPlayerMinion
            && (monster.NativeInitialization is { IsDungeonMonster: true }
                || world.HasNativeProgression
                    && world.NativeProgressionCohortFormatVersion >= DiabloCohortState.NativeCatacombsProgressionFormatVersion);

    private int NativeRememberedEnemyDirection(AuthoritativeCombatTarget monster, AuthoritativePlayerState player)
    {
        var last = CanRememberNativeEnemyPosition(monster)
            ? monster.NativeAiVars?.LastSeenEnemy ?? monster.NativeInitialization?.InitialState.Last : null;
        return last is { } point
            ? GetDirection(monster.PositionX, monster.PositionY, point.X, point.Y)
            : GetDirection(monster.PositionX, monster.PositionY, player.PositionX, player.PositionY);
    }

    private bool NativeSameTransparencyRegion(AuthoritativeCombatTarget monster, AuthoritativePlayerState player)
        => world.FindLevelGeometry(monster.LevelId)?.IsSameTransparencyRegion(monster.PositionX,
            monster.PositionY, player.FuturePositionX, player.FuturePositionY) ?? true;

    /** monsters.cpp: these AIs pass position.last to RandomWalk/RoundWalk; Zombie/Fat/Sneak use live targets. */
    private int NativeMovementDirection(AuthoritativeCombatTarget monster, AuthoritativePlayerState player)
        // Fallen's Normal goal delegates to SkeletonAi; its rally Attack goal
        // pursues the live enemy. Fear already supplies an explicit retreat direction.
        => (monster.NativeAi == "Fallen" && monster.FallenRallyTicks == 0 && !monster.FallenRallyAttackPending
            || monster.NativeAi is "SkeletonMelee" or "Scavenger" or "GoatMelee" or "Gharbad" or "Gargoyle"
            or "Rhino" or "SkeletonKing" or "Butcher" or "HorkDemon" or "Bat" or "Counselor" or "Zhar"
            or "GoatRanged" or "Acid" or "AcidUnique" or "Magma" or "Storm" or "Mega"
            or "Snake" or "Succubus" or "LazarusSuccubus" or "Diablo")
                ? NativeRememberedEnemyDirection(monster, player)
                : GetDirection(monster.PositionX, monster.PositionY, player.PositionX, player.PositionY);
}
