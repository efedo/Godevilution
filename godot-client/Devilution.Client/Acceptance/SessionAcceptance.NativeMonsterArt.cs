using Devilution.Client.Protocol;

namespace Devilution.Client.Acceptance;

public partial class SessionAcceptance
{
    private readonly NativeMonsterJourneyEvidence nativeMonsterJourneyEvidence = new();
    private static bool RequiresNativeMonsterArt => System.Environment.GetEnvironmentVariable("GODEVILUTION_NATIVE_DEPTH_REQUIRE_MONSTER_ART") == "1";

    private async Task RequireNativeMonsterArtBeforeClickAsync(Main main, int x, int y)
    {
        if (!RequiresNativeMonsterArt || main.ObservedSnapshot is not { } snapshot || snapshot.Players.Count == 0) return;
        var target = AuthoritativeTargetSelector.SelectCombatTarget(snapshot, snapshot.Players[0].EntityId, x, y);
        if (target is null || !snapshot.Monsters.Any(monster => monster.EntityId == target)) return;
        var level = snapshot.Players[0].LevelId;
        await Until(() => nativeMonsterJourneyEvidence.Observe(level, target.Value, snapshot.Tick, main.ObservedNativeMonsterDrawing),
            $"Native monster {target} on L{level} did not draw with its native sheet before combat; pack: {main.ObservedNativeMonsterPack?.Diagnostic}", 10);
    }
}
