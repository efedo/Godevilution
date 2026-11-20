using Devilution.Protocol;
using Devilution.Protocol.V1;
using Devilution.Server.Protocol;

namespace Devilution.Server.Host;

public sealed partial class AuthoritativeTcpServer
{
    private sealed record VerifiedHeroPeer(string GroupId, string OwnerKeyId);

    private async Task<Envelope?> ReadAfterHeroProbeAsync(Stream stream,
        MultiplayerHeroChannel? channel, MultiplayerHeroOffer offer, CancellationToken token)
    {
        await EnvelopeCodec.WriteAsync(stream, new Envelope { MultiplayerHeroOffer = offer }, token);
        var response = await EnvelopeCodec.ReadAsync(stream, token);
        return response is not null && channel is not null
            ? new Envelope { ClientHello = channel.ReadClientHello(response) } : response;
    }

    private Envelope ProjectHeroHello(Stream stream, ServerHello hello, MultiplayerHeroChannel? channel)
    {
        var envelope = new Envelope { ServerHello = hello };
        if (channel is null) return envelope;

        var projected = ProjectSnapshotGeometry(stream, envelope);
        return channel.ProtectServerHello(projected.ServerHello);
    }
}
