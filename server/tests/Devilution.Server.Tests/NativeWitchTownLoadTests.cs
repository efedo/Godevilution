using System.Net;
using System.Net.Sockets;
using System.Security.Cryptography;
using System.Text;
using System.Text.Json;
using System.Text.Json.Nodes;
using Devilution.Client.Protocol;
using Devilution.Diablo;
using Devilution.Engine;
using Devilution.Protocol.V1;
using Devilution.Server.Commands;
using Devilution.Server.Gameplay;
using Devilution.Server.Host;
using Devilution.Server.Protocol;
using Devilution.Server.Stores;
using Devilution.Tests;
using Google.Protobuf;
using Xunit;

namespace Devilution.Server.Tests;

public sealed class NativeWitchTownLoadTests
{
    [Theory]
    [InlineData(true, false, false)]
    [InlineData(true, false, true)]
    [InlineData(true, true, false)]
    [InlineData(false, false, false)]
    public async Task CheckpointResumeKeepsWarriorRngStockWorldAndCommandCursorExactly(bool inTown, bool olderSave, bool shopOpen)
    {
        const string token = "witch-town-checkpoint-resume";
        var session = Convert.ToHexString(SHA256.HashData(Encoding.UTF8.GetBytes(token))).ToLowerInvariant();
        var source = CreateAdapter();
        source.InitializeParticipant(session, new AuthoritativeParticipantSelection(0) { EntityId = 17 });
        var originalCommands = new AuthoritativeCommandServer(source);
        ulong sequence = 0;
        Command Open() => new() { ClientSequence = ++sequence, OpenStoreRequested = new() { StoreId = 2 } };
        Assert.Equal(CommandStatus.Accepted, originalCommands.Process(session, Open(), 0).Status);
        var firstStock = source.CreateSnapshot(session, 17, 0).ActiveStore;
        var finite = firstStock.Items.First(item => item.StoreSlot >= 3 && item.Price <= source.GetPlayerState(session).Gold);
        var bought = new Command { ClientSequence = ++sequence, PurchaseRequested = new() {
            StoreId = 2, StoreSlot = finite.StoreSlot, OfferId = finite.OfferId,
        } };
        Assert.Equal(CommandStatus.Accepted, originalCommands.Process(session, bought, 0).Status);
        Assert.Equal(CommandStatus.Accepted, originalCommands.Process(session, new() {
            ClientSequence = ++sequence, CloseStoreRequested = new(),
        }, 0).Status);
        if (shopOpen) Assert.Equal(CommandStatus.Accepted, originalCommands.Process(session, Open(), 0).Status);
        var module = source.CaptureCohortState();
        var codec = new DiabloCohortCodec();
        if (!inTown) {
            var level = source.CreateSnapshot(session, 17, 0).LevelGeometry.Single(row => row.LevelId == 1);
            var entry = level.WarpTriggers.First(row => row.TargetLevelId == 0);
            var state = codec.Deserialize(module.SerializedState);
            var participant = state.Participants.Single();
            state = state with { Participants = [participant with { Player = participant.Player with {
                LevelId = 1, PositionX = entry.TriggerX, PositionY = entry.TriggerY,
            } }] };
            module = module with { SerializedState = codec.Serialize(state) };
        }
        if (olderSave) {
            var legacy = JsonNode.Parse(module.SerializedState)!;
            foreach (var store in legacy["Stores"]!.AsArray()) store!.AsObject().Remove("PersonalStocks");
            module = module with { SerializedState = codec.Serialize(codec.Deserialize(legacy.ToJsonString())) };
        }
        var saved = codec.Deserialize(module.SerializedState);
        var commandState = originalCommands.CaptureCohortState();
        var baseline = source;
        if (olderSave || !inTown) {
            baseline = CreateAdapter();
            using var prepared = baseline.PrepareCohortRestore(module);
            baseline.CommitCohortRestore(prepared);
        }
        var expectedView = baseline.CreateSnapshot(session, 17, saved.Tick);
        Assert.Equal(module.SerializedState, baseline.CaptureCohortState().SerializedState);
        var expectedPayload = expectedView.Players.Single().ToByteArray();
        var expectedWorld = WorldPayloads(expectedView);
        var selected = new NativeClassSelectingGameHostAdapter(new Dictionary<uint, StoreSimulationExecutor> { [0] = CreateAdapter() });
        var clock = new FixedClock(saved.Tick);
        var rulesets = new GameplayRulesetRuntime<IAuthoritativeGameHostAdapter>(CavesRunTestFixture.Content.Manifest,
            [DiabloModule.Instance], clock, (_, _) => selected);
        using var leased = new LeasedAuthoritativeGameHostAdapter(rulesets);
        var root = Directory.CreateTempSubdirectory("witch-town-continuation-").FullName;
        try {
            const string hash = "aaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaa";
            var identity = new AuthoritativeCohortIdentity(module.ModuleId, 1,
                ProtocolServerIdentity.IndependentIdentityProtocolSchemaVersion, hash, hash, 20, AuthoritativeGameMode.SinglePlayer);
            using var store = new AuthoritativeCohortStore(root);
            var document = AuthoritativeTcpServer.ComposeCohortDocument(1, identity, module, commandState, 18, module.Participants);
            store.Save(document);
            var handshake = new ProtocolHandshake(new ProtocolServerIdentity("witch-town-continuation",
                ProtocolServerIdentity.IndependentIdentityProtocolSchemaVersion, hash, 20));
            var commands = new AuthoritativeCommandServer(leased);
            await using var server = new AuthoritativeTcpServer(commands, handshake, clock, leased,
                port: 0, address: IPAddress.Loopback) { CohortStore = store };
            server.Start();
            var loaded = codec.Deserialize(selected.CaptureCohortState().SerializedState);
            Assert.Equal(saved.RandomState, loaded.RandomState);
            Assert.Equal(module.SerializedState, selected.CaptureCohortState().SerializedState);
            Assert.Equal(JsonSerializer.Serialize(saved.Stores), JsonSerializer.Serialize(loaded.Stores));
            Assert.Equal(saved.Participants.Single().Player.ActiveStoreId, loaded.Participants.Single().Player.ActiveStoreId);
            var restoredCommands = commands.CaptureCohortState();
            Assert.Equal(commandState.CurrentTick, restoredCommands.CurrentTick);
            Assert.Equal(commandState.NextServerReceiptSequence, restoredCommands.NextServerReceiptSequence);
            Assert.Equal(commandState.Sessions.Single().CommandResults.Select(row => row.ToByteArray()),
                restoredCommands.Sessions.Single().CommandResults.Select(row => row.ToByteArray()));
            var committed = store.Load(identity)!;
            Assert.Equal(document.NextEntityId, committed.NextEntityId);
            Assert.Equal(document.SerializedModuleState, committed.SerializedModuleState);

            // The same pre-input guard as NativeDepthResume, through real host publication and client admission.
            using var timeout = CancellationTokenSource.CreateLinkedTokenSource(TestContext.Current.CancellationToken);
            timeout.CancelAfter(TimeSpan.FromSeconds(20));
            using var connection = new TcpClient();
            await connection.ConnectAsync(IPAddress.Loopback, server.Port, timeout.Token);
            await using var stream = connection.GetStream();
            await EnvelopeCodec.WriteAsync(stream, new() { ClientHello = new() {
                ClientBuildId = "witch-town-retention", ProtocolSchemaVersion = identity.ProtocolSchemaVersion,
                ContentManifestHash = hash, RulesetIdentityHash = hash, ResumeToken = token,
            } }, timeout.Token);
            var hello = (await EnvelopeCodec.ReadAsync(stream, timeout.Token))!.ServerHello;
            Assert.Equal(token, hello.SessionToken);
            Assert.Equal(sequence, hello.LastClientSequence);
            var first = (await EnvelopeCodec.ReadAsync(stream, timeout.Token))!.Snapshot;
            Assert.NotNull(first);
            AuthoritativeSnapshotValidator.Validate(first);
            var client = new AuthoritativeClientModel(); client.Apply(new(Snapshot: first));
            var observed = client.Snapshot!;
            Assert.Equal(expectedPayload, observed.Players.Single().ToByteArray());
            Assert.Equal(saved.RandomState, observed.RandomState);
            Assert.Equal(expectedView.ActiveStore, observed.ActiveStore);
            Assert.Equal(expectedWorld, WorldPayloads(observed));
            Assert.Equal(module.SerializedState, selected.CaptureCohortState().SerializedState);
            Assert.Equal(CommandStatus.Duplicate, commands.Process(session, bought, saved.Tick).Status);
            Assert.Equal(module.SerializedState, selected.CaptureCohortState().SerializedState);
            if (!olderSave) Assert.DoesNotContain(loaded.Stores.Single(row => row.StoreId == 2).PersonalStocks!.Single().Items,
                item => item.StoreSlot == finite.StoreSlot);
            if (shopOpen) {
                // No restock occurred, so a still-unapplied purchase keeps the exact saved offer/context.
                var pending = expectedView.ActiveStore.Items.First(item => item.StoreSlot >= 3
                    && item.Price <= expectedView.Players.Single().Gold);
                var purchase = new Command { ClientSequence = sequence + 1, PurchaseRequested = new() {
                    StoreId = 2, StoreSlot = pending.StoreSlot, OfferId = pending.OfferId,
                } };
                Assert.Equal(CommandStatus.Accepted, commands.Process(session, purchase, saved.Tick).Status);
                Assert.Equal(CommandStatus.Duplicate, commands.Process(session, purchase, saved.Tick).Status);
                Assert.Equal(expectedView.Players.Single().Gold - pending.Price, executorGold());
            }
            uint executorGold() => selected.CreateSnapshot(session, 17, saved.Tick).Players.Single().Gold;
        } finally { Directory.Delete(root, true); }
    }

    // NativeDepthResume's unscoped HashNativeProgressionWorld compares these same ordered wire bodies.
    private static byte[][] WorldPayloads(Snapshot view)
        => view.LevelGeometry.OrderBy(row => row.LevelId).Select(row => row.ToByteArray())
            .Concat(view.Monsters.OrderBy(row => row.EntityId).Select(row => row.ToByteArray()))
            .Concat(view.Objects.OrderBy(row => row.EntityId).Select(row => row.ToByteArray()))
            .Concat(view.WorldItems.OrderBy(row => row.EntityId).Select(row => row.ToByteArray()))
            .Concat(view.Corpses.OrderBy(row => row.EntityId).Select(row => row.ToByteArray()))
            .Concat(view.Projectiles.OrderBy(row => row.EntityId).Select(row => row.ToByteArray()))
            .Concat(view.Portals.OrderBy(row => row.PortalId).Select(row => row.ToByteArray())).ToArray();

    private static StoreSimulationExecutor CreateAdapter()
    {
        var activation = CavesRunTestFixture.Activate(0);
        return new(activation, (id, _) => activation.PlayerLoadouts.CreateTemplate(id, 0, 10000, null, null,
            0, startingPositionX: 79, startingPositionY: 20));
    }

    private sealed class FixedClock(ulong tick) : IAuthoritativeClock
    {
        public ulong CurrentTick => tick;
    }
}
