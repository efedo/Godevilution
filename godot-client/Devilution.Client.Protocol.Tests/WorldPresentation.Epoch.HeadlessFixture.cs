using Devilution.Client.Protocol;
using Devilution.Client.PresentationAssets;
using Devilution.Protocol.V1;

namespace Devilution.Client;

public partial class WorldPresentation
{
    private readonly AuthoritativePresentationClock presentationClock = new();
    private readonly AuthoritativeLocalPlayerPresentation localMovement = new();
    private readonly NativeTownerPresentationClock nativeTownerClock = new();
    private readonly EpochAssetProbe assets = new();
    private sealed class EpochAssetProbe { internal void ResetAnimation() { } }

    internal void ApplyPortalEpochTest(Snapshot state, bool connected, ulong revision, bool contentChanged)
    {
        var reset = ObservePresentationEpoch(state, connected, revision);
        ObserveNativePortalSnapshot(state, state.Players[0].LevelId, contentChanged, reset);
    }
    internal NativeSpriteSelection ResolvePortalEpochTest(NativeSpriteCatalog catalog, Snapshot state)
    {
        if (!nativePortalPresentation.TryResolve(catalog, state.Portals[0], Devilution.Client.Protocol.Tests.ItemArtFixture.Hash,
            state.Players[0].LevelId, state.Tick, state.Tick, out var selected)) throw new InvalidOperationException("Portal art missing.");
        return selected;
    }
}
