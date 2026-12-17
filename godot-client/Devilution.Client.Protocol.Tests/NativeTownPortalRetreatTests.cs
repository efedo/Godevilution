using Devilution.Client.Acceptance;
using Devilution.Client.Protocol;
using Devilution.Protocol.V1;
using Xunit;

namespace Devilution.Client.Protocol.Tests;

public sealed class NativeTownPortalRetreatTests
{
    [Theory]
    [InlineData(false, 12U)] [InlineData(true, 12U)] [InlineData(true, 0U)]
    public void NativePortalCastAvoidsBothOccupiedMonsterCellsIncludingItsMovingDestination(bool moving, uint level)
    {
        var scene = Scene(); var player = scene.Players[0]; player.LevelId = 12; player.PositionX = 67; player.PositionY = 19;
        scene.LevelGeometry.Add(new LevelGeometrySnapshot { LevelId = 12, Width = 112, Height = 112 });
        // The synthetic entrance leaves south (67,20) as the first clear adjacent cast tile.
        scene.LevelGeometry[0].BlockedCells.Add(new[] { 18 * 112 + 67, 19 * 112 + 66, 19 * 112 + 68 });
        var monster = new MonsterSnapshot { EntityId = 151719956, LevelId = level, Alive = true,
            PositionX = 67, PositionY = 21, Moving = moving, FuturePositionX = 67, FuturePositionY = 20 };
        scene.Monsters.Add(monster);
        var target = NativeTownPortalRetreat.CastTarget(scene);
        Assert.Equal(!moving, target == (67, 20));
        Assert.Null(AuthoritativeTargetSelector.SelectCombatTarget(scene, player.EntityId, target.X, target.Y));
    }

    [Fact]
    public void RemotePlayersCannotTurnTheReadiedPortalIntoARightClickAttack()
    {
        var scene = Scene(); var player = scene.Players[0]; player.LevelId = 12; player.PositionX = 67; player.PositionY = 19;
        scene.LevelGeometry.Add(new LevelGeometrySnapshot { LevelId = 12, Width = 112, Height = 112 });
        // The synthetic entrance leaves south (67,20) as the first clear adjacent cast tile.
        scene.LevelGeometry[0].BlockedCells.Add(new[] { 18 * 112 + 67, 19 * 112 + 66, 19 * 112 + 68 });
        scene.Players.Add(new PlayerSnapshot { EntityId = 2, LevelId = 12, Life = 64, PositionX = 67, PositionY = 21,
            CurrentAction = new() { Kind = PlayerActionKind.Move, DirectionY = -1 } });
        var target = NativeTownPortalRetreat.CastTarget(scene);
        Assert.NotEqual((67, 20), target);
        Assert.Null(AuthoritativeTargetSelector.SelectCombatTarget(scene, player.EntityId, target.X, target.Y));
    }

    [Fact]
    public async Task AMonsterEnteringTheCastTileDuringPreparationIsReplannedBeforeTheActualPress()
    {
        var scene = Scene(); var player = scene.Players[0]; player.LevelId = 12; player.PositionX = 67; player.PositionY = 19;
        scene.LevelGeometry.Add(new LevelGeometrySnapshot { LevelId = 12, Width = 112, Height = 112 });
        // The synthetic entrance leaves south (67,20) as the first clear adjacent cast tile.
        scene.LevelGeometry[0].BlockedCells.Add(new[] { 18 * 112 + 67, 19 * 112 + 66, 19 * 112 + 68 });
        var monster = new MonsterSnapshot { EntityId = 151719956, LevelId = 12, Alive = true, PositionX = 68, PositionY = 21 };
        scene.Monsters.Add(monster); Command? queued = null;
        Assert.Equal((67, 20), NativeTownPortalRetreat.CastTarget(scene));
        var target = await NativeTownPortalRetreat.PressCastAsync(() => scene, () => {
            scene.Tick++; monster.PositionX = 67; monster.PositionY = 20;
            return Task.CompletedTask;
        }, (x, y) => {
            // Main's normal right-click routing attacks an occupied tile before consulting the readied spell.
            queued = AuthoritativeTargetSelector.SelectCombatTarget(scene, player.EntityId, x, y) is { } actor
                ? new() { AttackRequested = new() { TargetEntityId = actor } }
                : new() { CastRequested = new() { SpellId = NativeTownPortalRetreat.SpellId, Source = CastSourceKind.ConsumableItem, TargetX = x, TargetY = y } };
        });
        Assert.NotEqual((67, 20), target);
        Assert.Equal(Command.IntentOneofCase.CastRequested, queued!.IntentCase);
        Assert.Equal(39U, queued.CastRequested.SpellId); Assert.Equal(CastSourceKind.ConsumableItem, queued.CastRequested.Source);
        Assert.Equal(1, NativeTownPortalRetreat.Scrolls(player)); // Only the server may consume the scroll.
    }

    [Theory]
    [InlineData(false)] [InlineData(true)]
    public async Task PortalEntryChoosesTheExactDestinationInsteadOfPickingUpLootUnderIt(bool startOnPortal)
    {
        // 28aj Hell: move 541 reaches (50,23); a normal click there queues pickup
        // 542 for 1073741849, while the owned L16 portal remains open underneath.
        var scene = Scene(); var player = scene.Players[0]; player.LevelId = 16;
        player.PositionX = 50; player.PositionY = startOnPortal ? 23 : 24;
        var portal = Portal(); portal.PortalId = 536870912; portal.SourceLevelId = 16;
        portal.SourcePositionX = 50; portal.SourcePositionY = 23; scene.Portals.Add(portal);
        scene.WorldItems.Add(new WorldItemSnapshot { EntityId = 1073741849, LevelId = 16, PositionX = 50, PositionY = 23 });
        var other = portal.Clone(); other.PortalId++; other.SourcePositionX++; scene.Portals.Add(other);
        Command? queued = null; var movements = 0; var selections = 0;
        Task WorldClick(int x, int y, bool walk) {
            if (walk) {
                movements++; player.PositionX = x; player.PositionY = y;
                queued = new() { MoveRequested = new() { TargetCell = true, TargetX = x, TargetY = y } };
            } else queued = new() { PickupWorldItemRequested = new() { ItemEntityId = scene.WorldItems[0].EntityId } };
            return Task.CompletedTask;
        }
        Task SelectDestination(string key) {
            selections++;
            var target = AuthoritativeWorldDestinationSelector.GetDestinations(scene).Single(value => value.Key == key);
            var travel = new AuthoritativeInteractionTravel();
            travel.Start(scene, target.X, target.Y, target.CreateInteraction(), true);
            queued = travel.Next(scene, null, true, 0,
                AuthoritativeWorldDestinationSelector.IsPresent(scene, target.X, target.Y, target.CreateInteraction()),
                AuthoritativeInteractionRange.IsAtPortalEndpoint(player, portal));
            return Task.CompletedTask;
        }
        if (!startOnPortal) {
            await NativeTownPortalRetreat.RequestEntryAsync(scene, portal, WorldClick, SelectDestination);
            Assert.NotNull(queued!.MoveRequested); queued = null;
        }
        await NativeTownPortalRetreat.RequestEntryAsync(scene, portal, WorldClick, SelectDestination);
        Assert.Equal(Command.IntentOneofCase.UsePortalRequested, queued!.IntentCase);
        Assert.Equal(portal.PortalId, queued.UsePortalRequested.PortalId);
        Assert.Equal(startOnPortal ? 0 : 1, movements); Assert.Equal(1, selections);
        Assert.Single(scene.WorldItems); // The opening must not be proved by a pickup.
    }

    [Theory]
    [InlineData("missing")] [InlineData("owner")] [InlineData("source")]
    [InlineData("endpoint")] [InlineData("expired")]
    public async Task EntryNeverSubstitutesAChangedPortalOrAnUnrelatedWorldClick(string change)
    {
        var scene = Scene(); var expected = Portal(); var current = expected.Clone(); scene.Portals.Add(current);
        switch (change) {
        case "missing": scene.Portals.Clear(); break;
        case "owner": current.OwnerEntityId++; break;
        case "source": current.SourceLevelId--; break;
        case "endpoint": current.SourcePositionY++; break;
        case "expired": current.RemainingTicks = 0; break;
        }
        var error = await Assert.ThrowsAsync<InvalidOperationException>(() => NativeTownPortalRetreat.RequestEntryAsync(
            scene, expected, (_, _, _) => throw new Exception("No world click may substitute for this portal"),
            _ => throw new Exception("No other declared portal may be selected")));
        Assert.Contains("portal", error.Message, StringComparison.OrdinalIgnoreCase);
    }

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

    [Theory]
    [InlineData(4U)] [InlineData(7U)] [InlineData(14U)]
    public async Task InterruptedCastRetriesTheRetainedScrollThenRestocksAndReturnsThroughTheSamePortal(uint level)
    {
        var scene = Scene(); scene.Players[0].LevelId = level;
        var calls = new List<string>(); var attempts = 0; var checks = 0;
        Task Safety() { checks++; new NativeJourneySafety().Observe(scene, false, true); return Task.CompletedTask; }
        var result = await NativeTownPortalRetreat.RoundTripAsync(() => scene, Safety, () => {
            calls.Add("cast"); attempts++;
            if (attempts == 1) { scene.Players[0].CombatMode = PlayerCombatMode.GotHit; return Task.CompletedTask; }
            scene.Players[0].Inventory.Clear(); scene.Players[0].CombatMode = PlayerCombatMode.Stand;
            var portal = Portal(); portal.SourceLevelId = level; scene.Portals.Add(portal);
            return Task.CompletedTask;
        }, portal => {
            Assert.Equal(7U, portal.PortalId); calls.Add(scene.Players[0].LevelId == 0 ? "return" : "enter");
            scene.Players[0].LevelId = scene.Players[0].LevelId == 0 ? level : 0U;
            if (scene.Players[0].LevelId == level) scene.Portals.Clear(); return Task.CompletedTask;
        }, () => { calls.Add("restock"); scene.Players[0].Life = 15488; return Task.CompletedTask; });
        Assert.True(result); Assert.Equal(new[] { "cast", "cast", "enter", "restock", "return" }, calls);
        Assert.True(checks >= 6); Assert.Equal(level, scene.Players[0].LevelId); Assert.Empty(scene.Portals);
    }

    [Theory]
    [InlineData(false, true)] [InlineData(true, true)] [InlineData(false, false)]
    public async Task RecordedShrineEscapeAcceptsAutomaticTownArrivalOnlyThroughItsPortal(bool alreadyOpen, bool exactEndpoint)
    {
        var scene = Scene(); var player = scene.Players.Single();
        (player.LevelId, player.PositionX, player.PositionY, player.Life, player.LifeMaximum) = (7U, 55, 55, 9261, 11648);
        var portal = Portal();
        (portal.PortalId, portal.SourceLevelId, portal.SourcePositionX, portal.SourcePositionY) =
            (536870912U, 7U, 55, exactEndpoint ? 55 : 54);
        if (alreadyOpen) scene.Portals.Add(portal);
        void Arrive() => (player.LevelId, player.PositionX, player.PositionY) = (0U, 58, 41);
        Task Safety() { if (alreadyOpen) Arrive(); return Task.CompletedTask; }
        Task Cast() {
            Assert.False(alreadyOpen); player.Inventory.Clear(); scene.Portals.Add(portal); Arrive();
            return Task.CompletedTask;
        }
        Task<PortalSnapshot?> Escape() => NativeTownPortalRetreat.EscapeAsync(() => scene, Safety, Cast,
            _ => throw new InvalidOperationException("Automatic arrival must not click the Town-side return."));
        if (exactEndpoint)
            Assert.Equal(portal.PortalId, (await Escape())!.PortalId);
        else
            Assert.Contains("before entering its portal", (await Assert.ThrowsAsync<InvalidOperationException>(Escape)).Message);
    }

    [Theory]
    [InlineData(2147483659U, 1)] [InlineData(2147483651U, 0)]
    public async Task LazarussLairEscapesByTownPortalButOtherSetLevelsDoNot(uint level, int expectedCasts)
    {
        // Native portal.cpp opens a Town Portal from a set level; the lair has no other exit before Lazarus dies.
        var scene = Scene(); scene.Players[0].LevelId = level;
        var casts = 0;
        var result = await NativeTownPortalRetreat.EscapeAsync(() => scene, () => Task.CompletedTask, () => {
            casts++; var local = Portal(); local.SourceLevelId = level; local.PortalId = 9; scene.Portals.Add(local);
            scene.Players[0].Inventory.Clear(); return Task.CompletedTask;
        }, portal => { scene.Players[0].LevelId = 0; return Task.CompletedTask; });
        Assert.Equal(expectedCasts, casts);
        Assert.Equal(expectedCasts == 1 ? 9U : null, result?.PortalId);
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

    [Theory]
    [InlineData(12U, false)] [InlineData(12U, true)]
    [InlineData(15U, false)] [InlineData(15U, true)]
    public async Task FinalPortalEscapeReachesTheWarpFloorWithoutInventingAClosedTownRoute(uint source, bool open)
    {
        // 28ai Caves: portal escape from L12 left all Town warps closed. Adria
        // restocking cannot unlock the L9 warp; only the native warp-up trip does.
        var scene = Scene(); scene.Players[0].LevelId = source; scene.Players[0].Gold = 10000;
        var owned = Portal(); owned.PortalId = 536870912; owned.SourceLevelId = source;
        scene.Portals.Add(owned);
        var depth = NativeDepthResumeEvidence.ReturnWarpDepth(source);
        scene.LevelGeometry.Add(new LevelGeometrySnapshot { LevelId = 0, WarpTriggers = {
            new WarpTriggerSnapshot { WarpId = 9, TargetLevelId = depth, Available = open },
        } });
        var trips = new List<uint>(); var returns = 0; var shops = 0;
        Task Enter(PortalSnapshot portal) {
            Assert.Equal(owned.PortalId, portal.PortalId);
            var player = scene.Players[0]; player.LevelId = player.LevelId == 0 ? source : 0;
            if (player.LevelId == source) { returns++; scene.Portals.Clear(); }
            return Task.CompletedTask;
        }
        var escaped = await NativeTownPortalRetreat.EscapeAsync(() => scene, () => Task.CompletedTask,
            () => throw new Exception("The exact portal is already open"), Enter);
        Assert.NotNull(escaped); Assert.Equal(0U, scene.Players[0].LevelId);
        shops++; scene.Players[0].Gold -= 200; scene.Players[0].Inventory.Add(new ItemSnapshot { State = Scroll() });
        NativeTownWarpJourney.Observation Observe() => new(scene.Players[0].LevelId,
            scene.LevelGeometry[0].WarpTriggers[0].Available, scene.Players[0].PositionX, scene.Players[0].PositionY);
        Task Travel(uint destination) {
            var player = scene.Players[0];
            if (player.LevelId == 0)
                _ = scene.LevelGeometry[0].WarpTriggers.Single(route => route.Available && route.TargetLevelId == destination);
            else if (destination == 0) {
                Assert.Equal(depth, player.LevelId); scene.LevelGeometry[0].WarpTriggers[0].Available = true;
                (player.PositionX, player.PositionY) = depth == 9 ? (18, 69) : (41, 81);
            } else Assert.Equal(player.LevelId - 1, destination);
            player.LevelId = destination; trips.Add(destination); return Task.CompletedTask;
        }
        await NativeTownWarpJourney.ReachFloorAsync(depth, Observe, Travel,
            () => NativeTownPortalRetreat.ReturnAsync(escaped, () => scene, () => Task.CompletedTask, Enter));
        Assert.Equal(depth, scene.Players[0].LevelId);
        Assert.Equal(open ? 0 : 1, returns); Assert.Equal(1, shops);
        Assert.Equal(open ? new[] { depth } : Enumerable.Range((int)depth, (int)(source - depth)).Reverse().Select(level => (uint)level), trips);
        var evidence = await NativeTownWarpJourney.RunAsync(depth, Observe, Travel);
        Assert.Equal(open, evidence.AlreadyOpenBefore); Assert.Equal(!open, evidence.OpenedDuringLeg);
        Assert.Equal(0U, scene.Players[0].LevelId);
    }

    [Theory]
    [InlineData("id")] [InlineData("owner")] [InlineData("floor")]
    [InlineData("source-cell")] [InlineData("town-cell")] [InlineData("expired")]
    public async Task AClosedWarpFallbackStillRequiresItsExactUnchangedOwnedPortal(string change)
    {
        var scene = Scene(); scene.Players[0].LevelId = 0;
        var escaped = Portal(); var current = escaped.Clone(); scene.Portals.Add(current);
        switch (change) {
        case "id": current.PortalId++; break;
        case "owner": current.OwnerEntityId++; break;
        case "floor": current.SourceLevelId--; break;
        case "source-cell": current.SourcePositionX++; break;
        case "town-cell": current.DestinationPositionY++; break;
        case "expired": current.RemainingTicks = 0; break;
        }
        var error = await Assert.ThrowsAsync<InvalidOperationException>(() => NativeTownPortalRetreat.ReturnAsync(
            escaped, () => scene, () => Task.CompletedTask, _ => throw new Exception("No unrelated portal entry")));
        Assert.Contains("exact owned Town Portal return", error.Message);
    }

    [Theory]
    [InlineData(false)] [InlineData(true)]
    public async Task TheFallbackReturnMustReachItsSourceAndCloseTheOwnersPortal(bool wrongFloor)
    {
        var scene = Scene(); scene.Players[0].LevelId = 0; scene.Portals.Add(Portal());
        var escaped = scene.Portals[0].Clone();
        var error = await Assert.ThrowsAsync<InvalidOperationException>(() => NativeTownPortalRetreat.ReturnAsync(
            escaped, () => scene, () => Task.CompletedTask, _ => {
                scene.Players[0].LevelId = wrongFloor ? 13U : 14U;
                if (wrongFloor) scene.Portals.Clear();
                return Task.CompletedTask;
            }));
        Assert.Contains("resume its source floor and close the portal", error.Message);
    }

    [Theory]
    [InlineData(432U, 1, -1)]
    [InlineData(550U, 1, 0)]
    [InlineData(432U, 0, 0)]
    public void SarcophagusRestockKeepsQuotedHealingMoneyBeforeBuyingASpareEscapeScroll(uint gold, int scrolls, int selected)
    {
        StoreItemSnapshot[] potions = [new() { Price = 50, State = new() { ItemActionKind = ItemActionKind.RestorePartialLife } }];
        StoreItemSnapshot[] offers = [new() { Price = 200, State = Scroll() }];
        var budget = NativeCavesHealingStock.ShallowRefillBudget(4, potions);

        Assert.Equal(350U, budget);
        Assert.Equal(selected, NativeTownPortalRetreat.Offer(offers, gold, scrolls, budget));
    }

    [Fact]
    public async Task SarcophagusRestockDoesNotUseTheReturnPortalWithOnlyTheSpentReserve()
    {
        var scene = Scene();
        var player = scene.Players.Single();
        player.LevelId = 4;
        var portal = Portal();
        portal.SourceLevelId = 4;
        scene.Portals.Add(portal);
        var entries = 0;

        var failure = await Assert.ThrowsAsync<InvalidOperationException>(() => NativeTownPortalRetreat.RoundTripAsync(() => scene,
            () => Task.CompletedTask, () => throw new InvalidOperationException("The owned portal is already within reach."),
            _ => { entries++; player.LevelId = 0; return Task.CompletedTask; },
            () => { NativeCavesHealingStock.RequireDepartureSupply(6, 32, 4, regroupingShallow: true); return Task.CompletedTask; }));

        Assert.Contains("need at least 7", failure.Message);
        Assert.Equal(0U, player.LevelId);
        Assert.Equal(1, entries);
        NativeCavesHealingStock.RequireDepartureSupply(7, 32, 4, regroupingShallow: true);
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

    private static Snapshot WalledCatacombsRegroup()
    {
        // qb7 Catacombs L8 regroup at (46,36): walls at (45,36) and (47,36), a pack north and one Gargoyle south.
        var scene = Scene(); var player = scene.Players[0]; player.LevelId = 8; player.PositionX = 46; player.PositionY = 36;
        scene.LevelGeometry.Add(new LevelGeometrySnapshot { LevelId = 8, Width = 112, Height = 112 });
        scene.LevelGeometry[0].BlockedCells.Add(new[] { 36 * 112 + 45, 36 * 112 + 47, 37 * 112 + 45 });
        foreach (var (x, y) in new[] { (46, 35), (47, 35), (45, 35), (46, 37) })
            scene.Monsters.Add(new MonsterSnapshot { EntityId = (uint)(151457000 + x * 100 + y), LevelId = 8, Alive = true, PositionX = x, PositionY = y });
        return scene;
    }

    [Fact]
    public void TheCastTileMustBeOneNativeStepAwayNotACornerPastAWall()
    {
        // qb7: the scroll opened the portal at diagonal (47,37). Native CanStep refuses that diagonal past the
        // (47,36) wall and the Gargoyle held (46,37), so twelve entries were refused without a fight.
        var scene = WalledCatacombsRegroup();
        Assert.Equal((46, 36), NativeTownPortalRetreat.CastTarget(scene));
        scene.LevelGeometry[0].BlockedCells.Remove(36 * 112 + 47);
        Assert.Equal((47, 36), NativeTownPortalRetreat.CastTarget(scene));
    }

    [Fact]
    public void ADiagonalPortalPastAWallIsNotEnterableSoTheBotFightsForACardinalRoute()
    {
        var scene = WalledCatacombsRegroup();
        var portal = Portal(); portal.SourceLevelId = 8; portal.SourcePositionX = 47; portal.SourcePositionY = 37;
        scene.Portals.Add(portal);
        Assert.False(NativeTownPortalRetreat.CanEnterAdjacentPortal(scene, portal));
        Assert.False(NativeTownPortalRetreat.CanStep(scene.LevelGeometry[0], 46, 36, 47, 37));
        Assert.True(NativeTownPortalRetreat.CanStep(scene.LevelGeometry[0], 46, 36, 46, 37)); // A Gargoyle is no corner.
        scene.LevelGeometry[0].BlockedCells.Remove(36 * 112 + 47);
        Assert.True(NativeTownPortalRetreat.CanEnterAdjacentPortal(scene, portal));
        // Native IsTileNotSolid and the host's IsWalkable ignore objects: a static object on one corner
        // with open floor on the other still leaves the diagonal enterable.
        scene.LevelGeometry[0].StaticObjectBlockedCells.Add(36 * 112 + 47);
        Assert.True(NativeTownPortalRetreat.CanStep(scene.LevelGeometry[0], 46, 36, 47, 37));
        Assert.True(NativeTownPortalRetreat.CanEnterAdjacentPortal(scene, portal));
    }

    private static ItemStateSnapshot Scroll() => new() { StableItemId = 2127, ItemIndex = 27, SpellId = 39,
        SpellSourceKind = ItemSpellSourceKind.ConsumableItem, InventoryWidth = 1, InventoryHeight = 1 };
    private static Snapshot Scene() => new() { Tick = 23000, Players = { new PlayerSnapshot { EntityId = 1, LevelId = 14,
        Life = 15488, LifeMaximum = 15488, PositionX = 20, PositionY = 67, Inventory = { new ItemSnapshot { ItemSeed = 7, State = Scroll() } } } } };
    private static PortalSnapshot Portal() => new() { PortalId = 7, OwnerEntityId = 1, SourceLevelId = 14, SourcePositionX = 20,
        SourcePositionY = 67, DestinationLevelId = 0, DestinationPositionX = 60, DestinationPositionY = 41, RemainingTicks = 100, Bidirectional = true };
}
