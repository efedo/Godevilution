using Devilution.Protocol;
using Devilution.Protocol.V1;
using Google.Protobuf;

namespace Devilution.Client.Protocol;

/** The native cues shipped alongside an admitted legacy gameplay event. */
public readonly record struct AuthoritativeEventAudioTiming(ulong Tick, ulong FirstSound, ulong LastSound)
{
    public bool Includes(ulong sound) => FirstSound != 0 && sound >= FirstSound && sound <= LastSound;
}

public sealed partial class AuthoritativeClientModel
{
    private readonly List<AuthoritativeAudioEvent> recentAudioEvents = [];
    private readonly List<AuthoritativeEventAudioTiming> recentEventAudio = [];
    private ByteString audioStream = ByteString.Empty;
    private bool audioStreamMayChange = true;
    private ulong audioEpochTick;
    private bool hasAudioWatermark;
    private ulong lastAudioSequence;

    /** Ordered, bounded transient audio for the presentation layer. */
    public IReadOnlyList<AuthoritativeAudioEvent> RecentAudioEvents => recentAudioEvents;

    /** Monotonic client-local cursor for reading RecentAudioEvents once. */
    public ulong RecentAudioEventsEndSequence { get; private set; }

    public ulong RecentAudioEventsStartSequence => RecentAudioEventsEndSequence - (ulong)recentAudioEvents.Count;

    public ulong AudioEpoch { get; private set; }

    public AuthoritativeEventAudioTiming RecentEventAudioAt(int index) => recentEventAudio[index];

    public bool CanPlayEventAudio(ulong tick)
        => Snapshot is { } snapshot && !acceptNextSnapshotAsNewEpoch && tick > audioEpochTick && tick <= snapshot.Tick;

    private AuthoritativeEventAudioTiming AudioTiming(EventBatch batch)
        => batch.AudioEvents.Count != 0 && batch.AudioStreamId == audioStream
            ? new(batch.Tick, batch.AudioEvents[0].Sequence, batch.AudioEvents[^1].Sequence)
            : new(batch.Tick, 0, 0);

    private void EstablishAudioBaseline(Snapshot snapshot)
    {
        audioEpochTick = snapshot.Tick;
        hasAudioWatermark = snapshot.AudioBaseline is not null;
        if (snapshot.AudioBaseline is not { } baseline)
            return;

        lastAudioSequence = audioStream == baseline.StreamId
            ? Math.Max(lastAudioSequence, baseline.ThroughSequence)
            : baseline.ThroughSequence;
        audioStream = baseline.StreamId;
        audioStreamMayChange = false;
    }

    private void AdmitAudio(EventBatch batch)
    {
        if (Snapshot is null || acceptNextSnapshotAsNewEpoch || batch.AudioEvents.Count == 0)
            return;
        if (batch.AudioStreamId != audioStream && !audioStreamMayChange)
            return;

        foreach (var cue in batch.AudioEvents) {
            // Older hosts only identify the boundary by tick.
            if (!hasAudioWatermark && cue.Tick <= audioEpochTick)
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
