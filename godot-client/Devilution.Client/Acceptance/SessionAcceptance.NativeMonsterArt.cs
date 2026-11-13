using Devilution.Client.Protocol;

namespace Devilution.Client.Acceptance;

public partial class SessionAcceptance
{
    private readonly NativeMonsterJourneyEvidence nativeMonsterJourneyEvidence = new();
    private static bool RequiresNativeMonsterArt => System.Environment.GetEnvironmentVariable("GODEVILUTION_NATIVE_DEPTH_REQUIRE_MONSTER_ART") == "1";

    // Read the preceding real _Draw observations before Main prepares/clears the next frame.
    private void CaptureNativeMonsterArtDraws()
    {
        if (RequiresNativeMonsterArt && timingObservedMain is { } main)
            nativeMonsterJourneyEvidence.ObserveFrame(main.ObservedSnapshot, main.ObservedNativeMonsterDrawing);
    }

    private void CheckNativeMonsterArtDraws()
    {
        if (RequiresNativeMonsterArt) nativeMonsterJourneyEvidence.ThrowIfFailed();
    }

    private async Task RequireNativeMonsterCorpseAfterKillAsync(Main main, uint level, uint entity)
    {
        if (!RequiresNativeMonsterArt) return;
        nativeMonsterJourneyEvidence.RecordKill(level, entity);
        // Do not leave via a nearby stair before the kill snapshot has had a real canvas draw.
        await Until(() => nativeMonsterJourneyEvidence.HasRequiredCorpseDraw(level),
            $"Native monster {entity} was killed on L{level} but no native Death corpse draw was observed; "
                + $"pack: {main.ObservedNativeMonsterPack?.Diagnostic}", 10);
    }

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
