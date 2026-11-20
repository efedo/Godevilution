using System.Security.Cryptography;
using System.Text.Json;
using Google.Protobuf;

namespace Devilution.Protocol;

/** Server-authored packed hero for a group of multiplayer hosts using the same private signing key. */
public sealed record MultiplayerHeroHandoff(string HeroId, ulong Revision, LocalMultiplayerHeroCheckpoint Hero)
{
    // Absent in the old bearer format, which remains readable for local roster display.
    public string? GroupId { get; init; }
    public string? OwnerKeyId { get; init; }

    public const string KeyVariable = "GODEVILUTION_MULTIPLAYER_HERO_KEY";
    public const int KeyBytes = 32;
    public const int MaximumBytes = AuthoritativeProtocolLimits.MaximumEnvelopeBytes - 4096;
    private const int SignatureBytes = 32;

    public ByteString Seal(ReadOnlySpan<byte> key)
    {
        const int maximumPayloadBytes = MaximumBytes - SignatureBytes;
        var payload = JsonSerializer.SerializeToUtf8Bytes(this);
        if (payload.Length > maximumPayloadBytes && Hero.AncestorCount > 1) {
            var bareSize = JsonSerializer.SerializeToUtf8Bytes(this with { Hero = Hero.WithAncestorLimit(0) }).Length;
            var limit = Math.Max(1, (maximumPayloadBytes - bareSize) / MultiplayerHeroHistory.AncestorJsonBytes);
            // The first ancestor is hashed into the checkpoint itself, so even a very large hero keeps it.
            payload = JsonSerializer.SerializeToUtf8Bytes(this with { Hero = Hero.WithAncestorLimit(limit) });
        }
        if (payload.Length > maximumPayloadBytes)
            throw new InvalidDataException("The multiplayer hero is too large to hand off.");
        var signed = new byte[SignatureBytes + payload.Length];
        HMACSHA256.HashData(key, payload, signed.AsSpan(0, SignatureBytes));
        payload.CopyTo(signed.AsSpan(SignatureBytes));
        return ByteString.CopyFrom(signed);
    }

    public static MultiplayerHeroHandoff Open(ByteString envelope, ReadOnlySpan<byte> key, string groupId, string ownerKeyId)
    {
        if (envelope.Length is <= SignatureBytes or > MaximumBytes)
            throw new InvalidDataException("The multiplayer hero handoff has an invalid size.");
        var payload = envelope.Span[SignatureBytes..];
        Span<byte> hash = stackalloc byte[SignatureBytes];
        HMACSHA256.HashData(key, payload, hash);
        if (!CryptographicOperations.FixedTimeEquals(hash, envelope.Span[..SignatureBytes]))
            throw new InvalidDataException("The multiplayer hero was signed by a host outside this trust group.");
        var handoff = ReadPayload(envelope);
        if (handoff.OwnerKeyId != ownerKeyId || handoff.GroupId != groupId)
            throw new InvalidDataException("The multiplayer hero handoff belongs to a different roster owner or trust group.");
        return handoff;
    }

    /** Only for a local roster display. The destination host verifies the signature. */
    public static MultiplayerHeroHandoff ReadPayload(ByteString envelope)
    {
        if (envelope.Length is <= SignatureBytes or > MaximumBytes)
            throw new InvalidDataException("The multiplayer hero handoff has an invalid size.");
        try {
            var handoff = JsonSerializer.Deserialize<MultiplayerHeroHandoff>(envelope.Span[SignatureBytes..]);
            if (handoff is null || !LocalMultiplayerHeroCheckpoint.IsDigest(handoff.HeroId)
                || handoff.Revision == 0 || handoff.Revision == ulong.MaxValue
                || (handoff.GroupId is not null || handoff.OwnerKeyId is not null)
                && (!LocalMultiplayerHeroCheckpoint.IsDigest(handoff.GroupId)
                    || !LocalMultiplayerHeroCheckpoint.IsDigest(handoff.OwnerKeyId)))
                throw new InvalidDataException("The multiplayer hero handoff is invalid.");
            var hero = LocalMultiplayerHeroCheckpoint.Validate(handoff.Hero);
            if (hero.OwnerKeyId is { } owner && owner != handoff.OwnerKeyId)
                throw new InvalidDataException("The multiplayer handoff archive has a different roster owner.");
            return handoff;
        } catch (JsonException error) {
            throw new InvalidDataException("The multiplayer hero handoff is invalid.", error);
        }
    }

    public static byte[]? ReadSigningKey(string? configured)
    {
        if (string.IsNullOrEmpty(configured)) return null;
        if (!LocalMultiplayerHeroCheckpoint.IsDigest(configured))
            throw new InvalidDataException($"{KeyVariable} must contain 64 hexadecimal characters.");
        return Convert.FromHexString(configured);
    }
}
