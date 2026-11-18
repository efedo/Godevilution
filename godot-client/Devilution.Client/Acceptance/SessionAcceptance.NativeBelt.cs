using Devilution.Client.Protocol;
using Devilution.Protocol.V1;
using Godot;

namespace Devilution.Client.Acceptance;

public partial class SessionAcceptance
{
    private async Task RefillNativeHealingBeltIfSafeAsync(Main main)
    {
        HudBeltPlacement.Move? Next(bool continuing = false) => NativeHealingBeltRefill.Next(main.ObservedSnapshot!,
            ObserveNativeCommandBoundary(main).CommandsAdmitted, NativeHealingThresholdReached(main), continuing);
        if (Next() is null) return;
        var sections = (TabContainer)main.FindChild("HudSections", true, false);
        var hud = main.GetChildren().OfType<HudPresentation>().Single();
        var beforeBelt = main.ObservedSnapshot!.Players.Single().Belt.Count;
        await AcceptanceControlLayout.OnPageAsync(() => sections.CurrentTab, page => SelectTab(sections, page), async () => {
            for (var transferred = 0; transferred < 8 && Next(continuing: true) is { } move; transferred++) {
                var player = main.ObservedSnapshot!.Players.Single();
                var potion = player.Inventory[(int)move.Source.Slot].Clone();
                var layout = InventoryLayout.Build(player.Inventory, player.InventoryGrid);
                var sequence = NativeProgressionCommandCursor(main);
                await ClickGridCell(main, sections, 1, "InventoryGrid", layout.Anchors[(int)move.Source.Slot]);
                Require(hud.SelectedItemReference == move.Source && NativeProgressionCommandCursor(main) == sequence,
                    "Native belt refill did not select its exact inventory potion without a gameplay command.");
                var control = (Button)main.FindChild("StoreInBelt", true, false);
                await RevealControl(sections, 1, control);
                if (Next(continuing: true) != move) return; // A threat or a changed inventory aborts preparation.
                Require(!control.Disabled, "The ordinary Put in belt control is disabled for its exact prepared potion.");
                var gold = player.Gold;
                var supply = NativeHealingSupply(player);
                await Click(control.GetGlobalRect().GetCenter());
                await WaitForNativeCommandAppliedAsync(main, sequence, "Refill native healing belt");
                var after = main.ObservedSnapshot!.Players.Single();
                Require(main.ObservedCommandResult is { } receipt
                    && AuthoritativeCommandAckValidator.IsAcceptedOrSuccessfulDuplicate(receipt)
                    && main.ObservedReceiptMatchesIntent(receipt, sequence + 1)
                    && after.Belt.Any(item => item.Slot == move.Destination.Slot && item.ItemSeed == potion.ItemSeed && item.State == potion.State)
                    && after.Inventory.Count == player.Inventory.Count - 1 && after.Gold == gold && NativeHealingSupply(after) == supply,
                    "Native belt refill did not move the exact potion without consuming it or changing Gold.");
            }
        }, hud.ClearItemSelection);
        var current = main.ObservedSnapshot!.Players.Single();
        GD.Print($"Native L{current.LevelId} belt refill: occupied={beforeBelt}->{current.Belt.Count}; healing={NativeHealingSupply(current)}.");
    }
}
