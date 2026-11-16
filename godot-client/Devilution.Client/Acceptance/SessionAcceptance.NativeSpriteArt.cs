namespace Devilution.Client.Acceptance;

public partial class SessionAcceptance
{
    private readonly NativeSpriteJourneyEvidence nativeObjectJourneyEvidence = new("object");
    private static bool RequiresNativeObjectArt => System.Environment.GetEnvironmentVariable("GODEVILUTION_NATIVE_DEPTH_REQUIRE_OBJECT_ART") == "1";
    private readonly NativeSpriteJourneyEvidence nativeMissileJourneyEvidence = new("missile");
    private static bool RequiresNativeMissileArt => System.Environment.GetEnvironmentVariable("GODEVILUTION_NATIVE_DEPTH_REQUIRE_MISSILE_ART") == "1";
    private readonly NativeSpriteJourneyEvidence nativeItemJourneyEvidence = new("item");
    private static bool RequiresNativeItemArt => System.Environment.GetEnvironmentVariable("GODEVILUTION_NATIVE_DEPTH_REQUIRE_ITEM_ART") == "1";
    private bool cavesArtObserved;
    private InvalidOperationException? cavesArtFailure;
    private static bool IsCavesArtFrame(Main main) => main.ObservedSnapshot?.Players.FirstOrDefault() is { } player
        && NativeCavesArtEvidence.IsCaves(player.LevelId);
    private void CaptureNativeSpriteArtDraws()
    {
        if (timingObservedMain is { } cavesMain && IsCavesArtFrame(cavesMain)) {
            cavesArtObserved = true;
            if (cavesMain.ObservedNativeSceneDrawing is { NativeSceneActive: true, LevelId: { } level }) {
                try {
                    foreach (var draw in cavesMain.ObservedNativeObjectDrawing)
                        if (draw.LevelId == level) NativeCavesArtEvidence.RequireObject(level, draw.EntityId, draw.NativeObjectId,
                            draw.NativeArt, draw.GenericFallback, draw.AnchorInsideViewport);
                } catch (InvalidOperationException failure) { cavesArtFailure ??= failure; }
            }
        }
        if (RequiresNativeObjectArt && timingObservedMain is { } objectMain) objectMain.ObserveNativeObjectArtFrame(nativeObjectJourneyEvidence);
        if ((RequiresNativeItemArt || cavesArtObserved) && timingObservedMain is { } main) main.ObserveNativeItemArtFrame(nativeItemJourneyEvidence);
        if ((RequiresNativeMissileArt || cavesArtObserved) && timingObservedMain is { } missileMain) missileMain.ObserveNativeMissileArtFrame(nativeMissileJourneyEvidence);
    }
    private void CheckNativeSpriteArtDraws() {
        if (cavesArtFailure is not null) throw new InvalidOperationException(cavesArtFailure.Message, cavesArtFailure);
        timingObservedMain?.VerifyNativeWorldDraws();
        if (RequiresNativeObjectArt) nativeObjectJourneyEvidence.ThrowIfFailed();
        if (RequiresNativeItemArt || cavesArtObserved) nativeItemJourneyEvidence.ThrowIfFailed();
        if (RequiresNativeMissileArt || cavesArtObserved) nativeMissileJourneyEvidence.ThrowIfFailed();
    }
}
