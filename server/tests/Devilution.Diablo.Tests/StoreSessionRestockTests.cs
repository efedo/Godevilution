using Devilution.Diablo;
using Devilution.Engine;
using Xunit;

namespace Devilution.Diablo.Tests;

public sealed class StoreSessionRestockTests
{
    public static IEnumerable<object[]> Replacements()
        => Enum.GetValues<AuthoritativeStoreRole>().SelectMany(role => new[] { new object[] { role, false }, new object[] { role, true } });

    [Theory]
    [MemberData(nameof(Replacements))]
    public void ReplacementInvalidatesEveryOpenSessionBeforeAQueuedPurchaseCanSelectTheNewOffer(AuthoritativeStoreRole role, bool restore)
    {
        var catalog = new StoreCatalog();
        catalog.AddStore(3, [new(0, 11, 20)], role);
        catalog.AddStore(4, [new(0, 44, 30)]);
        var random = new DiabloRandom(2588);
        var processor = new DiabloStoreCommandProcessor(catalog, random: random);
        var a = Player(1); var b = Player(2); var other = Player(3);
        Assert.True(processor.Execute(a, new DiabloOpenStoreIntent(3), 0).Succeeded);
        Assert.True(processor.Execute(b, new DiabloOpenStoreIntent(3), 0).Succeeded);
        Assert.True(processor.Execute(other, new DiabloOpenStoreIntent(4), 0).Succeeded);
        var stock = new StoreItem[] { new(0, 99, 120) };
        if (restore)
            catalog.RestoreAll(catalog.CaptureAll().Select(row => row.StoreId == 3 ? row with { Items = stock } : row).ToArray());
        else
            catalog.ReplaceStore(3, stock);
        Assert.Null(a.ActiveStoreId); Assert.Null(b.ActiveStoreId);
        Assert.Equal(restore ? null : (uint?)4, other.ActiveStoreId);
        var beforeRandom = random.State;
        foreach (var player in new[] { a, b }) {
            Assert.Equal(DiabloRuleFailure.NotAllowed, processor.Execute(player, new DiabloPurchaseIntent(3, 0), 1).Failure);
            Assert.Equal(1000U, player.Gold); Assert.Empty(player.Inventory);
        }
        Assert.Equal(beforeRandom, random.State);
        Assert.Equal(stock, catalog.GetItems(3));
        Assert.True(processor.Execute(a, new DiabloOpenStoreIntent(3), 2).Succeeded);
        Assert.True(processor.Execute(a, new DiabloPurchaseIntent(3, 0), 3).Succeeded);
        Assert.Equal(880U, a.Gold); Assert.Equal(99U, Assert.Single(a.Inventory).ItemSeed);
    }

    [Fact]
    public void FinitePurchasesDoNotInvalidateOtherOffersOrOtherCustomers()
    {
        var catalog = new StoreCatalog(); catalog.AddStore(3, [new(0, 11, 20), new(1, 22, 30)]);
        var p = new DiabloStoreCommandProcessor(catalog);
        var a = Player(1); var b = Player(2);
        Assert.True(p.Execute(a, new DiabloOpenStoreIntent(3), 0).Succeeded);
        Assert.True(p.Execute(b, new DiabloOpenStoreIntent(3), 0).Succeeded);
        Assert.True(p.Execute(a, new DiabloPurchaseIntent(3, 0), 1).Succeeded);
        Assert.Equal(3U, a.ActiveStoreId); Assert.Equal(3U, b.ActiveStoreId);
        Assert.True(p.Execute(b, new DiabloPurchaseIntent(3, 1), 2).Succeeded);
    }

    [Theory]
    [InlineData(false)] [InlineData(true)]
    public void InvalidReplacementDoesNotInvalidateAnOpenSession(bool restore)
    {
        var catalog = new StoreCatalog(); catalog.AddStore(3, [new(0, 11, 20)]);
        var p = new DiabloStoreCommandProcessor(catalog); var hero = Player(1);
        Assert.True(p.Execute(hero, new DiabloOpenStoreIntent(3), 0).Succeeded);
        var invalid = new StoreItem[] { new(0, 22, 30), new(0, 33, 40) };
        if (restore) Assert.Throws<InvalidDataException>(() => catalog.RestoreAll([new(3, AuthoritativeStoreRole.Generic, invalid)]));
        else Assert.Throws<ArgumentException>(() => catalog.ReplaceStore(3, invalid));
        Assert.Equal(3U, hero.ActiveStoreId);
        Assert.True(p.Execute(hero, new DiabloPurchaseIntent(3, 0), 1).Succeeded);
        Assert.Equal(11U, Assert.Single(hero.Inventory).ItemSeed);
    }

    [Fact]
    public void RestoredSessionsBindToTheirStockWithoutChangingCheckpointBytes()
    {
        var catalog = new StoreCatalog(); catalog.AddStore(3, [new(0, 11, 20)]);
        var options = new DiabloSimulationOptions(catalog, new DiabloStoreRules());
        var simulation = DiabloSimulationFactory.Instance.Create(options);
        var runtime = simulation.CreateRuntime(DiabloPlayerTemplate.CreateDefault(1000, 100, 0, 0));
        runtime.AddParticipant("a", Player(1)); runtime.AddParticipant("b", Player(2));
        var a = runtime.Read("a", player => player); var b = runtime.Read("b", player => player);
        Assert.True(simulation.Execute(a, new DiabloOpenStoreIntent(3), 0).Succeeded);
        Assert.True(simulation.Execute(b, new DiabloOpenStoreIntent(3), 0).Succeeded);
        var savedA = simulation.CaptureSnapshot(a, 0); var savedB = simulation.CaptureSnapshot(b, 0);
        var cohort = simulation.CaptureCohortState(runtime);
        var candidate = DiabloSimulation.CreateCohortCandidate(options, cohort);
        var restored = candidate.CreateRuntime();
        Assert.Equal(System.Text.Json.JsonSerializer.Serialize(cohort),
            System.Text.Json.JsonSerializer.Serialize(candidate.Simulation.CaptureCohortState(restored)));
        a = restored.Read("a", player => player); b = restored.Read("b", player => player);
        // Importing one saved session replaces shared stock and invalidates the other customer's old menu.
        candidate.Simulation.RestoreSnapshot(a, savedA);
        Assert.Equal(3U, a.ActiveStoreId); Assert.Null(b.ActiveStoreId);
        candidate.Simulation.RestoreSnapshot(b, savedB);
        Assert.Null(a.ActiveStoreId); Assert.Equal(3U, b.ActiveStoreId);
    }

    private static AuthoritativePlayerState Player(uint id)
        => new(1000, 0, 0, 0, 100, new(new(10, 10), new(10, 10), new(10, 10), new(10, 10)),
            [], [], [], 0, 0, 100, 1, 0, 0) { EntityId = id };
}
