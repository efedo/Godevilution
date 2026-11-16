using Devilution.Client.Acceptance;
using Devilution.Client.PresentationAssets;

namespace Devilution.Client;

public partial class Main
{
    internal void ObserveNativeObjectArtFrame(NativeSpriteJourneyEvidence evidence) => world?.ObserveNativeObjectArtFrame(evidence);
    internal void ObserveNativeMissileArtFrame(NativeSpriteJourneyEvidence evidence) => world?.ObserveNativeMissileArtFrame(evidence);
    internal void ObserveNativeItemArtFrame(NativeSpriteJourneyEvidence evidence) => evidence.Observe(
        world?.BorrowNativeItemDrawing() ?? Array.Empty<NativeSpriteDrawObservation>(), hud?.NativeItemIconFailure);
}
