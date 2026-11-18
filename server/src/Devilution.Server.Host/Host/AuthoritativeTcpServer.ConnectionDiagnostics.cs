using Devilution.Protocol.V1;

namespace Devilution.Server.Host;

/** One credential-free terminal observation, including clean FIN and host-initiated closure. */
public sealed record AuthoritativeConnectionCloseObservation(
    int ConnectionOrdinal, ulong Tick, string Reason, string Detail, Exception? Failure);

public sealed partial class AuthoritativeTcpServer
{
    public Action<AuthoritativeConnectionCloseObservation>? ConnectionClosedObserver { get; init; }

    private sealed class ConnectionCloseContext(int ordinal)
    {
        private sealed record Cause(string Reason, string Detail, Exception? Failure);
        private Cause? first;
        public int Ordinal => ordinal;
        public void Reject(ProtocolErrorCode code, string detail) => Record("protocol-rejection", $"{code}: {detail}");
        public void Record(string reason, string detail, Exception? failure = null)
            => Interlocked.CompareExchange(ref first, new Cause(reason, detail, failure), null);
        public AuthoritativeConnectionCloseObservation Capture(ulong tick, bool shuttingDown, Exception? hostFailure)
        {
            // A fence synchronously closes every peer. Cancellation/EOF from that cleanup is secondary.
            if (hostFailure is not null)
                return new(ordinal, tick, "host-failure", $"{hostFailure.GetType().Name}: {hostFailure.Message}", hostFailure);
            var cause = Volatile.Read(ref first);
            return new(ordinal, tick, cause?.Reason ?? (shuttingDown ? "host-shutdown" : "peer-eof"),
                cause?.Detail ?? (shuttingDown ? "The host is shutting down." : "The peer finished sending envelopes."), cause?.Failure);
        }
    }

    private void ReportConnectionClosed(ConnectionCloseContext close, bool shuttingDown)
    {
        if (ConnectionClosedObserver is not { } observer) return;
        try { observer(close.Capture(commandServer.CurrentTick, shuttingDown, Volatile.Read(ref cohortFailure))); }
        catch { } // Diagnostic observers cannot prevent cleanup or change the host's primary outcome.
    }
}
