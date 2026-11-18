using Devilution.Client.Acceptance;
using Devilution.Protocol.V1;
using Xunit;

namespace Devilution.Client.Protocol.Tests;

public sealed class NativeTownPortalRetreatTests
{
    [Fact]
    public void AdriaSelectionUsesTheNativeScrollIdentityRatherThanANameOrUnrelatedSpell()
    {
        var wrong = Scroll(); wrong.SpellId = 1;
        var offers = new[] { new StoreItemSnapshot { State = wrong, Price = 50 }, new StoreItemSnapshot { State = Scroll(), Price = 200 } };
        Assert.Equal(-1, NativeTownPortalRetreat.Offer(offers, 199));
        Assert.Equal(1, NativeTownPortalRetreat.Offer(offers, 200));
        var scene = Scene(); scene.Players[0].MemorizedSpells.Add(new PlayerSpellLevelSnapshot { SpellId = 39, Level = 1 });
        Assert.Equal(CastSourceKind.ConsumableItem, AuthoritativeSpellSourceSelector.GetSources(scene)[NativeTownPortalRetreat.SourceIndex(scene)].Kind);
    }

    [Theory]
    [InlineData(false)] [InlineData(true)]
    public void ABoxedPlayerCanStillCastAtTheirOwnTileForTheNativePlacementSearch(bool boxed)
    {
        var scene = Scene(); var player = scene.Players.Single(); player.PositionX = 20; player.PositionY = 30;
        scene.LevelGeometry.Add(new LevelGeometrySnapshot { LevelId = 14, Width = 112, Height = 112 });
        if (boxed) for (var y = 29; y <= 31; y++) for (var x = 19; x <= 21; x++)
            if (x != 20 || y != 30) scene.Monsters.Add(new MonsterSnapshot { EntityId = (uint)(y * 112 + x), LevelId = 14, Alive = true, PositionX = x, PositionY = y });
        Assert.Equal((20, boxed ? 30 : 29), NativeTownPortalRetreat.CastTarget(scene));
    }

    [Fact]
    public async Task InterruptedCastRetriesTheRetainedScrollThenRestocksAndReturnsThroughTheSamePortal()
    {
        var scene = Scene(); var calls = new List<string>(); var attempts = 0; var checks = 0;
        Task Safety() { checks++; new NativeJourneySafety().Observe(scene, false, true); return Task.CompletedTask; }
        var result = await NativeTownPortalRetreat.RoundTripAsync(() => scene, Safety, () => {
            calls.Add("cast"); attempts++;
            if (attempts == 1) { scene.Players[0].CombatMode = PlayerCombatMode.GotHit; return Task.CompletedTask; }
            scene.Players[0].Inventory.Clear(); scene.Players[0].CombatMode = PlayerCombatMode.Stand; scene.Portals.Add(Portal()); return Task.CompletedTask;
        }, portal => {
            Assert.Equal(7U, portal.PortalId); calls.Add(scene.Players[0].LevelId == 0 ? "return" : "enter");
            scene.Players[0].LevelId = scene.Players[0].LevelId == 0 ? 14U : 0U;
            if (scene.Players[0].LevelId == 14) scene.Portals.Clear(); return Task.CompletedTask;
        }, () => { calls.Add("restock"); scene.Players[0].Life = 15488; return Task.CompletedTask; });
        Assert.True(result); Assert.Equal(new[] { "cast", "cast", "enter", "restock", "return" }, calls);
        Assert.True(checks >= 6); Assert.Equal(14U, scene.Players[0].LevelId); Assert.Empty(scene.Portals);
    }

    [Fact]
    public async Task ExistingOwnedPortalIsPreferredEvenWithoutAnotherScroll()
    {
        var scene = Scene(); scene.Players[0].Inventory.Clear(); scene.Portals.Add(Portal());
        var result = await NativeTownPortalRetreat.EscapeAsync(() => scene, () => Task.CompletedTask,
            () => throw new Exception("Do not recast an already open owned portal"), portal => { scene.Players[0].LevelId = 0; return Task.CompletedTask; });
        Assert.Equal(7U, result!.PortalId);
    }

    [Fact]
    public async Task AFarOwnedPortalIsRecastLocallyRatherThanWalkingBackThroughAPack()
    {
        var scene = Scene(); var old = Portal(); old.SourcePositionX = 100; old.SourcePositionY = 100; scene.Portals.Add(old);
        var casts = 0;
        var result = await NativeTownPortalRetreat.EscapeAsync(() => scene, () => Task.CompletedTask, () => {
            casts++; scene.Portals.Clear(); var local = Portal(); local.PortalId = 8; scene.Portals.Add(local);
            scene.Players[0].Inventory.Clear(); return Task.CompletedTask;
        }, portal => { Assert.Equal(8U, portal.PortalId); scene.Players[0].LevelId = 0; return Task.CompletedTask; });
        Assert.Equal(1, casts); Assert.Equal(8U, result!.PortalId);
    }

    [Fact]
    public async Task OtherPlayersOrOtherFloorsPortalsDoNotBecomeOurReturnRoute()
    {
        var scene = Scene(); scene.Players[0].Inventory.Clear();
        var other = Portal(); other.OwnerEntityId = 2; scene.Portals.Add(other);
        var old = Portal(); old.SourceLevelId = 13; old.PortalId = 8; scene.Portals.Add(old);
        Assert.Null(await NativeTownPortalRetreat.EscapeAsync(() => scene, () => Task.CompletedTask,
            () => throw new Exception("No scroll"), _ => throw new Exception("Wrong portal")));
    }

    [Fact]
    public async Task CastingThatRemainsImpossibleHasABoundedCheckedWalkingFallback()
    {
        var scene = Scene(); var attempts = 0; var checks = 0;
        Assert.Null(await NativeTownPortalRetreat.EscapeAsync(() => scene, () => { checks++; return Task.CompletedTask; },
            () => { attempts++; scene.Players[0].CombatMode = PlayerCombatMode.GotHit; return Task.CompletedTask; },
            _ => throw new Exception("No portal was published")));
        Assert.Equal(NativeTownPortalRetreat.CastAttempts, attempts); Assert.Equal(attempts + 1, checks);
        Assert.Equal(1, NativeTownPortalRetreat.Scrolls(scene.Players[0]));
    }

    [Fact]
    public async Task RestockLosingTheOwnedPortalFailsInsteadOfReturningByAnUnrelatedRoute()
    {
        var scene = Scene(); scene.Portals.Add(Portal());
        var failure = await Assert.ThrowsAsync<InvalidOperationException>(() => NativeTownPortalRetreat.RoundTripAsync(() => scene,
            () => Task.CompletedTask, () => Task.CompletedTask, _ => { scene.Players[0].LevelId = 0; return Task.CompletedTask; },
            () => { scene.Portals.Clear(); return Task.CompletedTask; }));
        Assert.Contains("exact owned Town Portal return", failure.Message);
    }

    [Fact]
    public async Task HealingAndDeathChecksAreNotSuppressedByThePortalDriver()
    {
        var scene = Scene(); var safety = new NativeJourneySafety(); var checks = 0;
        var failure = await Assert.ThrowsAsync<InvalidOperationException>(() => NativeTownPortalRetreat.EscapeAsync(() => scene, () => {
            checks++; if (checks == 2) scene.Players[0].Life = 0;
            safety.Observe(scene, false, true); return Task.CompletedTask;
        }, () => Task.CompletedTask, _ => Task.CompletedTask));
        Assert.Contains("the character died", failure.Message); Assert.Equal(2, checks);
    }

    [Fact]
    public async Task PortalRestockKeepsTheExistingCumulativeNoProgressLimitAndDoesNotWalkToTown()
    {
        var recovery = new NativeCavesCombatRecovery(); var trips = 0;
        Task Trip() => recovery.RestockAsync(14, (_, _) => throw new Exception("No walking retreat"),
            () => throw new Exception("The portal round trip owns the real shop callback"), portalRestock: () => { trips++; return Task.FromResult(true); });
        await Trip(); await Trip();
        Assert.Contains("two retreat/restock trips", (await Assert.ThrowsAsync<InvalidOperationException>(Trip)).Message);
        Assert.Equal(2, trips);
    }

    [Fact]
    public async Task NoScrollWalkingFallbackRestocksAndRetainsItsOriginalReturnRoute()
    {
        var recovery = new NativeCavesCombatRecovery(); var visits = new List<uint>(); var shop = 0;
        await recovery.RestockAsync(14, (level, _) => { visits.Add(level); return Task.CompletedTask; },
            () => { shop++; return Task.CompletedTask; }, portalRestock: () => Task.FromResult(false));
        Assert.Equal(new uint[] { 13, 0, 13, 14 }, visits); Assert.Equal(1, shop);
    }

    private static ItemStateSnapshot Scroll() => new() { StableItemId = 2127, ItemIndex = 27, SpellId = 39,
        SpellSourceKind = ItemSpellSourceKind.ConsumableItem, InventoryWidth = 1, InventoryHeight = 1 };
    private static Snapshot Scene() => new() { Tick = 23000, Players = { new PlayerSnapshot { EntityId = 1, LevelId = 14,
        Life = 15488, LifeMaximum = 15488, PositionX = 20, PositionY = 67, Inventory = { new ItemSnapshot { ItemSeed = 7, State = Scroll() } } } } };
    private static PortalSnapshot Portal() => new() { PortalId = 7, OwnerEntityId = 1, SourceLevelId = 14, SourcePositionX = 20,
        SourcePositionY = 67, DestinationLevelId = 0, DestinationPositionX = 60, DestinationPositionY = 41, RemainingTicks = 100, Bidirectional = true };
}
