using Devilution.Diablo;
using Devilution.Protocol.V1;
using Google.Protobuf;

namespace Devilution.Server.Protocol;

internal static partial class DiabloProtocolMapper
{
    internal static EventBatch? AppendNativeAudio(EventBatch? batch, IReadOnlyList<DiabloNativeAudioCue> audio,
        ByteString streamId, ulong tick)
    {
        if (audio.Count == 0)
            return batch;

        batch ??= new EventBatch { Tick = tick };
        batch.AudioStreamId = streamId;
        foreach (var cue in audio) {
            batch.AudioEvents.Add(new AuthoritativeAudioEvent {
                Sequence = cue.Sequence, Tick = cue.Tick, SoundId = cue.SoundId,
                LevelId = cue.LevelId, PositionX = cue.X, PositionY = cue.Y, SourceEntityId = cue.SourceId,
                RecipientEntityId = cue.RecipientId,
                Scope = cue.RecipientId == 0 ? AudioRecipientScope.Level : AudioRecipientScope.Participant,
            });
        }
        return batch;
    }
}
