using System.Globalization;
using Devilution.Protocol.V1;

namespace Devilution.Protocol;

/** Shared validation for the additive native audio event stream. */
public static class AuthoritativeAudioEventValidator
{
    public const int MaximumBatchSize = 256;

    public static void ValidateBaseline(Snapshot snapshot)
    {
        if (snapshot.AudioBaseline is { } baseline && (baseline.StreamId.Length != 16 || snapshot.StateUnchanged))
            throw new InvalidDataException("The native audio baseline is invalid.");
    }

    public static void Validate(EventBatch batch, uint recipientEntityId = 0)
    {
        if (batch.AudioEvents.Count == 0) {
            if (batch.AudioStreamId.Length != 0)
                throw new InvalidDataException("An empty audio batch has a stream ID.");
            return;
        }

        if (batch.AudioStreamId.Length != 16 || batch.AudioEvents.Count > MaximumBatchSize)
            throw new InvalidDataException("The native audio stream header is invalid.");

        ulong precedingSequence = 0;
        foreach (var cue in batch.AudioEvents) {
            if (cue.Sequence <= precedingSequence || cue.Tick > batch.Tick
                || cue.SourceEntityId == 0 || !IsNativeSoundId(cue.SoundId)
                || cue.PositionX is < -256 or > 511 || cue.PositionY is < -256 or > 511
                || (cue.Scope switch {
                    AudioRecipientScope.Level => cue.RecipientEntityId != 0,
                    AudioRecipientScope.Participant => cue.RecipientEntityId == 0
                        || recipientEntityId != 0 && cue.RecipientEntityId != recipientEntityId,
                    _ => true,
                })) {
                throw new InvalidDataException("The authoritative event batch contains invalid native audio.");
            }
            precedingSequence = cue.Sequence;
        }
    }

    private static bool IsNativeSoundId(string id)
    {
        if (id.StartsWith("sfx/", StringComparison.Ordinal)) {
            var symbol = id.AsSpan(4);
            if (symbol.Length is 0 or > 64 || !char.IsAsciiLetter(symbol[0]))
                return false;
            foreach (var c in symbol)
                if (!char.IsAsciiLetterOrDigit(c) && c != '_') return false;
            return true;
        }

        if (!id.StartsWith("monster/", StringComparison.Ordinal))
            return false;
        var remainder = id.AsSpan(8);
        var slash = remainder.IndexOf('/');
        return slash > 0 && (slash == 1 || remainder[0] != '0')
            && int.TryParse(remainder[..slash], NumberStyles.None, CultureInfo.InvariantCulture, out _)
            && remainder[(slash + 1)..] is "attack/1" or "attack/2" or "hit/1" or "hit/2"
                or "death/1" or "death/2" or "special/1" or "special/2";
    }
}
