using System.Net;
using System.Net.Sockets;
using Devilution.Engine;
using Devilution.Protocol;
using Devilution.Protocol.V1;
using Devilution.Server.Commands;
using Devilution.Server.Host;
using Devilution.Server.Protocol;
using Devilution.Server.Simulation;
using Devilution.Server.Snapshots;
using Xunit;

namespace Devilution.Server.Tests;

/** Multiplayer chat relay: negotiation, host-set sender, recipients, limits and rate limit. */
public sealed class ChatRelayTests
{
    [Theory]
    [InlineData("hello", ChatRejectReason.Unspecified)]
    [InlineData("", ChatRejectReason.InvalidText)]
    [InlineData("   ", ChatRejectReason.InvalidText)]
    [InlineData("bell\u0007", ChatRejectReason.InvalidText)]
    [InlineData("line\nbreak", ChatRejectReason.InvalidText)]
    [InlineData("\u202Eevil", ChatRejectReason.InvalidText)]
    [InlineData("bad\uFFFD", ChatRejectReason.InvalidText)]
    [InlineData("line\u2028separator", ChatRejectReason.InvalidText)]
    [InlineData("para\u2029separator", ChatRejectReason.InvalidText)]
    [InlineData("lone\uD800", ChatRejectReason.InvalidText)]
    [InlineData("lone\uDC00", ChatRejectReason.InvalidText)]
    [InlineData("pair\uD83D\uDE00", ChatRejectReason.Unspecified)]
    public void TextValidation(string text, ChatRejectReason expected)
        => Assert.Equal(expected, ChatLimits.Validate(text));

    [Fact]
    public void LengthIsCountedInUtf8Bytes()
    {
        Assert.Equal(ChatRejectReason.Unspecified, ChatLimits.Validate(new string('a', 79)));
        Assert.Equal(ChatRejectReason.TooLong, ChatLimits.Validate(new string('a', 80)));
        // 39 two-byte letters are 78 bytes; one more is 80.
        Assert.Equal(ChatRejectReason.Unspecified, ChatLimits.Validate(new string('\u00E9', 39)));
        Assert.Equal(ChatRejectReason.TooLong, ChatLimits.Validate(new string('\u00E9', 40)));
    }

    [Fact]
    public void RateLimiterAllowsABurstThenOnePerInterval()
    {
        var limiter = new ChatRateLimiter(0);
        for (var i = 0; i < ChatLimits.RateBurst; i++)
            Assert.True(limiter.TryTake(0));
        Assert.False(limiter.TryTake(0));
        Assert.False(limiter.TryTake(ChatLimits.RateRefillMilliseconds - 1));
        Assert.True(limiter.TryTake(ChatLimits.RateRefillMilliseconds));
        Assert.False(limiter.TryTake(ChatLimits.RateRefillMilliseconds));
        // Refill never exceeds the burst.
        var later = ChatLimits.RateRefillMilliseconds * 100;
        for (var i = 0; i < ChatLimits.RateBurst; i++)
            Assert.True(limiter.TryTake(later));
        Assert.False(limiter.TryTake(later));
    }

    [Theory]
    [InlineData(AuthoritativeGameMode.SinglePlayer, true)]
    [InlineData(AuthoritativeGameMode.Multiplayer, false)]
    public async Task ChatIsOfferedOnlyToClockedMultiplayerHosts(AuthoritativeGameMode mode, bool clockGated)
    {
        await using var host = Host.Start(mode, clockGated);
        using var timeout = Timeout();
        await using var session = await host.ConnectAsync("chat-none", supportsChat: true, timeout.Token);
        Assert.False(session.Hello.SupportsChat);
    }

    [Fact]
    public async Task BroadcastReachesChatPeersWithTheHostSetSender()
    {
        await using var host = Host.Start(AuthoritativeGameMode.Multiplayer);
        using var timeout = Timeout();
        var token = timeout.Token;
        await using var a = await host.ConnectAsync("chat-a", supportsChat: true, token);
        await using var b = await host.ConnectAsync("chat-b", supportsChat: true, token);
        await using var legacy = await host.ConnectAsync("chat-legacy", supportsChat: false, token);
        Assert.True(a.Hello.SupportsChat);
        Assert.False(legacy.Hello.SupportsChat);
        Assert.NotEqual(a.EntityId, b.EntityId);

        await a.SendAsync(new ChatSend { Text = "hello all", Broadcast = true }, token);
        var echo = await a.ReadChatAsync(token);
        var received = await b.ReadChatAsync(token);
        foreach (var message in new[] { echo, received }) {
            Assert.Equal(a.EntityId, message.SenderEntityId);
            Assert.Equal("hello all", message.Text);
            Assert.Equal(ChatRejectReason.Unspecified, message.RejectReason);
        }
        // The legacy peer gets no chat: its next envelope answers its own request.
        await legacy.RequestSnapshotAsync(token);
        Assert.Equal(0, host.World.Executed);
    }

    [Fact]
    public async Task WhispersReachOnlyTheNamedRecipientsAndTheSender()
    {
        await using var host = Host.Start(AuthoritativeGameMode.Multiplayer);
        using var timeout = Timeout();
        var token = timeout.Token;
        await using var a = await host.ConnectAsync("whisper-a", supportsChat: true, token);
        await using var b = await host.ConnectAsync("whisper-b", supportsChat: true, token);
        await using var c = await host.ConnectAsync("whisper-c", supportsChat: true, token);

        await a.SendAsync(new ChatSend { Text = "to b", RecipientEntityIds = { b.EntityId, 9999 } }, token);
        Assert.Equal("to b", (await a.ReadChatAsync(token)).Text);
        Assert.Equal("to b", (await b.ReadChatAsync(token)).Text);
        // Everyone muted: only the sender's echo.
        await a.SendAsync(new ChatSend { Text = "to nobody" }, token);
        Assert.Equal("to nobody", (await a.ReadChatAsync(token)).Text);
        await a.SendAsync(new ChatSend { Text = "to c", RecipientEntityIds = { c.EntityId } }, token);
        Assert.Equal("to c", (await a.ReadChatAsync(token)).Text);
        // C missed "to b" and "to nobody".
        Assert.Equal("to c", (await c.ReadChatAsync(token)).Text);
        await a.SendAsync(new ChatSend { Text = "last", Broadcast = true }, token);
        // B missed "to nobody" and "to c".
        Assert.Equal("last", (await b.ReadChatAsync(token)).Text);
    }

    [Fact]
    public async Task InvalidTextAndFloodsAreRefusedToTheSenderOnly()
    {
        var now = 0L;
        await using var host = Host.Start(AuthoritativeGameMode.Multiplayer, clock: () => now);
        using var timeout = Timeout();
        var token = timeout.Token;
        await using var a = await host.ConnectAsync("limit-a", supportsChat: true, token);
        await using var b = await host.ConnectAsync("limit-b", supportsChat: true, token);

        await a.SendAsync(new ChatSend { Text = new string('x', 80), Broadcast = true }, token);
        var tooLong = await a.ReadChatAsync(token);
        Assert.Equal(ChatRejectReason.TooLong, tooLong.RejectReason);
        Assert.Equal("", tooLong.Text);
        await a.SendAsync(new ChatSend { Text = "tab\there", Broadcast = true }, token);
        Assert.Equal(ChatRejectReason.InvalidText, (await a.ReadChatAsync(token)).RejectReason);

        for (var i = 0; i < ChatLimits.RateBurst; i++) {
            await a.SendAsync(new ChatSend { Text = $"m{i}", Broadcast = true }, token);
            Assert.Equal($"m{i}", (await a.ReadChatAsync(token)).Text);
        }
        await a.SendAsync(new ChatSend { Text = "flood", Broadcast = true }, token);
        Assert.Equal(ChatRejectReason.RateLimited, (await a.ReadChatAsync(token)).RejectReason);
        now += ChatLimits.RateRefillMilliseconds;
        await a.SendAsync(new ChatSend { Text = "later", Broadcast = true }, token);
        Assert.Equal("later", (await a.ReadChatAsync(token)).Text);

        // The peer saw only accepted messages.
        for (var i = 0; i < ChatLimits.RateBurst; i++)
            Assert.Equal($"m{i}", (await b.ReadChatAsync(token)).Text);
        Assert.Equal("later", (await b.ReadChatAsync(token)).Text);
    }

    [Fact]
    public async Task ChatFromAConnectionThatDidNotNegotiateItIsAProtocolError()
    {
        await using var host = Host.Start(AuthoritativeGameMode.Multiplayer);
        using var timeout = Timeout();
        await using var legacy = await host.ConnectAsync("chat-rogue", supportsChat: false, timeout.Token);
        await legacy.WriteAsync(new Envelope { ChatSend = new ChatSend { Text = "hi", Broadcast = true } }, timeout.Token);
        var response = await legacy.ReadAsync(timeout.Token);
        Assert.Equal(Envelope.PayloadOneofCase.Error, response!.PayloadCase);
        Assert.Equal(ProtocolErrorCode.InvalidMessage, response.Error.Code);
    }

    [Fact]
    public async Task EchoesReachTheNamedPlayerAndOnlyItsAnswerComesBack()
    {
        await using var host = Host.Start(AuthoritativeGameMode.Multiplayer);
        using var timeout = Timeout();
        var token = timeout.Token;
        await using var a = await host.ConnectAsync("echo-a", supportsChat: true, token, supportsEcho: true);
        await using var b = await host.ConnectAsync("echo-b", supportsChat: true, token, supportsEcho: true);
        await using var old = await host.ConnectAsync("echo-old", supportsChat: true, token);
        Assert.True(a.Hello.SupportsPlayerEcho);
        Assert.False(old.Hello.SupportsPlayerEcho);
        Task Echo(Session from, ulong id, uint to, bool reply)
            => from.WriteAsync(new Envelope { PlayerEcho = new PlayerEcho { RequestId = id, PlayerEntityId = to, Reply = reply } }, token);

        // An answer nobody asked for, an echo to a player that cannot answer and one to oneself all vanish.
        await Echo(b, 1, a.EntityId, reply: true);
        await Echo(a, 2, old.EntityId, reply: false);
        await Echo(a, 3, a.EntityId, reply: false);
        await Echo(a, 7, b.EntityId, reply: false);
        Assert.Equal(new PlayerEcho { RequestId = 7, PlayerEntityId = a.EntityId }, await b.ReadEchoAsync(token));
        await Echo(b, 6, a.EntityId, reply: true); // Wrong request.
        await Echo(b, 7, a.EntityId, reply: true);
        await Echo(b, 7, a.EntityId, reply: true); // Answered already.
        Assert.Equal(new PlayerEcho { RequestId = 7, PlayerEntityId = b.EntityId, Reply = true }, await a.ReadEchoAsync(token));

        // The clock stands still, so only the rest of the burst passes: request 7 took one.
        for (ulong id = 10; id < 20; id++) await Echo(a, id, b.EntityId, reply: false);
        await a.SendAsync(new ChatSend { Text = "done", Broadcast = true }, token);
        var received = new List<ulong>();
        while (await b.ReadAsync(token) is { } envelope && envelope.ChatMessage is null) received.Add(envelope.PlayerEcho.RequestId);
        Assert.Equal(Enumerable.Range(10, ChatLimits.RateBurst - 1).Select(id => (ulong)id), received);
        await a.ReadChatAsync(token);
        await a.RequestSnapshotAsync(token);
        await old.ReadChatAsync(token);
        await old.RequestSnapshotAsync(token);
        Assert.Equal(0, host.World.Executed);
    }

    [Fact]
    public async Task AnEchoFromAConnectionThatDidNotNegotiateItIsAProtocolError()
    {
        await using var host = Host.Start(AuthoritativeGameMode.Multiplayer);
        using var timeout = Timeout();
        await using var old = await host.ConnectAsync("echo-rogue", supportsChat: true, timeout.Token);
        await old.WriteAsync(new Envelope { PlayerEcho = new PlayerEcho { RequestId = 1, PlayerEntityId = 2 } }, timeout.Token);
        Assert.Equal(ProtocolErrorCode.InvalidMessage, (await old.ReadAsync(timeout.Token))!.Error.Code);
    }

    private static CancellationTokenSource Timeout()
    {
        var timeout = CancellationTokenSource.CreateLinkedTokenSource(TestContext.Current.CancellationToken);
        timeout.CancelAfter(TimeSpan.FromSeconds(10));
        return timeout;
    }

    private sealed class Host : IAsyncDisposable
    {
        public required AuthoritativeTcpServer Server { get; init; }
        public required CountingWorld World { get; init; }

        public static Host Start(AuthoritativeGameMode mode, bool clockGated = true, Func<long>? clock = null)
        {
            var time = new ManualClockTimeProvider();
            var authoritativeClock = new RealtimeAuthoritativeClock(20, time);
            var world = new CountingWorld();
            var commands = new AuthoritativeCommandServer(world, CommandAdmissionPolicy.ForLiveHost(20));
            var server = new AuthoritativeTcpServer(
                commands,
                new ProtocolHandshake(new ProtocolServerIdentity("server-build", "0.1.0", "content-hash", 20) {
                    GameMode = mode,
                }),
                (Devilution.Server.Simulation.IAuthoritativeClock)authoritativeClock,
                snapshotProvider: world) {
                UseClockGatedCommandScheduling = clockGated,
                ChatClockMilliseconds = clock ?? (() => 0),
            };
            server.Start();
            return new Host { Server = server, World = world };
        }

        public async Task<Session> ConnectAsync(string token, bool supportsChat, CancellationToken cancellationToken,
            bool supportsEcho = false)
        {
            var client = new TcpClient();
            await client.ConnectAsync(IPAddress.Loopback, Server.Port, cancellationToken);
            var stream = client.GetStream();
            await EnvelopeCodec.WriteAsync(stream, new Envelope {
                ClientHello = new ClientHello {
                    ClientBuildId = "client-build",
                    ProtocolSchemaVersion = "0.1.0",
                    ContentManifestHash = "content-hash",
                    ResumeToken = token,
                    SupportsClockGatedCommands = true,
                    SupportsChat = supportsChat,
                    SupportsPlayerEcho = supportsEcho,
                },
            }, cancellationToken);
            var hello = await EnvelopeCodec.ReadAsync(stream, cancellationToken);
            Assert.Equal(Envelope.PayloadOneofCase.ServerHello, hello!.PayloadCase);
            var snapshot = await EnvelopeCodec.ReadAsync(stream, cancellationToken);
            Assert.Equal(Envelope.PayloadOneofCase.Snapshot, snapshot!.PayloadCase);
            return new Session(client, stream, hello.ServerHello, snapshot.Snapshot.Players[0].EntityId);
        }

        public ValueTask DisposeAsync() => Server.DisposeAsync();
    }

    private sealed class Session(TcpClient client, NetworkStream stream, ServerHello hello, uint entityId) : IAsyncDisposable
    {
        public ServerHello Hello { get; } = hello;
        public uint EntityId { get; } = entityId;

        public Task WriteAsync(Envelope envelope, CancellationToken cancellationToken)
            => EnvelopeCodec.WriteAsync(stream, envelope, cancellationToken).AsTask();

        public Task<Envelope?> ReadAsync(CancellationToken cancellationToken)
            => EnvelopeCodec.ReadAsync(stream, cancellationToken).AsTask();

        public Task SendAsync(ChatSend send, CancellationToken cancellationToken)
            => WriteAsync(new Envelope { ChatSend = send }, cancellationToken);

        public async Task<ChatMessage> ReadChatAsync(CancellationToken cancellationToken)
        {
            while (true) {
                var envelope = await ReadAsync(cancellationToken);
                Assert.NotNull(envelope);
                Assert.NotEqual(Envelope.PayloadOneofCase.Error, envelope.PayloadCase);
                if (envelope.PayloadCase == Envelope.PayloadOneofCase.ChatMessage)
                    return envelope.ChatMessage;
            }
        }

        public async Task<PlayerEcho> ReadEchoAsync(CancellationToken cancellationToken)
        {
            var envelope = await ReadAsync(cancellationToken);
            Assert.Equal(Envelope.PayloadOneofCase.PlayerEcho, envelope!.PayloadCase);
            return envelope.PlayerEcho;
        }

        public async Task RequestSnapshotAsync(CancellationToken cancellationToken)
        {
            await WriteAsync(new Envelope { SnapshotRequest = new Envelope.Types.SnapshotRequest() }, cancellationToken);
            var envelope = await ReadAsync(cancellationToken);
            Assert.NotNull(envelope);
            Assert.Equal(Envelope.PayloadOneofCase.Snapshot, envelope.PayloadCase);
        }

        public async ValueTask DisposeAsync()
        {
            await stream.DisposeAsync();
            client.Dispose();
        }
    }

    private sealed class CountingWorld : IAuthoritativeCommandExecutor, IAuthoritativeSnapshotProvider
    {
        public int Executed { get; private set; }

        public CommandExecutionResult Execute(string sessionId, Command command, ulong appliedTick)
        {
            Executed++;
            return CommandExecutionResult.Accepted;
        }

        public Snapshot CreateSnapshot(string sessionId, uint entityId, ulong tick)
            => new() { Tick = tick, Players = { new PlayerSnapshot { EntityId = entityId } } };
    }
}
