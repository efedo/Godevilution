using System.Net;
using System.Text.Json.Nodes;
using Devilution.Diablo;
using Devilution.Engine;
using Devilution.Server.Commands;
using Devilution.Server.Gameplay;
using Devilution.Server.Host;
using Devilution.Server.Protocol;
using Devilution.Server.Stores;
using Devilution.Tests;
using Xunit;

namespace Devilution.Server.Tests;

public sealed class NativeWitchTownLoadTests
{
    [Theory]
    [InlineData(true, false)] [InlineData(true, true)] [InlineData(false, false)]
    public async Task HostLoadSpawnsTownStockOnceButCheckpointReconstructionDoesNot(bool inTown, bool olderSave)
    {
        var source = CavesRunTestFixture.Activate(2);
        var session = new string('a', 64);
        var runtime = source.Simulation.CreateRuntime(source.PlayerLoadouts.CreateTemplate(session, 2, 10000, null, null,
            0, startingPositionX: 79, startingPositionY: 20));
        runtime.Write(session, player => player.EntityId = 17);
        var hero = runtime.Read(session, player => player);
        Assert.True(source.Simulation.Execute(hero, new DiabloOpenStoreIntent(2), 0).Succeeded);
        var finite = source.Simulation.CapturePresentationSnapshot(hero, 0).ActiveStore!.Items.First(item => item.StoreSlot >= 3);
        Assert.True(source.Simulation.Execute(hero, new DiabloPurchaseIntent(2, finite.StoreSlot), 0).Succeeded);
        Assert.True(source.Simulation.Execute(hero, new DiabloCloseStoreIntent(), 0).Succeeded);
        hero.MarkLevelVisited(8);
        if (inTown) Assert.True(source.Simulation.Execute(hero, new DiabloOpenStoreIntent(2), 0).Succeeded);
        if (!inTown) {
            var stairs = source.Simulation.WorldState.World!.WarpTargets.Single(warp => warp.SourceLevelId == 0 && warp.TargetLevelId == 1);
            hero.LevelId = 1; hero.PositionX = stairs.TargetX; hero.PositionY = stairs.TargetY;
        }
        var codec = new DiabloCohortCodec();
        var saved = source.Simulation.CaptureCohortState(runtime);
        var bytes = codec.Serialize(saved);
        if (olderSave) {
            var legacy = JsonNode.Parse(bytes)!;
            foreach (var store in legacy["Stores"]!.AsArray()) store!.AsObject().Remove("PersonalStocks");
            bytes = codec.Serialize(codec.Deserialize(legacy.ToJsonString()));
        }
        var roster = new AuthoritativeModuleCohortParticipant[] { new(session, hero.EntityId) };
        var module = new AuthoritativeModuleCohortState("devilution.diablo", 1, saved.Tick, roster, bytes);
        var fresh = CavesRunTestFixture.Activate(2);
        var adapter = new StoreSimulationExecutor(fresh, (id, _) => fresh.PlayerLoadouts.CreateTemplate(id, 2, null, null, null, 0));
        // Exact restore is also used by command-log replay: it is not a level load.
        using (var prepared = adapter.PrepareCohortRestore(module)) adapter.CommitCohortRestore(prepared);
        Assert.Equal(bytes, adapter.CaptureCohortState().SerializedState);
        // The real server starts with a fresh adapter, and selects the restored native class.
        var activation = CavesRunTestFixture.Activate(2);
        var executor = new StoreSimulationExecutor(activation, (id, _) => activation.PlayerLoadouts.CreateTemplate(id, 2, null, null, null, 0));
        var selected = new NativeClassSelectingGameHostAdapter(new Dictionary<uint, StoreSimulationExecutor> { [2] = executor }, 2);
        var rulesets = new GameplayRulesetRuntime<IAuthoritativeGameHostAdapter>(CavesRunTestFixture.Content.Manifest,
            [DiabloModule.Instance], new FixedClock(saved.Tick), (_, _) => selected);
        using var leased = new LeasedAuthoritativeGameHostAdapter(rulesets);
        var root = Directory.CreateTempSubdirectory("witch-town-load-").FullName;
        try {
            const string hash = "aaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaa";
            var identity = new AuthoritativeCohortIdentity(module.ModuleId, 1, ProtocolServerIdentity.IndependentIdentityProtocolSchemaVersion, hash, hash, 20, AuthoritativeGameMode.SinglePlayer);
            using var store = new AuthoritativeCohortStore(root);
            store.Save(AuthoritativeTcpServer.ComposeCohortDocument(1, identity, module,
                new AuthoritativeCommandCohortState(saved.Tick, 1, [new(session, [])]), 18, roster));
            var handshake = new ProtocolHandshake(new ProtocolServerIdentity("witch-town-load", ProtocolServerIdentity.IndependentIdentityProtocolSchemaVersion, hash, 20));
            var commands = new AuthoritativeCommandServer(leased);
            await using var server = new AuthoritativeTcpServer(commands, handshake,
                new FixedClock(saved.Tick), leased, port: 0, address: IPAddress.Loopback) { CohortStore = store };
            server.Start();
            var loaded = codec.Deserialize(selected.CaptureCohortState().SerializedState);
            if (inTown) {
                // Native LoadGameLevelStores -> SetupTownStores -> SpawnWitch, once at this load.
                var expected = AuthoritativeCathedralThemeItemGenerator.SpawnWitch(saved.RandomState, 10,
                    source.Simulation.WorldState.NativeItemRuntime!.Profile.ItemCatalog, DiabloGameMode.SinglePlayer,
                    new(MaximumManaBase: hero.BaseManaMaximum, MaximumLifeBase: hero.BaseLifeMaximum));
                Assert.Equal(expected.FinalRandomState, loaded.RandomState);
                var personal = loaded.Stores.Single(row => row.StoreId == 2).PersonalStocks!.Single();
                Assert.Equal(10, personal.GenerationLevel);
                var items = source.Simulation.WorldState.NativeItemRuntime!;
                var offers = expected.Items.Select((raw, index) => {
                    var projected = items.ProjectNativeItem(index, 0, raw.Seed, (uint)raw.IdentifiedValue, raw,
                        items.GetContentBinding(raw.ItemIndex), items.Profile.ContentInventoryDimensions);
                    return new StoreItem((uint)index, projected.ItemSeed, projected.Price, projected.State);
                }).ToArray();
                Assert.Equal(offers, personal.Items);
                Assert.Contains(personal.Items, item => item.StoreSlot == finite.StoreSlot);
                Assert.Null(Assert.Single(loaded.Participants).Player.ActiveStoreId);
                var stale = saved.Stores.Single(row => row.StoreId == 2).PersonalStocks!.Single().Items.First(old => old.StoreSlot >= 3
                    && personal.Items.Any(current => current.StoreSlot == old.StoreSlot && current.Price <= hero.Gold
                        && (current.ItemSeed, current.Price) != (old.ItemSeed, old.Price)));
                var purchase = new Devilution.Protocol.V1.Command { ClientSequence = 1, RequestedTick = saved.Tick,
                    PurchaseRequested = new() { StoreId = 2, StoreSlot = stale.StoreSlot, OfferId = stale.OfferId } };
                var refused = commands.Process(session, purchase, saved.Tick);
                Assert.Equal(Devilution.Protocol.V1.CommandStatus.Rejected, refused.Status);
                Assert.Equal(Devilution.Protocol.V1.CommandRejectReason.NotAllowed, refused.RejectReason);
                var afterRefusal = codec.Deserialize(selected.CaptureCohortState().SerializedState);
                Assert.Equal(loaded.Participants.Single().Player.Gold, afterRefusal.Participants.Single().Player.Gold);
                Assert.Equal(loaded.RandomState, afterRefusal.RandomState);
                // A fresh session cannot revive a refused purchase; the ledger keeps its original result.
                var reopen = new Devilution.Protocol.V1.Command { ClientSequence = 3, RequestedTick = saved.Tick };
                if (olderSave) reopen.TalkToTownerRequested = new() { TownerId = 6 };
                else reopen.OpenStoreRequested = new() { StoreId = 2 };
                Assert.Equal(Devilution.Protocol.V1.CommandStatus.Accepted, commands.Process(session, reopen, saved.Tick).Status);
                // An older purchase that has never reached the ledger cannot borrow this new session either.
                var delayed = purchase.Clone(); delayed.ClientSequence = 2;
                var delayedReceipt = commands.Process(session, delayed, saved.Tick);
                Assert.Equal(Devilution.Protocol.V1.CommandStatus.Rejected, delayedReceipt.Status);
                Assert.Equal(Devilution.Protocol.V1.CommandRejectReason.NotAllowed, delayedReceipt.RejectReason);
                // Replay can queue the new open before the stale buy: its later sequence must not retarget stock.
                var queuedAfterReopen = purchase.Clone(); queuedAfterReopen.ClientSequence = 4;
                var queuedReceipt = commands.Process(session, queuedAfterReopen, saved.Tick);
                Assert.Equal(Devilution.Protocol.V1.CommandStatus.Rejected, queuedReceipt.Status);
                Assert.Equal(Devilution.Protocol.V1.CommandRejectReason.NotAllowed, queuedReceipt.RejectReason);
                Assert.Equal(afterRefusal.RandomState, codec.Deserialize(selected.CaptureCohortState().SerializedState).RandomState);
                Assert.Equal(afterRefusal.Participants.Single().Player.Gold, codec.Deserialize(selected.CaptureCohortState().SerializedState).Participants.Single().Player.Gold);
                var duplicate = commands.Process(session, purchase, saved.Tick);
                Assert.Equal(Devilution.Protocol.V1.CommandStatus.Duplicate, duplicate.Status);
                Assert.Equal(Devilution.Protocol.V1.CommandRejectReason.NotAllowed, duplicate.RejectReason);
            } else {
                Assert.Equal(saved.RandomState, loaded.RandomState);
                Assert.DoesNotContain(loaded.Stores.Single(row => row.StoreId == 2).PersonalStocks!.Single().Items,
                    item => item.StoreSlot == finite.StoreSlot);
            }
            var afterLoad = selected.CaptureCohortState().SerializedState;
            for (var i = 0; i < 3; i++) _ = selected.CreateSnapshot(session, hero.EntityId, saved.Tick);
            if (inTown) {
                Assert.True(selected.Execute(session, new() { OpenStoreRequested = new() { StoreId = 2 } }, saved.Tick).Succeeded);
                Assert.True(selected.Execute(session, new() { CloseStoreRequested = new() }, saved.Tick).Succeeded);
            }
            var afterOpen = codec.Deserialize(selected.CaptureCohortState().SerializedState);
            Assert.Equal(loaded.RandomState, afterOpen.RandomState);
            Assert.Equal(codec.Deserialize(afterLoad).Stores.Single(row => row.StoreId == 2).PersonalStocks!.Single().Items,
                afterOpen.Stores.Single(row => row.StoreId == 2).PersonalStocks!.Single().Items);
        } finally { Directory.Delete(root, true); }
    }

    private sealed class FixedClock(ulong tick) : IAuthoritativeClock
    {
        public ulong CurrentTick => tick;
    }
}
