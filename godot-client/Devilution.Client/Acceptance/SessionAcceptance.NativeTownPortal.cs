using Devilution.Client.Protocol;
using Devilution.Protocol.V1;
using Godot;

namespace Devilution.Client.Acceptance;

public partial class SessionAcceptance
{
    private async Task BuyNativeTownPortalScrollsAsync(Main main, uint refillBudget)
    {
        var target = NativeTownPortalRetreat.DesiredScrolls(NativeWarriorRestockDepth);
        if (NativeTownPortalRetreat.Scrolls(main.ObservedSnapshot!.Players.Single()) >= target) return;
        var sections = (TabContainer)main.FindChild("HudSections", true, false);
        await OpenNativeJourneyShopAsync(main, sections, 6, AuthoritativeWitchStore.StoreId, "OpenAdria");
        var before = NativeTownPortalRetreat.Scrolls(main.ObservedSnapshot!.Players.Single());
        for (var attempt = 0; attempt < target * 2; attempt++) {
            var scene = main.ObservedSnapshot!; var player = scene.Players.Single();
            if (NativeTownPortalRetreat.Scrolls(player) >= target) break;
            Require(scene.ActiveStore?.StoreId == AuthoritativeWitchStore.StoreId, "Adria's native shop closed before buying escape scrolls.");
            var rows = scene.ActiveStore!.Items.OrderBy(item => item.StoreSlot).ToArray();
            var index = NativeTownPortalRetreat.Offer(rows, player.Gold, NativeTownPortalRetreat.Scrolls(player), refillBudget);
            if (index < 0 || player.Belt.Count >= 8 && !InventoryLayout.Build(player.Inventory, player.InventoryGrid).Occupants.Any(cell => cell < 0)) break;
            var offer = rows[index]; var count = NativeTownPortalRetreat.Scrolls(player); var gold = player.Gold;
            await SelectNativeJourneyOfferAsync(main, sections, index);
            var sequence = main.ObservedLastQueuedSequence;
            await SubmitNativeJourneyOfferAsync(main, sections);
            await WaitForNativeCommandBoundaryAsync(main, "Buy Adria's Town Portal scroll");
            var receipt = main.ObservedCommandResult!;
            Require(main.ObservedReceiptMatchesIntent(receipt, sequence + 1), "Adria's purchase did not acknowledge its quoted buy intent.");
            if (receipt is { Status: CommandStatus.Rejected, RejectReason: CommandRejectReason.TooLate }) continue;
            Require(AuthoritativeCommandAckValidator.IsAcceptedOrSuccessfulDuplicate(receipt), $"Buy Adria's Town Portal scroll: {receipt.Status}/{receipt.RejectReason}.");
            var after = main.ObservedSnapshot!.Players.Single();
            Require(NativeTownPortalRetreat.Scrolls(after) == count + 1 && after.Gold == gold - offer.Price,
                "Adria's Town Portal purchase did not add one native scroll and debit its exact quote.");
        }
        var closing = main.ObservedLastQueuedSequence;
        await CloseNativeJourneyShopAsync(main, sections);
        await WaitForNativeCommandAppliedAsync(main, closing, "Close Adria's Witch shop");
        var final = main.ObservedSnapshot!.Players.Single();
        GD.Print($"Native Warrior Town Portal supplies: scrolls={before}->{NativeTownPortalRetreat.Scrolls(final)}; Gold={final.Gold}.");
    }

    private async Task CastNativeEscapePortalAsync(Main main)
    {
        await CheckNativeJourneySafetyAsync(main);
        if (NativePackWithdrawal.NeedsServerStop(main.ObservedSnapshot!.Players.Single()))
            await CancelNativeCavesRouteAsync(main, null, stopShallowWalk: true);
        await WaitForNativeCommandBoundaryAsync(main, "Native Town Portal before selecting its scroll", settlePlayer: false);
        var scene = main.ObservedSnapshot!; var player = scene.Players.Single();
        var index = NativeTownPortalRetreat.SourceIndex(scene);
        if (index < 0) return;
        var sections = (TabContainer)main.FindChild("HudSections", true, false);
        if (main.FindChild("NativeReadiedSpell", true, false) is Button readiedSpell) {
            await DismissNativeDialogueForInputAsync(main);
            await WaitForHudControlLayoutAsync(readiedSpell, () => GetViewport().GetVisibleRect(), () => { },
                "Open native readied-spell selection", requireEnabled: true);
            await Click(() => readiedSpell.GetGlobalRect().GetCenter());
        }
        await ClickListItem(sections, 0, (ItemList)main.FindChild("SpellSources", true, false), index);
        Require(main.ObservedSpellSourceArmed, "The real Town Portal scroll control did not arm a spell.");
        try {
            await PrepareNativeDepthWorldInputAsync(main);
            scene = main.ObservedSnapshot!; player = scene.Players.Single();
            var previousPortal = NativeTownPortalRetreat.OwnedPortal(scene, player.LevelId)?.PortalId;
            var sequence = main.ObservedLastQueuedSequence;
            var intent = checked(NativeLastQueuedSequence(main) + 1);
            var target = await NativeTownPortalRetreat.PressCastAsync(() => main.ObservedSnapshot!, Frame, (x, y) => {
                var current = main.ObservedSnapshot!.Players.Single();
                Require(current.LevelId == player.LevelId && main.ObservedSpellSourceArmed,
                    "The Town Portal preparation lost its floor or readied scroll.");
                GD.Print($"Native L{current.LevelId} escape: casting a Town Portal scroll at ({x},{y}); life={current.Life}; potions={NativeHealingSupply(current)}.");
                PressWorldClick(main, x, y, MouseButton.Right);
            });
            await Frame(); await Frame();
            if (main.ObservedLastQueuedSequence == sequence) return;
            Require(main.ObservedLastQueuedIntent == Command.IntentOneofCase.CastRequested,
                $"The Town Portal click at ({target.X},{target.Y}) queued {main.ObservedLastQueuedIntent} instead of a real cast; sequence={main.ObservedLastQueuedSequence}, tick={main.ObservedSnapshot!.Tick}.");
            var receipt = await WaitForNativeDeepCombatAsync(main, "Native Town Portal casting", intent,
                reached: snapshot => NativeTownPortalRetreat.OwnedPortal(snapshot, player.LevelId) is { } emitted && emitted.PortalId != previousPortal || Settled(main));
            Require(receipt is not null && (AuthoritativeCommandAckValidator.IsAcceptedOrSuccessfulDuplicate(receipt)
                || receipt.RejectReason is CommandRejectReason.NotAllowed or CommandRejectReason.InvalidTarget or CommandRejectReason.TooLate),
                $"Native Town Portal cast: {receipt?.Status}/{receipt?.RejectReason}.");
        } finally {
            await DisarmNativeJourneySpellAsync(main);
        }
    }

    private async Task EnterNativeEscapePortalAsync(Main main, PortalSnapshot portal)
    {
        var origin = main.ObservedSnapshot!.Players.Single().LevelId;
        var destination = origin == 0 ? portal.SourceLevelId : 0U;
        await CheckNativeJourneySafetyAsync(main);
        await DisarmNativeJourneySpellAsync(main);
        if (NativePackWithdrawal.NeedsServerStop(main.ObservedSnapshot!.Players.Single()))
            await CancelNativeCavesRouteAsync(main, null, stopShallowWalk: true);
        await WaitForNativeDeepCombatAsync(main, "Native Town Portal entry action boundary");
        var level = main.ObservedSnapshot!.Players.Single().LevelId;
        if (level == destination) return;
        Require(level == origin, $"Native Town Portal {portal.PortalId} entry arrived on unrelated L{level}.");
        if (origin == 0) {
            await ApproachDeclaredDestination(main, $"portal:{portal.PortalId}", distanceBoundedApproachDeadline: true);
            await WaitForNativeDeepCombatAsync(main, "Native Town Portal return arrival");
            return;
        }
        // A kill beside the portal refunds one of the twelve approaches; the total stays bounded.
        var entries = new NativeTravelAttemptBudget(stalledLimit: 12, totalLimit: 48);
        for (var attempt = 0; entries.Next(main.ObservedSnapshot!, destination); attempt++) {
            await CheckNativeJourneySafetyAsync(main);
            var player = main.ObservedSnapshot!.Players.Single();
            if (player.LevelId == 0) { await WaitForNativeDeepCombatAsync(main, "Native Town Portal Town arrival"); return; }
            var sequence = main.ObservedLastQueuedSequence;
            var intent = checked(NativeLastQueuedSequence(main) + 1);
            await NativeTownPortalRetreat.RequestEntryAsync(main.ObservedSnapshot!, portal,
                (x, y, walk) => ClickNativePlayfieldAsync(main, x, y, walk), async key => {
                    await SelectDeclaredDestinationAsync(main, key);
                    if (main.ObservedSnapshot!.Players.Single().LevelId == origin)
                        await ClickControl(main, (TabContainer)main.FindChild("HudSections", true, false), 4, "ApproachDestination");
                });
            if (main.ObservedLastQueuedSequence == sequence) { await Frame(); continue; }
            Require(main.ObservedLastQueuedIntent is Command.IntentOneofCase.MoveRequested or Command.IntentOneofCase.UsePortalRequested,
                $"Walking into Town Portal {portal.PortalId} queued an unrelated action: {main.ObservedLastQueuedIntent}, sequence {main.ObservedLastQueuedSequence}.");
            var receipt = await WaitForNativeDeepCombatAsync(main, "Step into native escape portal", intent,
                reached: snapshot => snapshot.Players.Single().LevelId == 0 || Settled(main));
            if (main.ObservedSnapshot!.Players.Single().LevelId == 0) continue;
            if (receipt is { Status: CommandStatus.Rejected } || attempt > 0) {
                await NativeCavesExitDefense.ClearAsync(() => main.ObservedSnapshot!, true, true,
                    () => CheckNativeJourneySafetyAsync(main, adjacentOnly: true), async (target, attacks) => {
                        var (_, used) = await AttackNativeWarriorTargetAsync(main, player.LevelId, target, attacks, adjacentOnly: true); return used;
                    }, canWalk: current => NativeTownPortalRetreat.CanEnterAdjacentPortal(current, portal),
                    preferred: current => NativeTownPortalRetreat.PortalBlocker(current, portal));
            }
        }
        // The last allowed approach can be the one that reaches Town.
        if (main.ObservedSnapshot!.Players.Single().LevelId == 0) { await WaitForNativeDeepCombatAsync(main, "Native Town Portal Town arrival"); return; }
        throw new InvalidOperationException($"Native Town Portal {portal.PortalId} could not be entered after {entries.StalledAttempts} checked approaches without a kill ({entries.Total - 1} in all).");
    }

    private async Task<bool> RestockViaNativeTownPortalAsync(Main main, uint? regroupDepth = null)
    {
        using var escape = nativeCavesCombatRecovery.BeginEscape(true);
        var returned = await NativeTownPortalRetreat.RoundTripAsync(() => main.ObservedSnapshot!, () => CheckNativeJourneySafetyAsync(main),
            () => CastNativeEscapePortalAsync(main), portal => EnterNativeEscapePortalAsync(main, portal), () => VisitNativeWarriorTownAsync(main, regroupDepth));
        if (!returned) GD.Print("Native Town Portal escape unavailable: no scroll or casting remained impossible after bounded native attempts; walking instead.");
        return returned;
    }

    private async Task<bool> EscapeViaNativeTownPortalAsync(Main main)
    {
        using var escape = nativeCavesCombatRecovery.BeginEscape(true);
        return await NativeTownPortalRetreat.EscapeAsync(() => main.ObservedSnapshot!, () => CheckNativeJourneySafetyAsync(main),
            () => CastNativeEscapePortalAsync(main), portal => EnterNativeEscapePortalAsync(main, portal)) is not null;
    }
}
