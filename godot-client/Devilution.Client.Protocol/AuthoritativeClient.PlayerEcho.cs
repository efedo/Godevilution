using System.Collections.Concurrent;
using Devilution.Protocol.V1;

namespace Devilution.Client.Protocol;

/**
 * Native SendEchoRequest and roundTripLatency (network/transport/base.cpp) for /ping: the host relays the request to
 * the other player's client, which answers at once. Presentation only; nothing here enters the authoritative state.
 */
public sealed partial class AuthoritativeClient
{
    /** An echo nobody answered in this time is reported as such. */
    public const long PlayerEchoTimeoutMilliseconds = 5000;

    private readonly ConcurrentDictionary<uint, (ulong RequestId, long SentAt)> pendingEchoes = new();
    private readonly ConcurrentQueue<PlayerEcho> echoOutbox = new();
    private readonly ConcurrentQueue<(uint PlayerEntityId, long? Milliseconds)> echoResults = new();
    private volatile bool supportsPlayerEcho;
    private ulong nextEchoRequestId;

    public bool SupportsPlayerEcho => supportsPlayerEcho && IsTransportConnected;

    /** Asks for one round trip to another player; a newer request replaces an unanswered one. */
    public bool RequestPlayerEcho(uint playerEntityId)
    {
        if (!SupportsPlayerEcho || playerEntityId == 0)
            return false;
        var request = Interlocked.Increment(ref nextEchoRequestId);
        pendingEchoes[playerEntityId] = (request, ElapsedMilliseconds);
        echoOutbox.Enqueue(new PlayerEcho { RequestId = request, PlayerEntityId = playerEntityId });
        return true;
    }

    /** One measured latency, or null milliseconds when the player did not answer. */
    public bool TryReceivePlayerLatency(out uint playerEntityId, out long? milliseconds)
    {
        foreach (var (player, sent) in pendingEchoes)
            if (ElapsedMilliseconds - sent.SentAt >= PlayerEchoTimeoutMilliseconds && pendingEchoes.TryRemove(new(player, sent)))
                echoResults.Enqueue((player, null));
        var found = echoResults.TryDequeue(out var result);
        (playerEntityId, milliseconds) = result;
        return found;
    }

    private async Task SendQueuedEchoesAsync(CancellationToken cancellationToken)
    {
        while (supportsPlayerEcho && echoOutbox.TryDequeue(out var echo))
            await WriteEnvelopeAsync(new Envelope { PlayerEcho = echo }, cancellationToken);
    }

    private void ResetPlayerEchoNegotiation()
    {
        supportsPlayerEcho = false;
        echoOutbox.Clear();
        pendingEchoes.Clear();
    }

    private void ObservePlayerEcho(PlayerEcho echo)
    {
        if (!echo.Reply) {
            // The host bounds requests per player; replies wait for the next poll.
            if (echoOutbox.Count < MaximumQueuedChatMessages)
                echoOutbox.Enqueue(new PlayerEcho { RequestId = echo.RequestId, PlayerEntityId = echo.PlayerEntityId, Reply = true });
            return;
        }
        if (pendingEchoes.TryGetValue(echo.PlayerEntityId, out var sent) && sent.RequestId == echo.RequestId
            && pendingEchoes.TryRemove(new(echo.PlayerEntityId, sent)))
            echoResults.Enqueue((echo.PlayerEntityId, Math.Max(0, ElapsedMilliseconds - sent.SentAt)));
    }
}
