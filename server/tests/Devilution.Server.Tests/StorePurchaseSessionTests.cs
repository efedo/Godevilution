using System.Text.Json.Nodes;
using Devilution.Diablo;
using Devilution.Protocol.V1;
using Devilution.Server.Commands;
using Devilution.Server.Host;
using Devilution.Server.Stores;
using Devilution.Server.Snapshots;
using Xunit;

namespace Devilution.Server.Tests;

public sealed class StorePurchaseSessionTests
{
    [Theory]
    [InlineData(AuthoritativeStoreRole.Generic)] [InlineData(AuthoritativeStoreRole.Smith)]
    [InlineData(AuthoritativeStoreRole.Witch)] [InlineData(AuthoritativeStoreRole.Wirt)]
    [InlineData(AuthoritativeStoreRole.Healer)] [InlineData(AuthoritativeStoreRole.Adria)]
    public void RestockAndCheckpointCannotRetargetAnUnacknowledgedPurchase(AuthoritativeStoreRole role)
    {
        const string session = "customer";
        var catalog = new StoreCatalog(); catalog.AddStore(3, [new(0, 11, 20)], role);
        var source = new StoreSimulationExecutor(catalog, 1000, startingLife: 100, startingLifeMaximum: 100);
        source.InitializeParticipant(session, new AuthoritativeParticipantSelection(null) { EntityId = 1 });
        var commands = new AuthoritativeCommandServer(source);
        Command Open(ulong sequence) => new() { ClientSequence = sequence, OpenStoreRequested = new() { StoreId = 3 } };
        Command Buy(ulong sequence) => StoreOfferTestCommands.Purchase(source, session, sequence, 3, 0);
        Assert.Equal(CommandStatus.Accepted, commands.Process(session, Open(1), 0).Status);
        var originalPurchase = Buy(2);
        Assert.Equal(CommandStatus.Accepted, commands.Process(session, originalPurchase, 0).Status);
        catalog.ReplaceStore(3, [new(0, 99, 120)]);
        Assert.Null(source.GetPlayerState(session).ActiveStoreId);
        // An already applied purchase keeps its receipt and cannot consume the replacement offer.
        Assert.Equal(CommandStatus.Duplicate, commands.Process(session, originalPurchase, 0).Status);
        Assert.Equal(980U, source.GetPlayerState(session).Gold);
        Assert.Equal(99U, Assert.Single(catalog.GetItems(3)).ItemSeed);
        Assert.Equal(CommandRejectReason.NotAllowed, commands.Process(session, Buy(3), 0).RejectReason);
        Assert.Equal(CommandStatus.Accepted, commands.Process(session, Open(5), 0).Status);
        var hash = SnapshotStateHasher.Compute(source.CreateSnapshot(session, 1, 0));
        var checkpoint = source.CaptureCohortState();
        Assert.Contains("\"ActiveStoreOpeningSequence\":5", checkpoint.SerializedState);
        var restored = Fresh(role);
        var codec = new DiabloCohortCodec();
        var state = codec.Deserialize(checkpoint.SerializedState);
        var otherSequence = state with { Participants = state.Participants.Select(row => row with {
            Player = row.Player with { ActiveStoreOpeningSequence = 100 },
        }).ToArray() };
        var hashOnly = Fresh(role);
        using (var prepared = hashOnly.PrepareCohortRestore(checkpoint with { SerializedState = codec.Serialize(otherSequence) }))
            hashOnly.CommitCohortRestore(prepared);
        Assert.Equal(hash, SnapshotStateHasher.Compute(hashOnly.CreateSnapshot(session, 1, 0)));
        using (var prepared = restored.PrepareCohortRestore(checkpoint)) restored.CommitCohortRestore(prepared);
        Assert.Equal(checkpoint.SerializedState, restored.CaptureCohortState().SerializedState);
        var resumed = new AuthoritativeCommandServer(restored);
        resumed.InitializeCohortState(commands.CaptureCohortState());
        var delayed = resumed.Process(session, Buy(4), 0);
        Assert.Equal(CommandStatus.Rejected, delayed.Status);
        Assert.Equal(CommandRejectReason.NotAllowed, delayed.RejectReason);
        Assert.Equal(980U, restored.GetPlayerState(session).Gold);
        Assert.Equal(11U, Assert.Single(restored.GetPlayerState(session).Inventory).ItemSeed);
        var freshPurchase = StoreOfferTestCommands.Purchase(restored, session, 6, 3, 0);
        Assert.Equal(CommandStatus.Accepted, resumed.Process(session, freshPurchase, 0).Status);
        Assert.Equal(CommandStatus.Duplicate, resumed.Process(session, freshPurchase, 0).Status);
        Assert.Equal(860U, restored.GetPlayerState(session).Gold);
        Assert.Equal(new uint[] { 11, 99 }, restored.GetPlayerState(session).Inventory.Select(item => item.ItemSeed));
    }

    [Fact]
    public void OlderCheckpointWithoutOpeningSequenceLoadsAndOrphanSequenceIsRefused()
    {
        var catalog = new StoreCatalog(); catalog.AddStore(3, [new(0, 11, 20)]);
        var source = new StoreSimulationExecutor(catalog, 1000, startingLife: 100, startingLifeMaximum: 100);
        source.InitializeParticipant("customer", new AuthoritativeParticipantSelection(null) { EntityId = 1 });
        Assert.True(source.Execute("customer", new() { ClientSequence = 1, OpenStoreRequested = new() { StoreId = 3 } }, 0).Succeeded);
        var codec = new DiabloCohortCodec(); var module = source.CaptureCohortState();
        var json = JsonNode.Parse(module.SerializedState)!;
        var player = json["Participants"]![0]!["Player"]!.AsObject();
        Assert.True(player.Remove("ActiveStoreOpeningSequence"));
        var older = module with { SerializedState = codec.Serialize(codec.Deserialize(json.ToJsonString())) };
        var restored = Fresh(AuthoritativeStoreRole.Generic);
        using (var prepared = restored.PrepareCohortRestore(older)) restored.CommitCohortRestore(prepared);
        Assert.Equal(0UL, restored.GetPlayerState("customer").ActiveStoreOpeningSequence);
        Assert.DoesNotContain("ActiveStoreOpeningSequence", restored.CaptureCohortState().SerializedState);
        player["ActiveStoreId"] = null; player["ActiveStoreOpeningSequence"] = 1;
        Assert.Throws<InvalidDataException>(() => Fresh(AuthoritativeStoreRole.Generic).PrepareCohortRestore(
            module with { SerializedState = json.ToJsonString() }));
    }
    private static StoreSimulationExecutor Fresh(AuthoritativeStoreRole role)
    {
        var catalog = new StoreCatalog(); catalog.AddStore(3, [], role);
        return new(catalog, 1000, startingLife: 100, startingLifeMaximum: 100);
    }

}
