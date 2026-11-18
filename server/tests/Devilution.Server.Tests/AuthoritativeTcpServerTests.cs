using System.Collections.Concurrent;
using System.Diagnostics;
using System.Net;
using System.Net.Sockets;
using System.Runtime.ExceptionServices;
using System.Security.Cryptography;
using System.Text;
using Devilution.Data;
using Devilution.Engine;
using Devilution.Protocol.V1;
using Devilution.Server.Commands;
using Devilution.Server.Host;
using Devilution.Server.Protocol;
using Devilution.Server.Snapshots;
using Devilution.Server.Stores;
using Xunit;
using Xunit.Sdk;

namespace Devilution.Server.Tests;

public sealed partial class AuthoritativeTcpServerTests
{
    [Theory]
    [InlineData(false)]
    [InlineData(true)]
    public async Task FailedReceiptPublicationSendsNoAckAndRetryRemainsDurableAcrossRestart(bool retryBeforeRestart)
    {
        if (!OperatingSystem.IsWindows())
            return; // Uses Windows no-delete sharing to fail atomic replacement.
        var root = Path.Combine(Path.GetTempPath(), "Godevilution-Receipt-Ack-" + Guid.NewGuid().ToString("N"));
        const string resumeToken = "receipt-publication-session";
        var sessionId = SessionIdForToken(resumeToken);
        var command = new Command { ClientSequence = 1, RequestedTick = 0,
            AttackRequested = new AttackRequested { TargetEntityId = 1 } };
        using var timeout = CancellationTokenSource.CreateLinkedTokenSource(TestContext.Current.CancellationToken);
        timeout.CancelAfter(TimeSpan.FromSeconds(10));
        var cancellationToken = timeout.Token;
        try {
            var executor = new RecordingExecutor();
            await using (var server = CreateServer(executor)) {
                server.Start();
                using var client = new TcpClient();
                await client.ConnectAsync(IPAddress.Loopback, server.Port, cancellationToken);
                await using var stream = client.GetStream();
                await SendHelloAsync(stream, cancellationToken, resumeToken);
                _ = await EnvelopeCodec.ReadAsync(stream, cancellationToken);
                // An empty rejected batch also establishes initial persistence.
                await EnvelopeCodec.WriteAsync(stream, new Envelope { CommandBatch = new CommandBatch() }, cancellationToken);
                Assert.Equal(CommandRejectReason.Malformed,
                    (await EnvelopeCodec.ReadAsync(stream, cancellationToken))!.CommandAck.Results.Single().RejectReason);
                var path = Path.Combine(root, sessionId + ".commands.json");
                using (var noDelete = new FileStream(path, FileMode.Open, FileAccess.Read, FileShare.ReadWrite)) {
                    await EnvelopeCodec.WriteAsync(stream, new Envelope {
                        CommandBatch = new CommandBatch { Commands = { command } },
                    }, cancellationToken);
                    // Publication fails after the combined checkpoint, before ACK.
                    Assert.Null(await EnvelopeCodec.ReadAsync(stream, cancellationToken));
                    Assert.Empty(new AuthoritativeCommandReceiptStore(root).Load(sessionId));
                    Assert.Equal(1UL, Assert.Single(new AuthoritativeSessionStore(root).Load(sessionId)!.CommandReceipts).ServerReceiptSequence);
                }
                if (retryBeforeRestart)
                    await AssertDuplicateAsync(server.Port);
                Assert.Equal(1, executor.CallCount);
            }
            var freshExecutor = new RecordingExecutor();
            await using (var restarted = CreateServer(freshExecutor)) {
                restarted.Start();
                await AssertDuplicateAsync(restarted.Port);
                Assert.Equal(0, freshExecutor.CallCount);
            }
            Assert.Empty(Directory.GetFiles(root, "*.tmp"));
        } finally {
            if (Directory.Exists(root))
                Directory.Delete(root, recursive: true);
        }

        AuthoritativeTcpServer CreateServer(RecordingExecutor executor)
            => new(new AuthoritativeCommandServer(executor),
                new ProtocolHandshake(new ProtocolServerIdentity("server-build", "0.1.0", "content-hash", 20)),
                // Frozen tick isolates publication failure from autonomous saves.
                () => 0, saveStore: new AuthoritativeSaveStore(root), saveProvider: new RecordingSaveProvider());

        async Task AssertDuplicateAsync(int port)
        {
            using var client = new TcpClient();
            await client.ConnectAsync(IPAddress.Loopback, port, cancellationToken);
            await using var stream = client.GetStream();
            await SendHelloAsync(stream, cancellationToken, resumeToken);
            _ = await EnvelopeCodec.ReadAsync(stream, cancellationToken);
            await EnvelopeCodec.WriteAsync(stream, new Envelope {
                CommandBatch = new CommandBatch { Commands = { command } },
            }, cancellationToken);
            var receipt = (await EnvelopeCodec.ReadAsync(stream, cancellationToken))!.CommandAck.Results.Single();
            Assert.Equal(CommandStatus.Duplicate, receipt.Status);
            Assert.Equal(1UL, receipt.ServerReceiptSequence);
            Assert.Equal(1UL, receipt.ClientSequence);
            Assert.Equal(1UL, Assert.Single(new AuthoritativeCommandReceiptStore(root).Load(sessionId)).ServerReceiptSequence);
        }
    }

    [Fact]
    public async Task StatePublicationRefreshesTickAfterEarlierHostWorkAdvancedTheSession()
    {
        var executor = new RecordingExecutor();
        var commandServer = new AuthoritativeCommandServer(executor);
        var saveProvider = new RecordingSaveProvider {
            // Deterministically reproduce advancement between a caller's tick
            // sample and its network projection, without thread timing races.
            OnExport = () => commandServer.AdvanceTo(20),
        };
        var events = new TickRecordingEventProvider();
        await using var server = new AuthoritativeTcpServer(commandServer,
            new ProtocolHandshake(new ProtocolServerIdentity("server-build", "0.1.0", "content-hash", 20)),
            () => 10, snapshotProvider: executor, eventProvider: events, saveProvider: saveProvider);
        server.Start();
        using var timeout = CancellationTokenSource.CreateLinkedTokenSource(TestContext.Current.CancellationToken);
        timeout.CancelAfter(TimeSpan.FromSeconds(5));
        using var client = new TcpClient();
        await client.ConnectAsync(IPAddress.Loopback, server.Port, timeout.Token);
        await using var stream = client.GetStream();
        await SendHelloAsync(stream, timeout.Token);
        _ = await EnvelopeCodec.ReadAsync(stream, timeout.Token);
        Assert.Equal(20UL, (await EnvelopeCodec.ReadAsync(stream, timeout.Token))!.Snapshot.Tick);

        saveProvider.OnExport = () => {
            if (commandServer.CurrentTick >= 25)
                commandServer.AdvanceTo(30);
        };
        await EnvelopeCodec.WriteAsync(stream, new Envelope {
            CommandBatch = new CommandBatch { Commands = { new Command {
                ClientSequence = 1, RequestedTick = 25,
                AttackRequested = new AttackRequested { TargetEntityId = 1 },
            } } },
        }, timeout.Token);
        var result = (await EnvelopeCodec.ReadAsync(stream, timeout.Token))!.CommandAck.Results.Single();
        Assert.Equal(CommandStatus.Accepted, result.Status);
        Assert.Equal(25UL, result.AppliedTick);
        Assert.Equal(30UL, (await EnvelopeCodec.ReadAsync(stream, timeout.Token))!.EventBatch.Tick);
        Assert.Equal(30UL, (await EnvelopeCodec.ReadAsync(stream, timeout.Token))!.Snapshot.Tick);
    }

    [Fact]
    public async Task FutureCommandsPublishOnlyAfterAdvancementAndKeepAutosaveAlive()
    {
        var probe = new FuturePublicationProbe();
        var commandServer = new AuthoritativeCommandServer(probe);
        var handshake = new ProtocolHandshake(new ProtocolServerIdentity("server-build", "0.1.0", "content-hash", 20));
        ulong tick = 0;
        await using var server = new AuthoritativeTcpServer(commandServer, handshake,
            () => Volatile.Read(ref tick), saveProvider: probe);
        server.Start();
        using var timeout = CancellationTokenSource.CreateLinkedTokenSource(TestContext.Current.CancellationToken);
        timeout.CancelAfter(TimeSpan.FromSeconds(10));
        var cancellationToken = timeout.Token;
        using var client = new TcpClient();
        await client.ConnectAsync(IPAddress.Loopback, server.Port, cancellationToken);
        await using var stream = client.GetStream();
        await SendHelloAsync(stream, cancellationToken);
        Assert.NotNull((await EnvelopeCodec.ReadAsync(stream, cancellationToken))!.ServerHello);

        for (ulong sequence = 1; sequence <= 32; sequence++) {
            var requestedTick = sequence * 100;
            await EnvelopeCodec.WriteAsync(stream, new Envelope {
                CommandBatch = new CommandBatch { Commands = { new Command {
                    ClientSequence = sequence, RequestedTick = requestedTick,
                    AttackRequested = new AttackRequested { TargetEntityId = 1 },
                } } },
            }, cancellationToken);
            var result = (await EnvelopeCodec.ReadAsync(stream, cancellationToken))!.CommandAck.Results.Single();
            Assert.Equal(CommandStatus.Accepted, result.Status);
            Assert.Equal(requestedTick, result.AppliedTick);
            Assert.Equal(requestedTick, commandServer.CurrentTick);
            var saved = probe.ExportCount;
            Volatile.Write(ref tick, requestedTick + 1);
            await WaitUntilAsync(() => probe.ExportCount > saved, cancellationToken);
        }
        Assert.Equal(0, probe.InvalidExportCount);
    }

    [Fact]
    public async Task FailedStartRollsBackSoTheServerCanRetryAfterThePortIsReleased()
    {
        using var portHolder = new TcpListener(IPAddress.Loopback, 0);
        portHolder.Start();
        var port = ((IPEndPoint)portHolder.LocalEndpoint).Port;
        var executor = new RecordingExecutor();
        var commandServer = new AuthoritativeCommandServer(executor);
        var handshake = new ProtocolHandshake(new ProtocolServerIdentity(
            "server-build",
            "0.1.0",
            "content-hash",
            20));
        await using var server = new AuthoritativeTcpServer(
            commandServer,
            handshake,
            () => 10,
            port);

        Assert.Throws<SocketException>(() => server.Start());
        portHolder.Stop();

        server.Start();
        Assert.Equal(port, server.Port);
    }

    [Fact]
    public async Task HandshakeAndCommandBatchRoundTripOverLoopback()
    {
        var executor = new RecordingExecutor();
        var commandServer = new AuthoritativeCommandServer(executor);
        var handshake = new ProtocolHandshake(new ProtocolServerIdentity("server-build", "0.1.0", "content-hash", 20));
        await using var server = new AuthoritativeTcpServer(commandServer, handshake, () => 10);
        server.Start();

        using var client = new TcpClient();
        var cancellationToken = TestContext.Current.CancellationToken;
        await client.ConnectAsync(IPAddress.Loopback, server.Port, cancellationToken);
        await using var stream = client.GetStream();
        await EnvelopeCodec.WriteAsync(stream, new Envelope {
            ClientHello = new ClientHello {
                ClientBuildId = "client-build",
                ProtocolSchemaVersion = "0.1.0",
                ContentManifestHash = "content-hash",
            },
        }, cancellationToken);

        var hello = await EnvelopeCodec.ReadAsync(stream, cancellationToken);
        Assert.NotNull(hello);
        Assert.Equal(Envelope.PayloadOneofCase.ServerHello, hello!.PayloadCase);

        var command = new Command {
            ClientSequence = 1,
            RequestedTick = 10,
            AttackRequested = new AttackRequested { TargetEntityId = 1 },
        };
        await EnvelopeCodec.WriteAsync(stream, new Envelope {
            CommandBatch = new CommandBatch { Commands = { command } },
        }, cancellationToken);

        var acknowledgement = await EnvelopeCodec.ReadAsync(stream, cancellationToken);
        Assert.NotNull(acknowledgement);
        Assert.Equal(Envelope.PayloadOneofCase.CommandAck, acknowledgement!.PayloadCase);
        Assert.Equal(CommandStatus.Accepted, acknowledgement.CommandAck.Results.Single().Status);

        await EnvelopeCodec.WriteAsync(stream, new Envelope {
            CommandBatch = new CommandBatch { Commands = { command } },
        }, cancellationToken);
        var duplicateAcknowledgement = await EnvelopeCodec.ReadAsync(stream, cancellationToken);
        Assert.NotNull(duplicateAcknowledgement);
        Assert.Equal(CommandStatus.Duplicate, duplicateAcknowledgement!.CommandAck.Results.Single().Status);
        Assert.Equal(1, executor.CallCount);
    }

    [Fact]
    public async Task ResumedSessionCanReconnectAfterLiveIdentityReplacement()
    {
        var executor = new RecordingExecutor();
        var commandServer = new AuthoritativeCommandServer(executor);
        var handshake = new ProtocolHandshake(new ProtocolServerIdentity(
            "server-build",
            ProtocolServerIdentity.IndependentIdentityProtocolSchemaVersion,
            "initial-content",
            20) {
            RulesetIdentityHash = "initial-ruleset",
        });
        await using var server = new AuthoritativeTcpServer(commandServer, handshake, () => 10);
        server.Start();
        var cancellationToken = TestContext.Current.CancellationToken;
        string resumeToken;

        using (var firstClient = new TcpClient()) {
            await firstClient.ConnectAsync(IPAddress.Loopback, server.Port, cancellationToken);
            await using var firstStream = firstClient.GetStream();
            await EnvelopeCodec.WriteAsync(firstStream, new Envelope {
                ClientHello = new ClientHello {
                    ProtocolSchemaVersion = ProtocolServerIdentity.IndependentIdentityProtocolSchemaVersion,
                    ContentManifestHash = "initial-content",
                    RulesetIdentityHash = "initial-ruleset",
                },
            }, cancellationToken);
            var firstHello = (await EnvelopeCodec.ReadAsync(firstStream, cancellationToken))!.ServerHello;
            resumeToken = firstHello.SessionToken;
            Assert.Equal("initial-ruleset", firstHello.RulesetIdentityHash);
        }

        handshake.UpdateIdentity(new ProtocolServerIdentity(
            "server-build",
            ProtocolServerIdentity.IndependentIdentityProtocolSchemaVersion,
            "replacement-content",
            20) {
            RulesetIdentityHash = "replacement-ruleset",
        });

        using var resumedClient = new TcpClient();
        await resumedClient.ConnectAsync(IPAddress.Loopback, server.Port, cancellationToken);
        await using var resumedStream = resumedClient.GetStream();
        await EnvelopeCodec.WriteAsync(resumedStream, new Envelope {
            ClientHello = new ClientHello {
                ProtocolSchemaVersion = ProtocolServerIdentity.IndependentIdentityProtocolSchemaVersion,
                ContentManifestHash = "initial-content",
                RulesetIdentityHash = "initial-ruleset",
                ResumeToken = resumeToken,
            },
        }, cancellationToken);
        var resumedHello = (await EnvelopeCodec.ReadAsync(resumedStream, cancellationToken))!.ServerHello;
        Assert.Equal(resumeToken, resumedHello.SessionToken);
        Assert.Equal("replacement-content", resumedHello.ContentManifestHash);
        Assert.Equal("replacement-ruleset", resumedHello.RulesetIdentityHash);

        using var unknownClient = new TcpClient();
        await unknownClient.ConnectAsync(IPAddress.Loopback, server.Port, cancellationToken);
        await using var unknownStream = unknownClient.GetStream();
        await EnvelopeCodec.WriteAsync(unknownStream, new Envelope {
            ClientHello = new ClientHello {
                ProtocolSchemaVersion = ProtocolServerIdentity.IndependentIdentityProtocolSchemaVersion,
                ContentManifestHash = "initial-content",
                RulesetIdentityHash = "initial-ruleset",
                ResumeToken = "unknown-session",
            },
        }, cancellationToken);
        var unknownResponse = await EnvelopeCodec.ReadAsync(unknownStream, cancellationToken);
        Assert.Equal(Envelope.PayloadOneofCase.Error, unknownResponse!.PayloadCase);
        Assert.Equal(ProtocolErrorCode.ContentMismatch, unknownResponse.Error.Code);
    }

    [Fact]
    public async Task FutureAppliedTickIsRetainedAcrossCommandAndSnapshotPoll()
    {
        var executor = new RecordingExecutor();
        var commandServer = new AuthoritativeCommandServer(executor);
        var handshake = new ProtocolHandshake(new ProtocolServerIdentity(
            "server-build",
            "0.1.0",
            "content-hash",
            20));
        await using var server = new AuthoritativeTcpServer(
            commandServer,
            handshake,
            () => 10,
            snapshotProvider: executor);
        server.Start();

        using var client = new TcpClient();
        var cancellationToken = TestContext.Current.CancellationToken;
        await client.ConnectAsync(IPAddress.Loopback, server.Port, cancellationToken);
        await using var stream = client.GetStream();
        await SendHelloAsync(stream, cancellationToken);
        Assert.Equal(
            Envelope.PayloadOneofCase.ServerHello,
            (await EnvelopeCodec.ReadAsync(stream, cancellationToken))!.PayloadCase);
        var initialSnapshot = await EnvelopeCodec.ReadAsync(stream, cancellationToken);
        Assert.Equal(10UL, initialSnapshot!.Snapshot.Tick);

        await EnvelopeCodec.WriteAsync(stream, new Envelope {
            CommandBatch = new CommandBatch {
                Commands = {
                    new Command {
                        ClientSequence = 1,
                        RequestedTick = 15,
                        AttackRequested = new AttackRequested { TargetEntityId = 1 },
                    },
                },
            },
        }, cancellationToken);

        var acknowledgement = await EnvelopeCodec.ReadAsync(stream, cancellationToken);
        Assert.Equal(Envelope.PayloadOneofCase.CommandAck, acknowledgement!.PayloadCase);
        Assert.Equal(15UL, acknowledgement.CommandAck.Results.Single().AppliedTick);
        Assert.Equal(15UL, Assert.Single(executor.AppliedTicks));

        var commandSnapshot = await EnvelopeCodec.ReadAsync(stream, cancellationToken);
        Assert.Equal(Envelope.PayloadOneofCase.Snapshot, commandSnapshot!.PayloadCase);
        Assert.Equal(15UL, commandSnapshot.Snapshot.Tick);

        await EnvelopeCodec.WriteAsync(stream, new Envelope {
            SnapshotRequest = new Envelope.Types.SnapshotRequest(),
        }, cancellationToken);
        var polledSnapshot = await EnvelopeCodec.ReadAsync(stream, cancellationToken);
        Assert.Equal(Envelope.PayloadOneofCase.Snapshot, polledSnapshot!.PayloadCase);
        Assert.Equal(15UL, polledSnapshot.Snapshot.Tick);
        Assert.Equal([10UL, 15UL, 15UL], executor.SnapshotTicks);
    }

    [Fact]
    public async Task FutureAppliedTickIsVisibleToOtherConnectedSession()
    {
        var executor = new RecordingExecutor();
        var commandServer = new AuthoritativeCommandServer(executor);
        var handshake = new ProtocolHandshake(new ProtocolServerIdentity(
            "server-build",
            "0.1.0",
            "content-hash",
            20));
        await using var server = new AuthoritativeTcpServer(
            commandServer,
            handshake,
            () => 10,
            snapshotProvider: executor);
        server.Start();

        using var firstClient = new TcpClient();
        using var secondClient = new TcpClient();
        var cancellationToken = TestContext.Current.CancellationToken;
        await firstClient.ConnectAsync(IPAddress.Loopback, server.Port, cancellationToken);
        await secondClient.ConnectAsync(IPAddress.Loopback, server.Port, cancellationToken);
        await using var firstStream = firstClient.GetStream();
        await using var secondStream = secondClient.GetStream();
        await SendHelloAsync(firstStream, cancellationToken);
        await SendHelloAsync(secondStream, cancellationToken);
        await ReadHandshakeSnapshotAsync(firstStream, 10, cancellationToken);
        await ReadHandshakeSnapshotAsync(secondStream, 10, cancellationToken);

        await EnvelopeCodec.WriteAsync(firstStream, new Envelope {
            CommandBatch = new CommandBatch {
                Commands = {
                    new Command {
                        ClientSequence = 1,
                        RequestedTick = 15,
                        AttackRequested = new AttackRequested { TargetEntityId = 1 },
                    },
                },
            },
        }, cancellationToken);
        var acknowledgement = await EnvelopeCodec.ReadAsync(firstStream, cancellationToken);
        Assert.Equal(15UL, acknowledgement!.CommandAck.Results.Single().AppliedTick);
        var firstSnapshot = await EnvelopeCodec.ReadAsync(firstStream, cancellationToken);
        Assert.Equal(15UL, firstSnapshot!.Snapshot.Tick);

        await EnvelopeCodec.WriteAsync(secondStream, new Envelope {
            SnapshotRequest = new Envelope.Types.SnapshotRequest(),
        }, cancellationToken);
        var secondSnapshot = await EnvelopeCodec.ReadAsync(secondStream, cancellationToken);
        Assert.Equal(15UL, secondSnapshot!.Snapshot.Tick);
        Assert.Equal([10UL, 10UL, 15UL, 15UL], executor.SnapshotTicks);
    }

    [Fact]
    public async Task OversizedCommandBatchIsRejectedBeforeExecution()
    {
        var executor = new RecordingExecutor();
        var commandServer = new AuthoritativeCommandServer(executor);
        var handshake = new ProtocolHandshake(new ProtocolServerIdentity("server-build", "0.1.0", "content-hash", 20));
        await using var server = new AuthoritativeTcpServer(commandServer, handshake, () => 10);
        server.Start();

        using var client = new TcpClient();
        var cancellationToken = TestContext.Current.CancellationToken;
        await client.ConnectAsync(IPAddress.Loopback, server.Port, cancellationToken);
        await using var stream = client.GetStream();
        await SendHelloAsync(stream, cancellationToken);
        Assert.Equal(
            Envelope.PayloadOneofCase.ServerHello,
            (await EnvelopeCodec.ReadAsync(stream, cancellationToken))!.PayloadCase);

        var batch = new CommandBatch();
        for (var index = 0; index <= AuthoritativeCommandBatchValidator.MaximumCommandBatchCount; index++)
            batch.Commands.Add(new Command {
                ClientSequence = (ulong)(index + 1),
                RequestedTick = 10,
                RestartTownRequested = new RestartTownRequested(),
            });
        await EnvelopeCodec.WriteAsync(stream, new Envelope { CommandBatch = batch }, cancellationToken);

        var error = await EnvelopeCodec.ReadAsync(stream, cancellationToken);
        Assert.NotNull(error);
        Assert.Equal(Envelope.PayloadOneofCase.Error, error!.PayloadCase);
        Assert.Equal(ProtocolErrorCode.InvalidMessage, error.Error.Code);
        Assert.Contains("command batch is too large", error.Error.Detail, StringComparison.OrdinalIgnoreCase);
        Assert.Equal(0, executor.CallCount);
    }

    [Fact]
    public async Task MalformedEventsFromAdapterAreRejectedBeforeWireSerialization()
    {
        var executor = new RecordingExecutor();
        var commandServer = new AuthoritativeCommandServer(executor);
        var handshake = new ProtocolHandshake(new ProtocolServerIdentity("server-build", "0.1.0", "content-hash", 20));
        await using var server = new AuthoritativeTcpServer(
            commandServer,
            handshake,
            () => 10,
            snapshotProvider: executor,
            eventProvider: new MalformedEventProvider());
        server.Start();

        using var client = new TcpClient();
        var cancellationToken = TestContext.Current.CancellationToken;
        await client.ConnectAsync(IPAddress.Loopback, server.Port, cancellationToken);
        await using var stream = client.GetStream();
        await SendHelloAsync(stream, cancellationToken);

        Assert.Equal(
            Envelope.PayloadOneofCase.ServerHello,
            (await EnvelopeCodec.ReadAsync(stream, cancellationToken))!.PayloadCase);
        Assert.Equal(
            Envelope.PayloadOneofCase.Snapshot,
            (await EnvelopeCodec.ReadAsync(stream, cancellationToken))!.PayloadCase);

        await EnvelopeCodec.WriteAsync(stream, new Envelope {
            CommandBatch = new CommandBatch {
                Commands = {
                    new Command {
                        ClientSequence = 1,
                        RequestedTick = 10,
                        AttackRequested = new AttackRequested { TargetEntityId = 1 },
                    },
                },
            },
        }, cancellationToken);

        Assert.Equal(
            Envelope.PayloadOneofCase.CommandAck,
            (await EnvelopeCodec.ReadAsync(stream, cancellationToken))!.PayloadCase);
        var error = await EnvelopeCodec.ReadAsync(stream, cancellationToken);
        Assert.NotNull(error);
        Assert.Equal(Envelope.PayloadOneofCase.Error, error!.PayloadCase);
        Assert.Equal(ProtocolErrorCode.InvalidMessage, error.Error.Code);
        Assert.Contains("unknown event kind", error.Error.Detail, StringComparison.OrdinalIgnoreCase);
    }

    [Fact]
    public async Task StaleEventBatchTickIsRejectedBeforeWireSerialization()
    {
        var executor = new RecordingExecutor();
        var commandServer = new AuthoritativeCommandServer(executor);
        var handshake = new ProtocolHandshake(new ProtocolServerIdentity("server-build", "0.1.0", "content-hash", 20));
        await using var server = new AuthoritativeTcpServer(
            commandServer,
            handshake,
            () => 10,
            snapshotProvider: executor,
            eventProvider: new StaleEventProvider());
        server.Start();

        using var client = new TcpClient();
        var cancellationToken = TestContext.Current.CancellationToken;
        await client.ConnectAsync(IPAddress.Loopback, server.Port, cancellationToken);
        await using var stream = client.GetStream();
        await SendHelloAsync(stream, cancellationToken);

        Assert.Equal(
            Envelope.PayloadOneofCase.ServerHello,
            (await EnvelopeCodec.ReadAsync(stream, cancellationToken))!.PayloadCase);
        Assert.Equal(
            Envelope.PayloadOneofCase.Snapshot,
            (await EnvelopeCodec.ReadAsync(stream, cancellationToken))!.PayloadCase);

        await EnvelopeCodec.WriteAsync(stream, new Envelope {
            CommandBatch = new CommandBatch {
                Commands = {
                    new Command {
                        ClientSequence = 1,
                        RequestedTick = 10,
                        AttackRequested = new AttackRequested { TargetEntityId = 1 },
                    },
                },
            },
        }, cancellationToken);

        Assert.Equal(
            Envelope.PayloadOneofCase.CommandAck,
            (await EnvelopeCodec.ReadAsync(stream, cancellationToken))!.PayloadCase);
        var error = await EnvelopeCodec.ReadAsync(stream, cancellationToken);
        Assert.NotNull(error);
        Assert.Equal(Envelope.PayloadOneofCase.Error, error!.PayloadCase);
        Assert.Equal(ProtocolErrorCode.InvalidMessage, error.Error.Code);
        Assert.Contains("does not match the applied tick", error.Error.Detail, StringComparison.OrdinalIgnoreCase);
    }

    [Fact]
    public async Task MalformedSnapshotsFromAdapterAreRejectedBeforeWireSerialization()
    {
        var executor = new RecordingExecutor();
        var commandServer = new AuthoritativeCommandServer(executor);
        var handshake = new ProtocolHandshake(new ProtocolServerIdentity("server-build", "0.1.0", "content-hash", 20));
        await using var server = new AuthoritativeTcpServer(
            commandServer,
            handshake,
            () => 10,
            snapshotProvider: new MalformedSnapshotProvider());
        server.Start();

        using var client = new TcpClient();
        var cancellationToken = TestContext.Current.CancellationToken;
        await client.ConnectAsync(IPAddress.Loopback, server.Port, cancellationToken);
        await using var stream = client.GetStream();
        await SendHelloAsync(stream, cancellationToken);

        Assert.Equal(
            Envelope.PayloadOneofCase.ServerHello,
            (await EnvelopeCodec.ReadAsync(stream, cancellationToken))!.PayloadCase);
        var error = await EnvelopeCodec.ReadAsync(stream, cancellationToken);
        Assert.NotNull(error);
        Assert.Equal(Envelope.PayloadOneofCase.Error, error!.PayloadCase);
        Assert.Equal(ProtocolErrorCode.InvalidMessage, error.Error.Code);
        Assert.Contains("invalid SHA-256 state hash", error.Error.Detail, StringComparison.OrdinalIgnoreCase);
    }

    [Fact]
    public async Task StoreSnapshotsAreSentAfterHandshakeAndCommands()
    {
        var catalog = new StoreCatalog();
        catalog.AddStore(1, new[] {
            new StoreItem(0, 42, 75, AuthoritativeItemState.Empty with { Identified = true, ItemType = 1 }),
        });
        var quotedOfferId = catalog.GetItems(1).Single(item => item.StoreSlot == 0).OfferId;
        var executor = new StoreSimulationExecutor(
            catalog,
            startingGold: 100,
            startingExperience: 200,
            startingLife: 640,
            startingMana: 32,
            startingAttributes: new PlayerAttributesState(
                new PlayerAttributeState(10, 12),
                new PlayerAttributeState(8, 9),
                new PlayerAttributeState(15, 16),
                new PlayerAttributeState(20, 21)),
            startingEquipment: [new EquippedStoreItem(0, 77)],
            startingInventoryGrid: []);
        var commandServer = new AuthoritativeCommandServer(executor);
        var handshake = new ProtocolHandshake(new ProtocolServerIdentity("server-build", "0.1.0", "content-hash", 20));
        await using var server = new AuthoritativeTcpServer(commandServer, handshake, () => 10, snapshotProvider: executor);
        server.Start();

        using var client = new TcpClient();
        var cancellationToken = TestContext.Current.CancellationToken;
        await client.ConnectAsync(IPAddress.Loopback, server.Port, cancellationToken);
        await using var stream = client.GetStream();
        await EnvelopeCodec.WriteAsync(stream, new Envelope {
            ClientHello = new ClientHello {
                ClientBuildId = "client-build",
                ProtocolSchemaVersion = "0.1.0",
                ContentManifestHash = "content-hash",
            },
        }, cancellationToken);

        var hello = await EnvelopeCodec.ReadAsync(stream, cancellationToken);
        Assert.NotNull(hello);
        Assert.Equal(Envelope.PayloadOneofCase.ServerHello, hello!.PayloadCase);

        var initialSnapshot = await EnvelopeCodec.ReadAsync(stream, cancellationToken);
        Assert.NotNull(initialSnapshot);
        Assert.Equal(Envelope.PayloadOneofCase.Snapshot, initialSnapshot!.PayloadCase);
        var initialPlayer = Assert.Single(initialSnapshot.Snapshot.Players);
        Assert.Equal(100U, initialPlayer.Gold);
        Assert.Equal(200U, initialPlayer.Experience);
        Assert.Equal(640, initialPlayer.Life);
        Assert.Equal(32, initialPlayer.Mana);
        Assert.Equal(0U, initialPlayer.ActiveStoreId);
        Assert.Equal(12, initialPlayer.Attributes.Strength.Current);
        Assert.Equal(77U, Assert.Single(initialPlayer.Equipment).ItemSeed);
        Assert.Empty(initialPlayer.InventoryGrid);
        Assert.Empty(initialPlayer.Inventory);
        Assert.Equal(SnapshotStateHasher.Compute(initialSnapshot.Snapshot), initialSnapshot.Snapshot.StateSha256);

        await EnvelopeCodec.WriteAsync(stream, new Envelope {
            CommandBatch = new CommandBatch {
                Commands = {
                    new Command {
                        ClientSequence = 1,
                        RequestedTick = 10,
                        OpenStoreRequested = new OpenStoreRequested { StoreId = 1 },
                    },
                },
            },
        }, cancellationToken);
        var openAck = await EnvelopeCodec.ReadAsync(stream, cancellationToken);
        Assert.NotNull(openAck);
        Assert.Equal(CommandStatus.Accepted, openAck!.CommandAck.Results.Single().Status);
        var openSnapshot = await EnvelopeCodec.ReadAsync(stream, cancellationToken);
        Assert.NotNull(openSnapshot);
        Assert.Equal(1U, Assert.Single(openSnapshot!.Snapshot.Players).ActiveStoreId);

        await EnvelopeCodec.WriteAsync(stream, new Envelope {
            CommandBatch = new CommandBatch {
                Commands = {
                    new Command {
                        ClientSequence = 2,
                        RequestedTick = 10,
                        PurchaseRequested = new PurchaseRequested { StoreId = 1, StoreSlot = 0, OfferId = quotedOfferId },
                    },
                },
            },
        }, cancellationToken);
        var purchaseAck = await EnvelopeCodec.ReadAsync(stream, cancellationToken);
        Assert.NotNull(purchaseAck);
        Assert.Equal(CommandStatus.Accepted, purchaseAck!.CommandAck.Results.Single().Status);
        var purchaseSnapshot = await EnvelopeCodec.ReadAsync(stream, cancellationToken);
        Assert.NotNull(purchaseSnapshot);
        var purchasePlayer = Assert.Single(purchaseSnapshot!.Snapshot.Players);
        Assert.Equal(25U, purchasePlayer.Gold);
        var purchaseItem = Assert.Single(purchasePlayer.Inventory);
        Assert.Equal(42U, purchaseItem.ItemSeed);
        Assert.True(purchaseItem.State.Identified);
        Assert.Equal(1, purchaseItem.State.ItemType);
        Assert.Equal(SnapshotStateHasher.Compute(purchaseSnapshot.Snapshot), purchaseSnapshot.Snapshot.StateSha256);
    }

    [Fact]
    public async Task ConnectedSessionsReceiveDistinctEntityIds()
    {
        var executor = new StoreSimulationExecutor(new StoreCatalog(), startingGold: 100);
        var commandServer = new AuthoritativeCommandServer(executor);
        var handshake = new ProtocolHandshake(new ProtocolServerIdentity("server-build", "0.1.0", "content-hash", 20));
        await using var server = new AuthoritativeTcpServer(commandServer, handshake, () => 10, snapshotProvider: executor);
        server.Start();
        var cancellationToken = TestContext.Current.CancellationToken;

        using var firstClient = new TcpClient();
        using var secondClient = new TcpClient();
        await firstClient.ConnectAsync(IPAddress.Loopback, server.Port, cancellationToken);
        await secondClient.ConnectAsync(IPAddress.Loopback, server.Port, cancellationToken);
        await using var firstStream = firstClient.GetStream();
        await using var secondStream = secondClient.GetStream();

        await SendHelloAsync(firstStream, cancellationToken);
        await SendHelloAsync(secondStream, cancellationToken);
        Assert.Equal(Envelope.PayloadOneofCase.ServerHello, (await EnvelopeCodec.ReadAsync(firstStream, cancellationToken))!.PayloadCase);
        Assert.Equal(Envelope.PayloadOneofCase.ServerHello, (await EnvelopeCodec.ReadAsync(secondStream, cancellationToken))!.PayloadCase);
        var firstSnapshot = await EnvelopeCodec.ReadAsync(firstStream, cancellationToken);
        var secondSnapshot = await EnvelopeCodec.ReadAsync(secondStream, cancellationToken);

        var firstEntityId = firstSnapshot!.Snapshot.Players[0].EntityId;
        var secondEntityId = secondSnapshot!.Snapshot.Players[0].EntityId;
        Assert.NotEqual(firstEntityId, secondEntityId);

        await EnvelopeCodec.WriteAsync(firstStream, new Envelope {
            CommandBatch = new CommandBatch {
                Commands = {
                    new Command {
                        ClientSequence = 1,
                        RequestedTick = 10,
                        SetFriendlyModeRequested = new SetFriendlyModeRequested {
                            FriendlyMode = true,
                        },
                    },
                },
            },
        }, cancellationToken);
        await EnvelopeCodec.WriteAsync(secondStream, new Envelope {
            CommandBatch = new CommandBatch {
                Commands = {
                    new Command {
                        ClientSequence = 1,
                        RequestedTick = 10,
                        SetFriendlyModeRequested = new SetFriendlyModeRequested {
                            FriendlyMode = true,
                        },
                    },
                },
            },
        }, cancellationToken);
        Assert.Equal(
            Envelope.PayloadOneofCase.CommandAck,
            (await EnvelopeCodec.ReadAsync(firstStream, cancellationToken))!.PayloadCase);
        Assert.Equal(
            Envelope.PayloadOneofCase.CommandAck,
            (await EnvelopeCodec.ReadAsync(secondStream, cancellationToken))!.PayloadCase);
        var firstCompleteSnapshot = (await EnvelopeCodec.ReadAsync(
            firstStream,
            cancellationToken))!.Snapshot;
        var secondCompleteSnapshot = (await EnvelopeCodec.ReadAsync(
            secondStream,
            cancellationToken))!.Snapshot;

        Assert.Equal(
            [firstEntityId, secondEntityId],
            firstCompleteSnapshot.Players.Select(player => player.EntityId));
        Assert.Equal(
            [secondEntityId, firstEntityId],
            secondCompleteSnapshot.Players.Select(player => player.EntityId));
        Assert.Equal(firstCompleteSnapshot.StateSha256, secondCompleteSnapshot.StateSha256);
    }

    [Fact]
    public async Task NewSessionSelectionIsInitializedOnceAndIgnoredOnResume()
    {
        var executor = new RecordingExecutor();
        var initializer = new RecordingParticipantInitializer();
        var commandServer = new AuthoritativeCommandServer(executor);
        var handshake = new ProtocolHandshake(new ProtocolServerIdentity(
            "server-build",
            "0.1.0",
            "content-hash",
            20));
        await using var server = new AuthoritativeTcpServer(
            commandServer,
            handshake,
            () => 10,
            snapshotProvider: executor,
            participantInitializer: initializer);
        server.Start();
        var cancellationToken = TestContext.Current.CancellationToken;
        Assert.Equal(handshake.Identity.RulesetIdentityHash, server.ActiveRulesetIdentityHash);
        Assert.Equal(0, server.RetiredRulesetCount);
        string resumeToken;

        using (var firstClient = new TcpClient()) {
            await firstClient.ConnectAsync(
                IPAddress.Loopback,
                server.Port,
                cancellationToken);
            await using var firstStream = firstClient.GetStream();
            await SendHelloAsync(
                firstStream,
                cancellationToken,
                requestedClassId: 3,
                requestedCharacterName: "Dead-Monk");
            resumeToken = (await EnvelopeCodec.ReadAsync(
                firstStream,
                cancellationToken))!.ServerHello.SessionToken;
            Assert.Equal(
                Envelope.PayloadOneofCase.Snapshot,
                (await EnvelopeCodec.ReadAsync(firstStream, cancellationToken))!.PayloadCase);
        }

        using (var resumedClient = new TcpClient()) {
            await resumedClient.ConnectAsync(
                IPAddress.Loopback,
                server.Port,
                cancellationToken);
            await using var resumedStream = resumedClient.GetStream();
            await SendHelloAsync(
                resumedStream,
                cancellationToken,
                resumeToken,
                requestedClassId: 1,
                requestedCharacterName: "Ignored-Rogue");
            Assert.Equal(
                resumeToken,
                (await EnvelopeCodec.ReadAsync(
                    resumedStream,
                    cancellationToken))!.ServerHello.SessionToken);
            Assert.Equal(
                Envelope.PayloadOneofCase.Snapshot,
                (await EnvelopeCodec.ReadAsync(resumedStream, cancellationToken))!.PayloadCase);
        }

        var initialized = Assert.Single(initializer.Selections);
        Assert.Equal(3U, initialized.Selection.ArchetypeId);
        Assert.Equal("Dead-Monk", initialized.Selection.CharacterName);
    }

    [Fact]
    public async Task SimulationLoopDoesNotSaveSessionBeforeParticipantInitializationCompletes()
    {
        var saveRoot = Path.Combine(
            Path.GetTempPath(),
            "Godevilution-Initialization-Race-" + Guid.NewGuid().ToString("N"));
        Exception? primaryFailure = null;
        try {
            var executor = new RecordingExecutor();
            var initializer = new BlockingParticipantInitializer();
            var saveProvider = new RecordingSaveProvider();
            var commandServer = new AuthoritativeCommandServer(executor);
            var handshake = new ProtocolHandshake(new ProtocolServerIdentity(
                "server-build",
                "0.1.0",
                "content-hash",
                20));
            ulong tick = 0;
            await using var server = new AuthoritativeTcpServer(
                commandServer,
                handshake,
                () => Interlocked.Increment(ref tick),
                snapshotProvider: executor,
                saveStore: new AuthoritativeSaveStore(saveRoot),
                saveProvider: saveProvider,
                participantInitializer: initializer);
            server.Start();
            using var fixtureDeadline = CancellationTokenSource.CreateLinkedTokenSource(TestContext.Current.CancellationToken);
            fixtureDeadline.CancelAfter(TimeSpan.FromSeconds(15));
            var cancellationToken = fixtureDeadline.Token;
            var gateProbe = Task.Factory.StartNew(
                () => {
                    Assert.True(
                        initializer.Entered.Task.Wait(TimeSpan.FromSeconds(5)),
                        "The participant initializer did not enter its controlled gate.");
                    Thread.Sleep(100);
                    Assert.Equal(0, saveProvider.ExportCount);
                    initializer.Release();
                },
                CancellationToken.None,
                TaskCreationOptions.LongRunning,
                TaskScheduler.Default);
            try {
                using var client = new TcpClient();
                await client.ConnectAsync(
                    IPAddress.Loopback,
                    server.Port,
                    cancellationToken);
                await using var stream = client.GetStream();
                await SendHelloAsync(stream, cancellationToken, requestedClassId: 2);
                await gateProbe.WaitAsync(TimeSpan.FromSeconds(5), cancellationToken);

                var serverHello = await ReadRequiredEnvelopeAsync(
                    stream,
                    cancellationToken,
                    server,
                    "participant initialization server hello");
                Assert.Equal(
                    Envelope.PayloadOneofCase.ServerHello,
                    serverHello.PayloadCase);
                var snapshot = await ReadRequiredEnvelopeAsync(
                    stream,
                    cancellationToken,
                    server,
                    "participant initialization snapshot");
                Assert.Equal(
                    Envelope.PayloadOneofCase.Snapshot,
                    snapshot.PayloadCase);
                await WaitUntilAsync(
                    () => saveProvider.ExportCount > 0,
                    cancellationToken);
            } catch (Exception exception) {
                primaryFailure = exception;
                throw;
            } finally {
                initializer.Release();
                var gateCleanupFailure = await JoinTaskAsync(
                    gateProbe,
                    "participant initialization gate probe");
                var initializerCleanupFailure = await JoinTaskAsync(
                    initializer.Completed.Task,
                    "participant initialization callback");
                var cleanupFailure = CombineFailures(
                    gateCleanupFailure,
                    initializerCleanupFailure);
                if (cleanupFailure is not null) {
                    if (primaryFailure is not null)
                        primaryFailure.Data["AuthoritativeTcpServerTests.InitializationCleanupFailure"] = cleanupFailure;
                    else {
                        primaryFailure = cleanupFailure;
                        throw cleanupFailure;
                    }
                }
            }
        } catch (Exception exception) {
            if (primaryFailure is null)
                primaryFailure = exception;
            else if (!ReferenceEquals(primaryFailure, exception)) {
                primaryFailure.Data["AuthoritativeTcpServerTests.ServerDisposalFailure"] = exception;
                ExceptionDispatchInfo.Capture(primaryFailure).Throw();
            }
            throw;
        } finally {
            if (primaryFailure is null) {
                try {
                    DeleteOwnedFixtureRoot(saveRoot);
                } catch (Exception cleanupFailure) {
                    cleanupFailure.Data["AuthoritativeTcpServerTests.PreservedFailureRoot"] =
                        Path.GetFullPath(saveRoot);
                    throw;
                }
            } else {
                PreserveFailedFixtureRoot(primaryFailure, saveRoot);
            }
        }
    }

    [Fact]
    public async Task FailedSaveImportIsRetriedInsteadOfCreatingFreshSessionState()
    {
        var saveRoot = Path.Combine(
            Path.GetTempPath(),
            "Godevilution-Invalid-Resume-" + Guid.NewGuid().ToString("N"));
        const string resumeToken = "invalid-save-resume-token";
        var sessionId = Convert.ToHexString(
                SHA256.HashData(Encoding.UTF8.GetBytes(resumeToken)))
            .ToLowerInvariant();
        try {
            var saveStore = new AuthoritativeSaveStore(saveRoot);
            saveStore.Save(sessionId, "invalid-save");
            var executor = new RecordingExecutor();
            var saveProvider = new RejectingSaveProvider();
            var initializer = new RecordingParticipantInitializer();
            var commandServer = new AuthoritativeCommandServer(executor);
            var handshake = new ProtocolHandshake(new ProtocolServerIdentity(
                "server-build",
                "0.1.0",
                "content-hash",
                20));
            await using var server = new AuthoritativeTcpServer(
                commandServer,
                handshake,
                () => 10,
                saveStore: saveStore,
                saveProvider: saveProvider,
                participantInitializer: initializer);
            server.Start();
            var cancellationToken = TestContext.Current.CancellationToken;

            for (var attempt = 0; attempt < 2; attempt++) {
                using var client = new TcpClient();
                await client.ConnectAsync(IPAddress.Loopback, server.Port, cancellationToken);
                await using var stream = client.GetStream();
                await SendHelloAsync(stream, cancellationToken, resumeToken);
                var error = await EnvelopeCodec.ReadAsync(stream, cancellationToken);
                Assert.NotNull(error);
                Assert.Equal(Envelope.PayloadOneofCase.Error, error!.PayloadCase);
                Assert.Equal(ProtocolErrorCode.InvalidMessage, error.Error.Code);
            }

            Assert.Equal(2, saveProvider.ImportCount);
            Assert.Empty(initializer.Selections);
        } finally {
            if (Directory.Exists(saveRoot))
                Directory.Delete(saveRoot, recursive: true);
        }
    }

    [Theory]
    [InlineData(false)]
    [InlineData(true)]
    public async Task TcpRestoreRaisesSharedTickToPersistedStateBoundary(bool useRealtimeClock)
    {
        var saveRoot = Path.Combine(
            Path.GetTempPath(),
            "Godevilution-Restored-Tick-Boundary-" + Guid.NewGuid().ToString("N"));
        const string resumeToken = "restored-tick-boundary-session";
        var sessionId = Convert.ToHexString(
                SHA256.HashData(Encoding.UTF8.GetBytes(resumeToken)))
            .ToLowerInvariant();
        try {
            var saveStore = new AuthoritativeSaveStore(saveRoot);
            saveStore.Save(sessionId, "persisted-state");
            var executor = new RecordingExecutor();
            var restoredTick = useRealtimeClock ? 10000UL : 15UL;
            var saveProvider = new RecordingSaveProvider { ImportedStateTick = restoredTick };
            var time = new ManualClockTimeProvider();
            IAuthoritativeClock clock = useRealtimeClock
                ? new Devilution.Server.Simulation.RealtimeAuthoritativeClock(20, time)
                : new DelegateAuthoritativeClock(() => 10);
            var commandServer = new AuthoritativeCommandServer(executor);
            var handshake = new ProtocolHandshake(new ProtocolServerIdentity(
                "server-build",
                "0.1.0",
                "content-hash",
                20));
            await using var server = new AuthoritativeTcpServer(
                commandServer,
                handshake,
                clock,
                snapshotProvider: executor,
                saveStore: saveStore,
                saveProvider: saveProvider);
            server.Start();

            var cancellationToken = TestContext.Current.CancellationToken;
            using var client = new TcpClient();
            await client.ConnectAsync(IPAddress.Loopback, server.Port, cancellationToken);
            await using var stream = client.GetStream();
            await SendHelloAsync(stream, cancellationToken, resumeToken);

            Assert.Equal(
                Envelope.PayloadOneofCase.ServerHello,
                (await EnvelopeCodec.ReadAsync(stream, cancellationToken))!.PayloadCase);
            var restoredSnapshot = (await EnvelopeCodec.ReadAsync(stream, cancellationToken))!.Snapshot;
            Assert.Equal(restoredTick, restoredSnapshot.Tick);
            Assert.Equal([restoredTick], executor.SnapshotTicks);
            if (useRealtimeClock) {
                Assert.Equal(restoredTick, clock.CurrentTick);
                time.AdvanceMilliseconds(50);
                // No command/poll may be required to unfreeze the resumed host.
                using var progressionTimeout = CancellationTokenSource.CreateLinkedTokenSource(cancellationToken);
                progressionTimeout.CancelAfter(TimeSpan.FromSeconds(5));
                while (commandServer.CurrentTick != restoredTick + 1)
                    await Task.Delay(10, progressionTimeout.Token);
                restoredTick++;
            }

            await EnvelopeCodec.WriteAsync(stream, new Envelope {
                CommandBatch = new CommandBatch {
                    Commands = { new Command {
                        ClientSequence = 1,
                        RequestedTick = restoredTick,
                        AttackRequested = new AttackRequested { TargetEntityId = 1 },
                    } },
                },
            }, cancellationToken);

            var acknowledgement = (await EnvelopeCodec.ReadAsync(stream, cancellationToken))!.CommandAck.Results.Single();
            Assert.Equal(CommandStatus.Accepted, acknowledgement.Status);
            Assert.Equal(restoredTick, acknowledgement.AppliedTick);
        } finally {
            if (Directory.Exists(saveRoot))
                Directory.Delete(saveRoot, recursive: true);
        }
    }

    [Fact]
    public async Task TcpServerRestartRestoresSavedSessionStateAcrossFreshAdapters()
    {
        var saveRoot = Path.Combine(
            Path.GetTempPath(),
            "Godevilution-Restart-Recovery-" + Guid.NewGuid().ToString("N"));
        const string resumeToken = "restart-recovery-session";
        var sessionId = Convert.ToHexString(
                SHA256.HashData(Encoding.UTF8.GetBytes(resumeToken)))
            .ToLowerInvariant();
        uint initialEntityId;
        string expectedStateHash;
        ulong acceptedCommandCount = 0;

        try {
            var initial = new ReloadableHostAdapter("initial");
            var initialRuntime = new GameplayRulesetRuntime<IAuthoritativeGameHostAdapter>(
                CreateReloadManifest("1", "initial"),
                [new ReloadableModule("rules", "1.0.0")],
                new DelegateAuthoritativeClock(() => 10),
                (_, _) => initial);
            var initialAdapter = new LeasedAuthoritativeGameHostAdapter(initialRuntime);
            var initialHandshake = new ProtocolHandshake(new ProtocolServerIdentity(
                "server-build",
                "0.1.0",
                "content-hash",
                20));
            var saveStore = new AuthoritativeSaveStore(saveRoot);
            await using (var server = new AuthoritativeTcpServer(
                             new AuthoritativeCommandServer(initialAdapter),
                             initialHandshake,
                             new DelegateAuthoritativeClock(() => 10),
                             gameAdapter: initialAdapter,
                             saveStore: saveStore)) {
                server.Start();
                var cancellationToken = TestContext.Current.CancellationToken;
                using var client = new TcpClient();
                await client.ConnectAsync(IPAddress.Loopback, server.Port, cancellationToken);
                await using var stream = client.GetStream();
                await SendHelloAsync(
                    stream,
                    cancellationToken,
                    resumeToken,
                    requestedCharacterName: "Persistent-Hero");
                var hello = (await EnvelopeCodec.ReadAsync(
                    stream,
                    cancellationToken))!.ServerHello;
                var initialSnapshot = (await EnvelopeCodec.ReadAsync(
                    stream,
                    cancellationToken))!.Snapshot;
                initialEntityId = Assert.Single(initialSnapshot.Players).EntityId;
                Assert.Equal("Persistent-Hero", Assert.Single(initialSnapshot.Players).CharacterName);
                expectedStateHash = initialSnapshot.StateSha256;
                Assert.Equal(
                    SnapshotStateHasher.Compute(initialSnapshot),
                    expectedStateHash);

                await EnvelopeCodec.WriteAsync(stream, new Envelope {
                    CommandBatch = new CommandBatch {
                        Commands = { new Command {
                            ClientSequence = 1,
                            RequestedTick = 10,
                            AttackRequested = new AttackRequested {
                                TargetEntityId = initialEntityId,
                            },
                        } },
                    },
                }, cancellationToken);
                var initialAcknowledgement = (await EnvelopeCodec.ReadAsync(
                    stream,
                    cancellationToken))!.CommandAck.Results.Single();
                Assert.Equal(CommandStatus.Accepted, initialAcknowledgement.Status);
                Assert.Equal(1UL, initialAcknowledgement.ServerReceiptSequence);
                acceptedCommandCount = 1;
                Assert.Equal(
                    "Persistent-Hero",
                    Assert.Single((await EnvelopeCodec.ReadAsync(
                        stream,
                        cancellationToken))!.Snapshot.Players).CharacterName);
                Assert.NotNull(saveStore.Load(sessionId));
                Assert.Equal(resumeToken, hello.SessionToken);
            }

            Assert.NotNull(new AuthoritativeSessionStore(saveRoot).Load(sessionId));
            File.WriteAllText(Path.Combine(saveRoot, sessionId + ".json"), "stale-save");
            File.WriteAllText(Path.Combine(saveRoot, sessionId + ".commands.json"), "malformed-receipts");

            const int freshAdapterRestarts = 4;
            for (var restart = 1; restart <= freshAdapterRestarts; restart++) {
                var replacement = new ReloadableHostAdapter($"fresh-{restart}");
                var replacementRuntime = new GameplayRulesetRuntime<IAuthoritativeGameHostAdapter>(
                    CreateReloadManifest("1", "initial"),
                    [new ReloadableModule("rules", "1.0.0")],
                    new DelegateAuthoritativeClock(() => 10),
                    (_, _) => replacement);
                var replacementAdapter = new LeasedAuthoritativeGameHostAdapter(replacementRuntime);
                var replacementHandshake = new ProtocolHandshake(new ProtocolServerIdentity(
                    "server-build",
                    "0.1.0",
                    "content-hash",
                    20));
                await using (var restartedServer = new AuthoritativeTcpServer(
                                 new AuthoritativeCommandServer(replacementAdapter),
                                 replacementHandshake,
                                 new DelegateAuthoritativeClock(() => 10),
                                 gameAdapter: replacementAdapter,
                                 saveStore: saveStore)) {
                    restartedServer.Start();
                    var restartCancellationToken = TestContext.Current.CancellationToken;
                    using var resumedClient = new TcpClient();
                    await resumedClient.ConnectAsync(
                        IPAddress.Loopback,
                        restartedServer.Port,
                        restartCancellationToken);
                    await using var resumedStream = resumedClient.GetStream();
                    await SendHelloAsync(
                        resumedStream,
                        restartCancellationToken,
                        resumeToken,
                        requestedCharacterName: "Ignored-New-Character");
                    var resumedHello = (await EnvelopeCodec.ReadAsync(
                        resumedStream,
                        restartCancellationToken))!.ServerHello;
                    var resumedSnapshot = (await EnvelopeCodec.ReadAsync(
                        resumedStream,
                        restartCancellationToken))!.Snapshot;
                    var resumedPlayer = Assert.Single(resumedSnapshot.Players);
                    Assert.Equal(resumeToken, resumedHello.SessionToken);
                    Assert.True(replacement.SessionStateImported);
                    Assert.Equal(initialEntityId, resumedPlayer.EntityId);
                    Assert.Equal("Persistent-Hero", resumedPlayer.CharacterName);
                    Assert.Equal(expectedStateHash, resumedSnapshot.StateSha256);
                    Assert.Equal(
                        SnapshotStateHasher.Compute(resumedSnapshot),
                        resumedSnapshot.StateSha256);

                    for (ulong replaySequence = 1; replaySequence <= acceptedCommandCount; replaySequence++) {
                        await EnvelopeCodec.WriteAsync(resumedStream, new Envelope {
                            CommandBatch = new CommandBatch {
                                Commands = { new Command {
                                    ClientSequence = replaySequence,
                                    RequestedTick = 10,
                                    AttackRequested = new AttackRequested {
                                        TargetEntityId = initialEntityId,
                                    },
                                } },
                            },
                        }, restartCancellationToken);
                        var duplicate = (await EnvelopeCodec.ReadAsync(
                            resumedStream,
                            restartCancellationToken))!.CommandAck.Results.Single();
                        Assert.Equal(CommandStatus.Duplicate, duplicate.Status);
                        Assert.Equal(replaySequence, duplicate.ClientSequence);
                        Assert.Equal(replaySequence, duplicate.ServerReceiptSequence);
                        await EnvelopeCodec.ReadAsync(resumedStream, restartCancellationToken);
                    }

                    if (restart < freshAdapterRestarts) {
                        var nextSequence = acceptedCommandCount + 1;
                        await EnvelopeCodec.WriteAsync(resumedStream, new Envelope {
                            CommandBatch = new CommandBatch {
                                Commands = { new Command {
                                    ClientSequence = nextSequence,
                                    RequestedTick = 10,
                                    AttackRequested = new AttackRequested {
                                        TargetEntityId = initialEntityId,
                                    },
                                } },
                            },
                        }, restartCancellationToken);
                        var accepted = (await EnvelopeCodec.ReadAsync(
                            resumedStream,
                            restartCancellationToken))!.CommandAck.Results.Single();
                        Assert.Equal(CommandStatus.Accepted, accepted.Status);
                        Assert.Equal(nextSequence, accepted.ClientSequence);
                        Assert.Equal(nextSequence, accepted.ServerReceiptSequence);
                        await EnvelopeCodec.ReadAsync(resumedStream, restartCancellationToken);
                        acceptedCommandCount = nextSequence;
                        Assert.Equal(1, replacement.ExecuteCount);
                    } else {
                        Assert.Equal(0, replacement.ExecuteCount);
                    }
                }

                Assert.True(replacement.Disposed);
            }
        } finally {
            if (Directory.Exists(saveRoot))
                Directory.Delete(saveRoot, recursive: true);
        }
    }

    [Fact]
    public async Task TcpServerRejectsCurrentCheckpointFromAnotherRulesetBeforeImport()
    {
        var saveRoot = Path.Combine(
            Path.GetTempPath(),
            "Godevilution-Ruleset-Checkpoint-Rejection-" + Guid.NewGuid().ToString("N"));
        const string resumeToken = "ruleset-checkpoint-session";
        var sessionId = SessionIdForToken(resumeToken);
        try {
            new AuthoritativeSessionStore(saveRoot).Save(
                sessionId,
                "old-state",
                new Dictionary<ulong, CommandResult>(),
                "old-ruleset");

            var adapter = new ReloadableHostAdapter("fresh");
            var handshake = new ProtocolHandshake(new ProtocolServerIdentity(
                "server-build",
                "0.1.0",
                "content-hash",
                20) {
                RulesetIdentityHash = "new-ruleset",
            });
            await using var server = new AuthoritativeTcpServer(
                new AuthoritativeCommandServer(adapter),
                handshake,
                new DelegateAuthoritativeClock(() => 10),
                gameAdapter: adapter,
                saveStore: new AuthoritativeSaveStore(saveRoot));
            server.Start();

            using var client = new TcpClient();
            var cancellationToken = TestContext.Current.CancellationToken;
            await client.ConnectAsync(IPAddress.Loopback, server.Port, cancellationToken);
            await using var stream = client.GetStream();
            await EnvelopeCodec.WriteAsync(stream, new Envelope {
                ClientHello = new ClientHello {
                    ClientBuildId = "client-build",
                    ProtocolSchemaVersion = "0.1.0",
                    ContentManifestHash = "content-hash",
                    ResumeToken = resumeToken,
                },
            }, cancellationToken);

            var error = await EnvelopeCodec.ReadAsync(stream, cancellationToken);
            Assert.NotNull(error);
            Assert.Equal(Envelope.PayloadOneofCase.Error, error!.PayloadCase);
            Assert.Equal(ProtocolErrorCode.InvalidMessage, error.Error.Code);
            Assert.Contains("ruleset identity", error.Error.Detail, StringComparison.OrdinalIgnoreCase);
            Assert.False(adapter.SessionStateImported);
        } finally {
            if (Directory.Exists(saveRoot))
                Directory.Delete(saveRoot, recursive: true);
        }
    }

}
