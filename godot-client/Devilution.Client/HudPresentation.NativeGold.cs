using Devilution.Client.PresentationAssets;
using Devilution.Client.Protocol;
using Devilution.Protocol.V1;
using Godot;

namespace Devilution.Client;

public partial class HudPresentation
{
    private Control? nativeGoldSplit;
    private Label? nativeGoldCaption;
    private LineEdit? nativeGoldAmount;
    private PlayerItemReference? nativeGoldItem;
    private (uint Seed, uint CreateInfo, int Amount) nativeGoldIdentity;
    internal event Action<PlayerItemReference, uint>? SplitGoldRequested;

    private void BuildNativeGoldSplit()
    {
        nativeGoldSplit = new Control {
            Name = "NativeGoldSplit", Size = new Vector2(261, 136), ZIndex = 9, Visible = false,
            TextureFilter = CanvasItem.TextureFilterEnum.Nearest,
        };
        nativeGoldSplit.Draw += () => DrawNativeFrame(nativeGoldSplit, "ctrlpan/golddrop", 0, Vector2.Zero);
        nativeGoldCaption = NativeField(nativeGoldSplit, new(31, 32, 200, 50));
        nativeGoldCaption.AutowrapMode = TextServer.AutowrapMode.WordSmart;
        nativeGoldAmount = new LineEdit { Name = "NativeGoldAmount", Alignment = HorizontalAlignment.Center, MaxLength = 10 };
        Place(nativeGoldAmount, new(37, 82, 187, 24));
        nativeGoldAmount.TextSubmitted += _ => SubmitNativeGoldSplit();
        nativeGoldSplit.AddChild(nativeGoldAmount);
        var confirm = new Button { Name = "SplitGold", Text = "Split", Flat = true };
        Place(confirm, new(37, 107, 87, 24));
        confirm.Pressed += SubmitNativeGoldSplit;
        nativeGoldSplit.AddChild(confirm);
        var cancel = new Button { Name = "CancelGoldSplit", Text = "Cancel", Flat = true };
        Place(cancel, new(135, 107, 87, 24));
        cancel.Pressed += CloseNativeGoldSplit;
        nativeGoldSplit.AddChild(cancel);
        AddChild(nativeGoldSplit);
    }

    private void HandleNativeInventoryPointer(Button control, int cell, InputEvent input)
    {
        if (input is not InputEventMouseButton { Pressed: true, ButtonIndex: MouseButton.Right } || ClassicCursorActive || InspectingPlayer
            || !currentClientConnected || currentPlayer is not { Life: > 0, HeldItem: null } player
            || cell < 0 || cell >= inventoryLayout.Occupants.Count) return;
        var index = inventoryLayout.Occupants[cell];
        if (ClassicInterface) {
            var used = index >= 0 && index < player.Inventory.Count ? player.Inventory[index] : null;
            ClassicPanelRightClick(used?.State is null ? null : new PlayerItemReference {
                Location = PlayerItemLocation.Inventory, Slot = (uint)index, StableItemId = used.State.StableItemId,
            }, used?.ItemSeed ?? 0, used?.State);
            control.AcceptEvent();
            return;
        }
        if (index < 0 || index >= player.Inventory.Count || player.Inventory[index].State is not { } item) return;
        var reference = new PlayerItemReference { Location = PlayerItemLocation.Inventory, Slot = (uint)index, StableItemId = item.StableItemId };
        if (HandleNativeItemUse(reference, player.Inventory[index].ItemSeed, item))
            control.AcceptEvent();
    }

    private void HandleNativeBeltPointer(Button control, InputEvent input)
    {
        if (input is not InputEventMouseButton { Pressed: true, ButtonIndex: MouseButton.Right } || ClassicCursorActive) return;
        if (ClassicInterface) {
            var slot = (uint)combatBeltQuickUseButtons.IndexOf(control);
            var used = CanInteractWithBelt(slot) ? currentPlayer?.Belt.FirstOrDefault(entry => entry.Slot == slot) : null;
            ClassicPanelRightClick(used?.State is null ? null : new PlayerItemReference {
                Location = PlayerItemLocation.Belt, Slot = slot, StableItemId = used.State.StableItemId,
            }, used?.ItemSeed ?? 0, used?.State, mainPanel: true);
            control.AcceptEvent();
            return;
        }
        if (UseNativeBeltSlot((uint)combatBeltQuickUseButtons.IndexOf(control))) control.AcceptEvent();
    }

    private bool HandleNativeItemUse(PlayerItemReference reference, uint seed, ItemStateSnapshot item)
    {
        // UseInvItem does nothing unless the cursor is the hand.
        if (ClassicInterface && (NativeOwnedItemTargeting || SpellCursorArmed?.Invoke() == true)) return true;
        if (RefuseClassicItemUse(item)) return true;
        if (ItemPresentationStyle.Resolve(item) == Protocol.ItemPresentationKind.Gold && item.Value > 0 && nativeGoldSplit is not null) {
            nativeGoldItem = reference;
            nativeGoldIdentity = (seed, item.CreateInfo, item.Value);
            nativeGoldCaption!.Text = $"You have {item.Value:N0} gold. How much do you want to drop?";
            nativeGoldAmount!.Text = "";
            nativeGoldSplit.Show();
            layoutDirty = true;
            if (ClassicInterface) OpenClassicGoldSplit(item.Value);
            else nativeGoldAmount.GrabFocus();
            return true;
        }
        if (BeginNativeIdentify(reference, seed, item) || BeginNativeOil(reference, item.ItemActionKind)) return true;
        if (UseScrollRequested?.Invoke(reference, item) == true) return true;
        if (AuthoritativeItemActionRules.IsTargetlessConsumable(item.ItemActionKind)) {
            UseConsumableRequested?.Invoke(reference);
            return true;
        }
        if (item.ItemActionKind == ItemActionKind.ReadBook) {
            ReadBookRequested?.Invoke(reference);
            return true;
        }
        return false;
    }

    private void SubmitNativeGoldSplit()
    {
        ValidateNativeGoldSplit(currentPlayer);
        if (nativeGoldItem is not { } source || !currentClientConnected
            || !uint.TryParse(nativeGoldAmount?.Text, out var amount) || amount == 0 || amount > nativeGoldIdentity.Amount)
            return;
        ClearSelectedItem();
        SplitGoldRequested?.Invoke(source, amount);
        CloseNativeGoldSplit();
    }

    private void ValidateNativeGoldSplit(PlayerSnapshot? player)
    {
        if (nativeGoldItem is not { } source) return;
        if (player is not { Life: > 0, HeldItem: null }) {
            CloseNativeGoldSplit();
            return;
        }
        var entry = source.Location == PlayerItemLocation.Inventory && source.Slot < player.Inventory.Count
            ? player.Inventory[(int)source.Slot] : null;
        var belt = source.Location == PlayerItemLocation.Belt ? player.Belt.FirstOrDefault(item => item.Slot == source.Slot) : null;
        var itemState = entry?.State ?? belt?.State;
        if (itemState is null || ItemPresentationStyle.Resolve(itemState) != Protocol.ItemPresentationKind.Gold
            || itemState.StableItemId != source.StableItemId
            || nativeGoldIdentity != (entry?.ItemSeed ?? belt!.ItemSeed, itemState.CreateInfo, itemState.Value))
            CloseNativeGoldSplit();
    }

    private void CloseNativeGoldSplit()
    {
        nativeGoldItem = null;
        classicGoldInput = null;
        nativeGoldSplit?.Hide();
    }
}
