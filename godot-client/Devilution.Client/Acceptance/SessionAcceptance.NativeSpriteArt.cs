namespace Devilution.Client.Acceptance;

public partial class SessionAcceptance
{
    private readonly NativeSpriteJourneyEvidence nativeObjectJourneyEvidence = new("object");
    private static bool RequiresNativeObjectArt => System.Environment.GetEnvironmentVariable("GODEVILUTION_NATIVE_DEPTH_REQUIRE_OBJECT_ART") == "1";
    private readonly NativeSpriteJourneyEvidence nativeMissileJourneyEvidence = new("missile");
    private static bool RequiresNativeMissileArt => System.Environment.GetEnvironmentVariable("GODEVILUTION_NATIVE_DEPTH_REQUIRE_MISSILE_ART") == "1";
    private readonly NativeSpriteJourneyEvidence nativeItemJourneyEvidence = new("item");
    private static bool RequiresNativeItemArt => System.Environment.GetEnvironmentVariable("GODEVILUTION_NATIVE_DEPTH_REQUIRE_ITEM_ART") == "1";
    private void CaptureNativeSpriteArtDraws()
    {
        if (RequiresNativeObjectArt && timingObservedMain is { } objectMain) objectMain.ObserveNativeObjectArtFrame(nativeObjectJourneyEvidence);
        if (RequiresNativeItemArt && timingObservedMain is { } main) main.ObserveNativeItemArtFrame(nativeItemJourneyEvidence);
        if (RequiresNativeMissileArt && timingObservedMain is { } missileMain) missileMain.ObserveNativeMissileArtFrame(nativeMissileJourneyEvidence);
    }
    private void CheckNativeSpriteArtDraws() {
        timingObservedMain?.VerifyNativeWorldDraws();
        if (RequiresNativeObjectArt) nativeObjectJourneyEvidence.ThrowIfFailed();
        if (RequiresNativeItemArt) nativeItemJourneyEvidence.ThrowIfFailed();
        if (RequiresNativeMissileArt) nativeMissileJourneyEvidence.ThrowIfFailed();
    }
}
