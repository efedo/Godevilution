using System.Buffers.Binary;
using System.Security.Cryptography;
using Devilution.Protocol.V1;
using Google.Protobuf;

namespace Devilution.Protocol;

/** Per-connection protection for the two hellos and the packed Leave Game receipt. */
public sealed class MultiplayerHeroChannel : IDisposable
{
    private const int NonceBytes = 12;
    private const int TagBytes = 16;
    private const int HeaderBytes = NonceBytes + TagBytes;
    private readonly AesGcm cipher;

    internal MultiplayerHeroChannel(ReadOnlySpan<byte> key) => cipher = new AesGcm(key, TagBytes);

    public Envelope ProtectClientHello(ClientHello hello)
        => new() { MultiplayerHeroProtected = Protect(hello.ToByteString(), 1, 0) };

    public ClientHello ReadClientHello(Envelope envelope)
        => ClientHello.Parser.ParseFrom(Read(envelope.MultiplayerHeroProtected, 1, 0));

    public Envelope ProtectServerHello(ServerHello hello)
        => new() { MultiplayerHeroProtected = Protect(hello.ToByteString(), 2, 0) };

    public ServerHello ReadServerHello(Envelope envelope)
        => ServerHello.Parser.ParseFrom(Read(envelope.MultiplayerHeroProtected, 2, 0));

    public ByteString ProtectHandoff(ByteString handoff, ulong requestId) => Protect(handoff, 3, requestId);

    public ByteString ReadHandoff(ByteString handoff, ulong requestId) => Read(handoff, 3, requestId);

    private ByteString Protect(ByteString message, byte purpose, ulong requestId)
    {
        var frame = new byte[HeaderBytes + message.Length];
        RandomNumberGenerator.Fill(frame.AsSpan(0, NonceBytes));
        Span<byte> context = stackalloc byte[9];
        context[0] = purpose;
        BinaryPrimitives.WriteUInt64LittleEndian(context[1..], requestId);
        cipher.Encrypt(frame.AsSpan(0, NonceBytes), message.Span, frame.AsSpan(HeaderBytes),
            frame.AsSpan(NonceBytes, TagBytes), context);
        return ByteString.CopyFrom(frame);
    }

    private ByteString Read(ByteString frame, byte purpose, ulong requestId)
    {
        if (frame.Length <= HeaderBytes)
            throw new InvalidDataException("The authenticated hero-transfer message is missing.");
        var message = new byte[frame.Length - HeaderBytes];
        Span<byte> context = stackalloc byte[9];
        context[0] = purpose;
        BinaryPrimitives.WriteUInt64LittleEndian(context[1..], requestId);
        try {
            cipher.Decrypt(frame.Span[..NonceBytes], frame.Span[HeaderBytes..], frame.Span[NonceBytes..HeaderBytes],
                message, context);
            return ByteString.CopyFrom(message);
        } catch (CryptographicException error) {
            throw new InvalidDataException("The authenticated hero-transfer message does not belong to this connection.", error);
        } finally {
            CryptographicOperations.ZeroMemory(message);
        }
    }

    public void Dispose() => cipher.Dispose();
}
