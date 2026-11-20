using System.Security.Cryptography;
using System.Text;
using Devilution.Protocol.V1;
using Google.Protobuf;

namespace Devilution.Protocol;

/** Authenticated ephemeral key exchange before disclosing any hero, password or resume credential. */
public static class MultiplayerHeroTransport
{
    private const int ChallengeBytes = 32;
    private const int PublicKeyBytes = 91;
    private const int SignatureBytes = 64;

    public static string GroupId(ReadOnlySpan<byte> signingKey)
    {
        using var identity = GroupKey(signingKey);
        return KeyId(identity.ExportSubjectPublicKeyInfo());
    }

    public static ECDiffieHellman CreateAgreement() => ECDiffieHellman.Create(ECCurve.NamedCurves.nistP256);

    public static MultiplayerHeroProbe Probe(ECDiffieHellman agreement)
        => new() { AgreementKey = ByteString.CopyFrom(agreement.ExportSubjectPublicKeyInfo()) };

    public static MultiplayerHeroChannel AcceptProbe(MultiplayerHeroProbe probe, ReadOnlySpan<byte> signingKey,
        string hostInstanceId, out MultiplayerHeroOffer offer)
    {
        using var identity = GroupKey(signingKey);
        using var agreement = CreateAgreement();
        var groupKey = identity.ExportSubjectPublicKeyInfo();
        offer = new() {
            GroupId = KeyId(groupKey), GroupKey = ByteString.CopyFrom(groupKey), HostInstanceId = hostInstanceId,
            Challenge = ByteString.CopyFrom(RandomNumberGenerator.GetBytes(ChallengeBytes)),
            AgreementKey = ByteString.CopyFrom(agreement.ExportSubjectPublicKeyInfo()),
        };
        var transcript = OfferTranscript(probe, offer);
        using var channelKey = ImportAgreement(probe.AgreementKey);
        offer.GroupProof = ByteString.CopyFrom(identity.SignData(transcript, HashAlgorithmName.SHA256));
        return DeriveChannel(agreement, channelKey, transcript);
    }

    public static MultiplayerHeroChannel VerifyHost(ECDiffieHellman agreement, MultiplayerHeroProbe probe, MultiplayerHeroOffer offer)
    {
        try {
            using var identity = ECDsa.Create();
            if (offer.GroupKey.Length != PublicKeyBytes || offer.GroupProof.Length != SignatureBytes
                || offer.Challenge.Length != ChallengeBytes || !Guid.TryParseExact(offer.HostInstanceId, "N", out _)
                || KeyId(offer.GroupKey.Span) != offer.GroupId)
                throw new InvalidDataException("The multiplayer host offered an invalid hero-transfer identity.");
            identity.ImportSubjectPublicKeyInfo(offer.GroupKey.Span, out var read);
            var transcript = OfferTranscript(probe, offer);
            if (read != PublicKeyBytes || identity.KeySize != 256
                || !identity.VerifyData(transcript, offer.GroupProof.Span, HashAlgorithmName.SHA256))
                throw new InvalidDataException("The multiplayer host did not prove the offered trust-group key.");

            using var channelKey = ImportAgreement(offer.AgreementKey);
            return DeriveChannel(agreement, channelKey, transcript);
        } catch (CryptographicException error) {
            throw new InvalidDataException("The multiplayer host offered an invalid hero-transfer key.", error);
        }
    }

    private static ECDiffieHellman ImportAgreement(ByteString bytes)
    {
        if (bytes.Length != PublicKeyBytes)
            throw new InvalidDataException("The multiplayer hero transfer has an invalid agreement key.");
        var peer = ECDiffieHellman.Create();
        try {
            peer.ImportSubjectPublicKeyInfo(bytes.Span, out var read);
            if (read != PublicKeyBytes || peer.KeySize != 256)
                throw new InvalidDataException("The multiplayer hero transfer has an invalid agreement key.");
            return peer;
        } catch (Exception error) when (error is CryptographicException or InvalidDataException) {
            peer.Dispose();
            throw new InvalidDataException("The multiplayer hero transfer has an invalid agreement key.", error);
        }
    }

    private static MultiplayerHeroChannel DeriveChannel(ECDiffieHellman agreement, ECDiffieHellman peer, byte[] transcript)
    {
        using var peerKey = peer.PublicKey;
        var shared = agreement.DeriveKeyFromHash(peerKey, HashAlgorithmName.SHA256);
        Span<byte> key = stackalloc byte[32];
        try {
            HKDF.DeriveKey(HashAlgorithmName.SHA256, shared, key,
                salt: SHA256.HashData(transcript), info: "godevilution/hero-transfer/message-key/v1"u8);
            return new MultiplayerHeroChannel(key);
        } finally {
            CryptographicOperations.ZeroMemory(shared);
            CryptographicOperations.ZeroMemory(key);
        }
    }

    private static byte[] OfferTranscript(MultiplayerHeroProbe probe, MultiplayerHeroOffer offer)
    {
        using var buffer = new MemoryStream();
        using var fields = new BinaryWriter(buffer, Encoding.UTF8);
        fields.Write("godevilution/hero-transfer/offer/v1");
        fields.Write(offer.GroupId);
        fields.Write(offer.HostInstanceId);
        fields.Write(offer.Challenge.Span);
        fields.Write(probe.AgreementKey.Span);
        fields.Write(offer.AgreementKey.Span);
        return buffer.ToArray();
    }

    private static ECDsa GroupKey(ReadOnlySpan<byte> signingKey)
        => DeriveKey(signingKey, "godevilution/hero-transfer/group-key/v1"u8);

    public static void SignAdmission(MultiplayerHeroOffer offer, ClientHello hello, Guid rosterSecret)
    {
        using var key = RosterKey(rosterSecret);
        hello.MultiplayerHeroOwnerKey = ByteString.CopyFrom(key.ExportSubjectPublicKeyInfo());
        hello.MultiplayerHeroOwnerProof = ByteString.CopyFrom(key.SignData(Transcript(offer, hello), HashAlgorithmName.SHA256));
    }

    public static string RosterKeyId(Guid rosterSecret)
    {
        using var key = RosterKey(rosterSecret);
        return KeyId(key.ExportSubjectPublicKeyInfo());
    }

    /** The wire label is signed for older peers. Only the proved key fingerprint identifies its owner. */
    public static string VerifyAdmission(MultiplayerHeroOffer offer, ClientHello hello)
    {
        if (!LocalMultiplayerHeroCheckpoint.IsDigest(hello.MultiplayerHeroId) || string.IsNullOrWhiteSpace(hello.ResumeToken)
            || hello.MultiplayerHeroOwnerKey.Length != PublicKeyBytes || hello.MultiplayerHeroOwnerProof.Length != 64)
            throw new InvalidDataException("The multiplayer hero admission is missing its roster or session proof.");

        try {
            using var key = ECDsa.Create();
            key.ImportSubjectPublicKeyInfo(hello.MultiplayerHeroOwnerKey.Span, out var read);
            if (read != PublicKeyBytes || key.KeySize != 256
                || !key.VerifyData(Transcript(offer, hello), hello.MultiplayerHeroOwnerProof.Span, HashAlgorithmName.SHA256))
                throw new InvalidDataException("The multiplayer hero proof does not match this host challenge and session.");
            return KeyId(hello.MultiplayerHeroOwnerKey.Span);
        } catch (CryptographicException error) {
            throw new InvalidDataException("The multiplayer hero proof uses an invalid roster key.", error);
        }
    }

    private static byte[] Transcript(MultiplayerHeroOffer offer, ClientHello hello)
    {
        using var buffer = new MemoryStream();
        using var fields = new BinaryWriter(buffer, Encoding.UTF8);
        fields.Write("godevilution/hero-transfer/admission/v1");
        fields.Write(offer.GroupId);
        fields.Write(offer.HostInstanceId);
        fields.Write(offer.Challenge.Span);
        fields.Write(hello.MultiplayerHeroId);
        fields.Write(hello.ResumeToken);
        fields.Write(SHA256.HashData(hello.MultiplayerHeroHandoff.Span));
        return buffer.ToArray();
    }

    private static ECDsa RosterKey(Guid rosterSecret)
        => DeriveKey(rosterSecret.ToByteArray(), "godevilution/hero-transfer/roster-key/v1"u8);

    private static ECDsa DeriveKey(ReadOnlySpan<byte> seed, ReadOnlySpan<byte> purpose)
    {
        Span<byte> scalar = stackalloc byte[32];
        HKDF.DeriveKey(HashAlgorithmName.SHA256, seed, scalar, salt: [], info: purpose);
        // A P-256 private scalar must be nonzero and smaller than the group order.
        ReadOnlySpan<byte> order = Convert.FromHexString("FFFFFFFF00000000FFFFFFFFFFFFFFFFBCE6FAADA7179E84F3B9CAC2FC632551");
        while (scalar.IndexOfAnyExcept((byte)0) < 0 || scalar.SequenceCompareTo(order) >= 0)
            SHA256.HashData(scalar, scalar);
        var privateKey = scalar.ToArray();
        try {
            return ECDsa.Create(new ECParameters { Curve = ECCurve.NamedCurves.nistP256, D = privateKey });
        } finally {
            CryptographicOperations.ZeroMemory(privateKey);
            CryptographicOperations.ZeroMemory(scalar);
        }
    }

    private static string KeyId(ReadOnlySpan<byte> publicKey) => Convert.ToHexString(SHA256.HashData(publicKey)).ToLowerInvariant();
}
