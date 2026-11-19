using Devilution.Protocol.V1;

namespace Devilution.Protocol;

/** DiabloUI game_selection.cpp IsDifficultyAllowed. */
public static class NativeMultiplayerDifficulty
{
    public static uint MinimumLevel(GameDifficulty difficulty) => difficulty switch {
        GameDifficulty.Normal => 1,
        GameDifficulty.Nightmare => 20,
        GameDifficulty.Hell => 30,
        _ => throw new ArgumentOutOfRangeException(nameof(difficulty)),
    };
}
