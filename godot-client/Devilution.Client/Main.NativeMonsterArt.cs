using Devilution.Client.Acceptance;
using Devilution.Client.PresentationAssets;

namespace Devilution.Client;

public partial class Main
{
    /** Synchronous main-thread observation; borrow only needed model rows, without cloning the complete snapshot. */
    internal void ObserveNativeMonsterArtFrame(NativeMonsterJourneyEvidence evidence)
    {
        if (model.Snapshot is not { } current || current.Players.Count == 0) return;
        evidence.ObserveFrame(current.Players[0].LevelId, current.Monsters, current.Corpses,
            world?.ObserveNativeMonsterDrawing() ?? Array.Empty<NativeMonsterDrawObservation>());
    }
}
