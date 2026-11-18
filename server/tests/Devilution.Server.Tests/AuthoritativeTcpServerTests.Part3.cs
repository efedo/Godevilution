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
    public async Task ReconnectPreservesFourParticipantSnapshotAndSelfFirstOrder()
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
        using var fourthClient = new TcpClient();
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

        await fourthClient.ConnectAsync(IPAddress.Loopback, server.Port, cancellationToken);
        await using var fourthStream = fourthClient.GetStream();
        await SendHelloAsync(fourthStream, cancellationToken);
        _ = await EnvelopeCodec.ReadAsync(fourthStream, cancellationToken);
        var fourthInitial = (await EnvelopeCodec.ReadAsync(fourthStream, cancellationToken))!.Snapshot;

        var firstEntityId = Assert.Single(firstInitial.Players).EntityId;
        var secondEntityId = secondInitial.Players[0].EntityId;
        var thirdEntityId = thirdInitial.Players[0].EntityId;
        var fourthEntityId = fourthInitial.Players[0].EntityId;
        Assert.NotEqual(firstEntityId, secondEntityId);
        Assert.NotEqual(secondEntityId, thirdEntityId);
        Assert.NotEqual(thirdEntityId, fourthEntityId);

        Assert.Equal(
            [fourthEntityId, firstEntityId, secondEntityId, thirdEntityId],
            fourthInitial.Players.Select(player => player.EntityId));
        Assert.Equal(
            SnapshotStateHasher.Compute(fourthInitial),
            fourthInitial.StateSha256);

        firstClient.Close();
        using var resumedClient = new TcpClient();
        await resumedClient.ConnectAsync(IPAddress.Loopback, server.Port, cancellationToken);
        await using var resumedStream = resumedClient.GetStream();
        await SendHelloAsync(resumedStream, cancellationToken, firstHello.SessionToken);
        var resumedHello = (await EnvelopeCodec.ReadAsync(resumedStream, cancellationToken))!.ServerHello;
        var resumedSnapshot = (await EnvelopeCodec.ReadAsync(resumedStream, cancellationToken))!.Snapshot;

        Assert.Equal(firstHello.SessionToken, resumedHello.SessionToken);
        Assert.Equal(
            [firstEntityId, secondEntityId, thirdEntityId, fourthEntityId],
            resumedSnapshot.Players.Select(player => player.EntityId));
        Assert.Equal(
            SnapshotStateHasher.Compute(resumedSnapshot),
            resumedSnapshot.StateSha256);
    }

    [Fact]
    public async Task ResumeTokenRestoresPurchasedStoreStateAndDuplicatePurchaseDoesNotMutateIt()
    {
        var catalog = new StoreCatalog();
        catalog.AddStore(1, new[] {
            new StoreItem(0, 42, 75, AuthoritativeItemState.Empty with { Identified = true, ItemType = 1 }),
            new StoreItem(1, 43, 25, RemainingStockState()),
        });
        var quotedOfferId = catalog.GetItems(1).Single(item => item.StoreSlot == 0).OfferId;
        var executor = new StoreSimulationExecutor(catalog, startingGold: 100, startingInventoryGrid: []);
        var commandServer = new AuthoritativeCommandServer(executor);
        var handshake = new ProtocolHandshake(new ProtocolServerIdentity("server-build", "0.1.0", "content-hash", 20));
        await using var server = new AuthoritativeTcpServer(commandServer, handshake, () => 10, snapshotProvider: executor);
        server.Start();
        var cancellationToken = TestContext.Current.CancellationToken;
        string resumeToken;
        Snapshot purchasedSnapshot;

        using (var firstClient = new TcpClient()) {
            await firstClient.ConnectAsync(IPAddress.Loopback, server.Port, cancellationToken);
            await using var firstStream = firstClient.GetStream();
            await SendHelloAsync(firstStream, cancellationToken);
            resumeToken = (await EnvelopeCodec.ReadAsync(firstStream, cancellationToken))!.ServerHello.SessionToken;
            Assert.NotEmpty(resumeToken);
            Assert.Equal(Envelope.PayloadOneofCase.Snapshot, (await EnvelopeCodec.ReadAsync(firstStream, cancellationToken))!.PayloadCase);

            await EnvelopeCodec.WriteAsync(firstStream, new Envelope {
                CommandBatch = new CommandBatch {
                    Commands = { new Command {
                        ClientSequence = 1,
                        RequestedTick = 10,
                        OpenStoreRequested = new OpenStoreRequested { StoreId = 1 },
                    } },
                },
            }, cancellationToken);
            Assert.Equal(CommandStatus.Accepted, (await EnvelopeCodec.ReadAsync(firstStream, cancellationToken))!.CommandAck.Results.Single().Status);
            Assert.Equal(Envelope.PayloadOneofCase.Snapshot, (await EnvelopeCodec.ReadAsync(firstStream, cancellationToken))!.PayloadCase);

            await EnvelopeCodec.WriteAsync(firstStream, new Envelope {
                CommandBatch = new CommandBatch {
                    Commands = { new Command {
                        ClientSequence = 2,
                        RequestedTick = 10,
                        PurchaseRequested = new PurchaseRequested { StoreId = 1, StoreSlot = 0, OfferId = quotedOfferId },
                    } },
                },
            }, cancellationToken);
            Assert.Equal(CommandStatus.Accepted, (await EnvelopeCodec.ReadAsync(firstStream, cancellationToken))!.CommandAck.Results.Single().Status);
            purchasedSnapshot = (await EnvelopeCodec.ReadAsync(firstStream, cancellationToken))!.Snapshot;
        }

        var purchasedPlayer = Assert.Single(purchasedSnapshot.Players);
        Assert.Equal(25U, purchasedPlayer.Gold);
        Assert.Equal(1U, purchasedPlayer.ActiveStoreId);
        Assert.Single(purchasedPlayer.Inventory);
        Assert.Equal(SnapshotStateHasher.Compute(purchasedSnapshot), purchasedSnapshot.StateSha256);
        AssertRemainingStoreStock(purchasedSnapshot);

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
        Assert.Equal(resumeToken, (await EnvelopeCodec.ReadAsync(secondStream, cancellationToken))!.ServerHello.SessionToken);
        var resumedSnapshot = (await EnvelopeCodec.ReadAsync(secondStream, cancellationToken))!.Snapshot;
        AssertMatchingStoreSnapshot(purchasedSnapshot, resumedSnapshot);

        await EnvelopeCodec.WriteAsync(secondStream, new Envelope {
            CommandBatch = new CommandBatch {
                Commands = { new Command {
                    ClientSequence = 2,
                    RequestedTick = 10,
                    PurchaseRequested = new PurchaseRequested { StoreId = 1, StoreSlot = 0, OfferId = quotedOfferId },
                } },
            },
        }, cancellationToken);
        Assert.Equal(CommandStatus.Duplicate, (await EnvelopeCodec.ReadAsync(secondStream, cancellationToken))!.CommandAck.Results.Single().Status);
        var duplicateSnapshot = (await EnvelopeCodec.ReadAsync(secondStream, cancellationToken))!.Snapshot;
        AssertMatchingStoreSnapshot(purchasedSnapshot, duplicateSnapshot);
    }

    [Fact]
    public async Task ResumeTokenPreservesPurchasedStateAndCompleteParticipantSet()
    {
        var catalog = new StoreCatalog();
        catalog.AddStore(1, new[] {
            new StoreItem(0, 42, 75, AuthoritativeItemState.Empty with { Identified = true, ItemType = 1 }),
        });
        var quotedOfferId = catalog.GetItems(1).Single(item => item.StoreSlot == 0).OfferId;
        var executor = new StoreSimulationExecutor(catalog, startingGold: 100, startingInventoryGrid: []);
        var commandServer = new AuthoritativeCommandServer(executor);
        var handshake = new ProtocolHandshake(new ProtocolServerIdentity("server-build", "0.1.0", "content-hash", 20));
        await using var server = new AuthoritativeTcpServer(
            commandServer,
            handshake,
            () => 10,
            snapshotProvider: executor,
            participantInitializer: executor);
        server.Start();
        var cancellationToken = TestContext.Current.CancellationToken;
        string firstResumeToken;
        uint firstEntityId;
        uint secondEntityId;
        Snapshot purchasedSnapshot;

        using (var firstClient = new TcpClient())
        using (var secondClient = new TcpClient()) {
            await firstClient.ConnectAsync(IPAddress.Loopback, server.Port, cancellationToken);
            await using var firstStream = firstClient.GetStream();
            await SendHelloAsync(firstStream, cancellationToken, requestedCharacterName: "Store-First");
            firstResumeToken = (await EnvelopeCodec.ReadAsync(firstStream, cancellationToken))!.ServerHello.SessionToken;
            var firstInitial = (await EnvelopeCodec.ReadAsync(firstStream, cancellationToken))!.Snapshot;
            firstEntityId = Assert.Single(firstInitial.Players).EntityId;

            await secondClient.ConnectAsync(IPAddress.Loopback, server.Port, cancellationToken);
            await using var secondStream = secondClient.GetStream();
            await SendHelloAsync(secondStream, cancellationToken, requestedCharacterName: "Store-Second");
            _ = await EnvelopeCodec.ReadAsync(secondStream, cancellationToken);
            var secondInitial = (await EnvelopeCodec.ReadAsync(secondStream, cancellationToken))!.Snapshot;
            secondEntityId = secondInitial.Players[0].EntityId;
            Assert.NotEqual(firstEntityId, secondEntityId);

            await EnvelopeCodec.WriteAsync(firstStream, new Envelope {
                CommandBatch = new CommandBatch {
                    Commands = { new Command {
                        ClientSequence = 1,
                        RequestedTick = 10,
                        OpenStoreRequested = new OpenStoreRequested { StoreId = 1 },
                    } },
                },
            }, cancellationToken);
            Assert.Equal(CommandStatus.Accepted, (await EnvelopeCodec.ReadAsync(firstStream, cancellationToken))!.CommandAck.Results.Single().Status);
            _ = await EnvelopeCodec.ReadAsync(firstStream, cancellationToken);

            await EnvelopeCodec.WriteAsync(firstStream, new Envelope {
                CommandBatch = new CommandBatch {
                    Commands = { new Command {
                        ClientSequence = 2,
                        RequestedTick = 10,
                        PurchaseRequested = new PurchaseRequested { StoreId = 1, StoreSlot = 0, OfferId = quotedOfferId },
                    } },
                },
            }, cancellationToken);
            Assert.Equal(CommandStatus.Accepted, (await EnvelopeCodec.ReadAsync(firstStream, cancellationToken))!.CommandAck.Results.Single().Status);
            purchasedSnapshot = (await EnvelopeCodec.ReadAsync(firstStream, cancellationToken))!.Snapshot;
            Assert.Equal(
                [firstEntityId, secondEntityId],
                purchasedSnapshot.Players.Select(player => player.EntityId));
            Assert.Equal(25U, purchasedSnapshot.Players[0].Gold);
            Assert.Single(purchasedSnapshot.Players[0].Inventory);
            Assert.Equal(SnapshotStateHasher.Compute(purchasedSnapshot), purchasedSnapshot.StateSha256);
        }

        using var resumedClient = new TcpClient();
        await resumedClient.ConnectAsync(IPAddress.Loopback, server.Port, cancellationToken);
        await using var resumedStream = resumedClient.GetStream();
        await SendHelloAsync(resumedStream, cancellationToken, firstResumeToken);
        var resumedHello = (await EnvelopeCodec.ReadAsync(resumedStream, cancellationToken))!.ServerHello;
        var resumedSnapshot = (await EnvelopeCodec.ReadAsync(resumedStream, cancellationToken))!.Snapshot;

        Assert.Equal(firstResumeToken, resumedHello.SessionToken);
        Assert.Equal(
            [firstEntityId, secondEntityId],
            resumedSnapshot.Players.Select(player => player.EntityId));
        Assert.Equal("Store-First", resumedSnapshot.Players[0].CharacterName);
        Assert.Equal("Store-Second", resumedSnapshot.Players[1].CharacterName);
        Assert.Equal(25U, resumedSnapshot.Players[0].Gold);
        Assert.Single(resumedSnapshot.Players[0].Inventory);
        Assert.Equal(purchasedSnapshot.StateSha256, resumedSnapshot.StateSha256);
        Assert.Equal(SnapshotStateHasher.Compute(resumedSnapshot), resumedSnapshot.StateSha256);
    }

    [Fact]
    public async Task TcpServerRestartRestoresTwoParticipantStoreStateWithAFreshAdapter()
    {
        var saveRoot = Path.Combine(
            Path.GetTempPath(),
            "Godevilution-Multiplayer-Restart-Recovery-" + Guid.NewGuid().ToString("N"));
        var catalog = new StoreCatalog();
        catalog.AddStore(1, new[] {
            new StoreItem(0, 42, 75, AuthoritativeItemState.Empty with {
                Identified = true,
                ItemType = 1,
            }),
        });
        var quotedOfferId = catalog.GetItems(1).Single(item => item.StoreSlot == 0).OfferId;
        const string firstCharacterName = "Restart-First";
        const string secondCharacterName = "Restart-Second";
        string firstResumeToken;
        string secondResumeToken;
        uint firstEntityId;
        uint secondEntityId;
        Snapshot purchasedSnapshot;

        try {
            var saveStore = new AuthoritativeSaveStore(saveRoot);
            var initialExecutor = new StoreSimulationExecutor(
                catalog,
                startingGold: 100,
                startingInventoryGrid: []);
            var initialCommandServer = new AuthoritativeCommandServer(initialExecutor);
            var initialHandshake = new ProtocolHandshake(new ProtocolServerIdentity(
                "server-build",
                "0.1.0",
                "content-hash",
                20));
            await using (var server = new AuthoritativeTcpServer(
                             initialCommandServer,
                             initialHandshake,
                             () => 10,
                             snapshotProvider: initialExecutor,
                             participantInitializer: initialExecutor,
                             saveProvider: initialExecutor,
                             saveStore: saveStore)) {
                server.Start();
                var cancellationToken = TestContext.Current.CancellationToken;
                using var firstClient = new TcpClient();
                using var secondClient = new TcpClient();
                await firstClient.ConnectAsync(IPAddress.Loopback, server.Port, cancellationToken);
                await using var firstStream = firstClient.GetStream();
                await SendHelloAsync(
                    firstStream,
                    cancellationToken,
                    requestedCharacterName: firstCharacterName);
                firstResumeToken = (await EnvelopeCodec.ReadAsync(
                    firstStream,
                    cancellationToken))!.ServerHello.SessionToken;
                var firstInitialSnapshot = (await EnvelopeCodec.ReadAsync(
                    firstStream,
                    cancellationToken))!.Snapshot;
                firstEntityId = Assert.Single(firstInitialSnapshot.Players).EntityId;

                await secondClient.ConnectAsync(IPAddress.Loopback, server.Port, cancellationToken);
                await using var secondStream = secondClient.GetStream();
                await SendHelloAsync(
                    secondStream,
                    cancellationToken,
                    requestedCharacterName: secondCharacterName);
                secondResumeToken = (await EnvelopeCodec.ReadAsync(
                    secondStream,
                    cancellationToken))!.ServerHello.SessionToken;
                var secondInitialSnapshot = (await EnvelopeCodec.ReadAsync(
                    secondStream,
                    cancellationToken))!.Snapshot;
                secondEntityId = secondInitialSnapshot.Players[0].EntityId;
                Assert.NotEqual(firstEntityId, secondEntityId);
                Assert.Equal(
                    [secondEntityId, firstEntityId],
                    secondInitialSnapshot.Players.Select(player => player.EntityId));

                await EnvelopeCodec.WriteAsync(firstStream, new Envelope {
                    CommandBatch = new CommandBatch {
                        Commands = { new Command {
                            ClientSequence = 1,
                            RequestedTick = 10,
                            OpenStoreRequested = new OpenStoreRequested { StoreId = 1 },
                        } },
                    },
                }, cancellationToken);
                Assert.Equal(
                    CommandStatus.Accepted,
                    (await EnvelopeCodec.ReadAsync(firstStream, cancellationToken))!
                        .CommandAck.Results.Single().Status);
                _ = await EnvelopeCodec.ReadAsync(firstStream, cancellationToken);

                await EnvelopeCodec.WriteAsync(firstStream, new Envelope {
                    CommandBatch = new CommandBatch {
                        Commands = { new Command {
                            ClientSequence = 2,
                            RequestedTick = 10,
                            PurchaseRequested = new PurchaseRequested {
                                StoreId = 1,
                                StoreSlot = 0,
                                OfferId = quotedOfferId,
                            },
                        } },
                    },
                }, cancellationToken);
                Assert.Equal(
                    CommandStatus.Accepted,
                    (await EnvelopeCodec.ReadAsync(firstStream, cancellationToken))!
                        .CommandAck.Results.Single().Status);
                purchasedSnapshot = (await EnvelopeCodec.ReadAsync(
                    firstStream,
                    cancellationToken))!.Snapshot;
                Assert.Equal(
                    [firstEntityId, secondEntityId],
                    purchasedSnapshot.Players.Select(player => player.EntityId));
                Assert.Equal(firstCharacterName, purchasedSnapshot.Players[0].CharacterName);
                Assert.Equal(secondCharacterName, purchasedSnapshot.Players[1].CharacterName);
                Assert.Equal(25U, purchasedSnapshot.Players[0].Gold);
                Assert.Single(purchasedSnapshot.Players[0].Inventory);
                Assert.Equal(
                    SnapshotStateHasher.Compute(purchasedSnapshot),
                    purchasedSnapshot.StateSha256);
            }

            Assert.NotNull(saveStore.Load(SessionIdForToken(firstResumeToken)));
            Assert.NotNull(saveStore.Load(SessionIdForToken(secondResumeToken)));

            var replacementExecutor = new StoreSimulationExecutor(
                catalog,
                startingGold: 100,
                startingInventoryGrid: []);
            var replacementCommandServer = new AuthoritativeCommandServer(replacementExecutor);
            var replacementHandshake = new ProtocolHandshake(new ProtocolServerIdentity(
                "server-build",
                "0.1.0",
                "content-hash",
                20));
            await using var restartedServer = new AuthoritativeTcpServer(
                replacementCommandServer,
                replacementHandshake,
                () => 10,
                snapshotProvider: replacementExecutor,
                participantInitializer: replacementExecutor,
                saveProvider: replacementExecutor,
                saveStore: saveStore);
            restartedServer.Start();
            var restartCancellationToken = TestContext.Current.CancellationToken;
            using var resumedFirstClient = new TcpClient();
            using var resumedSecondClient = new TcpClient();
            await resumedFirstClient.ConnectAsync(
                IPAddress.Loopback,
                restartedServer.Port,
                restartCancellationToken);
            await using var resumedFirstStream = resumedFirstClient.GetStream();
            await SendHelloAsync(
                resumedFirstStream,
                restartCancellationToken,
                firstResumeToken,
                requestedCharacterName: "Ignored-First-Name");
            var resumedFirstHello = (await EnvelopeCodec.ReadAsync(
                resumedFirstStream,
                restartCancellationToken))!.ServerHello;
            var resumedFirstOnlySnapshot = (await EnvelopeCodec.ReadAsync(
                resumedFirstStream,
                restartCancellationToken))!.Snapshot;
            Assert.Equal(firstResumeToken, resumedFirstHello.SessionToken);
            Assert.Single(resumedFirstOnlySnapshot.Players);

            await resumedSecondClient.ConnectAsync(
                IPAddress.Loopback,
                restartedServer.Port,
                restartCancellationToken);
            await using var resumedSecondStream = resumedSecondClient.GetStream();
            await SendHelloAsync(
                resumedSecondStream,
                restartCancellationToken,
                secondResumeToken,
                requestedCharacterName: "Ignored-Second-Name");
            var resumedSecondHello = (await EnvelopeCodec.ReadAsync(
                resumedSecondStream,
                restartCancellationToken))!.ServerHello;
            var resumedSecondSnapshot = (await EnvelopeCodec.ReadAsync(
                resumedSecondStream,
                restartCancellationToken))!.Snapshot;
            Assert.Equal(secondResumeToken, resumedSecondHello.SessionToken);
            Assert.Equal(
                [secondEntityId, firstEntityId],
                resumedSecondSnapshot.Players.Select(player => player.EntityId));
            Assert.Equal(secondCharacterName, resumedSecondSnapshot.Players[0].CharacterName);
            Assert.Equal(firstCharacterName, resumedSecondSnapshot.Players[1].CharacterName);
            Assert.Equal(25U, resumedSecondSnapshot.Players[1].Gold);
            Assert.Single(resumedSecondSnapshot.Players[1].Inventory);

            await EnvelopeCodec.WriteAsync(resumedFirstStream, new Envelope {
                SnapshotRequest = new Envelope.Types.SnapshotRequest(),
            }, restartCancellationToken);
            var resumedFirstSnapshot = (await EnvelopeCodec.ReadAsync(
                resumedFirstStream,
                restartCancellationToken))!.Snapshot;
            Assert.Equal(
                [firstEntityId, secondEntityId],
                resumedFirstSnapshot.Players.Select(player => player.EntityId));
            Assert.Equal(firstCharacterName, resumedFirstSnapshot.Players[0].CharacterName);
            Assert.Equal(secondCharacterName, resumedFirstSnapshot.Players[1].CharacterName);
            Assert.Equal(25U, resumedFirstSnapshot.Players[0].Gold);
            Assert.Single(resumedFirstSnapshot.Players[0].Inventory);
            Assert.Equal(purchasedSnapshot.StateSha256, resumedFirstSnapshot.StateSha256);
            Assert.Equal(
                SnapshotStateHasher.Compute(resumedFirstSnapshot),
                resumedFirstSnapshot.StateSha256);
        } finally {
            if (Directory.Exists(saveRoot))
                Directory.Delete(saveRoot, recursive: true);
        }
    }

    private static void AssertMatchingStoreSnapshot(Snapshot expected, Snapshot actual)
    {
        Assert.Equal(expected.StateSha256, actual.StateSha256);
        Assert.Equal(SnapshotStateHasher.Compute(actual), actual.StateSha256);

        var expectedPlayer = Assert.Single(expected.Players);
        var actualPlayer = Assert.Single(actual.Players);
        Assert.Equal(expectedPlayer.EntityId, actualPlayer.EntityId);
        Assert.Equal(expectedPlayer.Gold, actualPlayer.Gold);
        Assert.Equal(expectedPlayer.ActiveStoreId, actualPlayer.ActiveStoreId);
        Assert.Equal(expectedPlayer.Inventory.Select(item => item.ItemSeed), actualPlayer.Inventory.Select(item => item.ItemSeed));
        AssertRemainingStoreStock(expected);
        AssertRemainingStoreStock(actual);
    }

    private static string SessionIdForToken(string resumeToken)
    {
        return Convert.ToHexString(
                SHA256.HashData(Encoding.UTF8.GetBytes(resumeToken)))
            .ToLowerInvariant();
    }

    private static void AssertRemainingStoreStock(Snapshot snapshot)
    {
        var store = Assert.IsType<StoreSnapshot>(snapshot.ActiveStore);
        Assert.Equal(1U, store.StoreId);
        var item = Assert.Single(store.Items);
        Assert.Equal(1U, item.StoreSlot);
        Assert.Equal(43U, item.ItemSeed);
        Assert.Equal(25U, item.Price);
        Assert.Equal(new ItemStateSnapshot {
            CreateInfo = 43,
            ItemType = 2,
            PositionX = 3,
            PositionY = -4,
            Identified = true,
            Value = 50,
            MaxDamage = 7,
            Flags = 9,
            ItemIndex = 8,
            Durability = 2,
            MaxDurability = 10,
            PlusDamage = 11,
            PrefixPower = 12,
            SuffixPower = 13,
            Buff = 14,
        }, item.State);
    }

    private static AuthoritativeItemState RemainingStockState()
    {
        return AuthoritativeItemState.Empty with {
            CreateInfo = 43,
            ItemType = 2,
            PositionX = 3,
            PositionY = -4,
            Identified = true,
            Value = 50,
            MaxDamage = 7,
            Flags = 9,
            ItemIndex = 8,
            Durability = 2,
            MaxDurability = 10,
            PlusDamage = 11,
            PrefixPower = 12,
            SuffixPower = 13,
            Buff = 14,
        };
    }

    private static ValueTask SendHelloAsync(
        Stream stream,
        CancellationToken cancellationToken,
        string resumeToken = "",
        uint? requestedClassId = null,
        string? requestedCharacterName = null,
        string? rulesetIdentityHash = null)
    {
        var hello = new ClientHello {
            ClientBuildId = "client-build",
            ProtocolSchemaVersion = "0.1.0",
            ContentManifestHash = "content-hash",
            ResumeToken = resumeToken,
        };
        if (rulesetIdentityHash is not null)
            hello.RulesetIdentityHash = rulesetIdentityHash;
        if (requestedClassId.HasValue)
            hello.RequestedCharacterClassId = requestedClassId.Value;
        if (requestedCharacterName is not null)
            hello.RequestedCharacterName = requestedCharacterName;
        return EnvelopeCodec.WriteAsync(
            stream,
            new Envelope { ClientHello = hello },
            cancellationToken);
    }

    private static async Task ReadHandshakeSnapshotAsync(
        Stream stream,
        ulong expectedTick,
        CancellationToken cancellationToken)
    {
        var hello = await EnvelopeCodec.ReadAsync(stream, cancellationToken);
        Assert.Equal(Envelope.PayloadOneofCase.ServerHello, hello!.PayloadCase);
        var snapshot = await EnvelopeCodec.ReadAsync(stream, cancellationToken);
        Assert.Equal(Envelope.PayloadOneofCase.Snapshot, snapshot!.PayloadCase);
        Assert.Equal(expectedTick, snapshot.Snapshot.Tick);
    }

    private static ContentManifest CreateReloadManifest(string version, string value)
    {
        return new ContentManifest(
            "rules",
            version,
            [new ContentPack(
                "base",
                version,
                [TsvTable.Parse("rules.tsv", $"id\tvalue\na\t{value}\n")])]);
    }

    private static async Task WaitUntilAsync(
        Func<bool> predicate,
        CancellationToken cancellationToken)
    {
        for (var attempt = 0; attempt < 100; attempt++) {
            if (predicate())
                return;
            await Task.Delay(10, cancellationToken);
        }
        throw new TimeoutException("Timed out waiting for the server condition.");
    }

    private static async Task<Envelope> ReadRequiredEnvelopeAsync(
        Stream stream,
        CancellationToken cancellationToken,
        AuthoritativeTcpServer server,
        string stage,
        TimeSpan? maximumWait = null)
    {
        using var readDeadline = CancellationTokenSource.CreateLinkedTokenSource(cancellationToken);
        readDeadline.CancelAfter(maximumWait ?? TimeSpan.FromSeconds(5));
        var elapsed = Stopwatch.StartNew();
        string Diagnostics(string outcome) =>
            $"{stage} {outcome} after {elapsed.Elapsed.TotalMilliseconds:F0}ms. "
            + $"LastClientFailure: {DescribeFailure(server.LastClientFailure)}. "
            + $"HostCompleted: {server.Completion.IsCompleted}; HostCompletionFailure: {DescribeFailure(server.Completion.Exception)}.";
        try {
            var envelope = await EnvelopeCodec.ReadAsync(stream, readDeadline.Token);
            return envelope ?? throw new XunitException(Diagnostics("reached EOF"));
        } catch (OperationCanceledException exception) {
            throw new InvalidOperationException(Diagnostics(cancellationToken.IsCancellationRequested
                ? "was canceled" : "exceeded its read deadline"), exception);
        } catch (IOException exception) {
            throw new InvalidOperationException(Diagnostics("failed while reading"), exception);
        }
    }

    [Fact]
    public async Task RequiredInitializationReadReportsEofWithoutNullDereference()
    {
        await using var server = CreateReadDiagnosticServer();
        using var stream = new MemoryStream();
        var failure = await Assert.ThrowsAsync<XunitException>(() => ReadRequiredEnvelopeAsync(
            stream, TestContext.Current.CancellationToken, server, "negative EOF stage"));
        Assert.Contains("negative EOF stage reached EOF after", failure.Message, StringComparison.Ordinal);
        Assert.Contains("LastClientFailure:", failure.Message, StringComparison.Ordinal);
        Assert.Contains("HostCompleted:", failure.Message, StringComparison.Ordinal);
    }

    [Theory]
    [InlineData(false)]
    [InlineData(true)]
    public async Task RequiredInitializationReadReportsDeadlineOrCancellation(bool canceled)
    {
        await using var server = CreateReadDiagnosticServer();
        using var stream = new CancellationOnlyReadStream();
        using var cancellation = CancellationTokenSource.CreateLinkedTokenSource(TestContext.Current.CancellationToken);
        if (canceled)
            cancellation.Cancel();
        var failure = await Assert.ThrowsAsync<InvalidOperationException>(() => ReadRequiredEnvelopeAsync(
            stream, cancellation.Token, server, "negative bounded stage", TimeSpan.FromMilliseconds(50)));
        Assert.Contains(canceled ? "was canceled" : "exceeded its read deadline", failure.Message, StringComparison.Ordinal);
        Assert.Contains("negative bounded stage", failure.Message, StringComparison.Ordinal);
        Assert.IsAssignableFrom<OperationCanceledException>(failure.InnerException);
    }

    [Fact]
    public async Task InitializationGateReleaseJoinsCallbackAfterEarlyFailure()
    {
        var initializer = new BlockingParticipantInitializer();
        var callback = Task.Factory.StartNew(
            () => initializer.InitializeParticipant("fixture", new AuthoritativeParticipantSelection(1)),
            CancellationToken.None, TaskCreationOptions.LongRunning, TaskScheduler.Default);
        var sentinel = new InvalidOperationException("expected early assertion failure");
        var failure = await Assert.ThrowsAsync<InvalidOperationException>(async () => {
            try {
                await initializer.Entered.Task.WaitAsync(TimeSpan.FromSeconds(5), TestContext.Current.CancellationToken);
                throw sentinel;
            } finally {
                initializer.Release();
                Assert.Null(await JoinTaskAsync(callback, "negative early-failure callback"));
                Assert.Null(await JoinTaskAsync(initializer.Completed.Task, "negative initializer completion"));
            }
        });
        Assert.Same(sentinel, failure);
        Assert.True(callback.IsCompletedSuccessfully);
        Assert.Equal(1, initializer.CallCount);
    }

    private static AuthoritativeTcpServer CreateReadDiagnosticServer()
        => new(new AuthoritativeCommandServer(new RecordingExecutor()),
            new ProtocolHandshake(new ProtocolServerIdentity("fixture", "0.1.0", "fixture", 20)), () => 0);

    private sealed class CancellationOnlyReadStream : MemoryStream
    {
        public override async ValueTask<int> ReadAsync(Memory<byte> buffer, CancellationToken cancellationToken = default)
        {
            await Task.Delay(Timeout.InfiniteTimeSpan, cancellationToken);
            return 0;
        }
    }

    private static string DescribeFailure(Exception? failure)
        => failure is null
            ? "<none>"
            : $"{failure.GetType().Name}: {failure.Message}";

    private static async Task<Exception?> JoinTaskAsync(Task task, string stage)
    {
        try {
            if (await Task.WhenAny(task, Task.Delay(TimeSpan.FromSeconds(5))) != task)
                return new TimeoutException(
                    $"Timed out joining the {stage} during fixture cleanup.");
            await task;
            return null;
        } catch (Exception exception) {
            return new InvalidOperationException(
                $"The {stage} failed during fixture cleanup.",
                exception);
        }
    }

    private static Exception? CombineFailures(params Exception?[] failures)
    {
        var actual = failures.Where(failure => failure is not null)
            .Cast<Exception>()
            .ToArray();
        return actual.Length switch {
            0 => null,
            1 => actual[0],
            _ => new AggregateException("Multiple fixture cleanup tasks failed.", actual),
        };
    }

    private static void DeleteOwnedFixtureRoot(string root)
    {
        var fullRoot = ValidateOwnedFixtureRoot(root);
        if (!Directory.Exists(fullRoot))
            return;
        AssertNoFixtureReparsePoints(fullRoot);
        Directory.Delete(fullRoot, recursive: true);
    }

    private static void PreserveFailedFixtureRoot(Exception primaryFailure, string root)
    {
        try {
            primaryFailure.Data["AuthoritativeTcpServerTests.PreservedFailureRoot"] =
                ValidateOwnedFixtureRoot(root);
        } catch (Exception cleanupFailure) {
            primaryFailure.Data["AuthoritativeTcpServerTests.FailureRootPreservationFailure"] =
                cleanupFailure;
        }
    }

    private static string ValidateOwnedFixtureRoot(string root)
    {
        var fullRoot = Path.GetFullPath(root);
        var tempRoot = Path.GetFullPath(Path.GetTempPath())
            .TrimEnd(Path.DirectorySeparatorChar, Path.AltDirectorySeparatorChar);
        var leaf = new DirectoryInfo(fullRoot).Name;
        const string prefix = "Godevilution-Initialization-Race-";
        if (!string.Equals(
                Path.GetDirectoryName(fullRoot)?.TrimEnd(
                    Path.DirectorySeparatorChar,
                    Path.AltDirectorySeparatorChar),
                tempRoot,
                StringComparison.OrdinalIgnoreCase)
            || !leaf.StartsWith(prefix, StringComparison.Ordinal)
            || !Guid.TryParseExact(leaf[prefix.Length..], "N", out _))
            throw new InvalidOperationException(
                $"Refusing to access an unowned initialization-race root: {fullRoot}");
        return fullRoot;
    }

    private static void AssertNoFixtureReparsePoints(string root)
    {
        var pending = new Stack<string>();
        pending.Push(root);
        while (pending.Count != 0) {
            var current = pending.Pop();
            var attributes = File.GetAttributes(current);
            if ((attributes & FileAttributes.ReparsePoint) != 0)
                throw new InvalidOperationException(
                    $"Refusing to recurse through a fixture reparse point: {current}");
            if ((attributes & FileAttributes.Directory) == 0)
                continue;
            foreach (var child in Directory.EnumerateFileSystemEntries(current))
                pending.Push(child);
        }
    }

    private sealed class RecordingExecutor : IAuthoritativeCommandExecutor, IAuthoritativeSnapshotProvider
    {
        public int CallCount { get; private set; }

        public List<ulong> AppliedTicks { get; } = [];

        public List<ulong> SnapshotTicks { get; } = [];

        public CommandExecutionResult Execute(string sessionId, Command command, ulong appliedTick)
        {
            CallCount++;
            AppliedTicks.Add(appliedTick);
            return CommandExecutionResult.Accepted;
        }

        public Snapshot CreateSnapshot(string sessionId, uint entityId, ulong tick)
        {
            SnapshotTicks.Add(tick);
            return new Snapshot {
                Tick = tick,
                Players = { new PlayerSnapshot { EntityId = entityId } },
            };
        }
    }

    private sealed class MalformedEventProvider : IAuthoritativeEventProvider
    {
        public EventBatch? DrainEvents(string sessionId, uint entityId, ulong tick)
        {
            return new EventBatch {
                Tick = tick,
                Events = { new GameEvent() },
            };
        }
    }

    private sealed class ProjectionBoundaryExecutor
        : IAuthoritativeCommandExecutor,
          IAuthoritativeSnapshotProvider,
          IAuthoritativeEventProvider
    {
        private readonly ManualResetEventSlim releaseFirstProjection = new(false);
        private int activeProjections;
        private int firstProjectionEntered;
        private int overlapDetected;
        private bool raceWindowEnabled;

        public TaskCompletionSource FirstProjectionEntered { get; } = new(
            TaskCreationOptions.RunContinuationsAsynchronously);

        public bool OverlapDetected => Volatile.Read(ref overlapDetected) != 0;

        public CommandExecutionResult Execute(
            string sessionId,
            Command command,
            ulong appliedTick)
        {
            EnterProjection();
            try {
                return CommandExecutionResult.Accepted;
            } finally {
                ExitProjection();
            }
        }

        public Snapshot CreateSnapshot(string sessionId, uint entityId, ulong tick)
        {
            EnterProjection();
            try {
                return new Snapshot {
                    Tick = tick,
                    Players = { new PlayerSnapshot { EntityId = entityId } },
                };
            } finally {
                ExitProjection();
            }
        }

        public EventBatch? DrainEvents(string sessionId, uint entityId, ulong tick)
        {
            EnterProjection();
            try {
                return null;
            } finally {
                ExitProjection();
            }
        }

        public void EnableRaceWindow()
        {
            raceWindowEnabled = true;
        }

        public void ReleaseFirstProjection()
        {
            releaseFirstProjection.Set();
        }

        private void EnterProjection()
        {
            if (!raceWindowEnabled)
                return;
            var active = Interlocked.Increment(ref activeProjections);
            if (active > 1)
                Interlocked.Exchange(ref overlapDetected, 1);
            if (Interlocked.Exchange(ref firstProjectionEntered, 1) == 0) {
                FirstProjectionEntered.TrySetResult();
                releaseFirstProjection.Wait(TimeSpan.FromSeconds(5));
            }
        }

        private void ExitProjection()
        {
            if (raceWindowEnabled)
                Interlocked.Decrement(ref activeProjections);
        }
    }

    private sealed class StaleEventProvider : IAuthoritativeEventProvider
    {
        public EventBatch? DrainEvents(string sessionId, uint entityId, ulong tick)
        {
            return new EventBatch {
                Tick = tick == 0 ? 0 : tick - 1,
                Events = { new GameEvent { Experience = new ExperienceEvent() } },
            };
        }
    }

    private sealed class MalformedSnapshotProvider : IAuthoritativeSnapshotProvider
    {
        public Snapshot CreateSnapshot(string sessionId, uint entityId, ulong tick)
        {
            return new Snapshot {
                Tick = tick,
                StateSha256 = "not-a-hash",
            };
        }
    }

    private sealed class ReloadableHostAdapter(string name)
        : IAuthoritativeGameHostAdapter, IDisposable
    {
        private readonly Dictionary<string, string> sessionStates = new(StringComparer.Ordinal);
        private readonly object initializationSynchronization = new();
        private int executeCount;

        public bool Disposed { get; private set; }

        public bool SessionStateImported { get; private set; }

        public bool ThrowOnExport { get; init; }

        public string? ThrowOnExportSessionId { get; set; }

        public int ExecuteCount => Volatile.Read(ref executeCount);

        public List<string> InitializedNames { get; } = [];

        public CommandExecutionResult Execute(string sessionId, Command command, ulong appliedTick)
        {
            Interlocked.Increment(ref executeCount);
            return CommandExecutionResult.Accepted;
        }

        public void AdvanceTo(ulong tick)
        {
        }

        public Snapshot CreateSnapshot(string sessionId, uint entityId, ulong tick)
        {
            var snapshot = new Snapshot {
                Tick = tick,
                Players = { new PlayerSnapshot {
                    EntityId = entityId,
                    CharacterName = ExportSessionState(sessionId),
                } },
            };
            snapshot.StateSha256 = SnapshotStateHasher.Compute(snapshot);
            return snapshot;
        }

        public EventBatch? DrainEvents(string sessionId, uint entityId, ulong tick)
        {
            return null;
        }

        public string ExportPlayerSave(string sessionId)
        {
            return ExportSessionState(sessionId);
        }

        public void ImportPlayerSave(string sessionId, string serializedSave)
        {
            ImportSessionState(sessionId, serializedSave);
        }

        public string ExportSessionState(string sessionId)
        {
            if (ThrowOnExport || string.Equals(
                    ThrowOnExportSessionId,
                    sessionId,
                    StringComparison.Ordinal))
                throw new InvalidDataException("candidate session export rejected");
            lock (initializationSynchronization) {
                return sessionStates.TryGetValue(sessionId, out var state)
                    ? state
                    : name;
            }
        }

        public void ImportSessionState(string sessionId, string serializedState)
        {
            lock (initializationSynchronization)
                sessionStates[sessionId] = serializedState;
            SessionStateImported = true;
        }

        public void InitializeParticipant(
            string sessionId,
            AuthoritativeParticipantSelection selection)
        {
            var characterName = selection.CharacterName ?? name;
            lock (initializationSynchronization) {
                InitializedNames.Add(characterName);
                sessionStates.TryAdd(sessionId, characterName);
            }
        }

        public void Dispose()
        {
            Disposed = true;
        }
    }

    private sealed class MultiParticipantReloadableHostAdapter(string name)
        : IAuthoritativeGameHostAdapter, IDisposable
    {
        private readonly Dictionary<string, string> sessionStates = new(StringComparer.Ordinal);
        private readonly Dictionary<string, uint> sessionEntities = new(StringComparer.Ordinal);
        private readonly object synchronization = new();

        public bool SessionStateImported { get; private set; }

        public int ImportCount { get; private set; }

        public CommandExecutionResult Execute(string sessionId, Command command, ulong appliedTick)
            => CommandExecutionResult.Accepted;

        public void AdvanceTo(ulong tick)
        {
        }

        public Snapshot CreateSnapshot(string sessionId, uint entityId, ulong tick)
        {
            lock (synchronization) {
                sessionEntities[sessionId] = entityId;
                var snapshot = new Snapshot { Tick = tick };
                var ordered = sessionEntities
                    .OrderBy(pair => pair.Key == sessionId ? 0 : 1)
                    .ThenBy(pair => pair.Value);
                foreach (var pair in ordered) {
                    snapshot.Players.Add(new PlayerSnapshot {
                        EntityId = pair.Value,
                        CharacterName = sessionStates.TryGetValue(pair.Key, out var state)
                            ? state
                            : name,
                    });
                }
                snapshot.StateSha256 = SnapshotStateHasher.Compute(snapshot);
                return snapshot;
            }
        }

        public EventBatch? DrainEvents(string sessionId, uint entityId, ulong tick)
            => null;

        public string ExportPlayerSave(string sessionId)
        {
            lock (synchronization)
                return sessionStates.TryGetValue(sessionId, out var state) ? state : name;
        }

        public void ImportPlayerSave(string sessionId, string serializedSave)
        {
            lock (synchronization)
                sessionStates[sessionId] = serializedSave;
            ImportCount++;
            SessionStateImported = true;
        }

        public void InitializeParticipant(
            string sessionId,
            AuthoritativeParticipantSelection selection)
        {
            lock (synchronization)
                sessionStates.TryAdd(sessionId, selection.CharacterName ?? name);
        }

        public void Dispose()
        {
        }
    }

    private sealed class ReloadableModule(string id, string version) : IGameplayModule
    {
        public GameplayModuleIdentity Identity { get; } =
            new(id, version, $"hash-{version}");

        public void Register(GameplayModuleRegistry registry, GameplayModuleContext context)
        {
        }
    }

    private sealed class ParticipantSnapshotExecutor
        : IAuthoritativeCommandExecutor, IAuthoritativeSnapshotProvider
    {
        private readonly ConcurrentDictionary<uint, byte> participants = new();

        public CommandExecutionResult Execute(string sessionId, Command command, ulong appliedTick)
        {
            return CommandExecutionResult.Accepted;
        }

        public Snapshot CreateSnapshot(string sessionId, uint entityId, ulong tick)
        {
            participants.TryAdd(entityId, 0);
            var snapshot = new Snapshot { Tick = tick };
            snapshot.Players.Add(new PlayerSnapshot { EntityId = entityId });
            foreach (var participant in participants.Keys
                         .Where(participant => participant != entityId)
                         .OrderBy(participant => participant)) {
                snapshot.Players.Add(new PlayerSnapshot { EntityId = participant });
            }
            snapshot.StateSha256 = SnapshotStateHasher.Compute(snapshot);
            return snapshot;
        }
    }

    private sealed class RecordingParticipantInitializer
        : IAuthoritativeParticipantInitializer
    {
        public List<(string SessionId, AuthoritativeParticipantSelection Selection)>
            Selections { get; } = [];

        public void InitializeParticipant(
            string sessionId,
            AuthoritativeParticipantSelection selection)
        {
            Selections.Add((sessionId, selection));
        }
    }

    private sealed class BlockingParticipantInitializer
        : IAuthoritativeParticipantInitializer
    {
        private readonly ManualResetEventSlim release = new(initialState: false);

        public TaskCompletionSource Entered { get; } = new(
            TaskCreationOptions.RunContinuationsAsynchronously);

        public TaskCompletionSource Completed { get; } = new(
            TaskCreationOptions.RunContinuationsAsynchronously);

        public int CallCount { get; private set; }

        public void InitializeParticipant(
            string sessionId,
            AuthoritativeParticipantSelection selection)
        {
            CallCount++;
            Entered.TrySetResult();
            try {
                if (!release.Wait(TimeSpan.FromSeconds(5)))
                    throw new TimeoutException("The participant initializer was not released.");
            } finally {
                Completed.TrySetResult();
            }
        }

        public void Release()
        {
            release.Set();
        }
    }

    private sealed class FuturePublicationProbe : IAuthoritativeCommandExecutor,
        IAuthoritativeTickExecutor, IAuthoritativeSaveProvider
    {
        private ulong advancedTick;
        private ulong actionTick;
        private int exportCount;
        private int invalidExportCount;
        public int ExportCount => Volatile.Read(ref exportCount);
        public int InvalidExportCount => Volatile.Read(ref invalidExportCount);

        public CommandExecutionResult Execute(string sessionId, Command command, ulong appliedTick)
        {
            actionTick = appliedTick;
            // Let the periodic publisher contend while admission is in flight.
            Thread.Sleep(20);
            return CommandExecutionResult.Accepted;
        }

        public void AdvanceTo(ulong tick) => advancedTick = Math.Max(advancedTick, tick);
        public string ExportPlayerSave(string sessionId)
        {
            if (advancedTick < actionTick)
                Interlocked.Increment(ref invalidExportCount);
            Interlocked.Increment(ref exportCount);
            return "{}";
        }
        public void ImportPlayerSave(string sessionId, string serializedSave) { }
    }

    private sealed class RecordingSaveProvider : IAuthoritativeSaveProvider
    {
        private int exportCount;

        public int ExportCount => Volatile.Read(ref exportCount);

        public ulong ImportedStateTick { get; init; }

        public Action? OnExport { get; set; }

        public string ExportPlayerSave(string sessionId)
        {
            OnExport?.Invoke();
            Interlocked.Increment(ref exportCount);
            return "{}";
        }

        public void ImportPlayerSave(string sessionId, string serializedSave)
        {
        }

        public ulong GetSessionStateTick(string sessionId) => ImportedStateTick;
    }

    private sealed class TickRecordingEventProvider : IAuthoritativeEventProvider
    {
        public EventBatch? DrainEvents(string sessionId, uint entityId, ulong tick)
            => new() { Tick = tick, Events = { new GameEvent { Experience = new ExperienceEvent() } } };
    }

    private sealed class RejectingSaveProvider : IAuthoritativeSaveProvider
    {
        public int ImportCount { get; private set; }

        public string ExportPlayerSave(string sessionId) => "{}";

        public void ImportPlayerSave(string sessionId, string serializedSave)
        {
            ImportCount++;
            throw new InvalidDataException("The save is invalid.");
        }
    }
}
