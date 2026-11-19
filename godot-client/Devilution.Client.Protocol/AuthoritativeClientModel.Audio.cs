using Devilution.Protocol;
using Devilution.Protocol.V1;
using Google.Protobuf;

namespace Devilution.Client.Protocol;

/** The native cues shipped alongside an admitted legacy gameplay event. */
public readonly record struct AuthoritativeEventAudioTiming(ulong Tick, ulong FirstSound, ulong LastSound)
{
    internal ulong ObservedThroughTick { get; init; }

    public bool Includes(ulong sound) => FirstSound != 0 && sound >= FirstSound && sound <= LastSound;

    internal bool IncludesEffect(ulong effectTick)
        => effectTick == Tick || effectTick > ObservedThroughTick && effectTick < Tick;
}

public sealed partial class AuthoritativeClientModel
{
    private readonly List<AuthoritativeAudioEvent> recentAudioEvents = [];
    private readonly List<AuthoritativeEventAudioTiming> recentEventAudio = [];
    private readonly List<SpellCastBoundary> recentSpellCasts = [];
    private readonly record struct SpellCastBoundary(uint Source, uint Target, uint Level, ulong Start, ulong Effect);
    private ulong lastGameplayBatchTick;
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

    public bool HasAuthoritativeAudio => !acceptNextSnapshotAsNewEpoch
        && (hasAudioWatermark || !audioStreamMayChange);

    public AuthoritativeEventAudioTiming RecentEventAudioAt(int index) => recentEventAudio[index];

    public bool CanPlayEventAudio(ulong tick)
        => Snapshot is { } snapshot && !acceptNextSnapshotAsNewEpoch && tick > audioEpochTick && tick <= snapshot.Tick;

    private void RememberSpellCasts(Snapshot snapshot)
    {
        foreach (var caster in snapshot.Players) {
            if (caster.CurrentAction is not { Kind: PlayerActionKind.Cast } cast)
                continue;
            var association = new SpellCastBoundary(caster.EntityId, cast.TargetEntityId == 0 ? caster.EntityId : cast.TargetEntityId,
                caster.LevelId, cast.StartedAtTick, cast.EffectTick);
            if (recentSpellCasts.Contains(association))
                continue;
            if (recentSpellCasts.Count == AuthoritativeAudioEventValidator.MaximumBatchSize)
                recentSpellCasts.RemoveAt(0);
            recentSpellCasts.Add(association);
        }
    }

    /** Keep the admitted caster and target after wind-up and allow the host to drain several ticks together. */
    public bool IsEffectOfHealingCast(AuthoritativeAudioEvent cue, uint target, AuthoritativeEventAudioTiming timing)
    {
        foreach (var cast in recentSpellCasts) {
            if (cast.Source == cue.SourceEntityId && cast.Target == target && cast.Level == cue.LevelId
                && cast.Start == cue.Tick && timing.IncludesEffect(cast.Effect))
                return true;
        }
        return false;
    }

    private AuthoritativeEventAudioTiming AudioTiming(EventBatch batch)
    {
        var timing = batch.AudioEvents.Count != 0 && batch.AudioStreamId == audioStream
            ? new AuthoritativeEventAudioTiming(batch.Tick, batch.AudioEvents[0].Sequence, batch.AudioEvents[^1].Sequence)
            : new(batch.Tick, 0, 0);
        var observedThrough = Math.Max(CurrentTick, lastGameplayBatchTick);
        lastGameplayBatchTick = Math.Max(lastGameplayBatchTick, batch.Tick);
        return timing with { ObservedThroughTick = observedThrough };
    }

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
