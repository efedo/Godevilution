using Devilution.Client.PresentationAssets;
using Devilution.Client.Protocol;
using Devilution.Protocol.V1;
using Godot;

namespace Devilution.Client;

public partial class HudPresentation
{
    private Control? nativeTownStore;
    private Label? nativeStoreTitle, nativeStoreGold;
    private VBoxContainer? nativeStoreChoices;
    private ItemList? nativeStoreItems;
    private Button? nativeStoreSubmit, nativeStoreBack, nativeStoreLeave, nativeSellYes, nativeSellNo;
    private Label? nativeSellPrompt, nativeSellItem, nativeSellPrice;
    private readonly NativeSaleConfirmation nativeSale = new();
    private NativeResidentMenu? nativeResident;
    private ScrollContainer? nativeTownTopics;
    private VBoxContainer? nativeTownTopicRows;
    private IReadOnlyList<QuestSnapshot> nativeTownQuests = [];
    private (int Resident, object Quests)? nativeTopicKey;
    private IReadOnlyList<uint> nativeGossipChoices = [];
    private uint? nativeGossipViewer;
    private bool NativeStoreIsList => nativeStoreMode is not (NativeStoreAction.Menu or NativeStoreAction.Talk);
    private uint nativeStoreId;
    private NativeStoreAction nativeStoreMode;
    private StoreSnapshot? nativeStoreStock;
    private NativeStoreRow? nativeStoreSelection;
    private readonly List<NativeStoreRow> nativeStoreRows = [];
    private readonly Dictionary<NativeStoreAction, Button> nativeStoreButtons = [];
    private (NativeStoreAction Mode, StoreSnapshot? Stock, object? Inventory, object? Belt, object? Equipment)? nativeStoreListKey;

    private sealed record NativeStoreRow(uint? StoreSlot, PlayerItemReference? Item, uint Seed,
        ItemStateSnapshot? State, string Text, bool Payable, uint? Price = null, string? Quote = null);
    private bool NativeTownStoreOpen => nativeShopBehindDialogue || nativeTownStore?.Visible == true;
    internal bool NativeTownStoreVisible => nativeTownStore?.IsVisibleInTree() == true;

    private void BuildNativeTownStore()
    {
        var panel = new Control { Name = "NativeTownStore", Visible = false, ZIndex = 7,
            TextureFilter = CanvasItem.TextureFilterEnum.Nearest, MouseFilter = Control.MouseFilterEnum.Stop };
        nativeTownStore = panel;
        panel.Draw += () => {
            if (ClassicInterface) {
                DrawClassicStore(panel);
                return;
            }
            var list = NativeStoreIsList;
            DrawNativeFrame(panel, list ? "data/textbox" : "data/textbox2", 0, Vector2.Zero);
            panel.DrawRect(new Rect2(3, 3, panel.Size.X - 6, panel.Size.Y - 6), new Color(0, 0, 0, 0.45f));
        };
        panel.GuiInput += ClassicStoreInput;
        AddChild(panel);
        nativeStoreTitle = NativeField(panel, new(10, 12, 251, 32));
        nativeStoreTitle.Name = "NativeStoreTitle";
        nativeStoreTitle.AutowrapMode = TextServer.AutowrapMode.WordSmart;
        nativeStoreGold = NativeField(panel, new(10, 46, 251, 20));
        nativeStoreChoices = new VBoxContainer { Name = "NativeStoreChoices" };
        nativeStoreChoices.AddThemeConstantOverride("separation", 3);
        Place(nativeStoreChoices, new(15, 80, 241, 170));
        panel.AddChild(nativeStoreChoices);
        nativeTownTopics = new ScrollContainer { Name = "NativeStoreTopics", Visible = false,
            HorizontalScrollMode = ScrollContainer.ScrollMode.Disabled };
        Place(nativeTownTopics, new(15, 65, 241, 185));
        nativeTownTopicRows = new VBoxContainer { SizeFlagsHorizontal = Control.SizeFlags.ExpandFill };
        nativeTownTopics.AddChild(nativeTownTopicRows);
        panel.AddChild(nativeTownTopics);
        foreach (var action in Enum.GetValues<NativeStoreAction>()) {
            if (action == NativeStoreAction.Menu) continue;
            var button = new Button {
                Name = $"NativeStore{action}", Flat = true, Text = NativeStoreLabel(action),
                CustomMinimumSize = new Vector2(0, 24), ClipText = true,
            };
            button.Pressed += () => SelectNativeStoreAction(action);
            nativeStoreChoices.AddChild(button);
            nativeStoreButtons.Add(action, button);
        }

        nativeStoreItems = new ItemList { Name = "NativeStoreItems", AllowReselect = true,
            FixedIconSize = new Vector2I(29, 29), IconMode = ItemList.IconModeEnum.Left };
        nativeStoreItems.AddThemeStyleboxOverride("panel", new StyleBoxEmpty());
        nativeStoreItems.AddThemeConstantOverride("v_separation", 5);
        nativeStoreItems.ItemSelected += index => {
            nativeStoreSelection = nativeStoreRows[(int)index];
            UpdateNativeStoreSubmit();
        };
        nativeStoreItems.ItemActivated += _ => SubmitNativeStoreSelection();
        nativeStoreItems.ClipContents = true;
        nativeStoreItems.Draw += DrawNativeStorePrices;
        nativeStoreItems.GetVScrollBar().ValueChanged += _ => nativeStoreItems.QueueRedraw();
        Place(nativeStoreItems, new(27, 74, 537, 180));
        panel.AddChild(nativeStoreItems);
        nativeStoreSubmit = AddNativeStoreButton(panel, "NativeStoreSubmit", "Select item", SubmitNativeStoreSelection);
        nativeStoreBack = AddNativeStoreButton(panel, "NativeStoreBack", "Back", () => SetNativeStoreMode(NativeStoreAction.Menu));
        nativeStoreLeave = AddNativeStoreButton(panel, "NativeStoreLeave", "Leave", DismissNativeTownStore);
        nativeSellItem = NativeField(panel, new(46, 107, 397, 24));
        nativeSellItem.HorizontalAlignment = HorizontalAlignment.Left;
        nativeSellPrice = NativeField(panel, new(455, 107, 85, 24));
        nativeSellPrice.HorizontalAlignment = HorizontalAlignment.Right;
        nativeSellPrompt = NativeField(panel, new(30, 165, 531, 24));
        nativeSellPrompt.Text = "Are you sure you want to sell this item?";
        nativeSellYes = AddNativeStoreButton(panel, "NativeStoreConfirmSale", "Yes", ConfirmNativeSale);
        nativeSellNo = AddNativeStoreButton(panel, "NativeStoreCancelSale", "No", () => CancelNativeSale());
        Place(nativeSellYes, new(230, 201, 131, 24));
        Place(nativeSellNo, new(230, 233, 131, 24));
    }

    private static Button AddNativeStoreButton(Control parent, string name, string text, Action onPressed)
    {
        var button = new Button { Name = name, Text = text, Flat = true, ClipText = true };
        button.Pressed += onPressed;
        parent.AddChild(button);
        return button;
    }

    private void ApplyNativeStoreTheme()
    {
        if (nativeStoreItems is null || nativeUi is null) return;
        var bar = nativeStoreItems.GetVScrollBar();
        if (nativeUi.Frame("data/textslid", 13, nativePalette) is { } track)
            bar.AddThemeStyleboxOverride("scroll", new StyleBoxTexture { Texture = track });
        if (nativeUi.Frame("data/textslid", 12, nativePalette) is { } grip) {
            var style = new StyleBoxTexture { Texture = grip };
            bar.AddThemeStyleboxOverride("grabber", style);
            bar.AddThemeStyleboxOverride("grabber_highlight", style);
            bar.AddThemeStyleboxOverride("grabber_pressed", style);
        }
        for (var i = 0; i < 2; i++) {
            var name = i == 0 ? "decrement" : "increment";
            var frame = i == 0 ? 9 : 8;
            if (nativeUi.Frame("data/textslid", frame, nativePalette) is { } icon) {
                bar.AddThemeIconOverride(name, icon);
                bar.AddThemeIconOverride($"{name}_highlight", icon);
            }
            if (nativeUi.Frame("data/textslid", i == 0 ? 11 : 10, nativePalette) is { } pressed)
                bar.AddThemeIconOverride($"{name}_pressed", pressed);
        }
    }

    private void PlaceNativeTownStore(Vector2 size, Rect2 main, float scale)
    {
        if (nativeTownStore?.Visible != true) return;
        if (ClassicInterface) {
            PlaceClassicStore(main, scale);
            return;
        }
        var rect = NativeTownStorePresentation.Place((int)(size.X / scale), (int)(main.Position.Y / scale),
            NativeStoreIsList);
        nativeTownStore.Scale = new Vector2(scale, scale);
        nativeTownStore.Position = new Vector2(rect.X, rect.Y) * scale;
        nativeTownStore.Size = new Vector2(rect.Width, rect.Height);
        var list = NativeStoreIsList;
        Place(nativeStoreTitle!, new(10, 12, rect.Width - 20, 32));
        Place(nativeStoreGold!, new(10, 46, rect.Width - 20, 20));
        Place(nativeStoreSubmit!, new(143, 263, 305, 28));
        Place(nativeStoreBack!, new(22, 263, 103, 28));
        Place(nativeStoreLeave!, new(rect.Width - 120, 263, 103, 28));
        if (!list) Place(nativeStoreLeave!, new(68, 263, 135, 28));
    }

    private bool TryShowNativeResidentMenu(Snapshot? snapshot, PlayerSnapshot player, DialogueEvent dialogue)
    {
        if (NativeTownStorePresentation.ForGreeting(snapshot, player, dialogue) is not { } resident) return false;
        // The explicit temporary Trade/Routes controls remain usable alongside the native interface.
        if (sidePanel!.Visible) return false;
        nativeResident = resident;
        nativeStoreId = player.ActiveStoreId != 0 ? player.ActiveStoreId : resident.StoreId;
        ShowNativeTownStore();
        SetNativeStoreMode(NativeStoreAction.Menu);
        return true;
    }

    private void ShowNativeStore(uint id)
    {
        if (nativeTownStore is null) return;
        if (NativeTownStoreOpen && nativeStoreId == id) return;
        nativeStoreId = id;
        nativeResident = NativeTownStorePresentation.ForStore(id);
        ShowNativeTownStore();
        SetNativeStoreMode(NativeStoreAction.Menu);
    }

    private void ShowNativeTownStore()
    {
        TryDismissNativeDialogue();
        HideNativeRightPanel();
        nativeTownStore!.Show();
        if (ClassicInterface) OpenClassicStore();
    }

    private void BackNativeTownStore()
    {
        if (ClassicInterface) {
            HandleClassicStoreEffect(classicStore.StoreESC());
            return;
        }
        if (CancelNativeSale()) return;
        if (nativeStoreMode != NativeStoreAction.Menu) SetNativeStoreMode(NativeStoreAction.Menu);
        else DismissNativeTownStore();
    }

    private void DismissNativeTownStore()
    {
        if (CancelNativeSale() || currentClient?.PendingCommandCount > 0) return;
        if (currentClientConnected && currentPlayer?.ActiveStoreId > 0) {
            CloseStoreRequested?.Invoke();
            return;
        }
        ResetNativeTownStore();
    }

    private void ResetNativeTownStore()
    {
        nativeTownStore?.Hide();
        classicStore.Close();
        classicStorePending = NativeTalk.None;
        nativeResident = null;
        nativeShopBehindDialogue = false;
        nativeTopicKey = null;
        nativeStoreId = 0;
        nativeStoreStock = null;
        nativeStoreSelection = null;
        nativeStoreListKey = null;
        nativeSale.Cancel();
    }

    private void SetNativeStoreMode(NativeStoreAction action)
    {
        nativeStoreMode = action;
        nativeSale.Cancel();
        nativeStoreSelection = null;
        nativeStoreListKey = null;
        layoutDirty = true;
        nativeTownStore!.QueueRedraw();
        ApplyNativeTownStore(nativeStoreStock, currentPlayer);
        hudChanges.Invalidate();
    }

    private void SelectNativeStoreAction(NativeStoreAction action)
    {
        if (action == NativeStoreAction.Talk) {
            SetNativeStoreMode(action);
            return;
        }
        if (!currentClientConnected || currentClient?.PendingCommandCount != 0) return;
        if (action == NativeStoreAction.Stash) {
            ResetNativeTownStore();
            OpenStashRequested?.Invoke();
            return;
        }
        if (currentPlayer?.ActiveStoreId != nativeStoreId)
            OpenStoreRequested?.Invoke(nativeStoreId);
        SetNativeStoreMode(action);
    }

    private void ApplyNativeTownStore(StoreSnapshot? stock, PlayerSnapshot? player)
    {
        nativeStoreStock = stock;
        if (!NativeTownStoreVisible) return;
        if (player is not { LevelId: 0, Life: > 0 } || !currentClientConnected) {
            ResetNativeTownStore();
            return;
        }
        if (ClassicInterface) {
            ApplyClassicStore(stock, player);
            return;
        }

        var list = NativeStoreIsList;
        var confirming = nativeSale.Offer is not null;
        var topicsOpen = nativeStoreMode == NativeStoreAction.Talk;
        nativeStoreChoices!.Visible = !list && !topicsOpen;
        nativeTownTopics!.Visible = topicsOpen;
        nativeStoreItems!.Visible = nativeStoreSubmit!.Visible = list && !confirming;
        nativeStoreBack!.Visible = topicsOpen || list && !confirming;
        nativeStoreLeave!.Visible = !topicsOpen && !confirming;
        nativeStoreLeave.Disabled = currentClient?.PendingCommandCount > 0;
        nativeSellPrompt!.Visible = nativeSellItem!.Visible = nativeSellPrice!.Visible =
            nativeSellYes!.Visible = nativeSellNo!.Visible = confirming;
        nativeStoreGold!.Text = list ? $"Gold {player.Gold:N0}" : "Would you like to:";
        if (topicsOpen && nativeResident is { } residentSpeaker) {
            nativeStoreTitle!.Text = $"Talk to {residentSpeaker.Name}";
            nativeStoreGold!.Text = "";
            UpdateNativeTownTopics(residentSpeaker);
            return;
        }
        if (!list) {
            nativeStoreTitle!.Text = nativeResident?.Title ?? "Shop";
            var actions = NativeTownStorePresentation.Actions(nativeResident, nativeStoreId, stock).ToHashSet();
            foreach (var (action, button) in nativeStoreButtons) {
                button.Visible = actions.Contains(action);
                if (action == NativeStoreAction.Talk && nativeResident is { } resident)
                    button.Text = $"Talk to {resident.Name}";
            }
            return;
        }

        var key = (nativeStoreMode, stock, (object)player.Inventory, (object)player.Belt, (object)player.Equipment);
        if (key != nativeStoreListKey) {
            nativeStoreListKey = key;
            FillNativeStoreRows(stock, player);
        }
        nativeStoreTitle!.Text = stock?.StoreId != nativeStoreId
            ? currentClient?.PendingCommandCount > 0 ? "Opening shop?" : "The shop is closed"
            : nativeStoreRows.Count == 0 ? "No items available" : NativeStoreLabel(nativeStoreMode);
        if (nativeSale.Offer is { } offer) {
            var current = nativeStoreRows.Find(row => SaleOffer(row) == offer);
            nativeSellItem!.Text = current?.Text ?? "This offer is no longer available.";
            nativeSellPrice!.Text = current?.Price?.ToString("N0") ?? "";
            nativeSellYes!.Disabled = current is null || currentClient?.PendingCommandCount != 0;
        }
        UpdateNativeStoreSubmit();
    }

    private void ObserveNativeTownTopics(Snapshot? snapshot, PlayerSnapshot? player)
    {
        nativeTownQuests = snapshot?.Quests ?? (IReadOnlyList<QuestSnapshot>)Array.Empty<QuestSnapshot>();
        uint? viewer = player?.LevelId == 0 ? player.EntityId : null;
        if (nativeGossipViewer == viewer) return;
        nativeGossipViewer = viewer;
        nativeGossipChoices = viewer is null ? [] : NativeTownDialogue.RollGossipChoices(Random.Shared.Next);
        nativeTopicKey = null;
    }

    private void UpdateNativeTownTopics(NativeResidentMenu resident)
    {
        var key = (resident.Towner, (object)nativeTownQuests);
        if (nativeTopicKey == key) return;
        nativeTopicKey = key;
        foreach (var child in nativeTownTopicRows!.GetChildren()) {
            nativeTownTopicRows.RemoveChild(child);
            child.QueueFree();
        }
        foreach (var topic in NativeTownDialogue.Topics(resident.Towner, nativeTownQuests,
                     nativeGossipChoices.ElementAtOrDefault(resident.Towner))) {
            var button = new Button { Name = topic.Gossip ? "NativeStoreGossip" : $"NativeStoreTopic{topic.Speech.MessageId}",
                Text = topic.Caption, Flat = true, ClipText = true, CustomMinimumSize = new Vector2(0, 24) };
            button.Pressed += () => PlayNativeTownTopic(topic.Speech);
            nativeTownTopicRows.AddChild(button);
        }
    }

    private void FillNativeStoreRows(StoreSnapshot? stock, PlayerSnapshot player)
    {
        nativeStoreRows.Clear();
        nativeStoreItems!.Clear();
        if (stock?.StoreId == nativeStoreId) {
            if (nativeStoreMode == NativeStoreAction.Buy) {
                foreach (var offer in stock.Items.OrderBy(offer => offer.StoreSlot))
                    AddNativeStoreRow(new(offer.StoreSlot, null, offer.ItemSeed, offer.State,
                        NativeItemName(offer.State), true, offer.Price, offer.HasOfferId ? offer.OfferId : null));
            } else if (nativeStoreMode == NativeStoreAction.RefillMana) {
                var quote = AuthoritativeStoreServiceQuotePresentation.ResolveRefillMana(stock, true, stock.Services?.RefillMana != false);
                AddNativeStoreRow(new(null, null, 0, null, "Restore mana", quote.CanInvoke, quote.Price));
            } else {
                for (var i = 0; i < player.Inventory.Count; i++)
                    AddNativeServiceItem(stock, PlayerItemLocation.Inventory, (uint)i, player.Inventory[i].ItemSeed, player.Inventory[i].State);
                foreach (var item in player.Belt)
                    AddNativeServiceItem(stock, PlayerItemLocation.Belt, item.Slot, item.ItemSeed, item.State);
                foreach (var item in player.Equipment)
                    AddNativeServiceItem(stock, PlayerItemLocation.Equipment, item.Slot, item.ItemSeed, item.State);
            }
        }
        var selected = nativeStoreRows.IndexOf(nativeStoreSelection!);
        if (selected >= 0) nativeStoreItems.Select(selected);
        else nativeStoreSelection = null;
    }

    private void AddNativeServiceItem(StoreSnapshot stock, PlayerItemLocation location, uint slot, uint seed, ItemStateSnapshot? item)
    {
        if (item is not { Deleted: false }) return;
        var reference = new PlayerItemReference { Location = location, Slot = slot, StableItemId = item.StableItemId };
        if (nativeStoreMode == NativeStoreAction.Sell) {
            // Native sells from the pack (Adria also accepts eligible belt items).
            if (location == PlayerItemLocation.Equipment || location == PlayerItemLocation.Belt && stock.StoreId == 1
                || NativeTownStorePresentation.SalePrice(stock, reference, item) is not { } price) return;
            AddNativeStoreRow(new(null, reference, seed, item, NativeItemName(item), true, price));
            return;
        }
        var action = nativeStoreMode switch {
            NativeStoreAction.Repair => StoreServiceQuoteAction.Repair,
            NativeStoreAction.Recharge => StoreServiceQuoteAction.Recharge,
            _ => StoreServiceQuoteAction.Identify,
        };
        var supported = action switch {
            StoreServiceQuoteAction.Repair => stock.Services?.Repair != false && item.MaxDurability > item.Durability,
            StoreServiceQuoteAction.Recharge => stock.Services?.Recharge != false && item.MaxCharges > item.Charges,
            _ => stock.Services?.Identify != false && !item.Identified && item.Magical != 0,
        };
        if (!supported) return;
        var quote = AuthoritativeStoreServiceQuotePresentation.ResolveItem(stock, reference, action, true, supported);
        if (quote.State == StoreServiceQuoteState.Unavailable) return;
        AddNativeStoreRow(new(null, reference, seed, item, NativeItemName(item), quote.CanInvoke, quote.Price));
    }

    private void AddNativeStoreRow(NativeStoreRow row)
    {
        // Store item graphics: an unusable item is drawn red through the infravision table, as stores.cpp does.
        var index = nativeStoreItems!.AddItem(row.Text, NativeDrawnIcon(row.State));
        nativeStoreItems.SetItemDisabled(index, !row.Payable);
        if (row.State is not null) nativeStoreItems.SetItemTooltip(index, Tip(DescribeItem(row.State)));
        nativeStoreRows.Add(row);
    }

    private void DrawNativeStorePrices()
    {
        if (nativeStoreItems is not { } list || nativeFont is null) return;
        var scroll = list.GetVScrollBar();
        var scrollWidth = scroll.Visible ? (int)scroll.Size.X : 0;
        for (var i = 0; i < nativeStoreRows.Count; i++) {
            if (nativeStoreRows[i].Price is not { } price) continue;
            var cell = list.GetItemRect(i, expand: true);
            var y = (int)(cell.Position.Y - scroll.Value);
            if (y < 0 || y + cell.Size.Y > list.Size.Y) continue;
            var bounds = NativeTownStorePresentation.PriceColumn(new(0, y, (int)list.Size.X, (int)cell.Size.Y), scrollWidth);
            var baseline = bounds.Y + (bounds.Height - nativeFont.GetHeight(12)) / 2 + nativeFont.GetAscent(12);
            var color = nativeStoreRows[i].Payable ? Colors.White : Colors.Gray;
            list.DrawString(nativeFont, new Vector2(bounds.X, baseline), price.ToString("N0"),
                HorizontalAlignment.Right, bounds.Width, 12, color);
        }
    }

    private NativeSaleOffer? SaleOffer(NativeStoreRow row)
        => nativeStoreMode == NativeStoreAction.Sell && row is { Payable: true, Item: { } item, State: { } state, Price: { } price }
            ? new(nativeStoreId, item.Location, item.Slot, row.Seed, item.StableItemId, state.CreateInfo, state.ItemIndex, price)
            : null;

    private void ConfirmNativeSale()
    {
        if (currentClient?.PendingCommandCount != 0 || currentPlayer?.ActiveStoreId != nativeStoreId) return;
        var current = nativeStoreRows.Find(row => SaleOffer(row) is { } offer && offer == nativeSale.Offer);
        if (nativeSale.TryConfirm(current is null ? null : SaleOffer(current)) && current?.Item is { } item)
            SellItemRequested?.Invoke(item);
        nativeStoreSelection = null;
        hudChanges.Invalidate();
        ApplyNativeTownStore(nativeStoreStock, currentPlayer);
    }

    private bool CancelNativeSale()
    {
        if (nativeSale.Offer is null) return false;
        nativeSale.Cancel();
        ApplyNativeTownStore(nativeStoreStock, currentPlayer);
        hudChanges.Invalidate();
        return true;
    }

    private static string NativeItemName(ItemStateSnapshot? item)
        => item is null ? "Item" : ItemPresentationStyle.ResolveName(item) ?? "Item";

    internal int NativeShopCarriedItemRow(uint seed, uint stableId)
        => nativeStoreMode == NativeStoreAction.Sell && nativeStoreItems?.IsVisibleInTree() == true
            ? nativeStoreRows.FindIndex(row => row.Seed == seed && row.Item?.StableItemId == stableId)
            : -1;


    private void UpdateNativeStoreSubmit()
    {
        nativeStoreSubmit!.Text = nativeStoreMode switch {
            NativeStoreAction.Buy => "Buy selected",
            NativeStoreAction.Sell => "Sell selected",
            _ => NativeStoreLabel(nativeStoreMode),
        };
        nativeStoreSubmit.Disabled = currentClient?.PendingCommandCount != 0
            || currentPlayer?.ActiveStoreId != nativeStoreId || nativeStoreSelection is not { Payable: true }
            || nativeStoreMode == NativeStoreAction.Buy && currentClient?.CanPurchase != true;
    }

    private void SubmitNativeStoreSelection()
    {
        UpdateNativeStoreSubmit();
        if (nativeStoreSubmit!.Disabled || nativeSale.Offer is not null || nativeStoreSelection is not { } row) return;
        if (SaleOffer(row) is { } sale) {
            nativeSale.Open(sale);
            hudChanges.Invalidate();
            ApplyNativeTownStore(nativeStoreStock, currentPlayer);
            nativeSellNo!.GrabFocus();
            return;
        }
        if (nativeStoreMode == NativeStoreAction.Buy && row.StoreSlot is { } slot) {
            PurchaseRequested?.Invoke(nativeStoreId, slot);
        } else if (nativeStoreMode == NativeStoreAction.RefillMana) {
            RefillManaRequested?.Invoke();
        } else if (row.Item is { } item) {
            switch (nativeStoreMode) {
            case NativeStoreAction.Repair: RepairItemRequested?.Invoke(item); break;
            case NativeStoreAction.Recharge: RechargeItemRequested?.Invoke(item); break;
            case NativeStoreAction.Identify: IdentifyItemRequested?.Invoke(item); break;
            }
        }
        nativeStoreSelection = null;
        hudChanges.Invalidate();
    }

    private static string NativeStoreLabel(NativeStoreAction action) => action switch {
        NativeStoreAction.Talk => "Talk",
        NativeStoreAction.Buy => "Buy items",
        NativeStoreAction.Sell => "Sell items",
        NativeStoreAction.Repair => "Repair items",
        NativeStoreAction.Identify => "Identify an item",
        NativeStoreAction.Recharge => "Recharge staves",
        NativeStoreAction.RefillMana => "Restore mana",
        NativeStoreAction.Stash => "Open stash",
        _ => "",
    };
}
