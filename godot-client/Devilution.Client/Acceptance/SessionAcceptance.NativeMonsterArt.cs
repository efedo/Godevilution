using Devilution.Client.Protocol;

namespace Devilution.Client.Acceptance;

public partial class SessionAcceptance
{
    private readonly NativeMonsterJourneyEvidence nativeMonsterJourneyEvidence = new();
    private static bool RequiresNativeMonsterArt => System.Environment.GetEnvironmentVariable("GODEVILUTION_NATIVE_DEPTH_REQUIRE_MONSTER_ART") == "1";

    // Read the preceding real _Draw observations before Main prepares/clears the next frame.
    private void CaptureNativeMonsterArtDraws()
    {
        if (timingObservedMain is { } main && (RequiresNativeMonsterArt || IsStrictNativeArtFrame(main)))
            main.ObserveNativeMonsterArtFrame(nativeMonsterJourneyEvidence);
    }

    private void CheckNativeMonsterArtDraws()
    {
        CheckNativeSpriteArtDraws();
        if (RequiresNativeMonsterArt || cavesArtObserved) nativeMonsterJourneyEvidence.ThrowIfFailed();
        if (nativeFightCaptureFailure is not null) throw new InvalidOperationException("Visible native fight capture failed.", nativeFightCaptureFailure);
    }

    private async Task RequireNativeMonsterCorpseAfterKillAsync(Main main, uint level, uint entity)
    {
        if (!RequiresNativeMonsterArt && !NativeCavesArtEvidence.RequiresCompleteArt(level)) return;
        nativeMonsterJourneyEvidence.RecordKill(level, entity);
        // Do not leave via a nearby stair before the kill snapshot has had a real canvas draw.
        await Until(() => nativeMonsterJourneyEvidence.HasRequiredCorpseDraw(level, entity)
                && (nativeFightCaptures is null || nativeFightCaptures.HasPair(level)),
            $"Native monster {entity} was killed on L{level} but no native Death corpse draw was observed; "
                + $"pack: {main.ObservedNativeMonsterPack?.Diagnostic}", 10);
    }

    private async Task RequireNativeMonsterArtBeforeClickAsync(Main main, int x, int y)
    {
        if (main.ObservedSnapshot is not { } snapshot || snapshot.Players.Count == 0
            || !RequiresNativeMonsterArt && !NativeCavesArtEvidence.RequiresCompleteArt(snapshot.Players[0].LevelId)) return;
        var target = AuthoritativeTargetSelector.SelectCombatTarget(snapshot, snapshot.Players[0].EntityId, x, y);
        if (target is null || !snapshot.Monsters.Any(monster => monster.EntityId == target)) return;
        var level = snapshot.Players[0].LevelId;
        nativeFightCaptures?.Target(level, target.Value, snapshot.Tick);
        await Until(() => nativeMonsterJourneyEvidence.Observe(level, target.Value, snapshot.Tick, main.ObservedNativeMonsterDrawing),
            $"Native monster {target} on L{level} did not draw with its native sheet before combat; pack: {main.ObservedNativeMonsterPack?.Diagnostic}", 10);
        if (nativeFightCaptures is not null && nativeFightCaptures.Includes(level))
            await Until(() => nativeFightCaptures.HasFight(level, target.Value),
                $"Native fight target {target} on L{level} did not appear in a visible capture before combat.", 10);
    }
}
