using System.Diagnostics;
using System.Net;
using System.Net.Sockets;
using Devilution.Protocol;
using Devilution.Protocol.V1;

namespace Devilution.Client.Protocol;

public sealed partial class AuthoritativeClient
{
    internal string? VerifiedMultiplayerHeroGroupId { get; private set; }
    internal RosterHandoff? AdmittedRosterHandoff { get; private set; }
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
        if (options.MultiplayerRoster is not { } roster) return null;

        using var agreement = MultiplayerHeroTransport.CreateAgreement();
        var probe = MultiplayerHeroTransport.Probe(agreement);
        await WriteEnvelopeAsync(new Envelope { MultiplayerHeroProbe = probe }, cancellationToken);
        var reply = await ReadEnvelopeAsync(stream!, cancellationToken);
        if (reply?.MultiplayerHeroOffer is not { GroupId.Length: > 0 } offer)
            throw new InvalidDataException("The host did not authenticate for roster play.");

        // Check both possession of the offered key and continuity with earlier visits, before sending credentials.
        heroChannel = MultiplayerHeroTransport.VerifyHost(agreement, probe, offer);
        roster.VerifyHost(offer.GroupId);
        return offer;
    }
}
