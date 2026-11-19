using Devilution.Protocol;
using Devilution.Protocol.V1;
using Google.Protobuf;

namespace Devilution.Client.Protocol;

public sealed partial class AuthoritativeClientModel
{
    private readonly List<AuthoritativeAudioEvent> recentAudioEvents = [];
    private ByteString audioStream = ByteString.Empty;
    private bool audioStreamMayChange = true;
    private ulong audioEpochTick;
    private ulong lastAudioSequence;

    /** Ordered, bounded transient audio for the presentation layer. */
    public IReadOnlyList<AuthoritativeAudioEvent> RecentAudioEvents => recentAudioEvents;

    /** Monotonic client-local cursor for reading RecentAudioEvents once. */
    public ulong RecentAudioEventsEndSequence { get; private set; }

    public ulong RecentAudioEventsStartSequence => RecentAudioEventsEndSequence - (ulong)recentAudioEvents.Count;

    private void AdmitAudio(EventBatch batch)
    {
        if (Snapshot is null || acceptNextSnapshotAsNewEpoch || batch.AudioEvents.Count == 0)
            return;
        if (batch.AudioStreamId != audioStream && !audioStreamMayChange)
            return;

        foreach (var cue in batch.AudioEvents) {
            if (cue.Tick <= audioEpochTick)
                continue;
            if (batch.AudioStreamId != audioStream) {
                audioStream = batch.AudioStreamId;
                lastAudioSequence = 0;
            }
            audioStreamMayChange = false;
            if (cue.Sequence <= lastAudioSequence)
                continue;

            lastAudioSequence = cue.Sequence;
            // The host scopes delivery at emission. Audio can precede the level-changing snapshot.
            recentAudioEvents.Add(cue.Clone());
            RecentAudioEventsEndSequence++;
        }
        var excess = recentAudioEvents.Count - AuthoritativeAudioEventValidator.MaximumBatchSize;
        if (excess > 0)
            recentAudioEvents.RemoveRange(0, excess);
    }
}
