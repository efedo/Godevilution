using Devilution.Protocol.V1;
using Godot;

namespace Devilution.Client.Acceptance;

public partial class SessionAcceptance
{
    private async Task OpenNativeJourneyShopAsync(Main main, TabContainer sections, int resident, uint store,
        string temporaryOpenControl, bool verifyDialogue = false)
    {
        await ApproachDeclaredDestination(main, $"towner:{resident}", distanceBoundedApproachDeadline: true);
        var scene = main.ObservedSnapshot!;
        if (main.FindChild("NativeTownStore", true, false) is not null
            && scene.NativeTownResidents.FirstOrDefault(row => row.TownerId == resident) is { } towner) {
            await DismissNativeDialogueForInputAsync(main);
            // Travel uses the temporary Routes tab. Adria may have opened the temporary shop on arrival.
            await CloseNativeHudTabsAsync(sections);
            await Until(() => main.ObservedSnapshot?.ActiveStore is null && main.ObservedPendingCommandCount == 0,
                "The native resident approach left a temporary shop open.", 5);
            await ClickNativeTownResidentAsync(main, towner);
            var result = main.ObservedCommandResult;
            var openedOnGreeting = main.ObservedSnapshot?.ActiveStore?.StoreId == store;
            if (verifyDialogue) {
                var hud = main.GetChildren().OfType<HudPresentation>().Single();
                await ClickPresentationControl(main, "NativeStoreTalk");
                await ClickPresentationControl(main, "NativeStoreGossip");
                await Until(() => hud.NativeTopicNarration is { Text.Length: > 0 } narration
                    && main.FindChild("NativeDialogueText", true, false) is Label text
                    && text.IsVisibleInTree() && text.Text == narration.Text && hud.NativeDialogueTextPaints,
                    "The Smith's native gossip did not render its dialogue text.", 5);
                await ClickPresentationControl(main, "CloseNativeDialogue");
                await ClickPresentationControl(main, "NativeStoreBack");
            }
            await ClickPresentationControl(main, "NativeStoreBuy");
            if (!openedOnGreeting)
                await AcceptedAndSettled(main, result!.ClientSequence, $"Open native shop {store}");
            await Until(() => main.ObservedPendingCommandCount == 0
                && main.ObservedSnapshot?.ActiveStore?.StoreId == store,
                $"The native shop {store} did not publish its stock: {main.ObservedCommandResult?.Status}/{main.ObservedCommandResult?.RejectReason}.", 10);
            return;
        }

        Require(!verifyDialogue, "Town Smoke requires the native Town resident menu and dialogue.");
        if (scene.ActiveStore?.StoreId != store) {
            var sequence = main.ObservedLastQueuedSequence;
            await ClickControl(main, sections, 2, temporaryOpenControl);
            await AcceptedAndSettled(main, sequence, $"Open native shop {store}");
        }
        Require(main.ObservedSnapshot?.ActiveStore?.StoreId == store, $"Shop {store} did not publish its stock.");
    }

    private async Task ClickNativeTownResidentAsync(Main main, NativeTownResidentSnapshot resident)
    {
        var before = main.ObservedLastQueuedSequence;
        await Click(() => CaptureResidentPoint(main, resident.PositionX, resident.PositionY));
        await AcceptedAndSettled(main, before, $"Talk to native resident {resident.TownerId}");
        await Until(() => IsPresentationControlVisible(main, "NativeTownStore")
                && main.ObservedPendingCommandCount == 0,
            $"Resident {resident.TownerId} did not open the native Town menu.", 10);
    }

    private Task SelectNativeJourneyOfferAsync(Main main, TabContainer sections, int index)
        => IsPresentationControlVisible(main, "NativeTownStore")
            ? ClickVisibleListItem((ItemList)main.FindChild("NativeStoreItems", true, false), index)
            : ClickListItem(sections, 2, (ItemList)main.FindChild("StoreItems", true, false), index);

    private Task SubmitNativeJourneyOfferAsync(Main main, TabContainer sections)
        => IsPresentationControlVisible(main, "NativeTownStore")
            ? ClickPresentationControl(main, "NativeStoreSubmit")
            : ClickControl(main, sections, 2, "BuySelected");

    private Task CloseNativeJourneyShopAsync(Main main, TabContainer sections)
        => IsPresentationControlVisible(main, "NativeTownStore")
            ? ClickPresentationControl(main, "NativeStoreLeave")
            : ClickControl(main, sections, 2, "CloseStore");
}
