using System.Net;
using System.Net.Sockets;
using Devilution.Protocol.V1;
using Devilution.Server.Commands;
using Devilution.Server.Host;
using Devilution.Server.Protocol;
using Xunit;

namespace Devilution.Server.Tests;

public sealed class ConnectionCloseDiagnosticsTests
{
    [Theory]
    [InlineData(false, "fin")] [InlineData(true, "fin")]
    [InlineData(false, "truncated")] [InlineData(true, "truncated")]
    [InlineData(false, "rejected")] [InlineData(true, "rejected")]
    [InlineData(false, "shutdown")] [InlineData(true, "shutdown")]
    public async Task EveryTerminalPathReportsItsReasonOnce(bool clocked, string end)
    {
        using var timeout = CancellationTokenSource.CreateLinkedTokenSource(TestContext.Current.CancellationToken);
        timeout.CancelAfter(TimeSpan.FromSeconds(10));
        var closed = new TaskCompletionSource<AuthoritativeConnectionCloseObservation>(TaskCreationOptions.RunContinuationsAsynchronously);
        var count = 0;
        await using var server = new AuthoritativeTcpServer(new AuthoritativeCommandServer(new Executor()),
            new ProtocolHandshake(new ProtocolServerIdentity("close-test", "0.1.0", "content-hash", 20)), () => 0) {
            UseClockGatedCommandScheduling = clocked,
            ConnectionClosedObserver = value => { Interlocked.Increment(ref count); closed.TrySetResult(value); throw new InvalidOperationException("diagnostic observer fault"); },
        };
        server.Start();
        using var socket = new TcpClient();
        await socket.ConnectAsync(IPAddress.Loopback, server.Port, timeout.Token);
        var stream = socket.GetStream();
        await EnvelopeCodec.WriteAsync(stream, new() { ClientHello = new() {
            ProtocolSchemaVersion = "0.1.0", ContentManifestHash = "content-hash", SupportsClockGatedCommands = clocked,
        } }, timeout.Token);
        Assert.NotNull((await EnvelopeCodec.ReadAsync(stream, timeout.Token))!.ServerHello);
        if (end == "rejected") {
            await EnvelopeCodec.WriteAsync(stream, new() { ClientHello = new() }, timeout.Token);
            Assert.NotNull((await EnvelopeCodec.ReadAsync(stream, timeout.Token))!.Error);
        } else if (end == "shutdown") await server.DisposeAsync();
        else {
            if (end == "truncated") await stream.WriteAsync(new byte[] { 1, 0 }, timeout.Token);
            socket.Client.Shutdown(SocketShutdown.Send);
        }
        var observation = await closed.Task.WaitAsync(timeout.Token);
        Assert.True(observation.ConnectionOrdinal > 0);
        Assert.Equal(end switch { "fin" => "peer-eof", "truncated" => "truncated-input", "rejected" => "protocol-rejection", _ => "host-shutdown" }, observation.Reason);
        Assert.NotEmpty(observation.Detail);
        Assert.Equal(1, Volatile.Read(ref count));
        if (end != "shutdown") Assert.False(server.Completion.IsCompleted);
    }

    [Fact]
    public async Task PeriodicAuthorityFailureLogsTheOriginalFenceEvenWhenReadersOnlySeeCancellation()
    {
        var closed = new TaskCompletionSource<AuthoritativeConnectionCloseObservation>(TaskCreationOptions.RunContinuationsAsynchronously);
        var failure = new InvalidDataException("native carried-item boundary failed");
        var sessionFailures = 0;
        var host = new NativeTrapHostPublicationTests.SnapshotHost(0, tick => new() {
            Tick = tick, StateSha256 = new string('a', 64), Players = { new PlayerSnapshot { EntityId = 1 } },
        }, tick => { if (tick > 0) throw failure; }, failureObserver: _ => Interlocked.Increment(ref sessionFailures), closedObserver: value => closed.TrySetResult(value));
        try {
            await host.ConnectAsync();
            host.AdvanceClock(1); // No request can race the periodic advance into a different failure path.
            var reported = await Assert.ThrowsAsync<InvalidDataException>(() => host.Server.Completion.WaitAsync(TimeSpan.FromSeconds(5), TestContext.Current.CancellationToken));
            Assert.Same(failure, reported);
            var observation = await closed.Task.WaitAsync(TimeSpan.FromSeconds(5), TestContext.Current.CancellationToken);
            Assert.Equal("host-failure", observation.Reason);
            Assert.Same(failure, observation.Failure);
            Assert.Contains(failure.Message, observation.Detail);
            Assert.Equal(0, Volatile.Read(ref sessionFailures)); // This is why the old session-only logger was silent.
        } finally {
            try { await host.DisposeAsync(); } catch (InvalidDataException actual) { Assert.Same(failure, actual); }
        }
    }

    private sealed class Executor : IAuthoritativeCommandExecutor
    {
        public CommandExecutionResult Execute(string sessionId, Command command, ulong tick) => CommandExecutionResult.Accepted;
    }
}
