using Devilution.Client.Protocol;
using Devilution.Client.PresentationAssets;
using Devilution.Protocol.V1;

namespace Devilution.Client;

public partial class WorldPresentation
{
    private readonly AuthoritativePresentationEpochGate presentationEpoch = new();
    private bool presentationEpochPending => presentationEpoch.IsPending;
    internal ulong PresentationEpochResetCount { get; private set; }
    private readonly NativePortalPresentation nativePortalPresentation = new();

    /** Freezes presentation animation until a newer admitted model epoch arrives. */
    internal void MarkPresentationEpochPending(ulong admittedRevision)
        => presentationEpoch.WaitForAdmission(admittedRevision);

    private bool ObservePresentationEpoch(Snapshot? next, bool connected, ulong? admittedRevision)
    {
        if (!presentationEpoch.Observe(next is not null, connected, admittedRevision)) return false;
        ResetSmoothLightingEpoch();
        presentationClock.Reset();
        localMovement.Reset();
        nativePlayerPresentationTick = null;
        assets.ResetAnimation();
        nativeTownerClock.Reset();
        // SyncPortals idles existing endpoints on every admission epoch, even with retained art.
        nativePortalPresentation.Reset();
        PresentationEpochResetCount++;
        return true;
    }

    private void ObserveNativePortalSnapshot(Snapshot state, uint level, bool contentChanged, bool epochReset)
    {
        if (contentChanged || epochReset) nativePortalPresentation.Observe(state, level);
    }
}
