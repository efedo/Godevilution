namespace Devilution.Client.Acceptance;

public partial class SessionAcceptance
{
    private readonly NativeSpriteJourneyEvidence nativeItemJourneyEvidence = new("item");
    private static bool RequiresNativeItemArt => System.Environment.GetEnvironmentVariable("GODEVILUTION_NATIVE_DEPTH_REQUIRE_ITEM_ART") == "1";
    private void CaptureNativeSpriteArtDraws()
    {
        if (RequiresNativeItemArt && timingObservedMain is { } main) main.ObserveNativeItemArtFrame(nativeItemJourneyEvidence);
    }
    private void CheckNativeSpriteArtDraws() { if (RequiresNativeItemArt) nativeItemJourneyEvidence.ThrowIfFailed(); }
}
