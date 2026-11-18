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
    [Fact]
    public async Task TcpServerRestartRestoresTwoParticipantSessionsAndReceiptLedgers()
    {
        var saveRoot = Path.Combine(
            Path.GetTempPath(),
            "Godevilution-Two-Participant-Restart-" + Guid.NewGuid().ToString("N"));
        const string firstResumeToken = "two-participant-first";
        const string secondResumeToken = "two-participant-second";
        var firstSessionId = Convert.ToHexString(
                SHA256.HashData(Encoding.UTF8.GetBytes(firstResumeToken)))
            .ToLowerInvariant();
        var secondSessionId = Convert.ToHexString(
                SHA256.HashData(Encoding.UTF8.GetBytes(secondResumeToken)))
            .ToLowerInvariant();
        uint firstEntityId;
        uint secondEntityId;

        try {
            var initial = new MultiParticipantReloadableHostAdapter("initial");
            var initialRuntime = new GameplayRulesetRuntime<IAuthoritativeGameHostAdapter>(
                CreateReloadManifest("1", "initial"),
                [new ReloadableModule("rules", "1.0.0")],
                new DelegateAuthoritativeClock(() => 10),
                (_, _) => initial);
            var initialAdapter = new LeasedAuthoritativeGameHostAdapter(initialRuntime);
            var handshake = new ProtocolHandshake(new ProtocolServerIdentity(
                "server-build",
                "0.1.0",
                "content-hash",
                20));
            var saveStore = new AuthoritativeSaveStore(saveRoot);
            await using (var server = new AuthoritativeTcpServer(
                             new AuthoritativeCommandServer(initialAdapter),
                             handshake,
                             new DelegateAuthoritativeClock(() => 10),
                             gameAdapter: initialAdapter,
                             saveStore: saveStore)) {
                server.Start();
                var cancellationToken = TestContext.Current.CancellationToken;

                using var firstClient = new TcpClient();
                await firstClient.ConnectAsync(IPAddress.Loopback, server.Port, cancellationToken);
                await using var firstStream = firstClient.GetStream();
                await SendHelloAsync(
                    firstStream,
                    cancellationToken,
                    firstResumeToken,
                    requestedCharacterName: "First-Participant");
                var firstHello = (await EnvelopeCodec.ReadAsync(
                    firstStream,
                    cancellationToken))!.ServerHello;
                var firstSnapshot = (await EnvelopeCodec.ReadAsync(
                    firstStream,
                    cancellationToken))!.Snapshot;
                firstEntityId = Assert.Single(firstSnapshot.Players).EntityId;
                Assert.Equal("First-Participant", firstSnapshot.Players[0].CharacterName);

                using var secondClient = new TcpClient();
                await secondClient.ConnectAsync(IPAddress.Loopback, server.Port, cancellationToken);
                await using var secondStream = secondClient.GetStream();
                await SendHelloAsync(
                    secondStream,
                    cancellationToken,
                    secondResumeToken,
                    requestedCharacterName: "Second-Participant");
                var secondHello = (await EnvelopeCodec.ReadAsync(
                    secondStream,
                    cancellationToken))!.ServerHello;
                var secondSnapshot = (await EnvelopeCodec.ReadAsync(
                    secondStream,
                    cancellationToken))!.Snapshot;
                secondEntityId = secondSnapshot.Players[0].EntityId;
                Assert.NotEqual(firstEntityId, secondEntityId);
                Assert.Equal(
                    [secondEntityId, firstEntityId],
                    secondSnapshot.Players.Select(player => player.EntityId));
                Assert.Equal(firstResumeToken, firstHello.SessionToken);
                Assert.Equal(secondResumeToken, secondHello.SessionToken);

                await EnvelopeCodec.WriteAsync(firstStream, new Envelope {
                    CommandBatch = new CommandBatch {
                        Commands = { new Command {
                            ClientSequence = 1,
                            RequestedTick = 10,
                            AttackRequested = new AttackRequested {
                                TargetEntityId = secondEntityId,
                            },
                        } },
                    },
                }, cancellationToken);
                var firstAcknowledgement = (await EnvelopeCodec.ReadAsync(
                    firstStream,
                    cancellationToken))!.CommandAck.Results.Single();
                Assert.Equal(CommandStatus.Accepted, firstAcknowledgement.Status);
                Assert.Equal(1UL, firstAcknowledgement.ServerReceiptSequence);
                await EnvelopeCodec.ReadAsync(firstStream, cancellationToken);

                await EnvelopeCodec.WriteAsync(secondStream, new Envelope {
                    CommandBatch = new CommandBatch {
                        Commands = { new Command {
                            ClientSequence = 1,
                            RequestedTick = 10,
                            AttackRequested = new AttackRequested {
                                TargetEntityId = firstEntityId,
                            },
                        } },
                    },
                }, cancellationToken);
                var secondAcknowledgement = (await EnvelopeCodec.ReadAsync(
                    secondStream,
                    cancellationToken))!.CommandAck.Results.Single();
                Assert.Equal(CommandStatus.Accepted, secondAcknowledgement.Status);
                Assert.Equal(2UL, secondAcknowledgement.ServerReceiptSequence);
                await EnvelopeCodec.ReadAsync(secondStream, cancellationToken);
            }

            Assert.NotNull(new AuthoritativeSessionStore(saveRoot).Load(firstSessionId));
            Assert.NotNull(new AuthoritativeSessionStore(saveRoot).Load(secondSessionId));

            var replacement = new MultiParticipantReloadableHostAdapter("replacement");
            var replacementRuntime = new GameplayRulesetRuntime<IAuthoritativeGameHostAdapter>(
                CreateReloadManifest("1", "initial"),
                [new ReloadableModule("rules", "1.0.0")],
                new DelegateAuthoritativeClock(() => 10),
                (_, _) => replacement);
            var replacementAdapter = new LeasedAuthoritativeGameHostAdapter(replacementRuntime);
            await using (var restartedServer = new AuthoritativeTcpServer(
                             new AuthoritativeCommandServer(replacementAdapter),
                             handshake,
                             new DelegateAuthoritativeClock(() => 10),
                             gameAdapter: replacementAdapter,
                             saveStore: saveStore)) {
                restartedServer.Start();
                var cancellationToken = TestContext.Current.CancellationToken;
                using var resumedFirstClient = new TcpClient();
                await resumedFirstClient.ConnectAsync(
                    IPAddress.Loopback,
                    restartedServer.Port,
                    cancellationToken);
                await using var resumedFirstStream = resumedFirstClient.GetStream();
                await SendHelloAsync(resumedFirstStream, cancellationToken, firstResumeToken);
                var resumedFirstHello = (await EnvelopeCodec.ReadAsync(
                    resumedFirstStream,
                    cancellationToken))!.ServerHello;
                var resumedFirstSnapshot = (await EnvelopeCodec.ReadAsync(
                    resumedFirstStream,
                    cancellationToken))!.Snapshot;

                using var resumedSecondClient = new TcpClient();
                await resumedSecondClient.ConnectAsync(
                    IPAddress.Loopback,
                    restartedServer.Port,
                    cancellationToken);
                await using var resumedSecondStream = resumedSecondClient.GetStream();
                await SendHelloAsync(resumedSecondStream, cancellationToken, secondResumeToken);
                var resumedSecondHello = (await EnvelopeCodec.ReadAsync(
                    resumedSecondStream,
                    cancellationToken))!.ServerHello;
                var resumedSecondSnapshot = (await EnvelopeCodec.ReadAsync(
                    resumedSecondStream,
                    cancellationToken))!.Snapshot;
                Assert.Equal(firstResumeToken, resumedFirstHello.SessionToken);
                Assert.Equal(secondResumeToken, resumedSecondHello.SessionToken);
                Assert.Equal(firstEntityId, Assert.Single(resumedFirstSnapshot.Players).EntityId);
                Assert.Equal(secondEntityId, resumedSecondSnapshot.Players[0].EntityId);
                Assert.Equal(
                    [secondEntityId, firstEntityId],
                    resumedSecondSnapshot.Players.Select(player => player.EntityId));
                Assert.Equal("First-Participant", resumedFirstSnapshot.Players[0].CharacterName);
                Assert.Equal("Second-Participant", resumedSecondSnapshot.Players[0].CharacterName);
                Assert.True(replacement.SessionStateImported);
                Assert.Equal(2, replacement.ImportCount);

                await EnvelopeCodec.WriteAsync(resumedFirstStream, new Envelope {
                    CommandBatch = new CommandBatch {
                        Commands = { new Command {
                            ClientSequence = 1,
                            RequestedTick = 10,
                            AttackRequested = new AttackRequested {
                                TargetEntityId = secondEntityId,
                            },
                        } },
                    },
                }, cancellationToken);
                var duplicate = (await EnvelopeCodec.ReadAsync(
                    resumedFirstStream,
                    cancellationToken))!.CommandAck.Results.Single();
                Assert.Equal(CommandStatus.Duplicate, duplicate.Status);
                Assert.Equal(1UL, duplicate.ServerReceiptSequence);
                await EnvelopeCodec.ReadAsync(resumedFirstStream, cancellationToken);

                await EnvelopeCodec.WriteAsync(resumedSecondStream, new Envelope {
                    CommandBatch = new CommandBatch {
                        Commands = { new Command {
                            ClientSequence = 2,
                            RequestedTick = 10,
                            AttackRequested = new AttackRequested {
                                TargetEntityId = firstEntityId,
                            },
                        } },
                    },
                }, cancellationToken);
                var accepted = (await EnvelopeCodec.ReadAsync(
                    resumedSecondStream,
                    cancellationToken))!.CommandAck.Results.Single();
                Assert.Equal(CommandStatus.Accepted, accepted.Status);
                Assert.Equal(3UL, accepted.ServerReceiptSequence);
                await EnvelopeCodec.ReadAsync(resumedSecondStream, cancellationToken);
            }
        } finally {
            if (Directory.Exists(saveRoot))
                Directory.Delete(saveRoot, recursive: true);
        }
    }

    [Fact]
    public async Task TcpServerRestartRestoresThreeParticipantSessionsAndGlobalReceiptLedger()
    {
        var saveRoot = Path.Combine(
            Path.GetTempPath(),
            "Godevilution-Three-Participant-Restart-" + Guid.NewGuid().ToString("N"));
        string[] resumeTokens = [
            "three-participant-first",
            "three-participant-second",
            "three-participant-third",
        ];
        string[] characterNames = [
            "First-Participant",
            "Second-Participant",
            "Third-Participant",
        ];
        var entityIds = new uint[resumeTokens.Length];

        try {
            var initial = new MultiParticipantReloadableHostAdapter("initial");
            var initialRuntime = new GameplayRulesetRuntime<IAuthoritativeGameHostAdapter>(
                CreateReloadManifest("1", "initial"),
                [new ReloadableModule("rules", "1.0.0")],
                new DelegateAuthoritativeClock(() => 10),
                (_, _) => initial);
            var initialAdapter = new LeasedAuthoritativeGameHostAdapter(initialRuntime);
            var handshake = new ProtocolHandshake(new ProtocolServerIdentity(
                "server-build",
                "0.1.0",
                "content-hash",
                20));
            var saveStore = new AuthoritativeSaveStore(saveRoot);
            await using (var server = new AuthoritativeTcpServer(
                             new AuthoritativeCommandServer(initialAdapter),
                             handshake,
                             new DelegateAuthoritativeClock(() => 10),
                             gameAdapter: initialAdapter,
                             saveStore: saveStore)) {
                server.Start();
                var cancellationToken = TestContext.Current.CancellationToken;
                var clients = new List<TcpClient>();
                try {
                    var streams = new List<NetworkStream>();
                    for (var index = 0; index < resumeTokens.Length; index++) {
                        var client = new TcpClient();
                        clients.Add(client);
                        await client.ConnectAsync(IPAddress.Loopback, server.Port, cancellationToken);
                        var stream = client.GetStream();
                        streams.Add(stream);
                        await SendHelloAsync(
                            stream,
                            cancellationToken,
                            resumeTokens[index],
                            requestedCharacterName: characterNames[index]);
                        var hello = (await EnvelopeCodec.ReadAsync(
                            stream,
                            cancellationToken))!.ServerHello;
                        var snapshot = (await EnvelopeCodec.ReadAsync(
                            stream,
                            cancellationToken))!.Snapshot;
                        entityIds[index] = Assert.Single(
                            snapshot.Players,
                            player => player.CharacterName == characterNames[index]).EntityId;
                        Assert.Equal(resumeTokens[index], hello.SessionToken);
                        Assert.Equal(entityIds[index], snapshot.Players[0].EntityId);
                        Assert.Equal(index + 1, snapshot.Players.Count);
                    }

                    Assert.Equal(entityIds.Length, entityIds.Distinct().Count());
                    for (var index = 0; index < streams.Count; index++) {
                        await EnvelopeCodec.WriteAsync(streams[index], new Envelope {
                            CommandBatch = new CommandBatch {
                                Commands = { new Command {
                                    ClientSequence = 1,
                                    RequestedTick = 10,
                                    AttackRequested = new AttackRequested {
                                        TargetEntityId = entityIds[(index + 1) % entityIds.Length],
                                    },
                                } },
                            },
                        }, cancellationToken);
                        var acknowledgement = (await EnvelopeCodec.ReadAsync(
                            streams[index],
                            cancellationToken))!.CommandAck.Results.Single();
                        Assert.Equal(CommandStatus.Accepted, acknowledgement.Status);
                        Assert.Equal((ulong)index + 1, acknowledgement.ServerReceiptSequence);
                        await EnvelopeCodec.ReadAsync(streams[index], cancellationToken);
                    }
                } finally {
                    foreach (var client in clients)
                        client.Dispose();
                }
            }

            foreach (var resumeToken in resumeTokens)
                Assert.NotNull(new AuthoritativeSessionStore(saveRoot).Load(SessionIdForToken(resumeToken)));

            var replacement = new MultiParticipantReloadableHostAdapter("replacement");
            var replacementRuntime = new GameplayRulesetRuntime<IAuthoritativeGameHostAdapter>(
                CreateReloadManifest("1", "initial"),
                [new ReloadableModule("rules", "1.0.0")],
                new DelegateAuthoritativeClock(() => 10),
                (_, _) => replacement);
            var replacementAdapter = new LeasedAuthoritativeGameHostAdapter(replacementRuntime);
            await using (var restartedServer = new AuthoritativeTcpServer(
                             new AuthoritativeCommandServer(replacementAdapter),
                             handshake,
                             new DelegateAuthoritativeClock(() => 10),
                             gameAdapter: replacementAdapter,
                             saveStore: saveStore)) {
                restartedServer.Start();
                var cancellationToken = TestContext.Current.CancellationToken;
                var clients = new List<TcpClient>();
                try {
                    var streams = new List<NetworkStream>();
                    for (var index = 0; index < resumeTokens.Length; index++) {
                        var client = new TcpClient();
                        clients.Add(client);
                        await client.ConnectAsync(IPAddress.Loopback, restartedServer.Port, cancellationToken);
                        var stream = client.GetStream();
                        streams.Add(stream);
                        await SendHelloAsync(stream, cancellationToken, resumeTokens[index]);
                        var hello = (await EnvelopeCodec.ReadAsync(
                            stream,
                            cancellationToken))!.ServerHello;
                        var snapshot = (await EnvelopeCodec.ReadAsync(
                            stream,
                            cancellationToken))!.Snapshot;
                        Assert.Equal(resumeTokens[index], hello.SessionToken);
                        Assert.Equal(entityIds[index], snapshot.Players[0].EntityId);
                        Assert.Equal(
                            entityIds.Take(index + 1).OrderBy(entityId => entityId),
                            snapshot.Players.Select(player => player.EntityId).OrderBy(entityId => entityId));
                        Assert.Equal(
                            characterNames.Take(index + 1).OrderBy(name => name),
                            snapshot.Players.Select(player => player.CharacterName).OrderBy(name => name));
                        Assert.Equal(index + 1, snapshot.Players.Count);
                    }

                    Assert.True(replacement.SessionStateImported);
                    Assert.Equal(resumeTokens.Length, replacement.ImportCount);
                    for (var index = 0; index < streams.Count; index++) {
                        await EnvelopeCodec.WriteAsync(streams[index], new Envelope {
                            CommandBatch = new CommandBatch {
                                Commands = { new Command {
                                    ClientSequence = 1,
                                    RequestedTick = 10,
                                    AttackRequested = new AttackRequested {
                                        TargetEntityId = entityIds[(index + 1) % entityIds.Length],
                                    },
                                } },
                            },
                        }, cancellationToken);
                        var duplicate = (await EnvelopeCodec.ReadAsync(
                            streams[index],
                            cancellationToken))!.CommandAck.Results.Single();
                        Assert.Equal(CommandStatus.Duplicate, duplicate.Status);
                        Assert.Equal((ulong)index + 1, duplicate.ServerReceiptSequence);
                        await EnvelopeCodec.ReadAsync(streams[index], cancellationToken);
                    }

                    await EnvelopeCodec.WriteAsync(streams[^1], new Envelope {
                        CommandBatch = new CommandBatch {
                            Commands = { new Command {
                                ClientSequence = 2,
                                RequestedTick = 10,
                                AttackRequested = new AttackRequested {
                                    TargetEntityId = entityIds[0],
                                },
                            } },
                        },
                    }, cancellationToken);
                    var accepted = (await EnvelopeCodec.ReadAsync(
                        streams[^1],
                        cancellationToken))!.CommandAck.Results.Single();
                    Assert.Equal(CommandStatus.Accepted, accepted.Status);
                    Assert.Equal(4UL, accepted.ServerReceiptSequence);
                    await EnvelopeCodec.ReadAsync(streams[^1], cancellationToken);
                } finally {
                    foreach (var client in clients)
                        client.Dispose();
                }
            }
        } finally {
            if (Directory.Exists(saveRoot))
                Directory.Delete(saveRoot, recursive: true);
        }
    }

    [Fact]
    public async Task ConcurrentConnectionsForOneTokenShareOneParticipantInitialization()
    {
        Exception? primaryFailure = null;
        try {
            var executor = new RecordingExecutor();
            var initializer = new BlockingParticipantInitializer();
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
            using var fixtureDeadline = CancellationTokenSource.CreateLinkedTokenSource(TestContext.Current.CancellationToken);
            fixtureDeadline.CancelAfter(TimeSpan.FromSeconds(15));
            var cancellationToken = fixtureDeadline.Token;
            using var firstClient = new TcpClient();
            using var secondClient = new TcpClient();
            var gateProbe = Task.Factory.StartNew(
                () => {
                    if (!initializer.Entered.Task.Wait(TimeSpan.FromSeconds(5)))
                        throw new TimeoutException("The concurrent initializer did not enter its controlled gate.");
                    initializer.Release();
                },
                CancellationToken.None,
                TaskCreationOptions.LongRunning,
                TaskScheduler.Default);
            try {
                await firstClient.ConnectAsync(IPAddress.Loopback, server.Port, cancellationToken);
                await secondClient.ConnectAsync(IPAddress.Loopback, server.Port, cancellationToken);
                await using var firstStream = firstClient.GetStream();
                await using var secondStream = secondClient.GetStream();
                const string resumeToken = "concurrent-session-token";
                await Task.WhenAll(
                    SendHelloAsync(firstStream, cancellationToken, resumeToken, requestedClassId: 2).AsTask(),
                    SendHelloAsync(secondStream, cancellationToken, resumeToken, requestedClassId: 5).AsTask());
                await gateProbe.WaitAsync(TimeSpan.FromSeconds(5), cancellationToken);
                var firstHello = (await ReadRequiredEnvelopeAsync(
                    firstStream,
                    cancellationToken,
                    server,
                    "concurrent first participant server hello")).ServerHello;
                var secondHello = (await ReadRequiredEnvelopeAsync(
                    secondStream,
                    cancellationToken,
                    server,
                    "concurrent second participant server hello")).ServerHello;
                Assert.Equal(firstHello.SessionToken, secondHello.SessionToken);
                var firstSnapshot = (await ReadRequiredEnvelopeAsync(
                    firstStream,
                    cancellationToken,
                    server,
                    "concurrent first participant snapshot")).Snapshot;
                var secondSnapshot = (await ReadRequiredEnvelopeAsync(
                    secondStream,
                    cancellationToken,
                    server,
                    "concurrent second participant snapshot")).Snapshot;
                Assert.Equal(
                    Assert.Single(firstSnapshot.Players).EntityId,
                    Assert.Single(secondSnapshot.Players).EntityId);
                Assert.Equal(1, initializer.CallCount);
            } catch (Exception exception) {
                primaryFailure = exception;
                throw;
            } finally {
                initializer.Release();
                var cleanupFailure = CombineFailures(
                    await JoinTaskAsync(gateProbe, "concurrent initialization gate probe"),
                    await JoinTaskAsync(initializer.Completed.Task, "concurrent participant initialization callback"));
                if (cleanupFailure is not null) {
                    if (primaryFailure is not null)
                        primaryFailure.Data["AuthoritativeTcpServerTests.ConcurrentInitializationCleanupFailure"] = cleanupFailure;
                    else {
                        primaryFailure = cleanupFailure;
                        throw cleanupFailure;
                    }
                }
            }
        } catch (Exception exception) {
            if (primaryFailure is not null && !ReferenceEquals(primaryFailure, exception)) {
                primaryFailure.Data["AuthoritativeTcpServerTests.ConcurrentInitializationDisposalFailure"] = exception;
                ExceptionDispatchInfo.Capture(primaryFailure).Throw();
            }
            throw;
        }
    }

    [Fact]
    public async Task ResumeTokenPreservesSessionLedgerAndEntityIdAcrossReconnect()
    {
        var executor = new RecordingExecutor();
        var commandServer = new AuthoritativeCommandServer(executor);
        var handshake = new ProtocolHandshake(new ProtocolServerIdentity("server-build", "0.1.0", "content-hash", 20));
        await using var server = new AuthoritativeTcpServer(commandServer, handshake, () => 10, snapshotProvider: executor);
        server.Start();
        var cancellationToken = TestContext.Current.CancellationToken;
        string resumeToken;
        uint firstEntityId;

        using (var firstClient = new TcpClient()) {
            await firstClient.ConnectAsync(IPAddress.Loopback, server.Port, cancellationToken);
            var firstStream = firstClient.GetStream();
            await SendHelloAsync(firstStream, cancellationToken);
            var firstHello = (await EnvelopeCodec.ReadAsync(firstStream, cancellationToken))!.ServerHello;
            resumeToken = firstHello.SessionToken;
            Assert.NotEmpty(resumeToken);
            var firstSnapshot = await EnvelopeCodec.ReadAsync(firstStream, cancellationToken);
            firstEntityId = Assert.Single(firstSnapshot!.Snapshot.Players).EntityId;

            await EnvelopeCodec.WriteAsync(firstStream, new Envelope {
                CommandBatch = new CommandBatch {
                    Commands = { new Command {
                        ClientSequence = 1,
                        RequestedTick = 10,
                        AttackRequested = new AttackRequested { TargetEntityId = 1 },
                    } },
                },
            }, cancellationToken);
            var acknowledgement = await EnvelopeCodec.ReadAsync(firstStream, cancellationToken);
            Assert.Equal(CommandStatus.Accepted, acknowledgement!.CommandAck.Results.Single().Status);
            firstClient.Dispose();
        }

        using var secondClient = new TcpClient();
        await secondClient.ConnectAsync(IPAddress.Loopback, server.Port, cancellationToken);
        await using var secondStream = secondClient.GetStream();
        await EnvelopeCodec.WriteAsync(secondStream, new Envelope {
            ClientHello = new ClientHello {
                ClientBuildId = "client-build",
                ProtocolSchemaVersion = "0.1.0",
                ContentManifestHash = "content-hash",
                ResumeToken = resumeToken,
            },
        }, cancellationToken);
        var secondHello = (await EnvelopeCodec.ReadAsync(secondStream, cancellationToken))!.ServerHello;
        Assert.Equal(resumeToken, secondHello.SessionToken);
        var secondSnapshot = await EnvelopeCodec.ReadAsync(secondStream, cancellationToken);
        Assert.Equal(firstEntityId, Assert.Single(secondSnapshot!.Snapshot.Players).EntityId);

        await EnvelopeCodec.WriteAsync(secondStream, new Envelope {
            CommandBatch = new CommandBatch {
                Commands = { new Command {
                    ClientSequence = 1,
                    RequestedTick = 10,
                    AttackRequested = new AttackRequested { TargetEntityId = 1 },
                } },
            },
        }, cancellationToken);
        var duplicate = await EnvelopeCodec.ReadAsync(secondStream, cancellationToken);

        Assert.Equal(CommandStatus.Duplicate, duplicate!.CommandAck.Results.Single().Status);
        Assert.Equal(1, executor.CallCount);
    }

    [Fact]
    public async Task TcpRulesetReloadMigratesAnActiveSessionAndResumesWithTheReplacementIdentity()
    {
        var initial = new ReloadableHostAdapter("initial");
        var replacement = new ReloadableHostAdapter("replacement");
        var candidates = new Queue<ReloadableHostAdapter>([initial, replacement]);
        var runtime = new GameplayRulesetRuntime<IAuthoritativeGameHostAdapter>(
            CreateReloadManifest("1", "initial"),
            [new ReloadableModule("rules", "1.0.0")],
            new DelegateAuthoritativeClock(() => 10),
            (_, _) => candidates.Dequeue());
        using var leasedAdapter = new LeasedAuthoritativeGameHostAdapter(runtime);
        var commandServer = new AuthoritativeCommandServer(leasedAdapter);
        var handshake = new ProtocolHandshake(new ProtocolServerIdentity(
            "server-build",
            "0.1.0",
            "content-hash",
            20));
        await using var server = new AuthoritativeTcpServer(
            commandServer,
            handshake,
            new DelegateAuthoritativeClock(() => 10),
            gameAdapter: leasedAdapter);
        server.Start();
        var cancellationToken = TestContext.Current.CancellationToken;
        string resumeToken;
        uint entityId;

        using (var firstClient = new TcpClient()) {
            await firstClient.ConnectAsync(IPAddress.Loopback, server.Port, cancellationToken);
            await using var firstStream = firstClient.GetStream();
            await SendHelloAsync(
                firstStream,
                cancellationToken,
                requestedCharacterName: "Migrating-Hero");
            var initialHello = (await EnvelopeCodec.ReadAsync(
                firstStream,
                cancellationToken))!.ServerHello;
            resumeToken = initialHello.SessionToken;
            var initialSnapshot = (await EnvelopeCodec.ReadAsync(
                firstStream,
                cancellationToken))!.Snapshot;
            Assert.Equal(handshake.Identity.ContentManifestHash, initialSnapshot.ContentManifestHash);
            Assert.Equal(handshake.Identity.RulesetIdentityHash, initialSnapshot.RulesetIdentityHash);
            var initialPlayer = Assert.Single(initialSnapshot.Players);
            entityId = initialPlayer.EntityId;
            Assert.Equal("Migrating-Hero", initialPlayer.CharacterName);
            Assert.Contains(Assert.Single(server.ActiveSessionIds), server.ActiveSessionIds);

            var reload = server.TryReloadRuleset(
                CreateReloadManifest("2", "replacement"),
                [new ReloadableModule("rules", "2.0.0")]);

            Assert.True(reload.Succeeded);
            Assert.True(initial.Disposed);
            Assert.True(replacement.SessionStateImported);
            Assert.Equal(
                reload.Active.Identity.CombinedSha256,
                handshake.Identity.ContentManifestHash);
            Assert.Equal(
                reload.Active.Identity.CombinedSha256,
                handshake.Identity.RulesetIdentityHash);
            Assert.Equal(handshake.Identity.RulesetIdentityHash, server.ActiveRulesetIdentityHash);
            Assert.Equal(0, server.RetiredRulesetCount);

            await EnvelopeCodec.WriteAsync(firstStream, new Envelope {
                CommandBatch = new CommandBatch {
                    Commands = { new Command {
                        ClientSequence = 1,
                        RequestedTick = 10,
                        AttackRequested = new AttackRequested { TargetEntityId = entityId },
                    } },
                },
            }, cancellationToken);
            Assert.Equal(
                CommandStatus.Accepted,
                (await EnvelopeCodec.ReadAsync(firstStream, cancellationToken))!.CommandAck.Results.Single().Status);
            var migratedSnapshot = (await EnvelopeCodec.ReadAsync(
                firstStream,
                cancellationToken))!.Snapshot;
            Assert.Equal(handshake.Identity.ContentManifestHash, migratedSnapshot.ContentManifestHash);
            Assert.Equal(handshake.Identity.RulesetIdentityHash, migratedSnapshot.RulesetIdentityHash);
            Assert.Equal("Migrating-Hero", Assert.Single(migratedSnapshot.Players).CharacterName);
        }

        using var resumedClient = new TcpClient();
        await resumedClient.ConnectAsync(IPAddress.Loopback, server.Port, cancellationToken);
        await using var resumedStream = resumedClient.GetStream();
        await EnvelopeCodec.WriteAsync(resumedStream, new Envelope {
            ClientHello = new ClientHello {
                ClientBuildId = "client-build",
                ProtocolSchemaVersion = "0.1.0",
                ContentManifestHash = handshake.Identity.ContentManifestHash,
                RulesetIdentityHash = handshake.Identity.RulesetIdentityHash,
                ResumeToken = resumeToken,
            },
        }, cancellationToken);
        var resumedHello = (await EnvelopeCodec.ReadAsync(
            resumedStream,
            cancellationToken))!.ServerHello;
        Assert.Equal(handshake.Identity.ContentManifestHash, resumedHello.ContentManifestHash);
        Assert.Equal(handshake.Identity.RulesetIdentityHash, resumedHello.RulesetIdentityHash);
        var resumedSnapshot = (await EnvelopeCodec.ReadAsync(
            resumedStream,
            cancellationToken))!.Snapshot;
        Assert.Equal(handshake.Identity.ContentManifestHash, resumedSnapshot.ContentManifestHash);
        Assert.Equal(handshake.Identity.RulesetIdentityHash, resumedSnapshot.RulesetIdentityHash);
        var resumedPlayer = Assert.Single(resumedSnapshot.Players);
        Assert.Equal(entityId, resumedPlayer.EntityId);
        Assert.Equal("Migrating-Hero", resumedPlayer.CharacterName);
    }

    [Fact]
    public async Task TcpRulesetReloadSoakKeepsAConnectedAndResumedSessionAcrossGenerations()
    {
        const int replacementGenerations = 32;
        var adapters = Enumerable.Range(0, replacementGenerations + 1)
            .Select(index => new ReloadableHostAdapter(
                index == 0 ? "initial" : $"replacement-{index}"))
            .ToArray();
        var nextAdapter = 0;
        var liveRuntime = new GameplayRulesetRuntime<IAuthoritativeGameHostAdapter>(
            CreateReloadManifest("1", "initial"),
            [new ReloadableModule("rules", "1.0.0")],
            new DelegateAuthoritativeClock(() => 10),
            (_, _) => adapters[nextAdapter++]);
        using var leasedAdapter = new LeasedAuthoritativeGameHostAdapter(liveRuntime);
        var commandServer = new AuthoritativeCommandServer(leasedAdapter);
        var handshake = new ProtocolHandshake(new ProtocolServerIdentity(
            "server-build",
            "0.1.0",
            "content-hash",
            20));
        await using var server = new AuthoritativeTcpServer(
            commandServer,
            handshake,
            new DelegateAuthoritativeClock(() => 10),
            gameAdapter: leasedAdapter);
        server.Start();
        var cancellationToken = TestContext.Current.CancellationToken;
        string resumeToken;
        uint entityId;

        using (var client = new TcpClient()) {
            await client.ConnectAsync(IPAddress.Loopback, server.Port, cancellationToken);
            await using var stream = client.GetStream();
            await SendHelloAsync(
                stream,
                cancellationToken,
                requestedCharacterName: "Soak-Hero");
            var initialHello = (await EnvelopeCodec.ReadAsync(
                stream,
                cancellationToken))!.ServerHello;
            resumeToken = initialHello.SessionToken;
            entityId = Assert.Single((await EnvelopeCodec.ReadAsync(
                stream,
                cancellationToken))!.Snapshot.Players).EntityId;

            for (var generation = 1; generation <= replacementGenerations; generation++) {
                var reload = server.TryReloadRuleset(
                    CreateReloadManifest(generation.ToString(), $"replacement-{generation}"),
                    [new ReloadableModule("rules", $"{generation + 1}.0.0")]);

                Assert.True(reload.Succeeded);
                Assert.True(adapters[generation - 1].Disposed);
                Assert.True(adapters[generation].SessionStateImported);
                Assert.Equal(
                    reload.Active.Identity.CombinedSha256,
                    handshake.Identity.RulesetIdentityHash);

                await EnvelopeCodec.WriteAsync(stream, new Envelope {
                    CommandBatch = new CommandBatch {
                        Commands = { new Command {
                            ClientSequence = (ulong)generation,
                            RequestedTick = 10,
                            AttackRequested = new AttackRequested {
                                TargetEntityId = entityId,
                            },
                        } },
                    },
                }, cancellationToken);
                Assert.Equal(
                    CommandStatus.Accepted,
                    (await EnvelopeCodec.ReadAsync(
                        stream,
                        cancellationToken))!.CommandAck.Results.Single().Status);
                var snapshot = (await EnvelopeCodec.ReadAsync(
                    stream,
                    cancellationToken))!.Snapshot;
                var player = Assert.Single(snapshot.Players);
                Assert.Equal(entityId, player.EntityId);
                Assert.Equal("Soak-Hero", player.CharacterName);
            }
        }

        using var resumedClient = new TcpClient();
        await resumedClient.ConnectAsync(IPAddress.Loopback, server.Port, cancellationToken);
        await using var resumedStream = resumedClient.GetStream();
        await EnvelopeCodec.WriteAsync(resumedStream, new Envelope {
            ClientHello = new ClientHello {
                ClientBuildId = "client-build",
                ProtocolSchemaVersion = "0.1.0",
                ContentManifestHash = handshake.Identity.ContentManifestHash,
                RulesetIdentityHash = handshake.Identity.RulesetIdentityHash,
                ResumeToken = resumeToken,
            },
        }, cancellationToken);
        var resumedHello = (await EnvelopeCodec.ReadAsync(
            resumedStream,
            cancellationToken))!.ServerHello;
        Assert.Equal(
            handshake.Identity.RulesetIdentityHash,
            resumedHello.RulesetIdentityHash);
        var resumedPlayer = Assert.Single((await EnvelopeCodec.ReadAsync(
            resumedStream,
            cancellationToken))!.Snapshot.Players);
        Assert.Equal(entityId, resumedPlayer.EntityId);
        Assert.Equal("Soak-Hero", resumedPlayer.CharacterName);
    }

    [Fact]
    public async Task TcpRulesetReloadPersistsMigratedSessionsBeforePublishingIdentity()
    {
        var saveRoot = Path.Combine(
            Path.GetTempPath(),
            "Godevilution-Ruleset-Reload-Persistence-" + Guid.NewGuid().ToString("N"));
        const string resumeToken = "ruleset-reload-persistence-session";
        var initialManifest = CreateReloadManifest("1", "initial");
        var replacementManifest = CreateReloadManifest("2", "replacement");
        var initialAdapter = new ReloadableHostAdapter("initial");
        var initialRuntime = new GameplayRulesetRuntime<IAuthoritativeGameHostAdapter>(
            initialManifest,
            [new ReloadableModule("rules", "1.0.0")],
            new DelegateAuthoritativeClock(() => 10),
            (_, _) => initialAdapter);
        var initialIdentity = initialRuntime.Active.Identity.CombinedSha256;

        try {
            using (var leasedAdapter = new LeasedAuthoritativeGameHostAdapter(initialRuntime)) {
                var handshake = new ProtocolHandshake(new ProtocolServerIdentity(
                    "server-build",
                    "0.1.0",
                    "content-hash",
                    20) {
                    RulesetIdentityHash = initialIdentity,
                });
                await using (var server = new AuthoritativeTcpServer(
                                 new AuthoritativeCommandServer(leasedAdapter),
                                 handshake,
                                 new DelegateAuthoritativeClock(() => 10),
                                 gameAdapter: leasedAdapter,
                                 saveStore: new AuthoritativeSaveStore(saveRoot))) {
                    server.Start();
                    var cancellationToken = TestContext.Current.CancellationToken;
                    using (var client = new TcpClient()) {
                        await client.ConnectAsync(IPAddress.Loopback, server.Port, cancellationToken);
                        await using var stream = client.GetStream();
                        await SendHelloAsync(
                            stream,
                            cancellationToken,
                            resumeToken: resumeToken,
                            requestedCharacterName: "Reload-Hero");
                        var hello = (await EnvelopeCodec.ReadAsync(
                            stream,
                            cancellationToken))!.ServerHello;
                        Assert.Equal(initialIdentity, hello.RulesetIdentityHash);
                        var snapshot = (await EnvelopeCodec.ReadAsync(
                            stream,
                            cancellationToken))!.Snapshot;
                        Assert.Equal("Reload-Hero", Assert.Single(snapshot.Players).CharacterName);
                    }

                    var reload = server.TryReloadRuleset(
                        replacementManifest,
                        [new ReloadableModule("rules", "2.0.0")]);

                    Assert.True(reload.Succeeded);
                    var persisted = new AuthoritativeSessionStore(saveRoot).Load(
                        SessionIdForToken(resumeToken),
                        reload.Active.Identity.CombinedSha256);
                    Assert.NotNull(persisted);
                    Assert.Equal(reload.Active.Identity.CombinedSha256, persisted.RulesetIdentityHash);
                    Assert.Equal("Reload-Hero", persisted.SerializedState);
                }
            }

            var replacementAdapter = new ReloadableHostAdapter("replacement");
            var replacementRuntime = new GameplayRulesetRuntime<IAuthoritativeGameHostAdapter>(
                replacementManifest,
                [new ReloadableModule("rules", "2.0.0")],
                new DelegateAuthoritativeClock(() => 10),
                (_, _) => replacementAdapter);
            using var replacementLeasedAdapter = new LeasedAuthoritativeGameHostAdapter(replacementRuntime);
            var replacementHandshake = new ProtocolHandshake(new ProtocolServerIdentity(
                "server-build",
                "0.1.0",
                "content-hash",
                20) {
                RulesetIdentityHash = replacementRuntime.Active.Identity.CombinedSha256,
            });
            await using var replacementServer = new AuthoritativeTcpServer(
                new AuthoritativeCommandServer(replacementLeasedAdapter),
                replacementHandshake,
                new DelegateAuthoritativeClock(() => 10),
                gameAdapter: replacementLeasedAdapter,
                saveStore: new AuthoritativeSaveStore(saveRoot));
            replacementServer.Start();

            using var resumedClient = new TcpClient();
            var resumedCancellationToken = TestContext.Current.CancellationToken;
            await resumedClient.ConnectAsync(
                IPAddress.Loopback,
                replacementServer.Port,
                resumedCancellationToken);
            await using var resumedStream = resumedClient.GetStream();
            await SendHelloAsync(
                resumedStream,
                resumedCancellationToken,
                resumeToken: resumeToken,
                rulesetIdentityHash: initialIdentity);
            var resumedHello = (await EnvelopeCodec.ReadAsync(
                resumedStream,
                resumedCancellationToken))!.ServerHello;
            Assert.Equal(
                replacementRuntime.Active.Identity.CombinedSha256,
                resumedHello.RulesetIdentityHash);
            var resumedSnapshot = (await EnvelopeCodec.ReadAsync(
                resumedStream,
                resumedCancellationToken))!.Snapshot;
            Assert.Equal("Reload-Hero", Assert.Single(resumedSnapshot.Players).CharacterName);
            Assert.True(replacementAdapter.SessionStateImported);
        } finally {
            if (Directory.Exists(saveRoot))
                Directory.Delete(saveRoot, recursive: true);
        }
    }

    [Fact]
    public async Task ConcurrentCommandAndSnapshotProjectionShareTheAuthoritativeBoundary()
    {
        var executor = new ProjectionBoundaryExecutor();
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
            eventProvider: executor);
        server.Start();
        var cancellationToken = TestContext.Current.CancellationToken;
        using var commandClient = new TcpClient();
        using var projectionClient = new TcpClient();
        await commandClient.ConnectAsync(IPAddress.Loopback, server.Port, cancellationToken);
        await projectionClient.ConnectAsync(IPAddress.Loopback, server.Port, cancellationToken);
        await using var commandStream = commandClient.GetStream();
        await using var projectionStream = projectionClient.GetStream();

        await SendHelloAsync(commandStream, cancellationToken);
        var commandHello = (await EnvelopeCodec.ReadAsync(
            commandStream,
            cancellationToken))!.ServerHello;
        await EnvelopeCodec.ReadAsync(commandStream, cancellationToken);
        await SendHelloAsync(projectionStream, cancellationToken, commandHello.SessionToken);
        await EnvelopeCodec.ReadAsync(projectionStream, cancellationToken);
        await EnvelopeCodec.ReadAsync(projectionStream, cancellationToken);
        executor.EnableRaceWindow();

        await Task.WhenAll(
            EnvelopeCodec.WriteAsync(commandStream, new Envelope {
                CommandBatch = new CommandBatch {
                    Commands = { new Command {
                        ClientSequence = 1,
                        RequestedTick = 10,
                        AttackRequested = new AttackRequested { TargetEntityId = 1 },
                    } },
                },
            }, cancellationToken).AsTask(),
            EnvelopeCodec.WriteAsync(projectionStream, new Envelope {
                SnapshotRequest = new Envelope.Types.SnapshotRequest(),
            }, cancellationToken).AsTask());

        await executor.FirstProjectionEntered.Task.WaitAsync(cancellationToken);
        await Task.Delay(100, cancellationToken);
        executor.ReleaseFirstProjection();

        var commandAck = await EnvelopeCodec.ReadAsync(commandStream, cancellationToken);
        var projection = await EnvelopeCodec.ReadAsync(projectionStream, cancellationToken);
        Assert.Equal(Envelope.PayloadOneofCase.CommandAck, commandAck!.PayloadCase);
        Assert.Equal(Envelope.PayloadOneofCase.Snapshot, projection!.PayloadCase);
        Assert.False(executor.OverlapDetected);
    }

    [Fact]
    public async Task TcpRulesetReloadCheckpointFailureKeepsPreviousGenerationAndIdentity()
    {
        var saveRoot = Path.Combine(
            Path.GetTempPath(),
            "Godevilution-Ruleset-Reload-Failure-" + Guid.NewGuid().ToString("N"));
        var initial = new ReloadableHostAdapter("initial");
        var replacement = new ReloadableHostAdapter("replacement") {
            ThrowOnExport = true,
        };
        var candidates = new Queue<ReloadableHostAdapter>([initial, replacement]);
        var runtime = new GameplayRulesetRuntime<IAuthoritativeGameHostAdapter>(
            CreateReloadManifest("1", "initial"),
            [new ReloadableModule("rules", "1.0.0")],
            new DelegateAuthoritativeClock(() => 10),
            (_, _) => candidates.Dequeue());
        var initialIdentity = runtime.Active.Identity.CombinedSha256;

        try {
            using var leasedAdapter = new LeasedAuthoritativeGameHostAdapter(runtime);
            var handshake = new ProtocolHandshake(new ProtocolServerIdentity(
                "server-build",
                "0.1.0",
                "content-hash",
                20) {
                RulesetIdentityHash = initialIdentity,
            });
            await using var server = new AuthoritativeTcpServer(
                new AuthoritativeCommandServer(leasedAdapter),
                handshake,
                new DelegateAuthoritativeClock(() => 10),
                gameAdapter: leasedAdapter,
                saveStore: new AuthoritativeSaveStore(saveRoot));
            server.Start();
            var cancellationToken = TestContext.Current.CancellationToken;
            using var client = new TcpClient();
            await client.ConnectAsync(IPAddress.Loopback, server.Port, cancellationToken);
            await using var stream = client.GetStream();
            await SendHelloAsync(
                stream,
                cancellationToken,
                requestedCharacterName: "Reload-Failure-Hero");
            var hello = (await EnvelopeCodec.ReadAsync(stream, cancellationToken))!.ServerHello;
            var snapshot = (await EnvelopeCodec.ReadAsync(stream, cancellationToken))!.Snapshot;
            Assert.Equal(initialIdentity, hello.RulesetIdentityHash);
            Assert.Equal("Reload-Failure-Hero", Assert.Single(snapshot.Players).CharacterName);

            var reload = server.TryReloadRuleset(
                CreateReloadManifest("2", "replacement"),
                [new ReloadableModule("rules", "2.0.0")]);

            Assert.False(reload.Succeeded);
            Assert.Equal(
                "ruleset-target-preparation-failed",
                Assert.Single(reload.Diagnostics).Code);
            Assert.Same(initial, runtime.Active.Target);
            Assert.Equal(initialIdentity, server.ActiveRulesetIdentityHash);
            Assert.False(initial.Disposed);
            Assert.True(replacement.Disposed);
            Assert.Equal(0, server.RetiredRulesetCount);
            var persisted = new AuthoritativeSessionStore(saveRoot).Load(
                SessionIdForToken(hello.SessionToken),
                initialIdentity);
            Assert.NotNull(persisted);
            Assert.Equal(initialIdentity, persisted.RulesetIdentityHash);
            Assert.Equal("Reload-Failure-Hero", persisted.SerializedState);
        } finally {
            if (Directory.Exists(saveRoot))
                Directory.Delete(saveRoot, recursive: true);
        }
    }

    [Fact]
    public async Task TcpRulesetReloadPreparesAllSessionCheckpointsBeforeWriting()
    {
        var saveRoot = Path.Combine(
            Path.GetTempPath(),
            "Godevilution-Ruleset-Reload-Batch-" + Guid.NewGuid().ToString("N"));
        var initial = new ReloadableHostAdapter("initial");
        var replacement = new ReloadableHostAdapter("replacement");
        var candidates = new Queue<ReloadableHostAdapter>([initial, replacement]);
        var runtime = new GameplayRulesetRuntime<IAuthoritativeGameHostAdapter>(
            CreateReloadManifest("1", "initial"),
            [new ReloadableModule("rules", "1.0.0")],
            new DelegateAuthoritativeClock(() => 10),
            (_, _) => candidates.Dequeue());
        var initialIdentity = runtime.Active.Identity.CombinedSha256;

        try {
            using var leasedAdapter = new LeasedAuthoritativeGameHostAdapter(runtime);
            var handshake = new ProtocolHandshake(new ProtocolServerIdentity(
                "server-build",
                "0.1.0",
                "content-hash",
                20) {
                RulesetIdentityHash = initialIdentity,
            });
            await using var server = new AuthoritativeTcpServer(
                new AuthoritativeCommandServer(leasedAdapter),
                handshake,
                new DelegateAuthoritativeClock(() => 10),
                gameAdapter: leasedAdapter,
                saveStore: new AuthoritativeSaveStore(saveRoot));
            server.Start();
            var cancellationToken = TestContext.Current.CancellationToken;
            using var firstClient = new TcpClient();
            await firstClient.ConnectAsync(IPAddress.Loopback, server.Port, cancellationToken);
            await using var firstStream = firstClient.GetStream();
            await SendHelloAsync(
                firstStream,
                cancellationToken,
                requestedCharacterName: "Batch-First");
            var firstHello = (await EnvelopeCodec.ReadAsync(
                firstStream,
                cancellationToken))!.ServerHello;
            _ = (await EnvelopeCodec.ReadAsync(firstStream, cancellationToken))!.Snapshot;

            using var secondClient = new TcpClient();
            await secondClient.ConnectAsync(IPAddress.Loopback, server.Port, cancellationToken);
            await using var secondStream = secondClient.GetStream();
            await SendHelloAsync(
                secondStream,
                cancellationToken,
                requestedCharacterName: "Batch-Second");
            var secondHello = (await EnvelopeCodec.ReadAsync(
                secondStream,
                cancellationToken))!.ServerHello;
            _ = (await EnvelopeCodec.ReadAsync(secondStream, cancellationToken))!.Snapshot;

            var failingSessionId = server.ActiveSessionIds
                .OrderBy(sessionId => sessionId, StringComparer.Ordinal)
                .Last();
            replacement.ThrowOnExportSessionId = failingSessionId;
            var reload = server.TryReloadRuleset(
                CreateReloadManifest("2", "replacement"),
                [new ReloadableModule("rules", "2.0.0")]);

            Assert.False(reload.Succeeded);
            Assert.Equal(
                "ruleset-target-preparation-failed",
                Assert.Single(reload.Diagnostics).Code);
            Assert.Same(initial, runtime.Active.Target);
            Assert.Equal(initialIdentity, server.ActiveRulesetIdentityHash);
            Assert.False(initial.Disposed);
            Assert.True(replacement.Disposed);
            Assert.Equal(0, server.RetiredRulesetCount);

            var store = new AuthoritativeSessionStore(saveRoot);
            var firstPersisted = store.Load(
                SessionIdForToken(firstHello.SessionToken),
                initialIdentity);
            var secondPersisted = store.Load(
                SessionIdForToken(secondHello.SessionToken),
                initialIdentity);
            Assert.NotNull(firstPersisted);
            Assert.NotNull(secondPersisted);
            Assert.Equal("Batch-First", firstPersisted.SerializedState);
            Assert.Equal("Batch-Second", secondPersisted.SerializedState);
            Assert.Equal(initialIdentity, firstPersisted.RulesetIdentityHash);
            Assert.Equal(initialIdentity, secondPersisted.RulesetIdentityHash);
        } finally {
            if (Directory.Exists(saveRoot))
                Directory.Delete(saveRoot, recursive: true);
        }
    }

    [Fact]
    public async Task TcpRulesetReloadSoakMigratesTwoConnectedSessionsAcrossGenerations()
    {
        const int replacementGenerations = 8;
        var adapters = Enumerable.Range(0, replacementGenerations + 1)
            .Select(index => new ReloadableHostAdapter(
                index == 0 ? "initial" : $"replacement-{index}"))
            .ToArray();
        var nextAdapter = 0;
        var runtime = new GameplayRulesetRuntime<IAuthoritativeGameHostAdapter>(
            CreateReloadManifest("1", "initial"),
            [new ReloadableModule("rules", "1.0.0")],
            new DelegateAuthoritativeClock(() => 10),
            (_, _) => adapters[nextAdapter++]);
        using var leasedAdapter = new LeasedAuthoritativeGameHostAdapter(runtime);
        var commandServer = new AuthoritativeCommandServer(leasedAdapter);
        var handshake = new ProtocolHandshake(new ProtocolServerIdentity(
            "server-build",
            "0.1.0",
            "content-hash",
            20));
        await using var server = new AuthoritativeTcpServer(
            commandServer,
            handshake,
            new DelegateAuthoritativeClock(() => 10),
            gameAdapter: leasedAdapter);
        server.Start();
        var cancellationToken = TestContext.Current.CancellationToken;
        string firstResumeToken;
        string secondResumeToken;
        uint firstEntityId;
        uint secondEntityId;

        using (var firstClient = new TcpClient())
        using (var secondClient = new TcpClient()) {
            await firstClient.ConnectAsync(IPAddress.Loopback, server.Port, cancellationToken);
            await secondClient.ConnectAsync(IPAddress.Loopback, server.Port, cancellationToken);
            await using var firstStream = firstClient.GetStream();
            await using var secondStream = secondClient.GetStream();
            await SendHelloAsync(
                firstStream,
                cancellationToken,
                requestedCharacterName: "Soak-First");
            await SendHelloAsync(
                secondStream,
                cancellationToken,
                requestedCharacterName: "Soak-Second");

            firstResumeToken = (await EnvelopeCodec.ReadAsync(
                firstStream,
                cancellationToken))!.ServerHello.SessionToken;
            secondResumeToken = (await EnvelopeCodec.ReadAsync(
                secondStream,
                cancellationToken))!.ServerHello.SessionToken;
            var initialFirstPlayer = Assert.Single((await EnvelopeCodec.ReadAsync(
                firstStream,
                cancellationToken))!.Snapshot.Players);
            var initialSecondPlayer = Assert.Single((await EnvelopeCodec.ReadAsync(
                secondStream,
                cancellationToken))!.Snapshot.Players);
            firstEntityId = initialFirstPlayer.EntityId;
            secondEntityId = initialSecondPlayer.EntityId;
            Assert.Equal(
                ["Soak-First", "Soak-Second"],
                adapters[0].InitializedNames.OrderBy(name => name, StringComparer.Ordinal));
            Assert.Equal("Soak-First", initialFirstPlayer.CharacterName);
            Assert.Equal("Soak-Second", initialSecondPlayer.CharacterName);
            Assert.Equal(2, server.ActiveSessionIds.Count);

            for (var generation = 1; generation <= replacementGenerations; generation++) {
                var reload = server.TryReloadRuleset(
                    CreateReloadManifest(generation.ToString(), $"replacement-{generation}"),
                    [new ReloadableModule("rules", $"{generation + 1}.0.0")]);

                Assert.True(reload.Succeeded);
                Assert.True(adapters[generation - 1].Disposed);
                Assert.True(adapters[generation].SessionStateImported);
                Assert.Equal(
                    reload.Active.Identity.CombinedSha256,
                    handshake.Identity.RulesetIdentityHash);

                await EnvelopeCodec.WriteAsync(firstStream, new Envelope {
                    CommandBatch = new CommandBatch {
                        Commands = { new Command {
                            ClientSequence = (ulong)generation,
                            RequestedTick = 10,
                            AttackRequested = new AttackRequested {
                                TargetEntityId = firstEntityId,
                            },
                        } },
                    },
                }, cancellationToken);
                await EnvelopeCodec.WriteAsync(secondStream, new Envelope {
                    CommandBatch = new CommandBatch {
                        Commands = { new Command {
                            ClientSequence = (ulong)generation,
                            RequestedTick = 10,
                            AttackRequested = new AttackRequested {
                                TargetEntityId = secondEntityId,
                            },
                        } },
                    },
                }, cancellationToken);

                Assert.Equal(
                    CommandStatus.Accepted,
                    (await EnvelopeCodec.ReadAsync(
                        firstStream,
                        cancellationToken))!.CommandAck.Results.Single().Status);
                Assert.Equal(
                    CommandStatus.Accepted,
                    (await EnvelopeCodec.ReadAsync(
                        secondStream,
                        cancellationToken))!.CommandAck.Results.Single().Status);
                var firstSnapshot = (await EnvelopeCodec.ReadAsync(
                    firstStream,
                    cancellationToken))!.Snapshot;
                var secondSnapshot = (await EnvelopeCodec.ReadAsync(
                    secondStream,
                    cancellationToken))!.Snapshot;
                var firstPlayer = Assert.Single(firstSnapshot.Players);
                var secondPlayer = Assert.Single(secondSnapshot.Players);
                Assert.Equal(firstEntityId, firstPlayer.EntityId);
                Assert.Equal(secondEntityId, secondPlayer.EntityId);
                Assert.Equal("Soak-First", firstPlayer.CharacterName);
                Assert.Equal("Soak-Second", secondPlayer.CharacterName);
            }
        }

        using var resumedFirstClient = new TcpClient();
        using var resumedSecondClient = new TcpClient();
        await resumedFirstClient.ConnectAsync(IPAddress.Loopback, server.Port, cancellationToken);
        await resumedSecondClient.ConnectAsync(IPAddress.Loopback, server.Port, cancellationToken);
        await using var resumedFirstStream = resumedFirstClient.GetStream();
        await using var resumedSecondStream = resumedSecondClient.GetStream();
        await EnvelopeCodec.WriteAsync(resumedFirstStream, new Envelope {
            ClientHello = new ClientHello {
                ClientBuildId = "client-build",
                ProtocolSchemaVersion = "0.1.0",
                ContentManifestHash = handshake.Identity.ContentManifestHash,
                RulesetIdentityHash = handshake.Identity.RulesetIdentityHash,
                ResumeToken = firstResumeToken,
            },
        }, cancellationToken);
        await EnvelopeCodec.WriteAsync(resumedSecondStream, new Envelope {
            ClientHello = new ClientHello {
                ClientBuildId = "client-build",
                ProtocolSchemaVersion = "0.1.0",
                ContentManifestHash = handshake.Identity.ContentManifestHash,
                RulesetIdentityHash = handshake.Identity.RulesetIdentityHash,
                ResumeToken = secondResumeToken,
            },
        }, cancellationToken);
        var resumedFirstHello = (await EnvelopeCodec.ReadAsync(
            resumedFirstStream,
            cancellationToken))!.ServerHello;
        var resumedSecondHello = (await EnvelopeCodec.ReadAsync(
            resumedSecondStream,
            cancellationToken))!.ServerHello;
        Assert.Equal(handshake.Identity.RulesetIdentityHash, resumedFirstHello.RulesetIdentityHash);
        Assert.Equal(handshake.Identity.RulesetIdentityHash, resumedSecondHello.RulesetIdentityHash);
        var resumedFirstPlayer = Assert.Single((await EnvelopeCodec.ReadAsync(
            resumedFirstStream,
            cancellationToken))!.Snapshot.Players);
        var resumedSecondPlayer = Assert.Single((await EnvelopeCodec.ReadAsync(
            resumedSecondStream,
            cancellationToken))!.Snapshot.Players);
        Assert.Equal(firstEntityId, resumedFirstPlayer.EntityId);
        Assert.Equal(secondEntityId, resumedSecondPlayer.EntityId);
        Assert.Equal("Soak-First", resumedFirstPlayer.CharacterName);
        Assert.Equal("Soak-Second", resumedSecondPlayer.CharacterName);
    }

    [Fact]
    public async Task ReconnectSoakPreservesCompleteParticipantSnapshotAndSelfFirstOrder()
    {
        var executor = new ParticipantSnapshotExecutor();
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
        var cancellationToken = TestContext.Current.CancellationToken;
        string resumeToken;
        uint firstEntityId;
        using var secondClient = new TcpClient();
        await secondClient.ConnectAsync(IPAddress.Loopback, server.Port, cancellationToken);
        await using var secondStream = secondClient.GetStream();
        await SendHelloAsync(secondStream, cancellationToken);
        Assert.Equal(
            Envelope.PayloadOneofCase.ServerHello,
            (await EnvelopeCodec.ReadAsync(secondStream, cancellationToken))!.PayloadCase);
        var secondInitialSnapshot = (await EnvelopeCodec.ReadAsync(
            secondStream,
            cancellationToken))!.Snapshot;
        var secondEntityId = Assert.Single(secondInitialSnapshot.Players).EntityId;

        using (var firstClient = new TcpClient()) {
            await firstClient.ConnectAsync(IPAddress.Loopback, server.Port, cancellationToken);
            await using var firstStream = firstClient.GetStream();
            await SendHelloAsync(firstStream, cancellationToken);
            var firstHello = (await EnvelopeCodec.ReadAsync(
                firstStream,
                cancellationToken))!.ServerHello;
            resumeToken = firstHello.SessionToken;
            firstEntityId = (await EnvelopeCodec.ReadAsync(
                firstStream,
                cancellationToken))!.Snapshot.Players[0].EntityId;
            Assert.NotEqual(firstEntityId, secondEntityId);
        }

        const int reconnectCycles = 12;
        for (var attempt = 0; attempt < reconnectCycles; attempt++) {
            using var resumedClient = new TcpClient();
            await resumedClient.ConnectAsync(IPAddress.Loopback, server.Port, cancellationToken);
            await using var resumedStream = resumedClient.GetStream();
            await SendHelloAsync(resumedStream, cancellationToken, resumeToken);
            var resumedHello = (await EnvelopeCodec.ReadAsync(
                resumedStream,
                cancellationToken))!.ServerHello;
            Assert.Equal(resumeToken, resumedHello.SessionToken);
            var resumedSnapshot = (await EnvelopeCodec.ReadAsync(
                resumedStream,
                cancellationToken))!.Snapshot;
            Assert.Equal(
                [firstEntityId, secondEntityId],
                resumedSnapshot.Players.Select(player => player.EntityId));
            Assert.Equal(
                SnapshotStateHasher.Compute(resumedSnapshot),
                resumedSnapshot.StateSha256);
        }
    }

    [Fact]
    public async Task ReconnectPreservesThreeParticipantSnapshotAndSelfFirstOrder()
    {
        var executor = new ParticipantSnapshotExecutor();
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
        var cancellationToken = TestContext.Current.CancellationToken;

        using var firstClient = new TcpClient();
        using var secondClient = new TcpClient();
        using var thirdClient = new TcpClient();
        await firstClient.ConnectAsync(IPAddress.Loopback, server.Port, cancellationToken);
        await using var firstStream = firstClient.GetStream();
        await SendHelloAsync(firstStream, cancellationToken);
        var firstHello = (await EnvelopeCodec.ReadAsync(firstStream, cancellationToken))!.ServerHello;
        var firstInitial = (await EnvelopeCodec.ReadAsync(firstStream, cancellationToken))!.Snapshot;

        await secondClient.ConnectAsync(IPAddress.Loopback, server.Port, cancellationToken);
        await using var secondStream = secondClient.GetStream();
        await SendHelloAsync(secondStream, cancellationToken);
        _ = await EnvelopeCodec.ReadAsync(secondStream, cancellationToken);
        var secondInitial = (await EnvelopeCodec.ReadAsync(secondStream, cancellationToken))!.Snapshot;

        await thirdClient.ConnectAsync(IPAddress.Loopback, server.Port, cancellationToken);
        await using var thirdStream = thirdClient.GetStream();
        await SendHelloAsync(thirdStream, cancellationToken);
        _ = await EnvelopeCodec.ReadAsync(thirdStream, cancellationToken);
        var thirdInitial = (await EnvelopeCodec.ReadAsync(thirdStream, cancellationToken))!.Snapshot;
        var firstEntityId = Assert.Single(firstInitial.Players).EntityId;
        var secondEntityId = secondInitial.Players[0].EntityId;
        var thirdEntityId = thirdInitial.Players[0].EntityId;
        Assert.NotEqual(firstEntityId, secondEntityId);
        Assert.NotEqual(secondEntityId, thirdEntityId);

        Assert.Equal(
            [secondEntityId, firstEntityId],
            secondInitial.Players.Select(player => player.EntityId));
        Assert.Equal(
            [thirdEntityId, firstEntityId, secondEntityId],
            thirdInitial.Players.Select(player => player.EntityId));
        Assert.Equal(
            SnapshotStateHasher.Compute(thirdInitial),
            thirdInitial.StateSha256);

        firstClient.Close();
        using var resumedClient = new TcpClient();
        await resumedClient.ConnectAsync(IPAddress.Loopback, server.Port, cancellationToken);
        await using var resumedStream = resumedClient.GetStream();
        await SendHelloAsync(resumedStream, cancellationToken, firstHello.SessionToken);
        var resumedHello = (await EnvelopeCodec.ReadAsync(resumedStream, cancellationToken))!.ServerHello;
        var resumedSnapshot = (await EnvelopeCodec.ReadAsync(resumedStream, cancellationToken))!.Snapshot;

        Assert.Equal(firstHello.SessionToken, resumedHello.SessionToken);
        Assert.Equal(
            [firstEntityId, secondEntityId, thirdEntityId],
            resumedSnapshot.Players.Select(player => player.EntityId));
        Assert.Equal(
            SnapshotStateHasher.Compute(resumedSnapshot),
            resumedSnapshot.StateSha256);
    }

}
