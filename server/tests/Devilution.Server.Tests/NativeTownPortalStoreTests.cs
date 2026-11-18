using Devilution.Client.Protocol;
using Devilution.Diablo;
using Devilution.Protocol.V1;
using Devilution.Server.Gameplay;
using Devilution.Server.Host;
using Devilution.Server.Protocol;
using Devilution.Server.Stores;
using Google.Protobuf;
using Devilution.Tests;
using Xunit;

namespace Devilution.Server.Tests;

public sealed class NativeTownPortalStoreTests
{
    [Fact]
    public void FiveQuotedAdriaScrollsPublishAsRealCastSourcesAndSurviveFreshHostRestore()
    {
        var source = CavesRunTestFixture.Activate();
        const string session = "portal-supplies";
        var runtime = source.Simulation.CreateRuntime(source.PlayerLoadouts.CreateTemplate(session, 0, 2000, null, null,
            0, startingPositionX: 79, startingPositionY: 20));
        runtime.Write(session, player => player.EntityId = 17);
        var hero = runtime.Read(session, player => player);
        Assert.True(source.Simulation.Execute(hero, new DiabloTalkToTownerIntent(6), 1, [hero]).Succeeded);
        var model = new AuthoritativeClientModel();
        Snapshot Publish(ulong tick)
        {
            var wire = DiabloProtocolMapper.ToProtocolSnapshot(source.Simulation.CapturePresentationSnapshot(hero, tick),
                items: source.Simulation.Items!, spells: source.Simulation.Spells);
            AuthoritativeSnapshotValidator.Validate(wire);
            model.Apply(new AuthoritativeClientMessage(Snapshot: Snapshot.Parser.ParseFrom(wire.ToByteArray())));
            return model.Snapshot!;
        }
        for (ulong tick = 2; tick <= 6; tick++) {
            var offer = Assert.Single(Publish(tick).ActiveStore.Items, item => item.State.ItemIndex == 27);
            Assert.NotEmpty(offer.OfferId); Assert.Equal(200U, offer.Price);
            Assert.Equal(ItemSpellSourceKind.ConsumableItem, offer.State.SpellSourceKind); Assert.Equal(39, offer.State.SpellId);
            Assert.True(source.Simulation.Execute(hero, new DiabloPurchaseIntent(2, offer.StoreSlot) { ExpectedOfferId = offer.OfferId }, tick).Succeeded);
        }
        var purchased = Publish(7);
        var sources = AuthoritativeSpellSourceSelector.GetSources(purchased).Where(item => item.SpellId == 39 && item.Kind == CastSourceKind.ConsumableItem).ToArray();
        Assert.Equal(5, sources.Length); Assert.Equal(1000U, hero.Gold);
        Assert.Equal(5, hero.Inventory.Where(item => item.State.SpellId == 39).Select(item => item.ItemSeed)
            .Concat(hero.Belt.Where(item => item.State.SpellId == 39).Select(item => item.ItemSeed)).Distinct().Count());
        Assert.All(sources, item => Assert.True(item.SourceItem!.Location is PlayerItemLocation.Inventory or PlayerItemLocation.Belt));
        var state = source.Simulation.CaptureCohortState(runtime);
        var bytes = new DiabloCohortCodec().Serialize(state);
        var module = new AuthoritativeModuleCohortState("devilution.diablo", 1, state.Tick, [new(session, hero.EntityId)], bytes);
        var fresh = CavesRunTestFixture.Activate();
        var host = new StoreSimulationExecutor(fresh, (id, _) => fresh.PlayerLoadouts.CreateTemplate(id, 0, null, null, null, 0));
        using (var prepared = host.PrepareCohortRestore(module)) host.CommitCohortRestore(prepared);
        Assert.Equal(bytes, host.CaptureCohortState().SerializedState);
        var restored = host.CreateSnapshot(session, hero.EntityId, state.Tick);
        AuthoritativeSnapshotValidator.Validate(restored);
        model = new AuthoritativeClientModel(); model.Apply(new AuthoritativeClientMessage(Snapshot: Snapshot.Parser.ParseFrom(restored.ToByteArray())));
        Assert.Equal(5, AuthoritativeSpellSourceSelector.GetSources(model.Snapshot).Count(item => item.SpellId == 39 && item.Kind == CastSourceKind.ConsumableItem));
    }
}
