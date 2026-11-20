using System.Diagnostics;
using System.Net;
using System.Net.Sockets;
using Devilution.Protocol;
using Devilution.Protocol.V1;

namespace Devilution.Client.Protocol;

public sealed partial class AuthoritativeClient
{
    internal string? VerifiedMultiplayerHeroGroupId { get; private set; }
    private MultiplayerHeroChannel? heroChannel;

    private async Task OpenTcpTransportAsync(CancellationToken cancellationToken)
    {
        tcpClient = new TcpClient();
        await tcpClient.ConnectAsync(options.Host, options.Port, cancellationToken);
        isLocalConnection = tcpClient.Client.RemoteEndPoint is IPEndPoint endpoint && IPAddress.IsLoopback(endpoint.Address);
        try {
            tcpClient.NoDelay = true;
        } catch (SocketException exception) {
            Trace.TraceError("Client error setting socket option: {0}", exception.Message);
        }
        stream = tcpClient.GetStream();
    }

    private async Task<MultiplayerHeroOffer?> NegotiateHeroTransportAsync(CancellationToken cancellationToken)
    {
        if (options.MultiplayerHeroProofSeed == Guid.Empty) return null;

        using var agreement = MultiplayerHeroTransport.CreateAgreement();
        var probe = MultiplayerHeroTransport.Probe(agreement);
        await WriteEnvelopeAsync(new Envelope { MultiplayerHeroProbe = probe }, cancellationToken);
        var reply = await ReadEnvelopeAsync(stream!, cancellationToken);
        // Older hosts expect ClientHello as their first envelope and close the probe connection.
        if (reply is null || reply.PayloadCase == Envelope.PayloadOneofCase.Error) {
            stream!.Dispose();
            tcpClient!.Dispose();
            await OpenTcpTransportAsync(cancellationToken);
            return null;
        }
        if (reply.PayloadCase != Envelope.PayloadOneofCase.MultiplayerHeroOffer)
            throw new InvalidDataException("Unexpected response to the multiplayer hero-transfer probe.");
        var offer = reply.MultiplayerHeroOffer;
        if (offer.GroupId.Length == 0 && offer.Challenge.IsEmpty && offer.HostInstanceId.Length == 0)
            return null;

        // Select an archive only after verifying the group key and its fresh proof.
        heroChannel = MultiplayerHeroTransport.VerifyHost(agreement, probe, offer);
        return offer;
    }
}
