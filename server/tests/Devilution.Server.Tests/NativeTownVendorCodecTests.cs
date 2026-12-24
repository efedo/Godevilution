using Devilution.Diablo;
using Devilution.Server.Protocol;
using Devilution.Server.Stores;
using Devilution.Tests;
using Xunit;

namespace Devilution.Server.Tests;

/** Wirt's offer and Griswold's premium items in saves and snapshots of a native Town host. */
public sealed class NativeTownVendorCodecTests
{
    private const string Session = "vendor-codec";

    [Fact]
    public void TownEntryCreatesBothStocksWhichRoundTripAndReachTheSmithSnapshot()
    {
        var activation = CavesRunTestFixture.Activate(legacy: true);
        var simulation = activation.Simulation;
        var runtime = simulation.CreateRuntime(activation.PlayerLoadouts.CreateTemplate(Session, 0, null, null, null, 0, 75, 68));
        runtime.Write(Session, player => player.EntityId = 0x70000001);
        var hero = runtime.Read(Session, player => player);
        simulation.AdvanceTick(1, [hero]);

        var codec = new DiabloCohortCodec();
        var text = codec.Serialize(simulation.CaptureCohortState(runtime));
        var stores = codec.Deserialize(text).Stores;
        var premium = Assert.Single(stores.Single(row => row.Role == AuthoritativeStoreRole.Smith).PremiumStocks!);
        Assert.Equal(6, premium.Items.Count);
        var boy = Assert.Single(stores.Single(row => row.Role == AuthoritativeStoreRole.Wirt).PersonalStocks!);
        Assert.Single(boy.Items);
        Assert.Equal(text, codec.Serialize(codec.Deserialize(text)));

        var smith = stores.Single(row => row.Role == AuthoritativeStoreRole.Smith).StoreId;
        hero.ActiveStoreId = smith;
        var snapshot = DiabloProtocolMapper.ToProtocolSnapshot(simulation.CapturePresentationSnapshot(hero, 1));
        Assert.Equal(premium.Items.Select(item => (item.StoreSlot, item.Price)),
            snapshot.ActiveStore.PremiumItems.Select(item => (item.StoreSlot, item.Price)));
        Assert.All(snapshot.ActiveStore.PremiumItems, item => Assert.True(item.HasOfferId));
        Assert.Empty(DiabloProtocolMapper.ToProtocolSnapshot(simulation.CaptureSnapshot(hero, 1)).ActiveStore.PremiumItems);

        // Wirt's item stays out of the presentation until the look is paid; the persisted store keeps it.
        var wirt = stores.Single(row => row.Role == AuthoritativeStoreRole.Wirt).StoreId;
        hero.ActiveStoreId = wirt;
        var withheld = DiabloProtocolMapper.ToProtocolSnapshot(simulation.CapturePresentationSnapshot(hero, 1)).ActiveStore;
        Assert.True(withheld.ItemWithheld);
        Assert.Empty(withheld.Items);
        Assert.Single(simulation.CaptureSnapshot(hero, 1).ActiveStore!.Items);
    }

    [Fact]
    public void ASavedPaidLookRequiresAnOpenStore()
    {
        var activation = CavesRunTestFixture.Activate(legacy: true);
        var simulation = activation.Simulation;
        var runtime = simulation.CreateRuntime(activation.PlayerLoadouts.CreateTemplate(Session, 0, null, null, null, 0, 75, 68));
        runtime.Write(Session, player => player.EntityId = 0x70000001);
        simulation.AdvanceTick(1, [runtime.Read(Session, player => player)]);
        var codec = new DiabloCohortCodec();
        var text = codec.Serialize(simulation.CaptureCohortState(runtime));
        var tampered = text.Replace("\"ActiveStoreId\":null", "\"ActiveStoreId\":null,\"StoreLookPaid\":true", StringComparison.Ordinal);
        Assert.NotEqual(text, tampered);
        Assert.ThrowsAny<Exception>(() => DiabloSimulationFactory.Instance.CreateCohortCandidate(activation.TrustedOptions!, codec.Deserialize(tampered)));
    }
}
