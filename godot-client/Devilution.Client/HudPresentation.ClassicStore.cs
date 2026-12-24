using Devilution.Client.PresentationAssets;
using Devilution.Client.Protocol;
using Devilution.Protocol.V1;
using Godot;

namespace Devilution.Client;

/**
 * Classic stores (stores.cpp): the native text rows, pentagram selector, dividers, gold line and slider drawn over
 * the 640x352 screen above the control panel. Selections become the existing store commands. Debug keeps the
 * Godot store controls.
 */
public partial class HudPresentation
{
    private const string ClassicTextBox = "data/textbox", ClassicTextBox2 = "data/textbox2", ClassicTextSlider = "data/textslid";
    private readonly NativeStoreText classicStore = new();
    private NativeTalk classicStorePending;
    private object? classicStoreKey;
    private int classicStoreScrollPressed = -1;

    internal NativeStoreText ClassicStore => classicStore;
    private bool ClassicStoreActive => ClassicInterface && nativeTownStore?.Visible == true;

    private void OpenClassicStore()
    {
        // Last among the HUD's controls, so it receives clicks before the control panel and the side panels.
        nativeTownStore!.MoveToFront();
        foreach (var child in nativeTownStore!.GetChildren())
            if (child is CanvasItem item) item.Visible = false;
        classicStorePending = NativeTalk.None;
        classicStoreKey = null;
        if (nativeResident is not { } resident) {
            classicStore.Close();
            return;
        }
        var data = ClassicStoreData(currentPlayer, nativeStoreStock);
        classicStore.Open(resident.Towner, data);
        // Wirt's menu depends on whether he has an item, which the host reports once his store is open.
        if (resident.StoreId == NativeStoreLists.WirtStore && !data.StoreReady && currentClientConnected) {
            OpenStoreRequested?.Invoke(resident.StoreId);
            classicStorePending = NativeTalk.Boy;
        }
        nativeTownStore.QueueRedraw();
    }

    private NativeStoreData ClassicStoreData(PlayerSnapshot? player, StoreSnapshot? stock)
    {
        var towner = nativeResident?.Towner ?? -1;
        var ready = player is not null && stock is not null && nativeStoreId != 0 && stock.StoreId == nativeStoreId
            && player.ActiveStoreId == nativeStoreId;
        var topics = towner < 0 ? [] : NativeTownDialogue.Topics(towner, nativeTownQuests,
            nativeGossipChoices.ElementAtOrDefault(towner));
        var quests = topics.Where(topic => !topic.Gossip).ToList();
        var vendor = ready ? NativeStoreLists.Vendor(stock, player) : [];
        var boy = nativeStoreId == NativeStoreLists.WirtStore;
        return new NativeStoreData {
            Towner = towner,
            StoreId = nativeStoreId,
            StoreReady = ready,
            Gold = player is null ? 0 : (long)player.Gold + player.StashGold,
            RoomForGold = player is null ? 0 : NativeItemRules.RoomForGold(player),
            Vendor = boy ? [] : vendor,
            Premium = ready ? NativeStoreLists.Premium(stock, player) : [],
            Boy = boy ? vendor.FirstOrDefault() : null,
            BoyWithheld = boy && ready && stock!.ItemWithheld,
            Sell = ready ? NativeStoreLists.Sell(stock!, player!) : [],
            Repair = ready ? NativeStoreLists.Repair(stock!, player!) : [],
            Recharge = ready ? NativeStoreLists.Recharge(stock!, player!) : [],
            Identify = ready ? NativeStoreLists.Identify(stock!, player!) : [],
            QuestTopics = quests.Select(topic => topic.Speech).ToList(),
            QuestTopicTitles = quests.Select(topic => topic.Caption).ToList(),
            Gossip = topics.FirstOrDefault(topic => topic.Gossip)?.Speech,
            CanPlace = state => player is not null && NativeStoreLists.CanPlace(player, state),
        };
    }

    private void ApplyClassicStore(StoreSnapshot? stock, PlayerSnapshot player)
    {
        if (!classicStore.IsOpen) {
            // A closing store waits for the host before it hides, so the admitted store is not reopened.
            if (player.ActiveStoreId == 0 && currentClient?.PendingCommandCount is null or 0) ResetNativeTownStore();
            return;
        }
        var key = (stock, player.Inventory, player.Belt, player.Equipment, player.Gold, player.StashGold, player.ActiveStoreId,
            nativeTownQuests, classicStorePending);
        if (Equals(key, classicStoreKey)) return;
        classicStoreKey = key;
        var data = ClassicStoreData(player, stock);
        if (classicStore.BoyLookPending && data.Boy is not null) {
            classicStore.SetData(data);
            AnswerClassicBoyLook(paid: true);
        } else if (classicStorePending != NativeTalk.None && data.StoreReady) {
            var page = classicStorePending;
            classicStorePending = NativeTalk.None;
            classicStore.SetData(data);
            classicStore.StartStore(page);
        } else {
            classicStore.Refresh(data);
        }
        nativeTownStore!.QueueRedraw();
    }

    // Native BoyEnter answers at once; the host answers the look by its own command result, matched by sequence in the
    // model so a later result cannot hide it. Without an answer in time the menu returns, as nothing is known about gold.
    private const double ClassicBoyLookTimeoutSeconds = 5;
    private double classicBoyLookDeadline;

    /** Main reports the queued look's sequence, which it also watches in the model; 0 when it could not be sent. */
    internal void TrackClassicBoyLook(ulong sequence)
    {
        classicBoyLookDeadline = sequence == 0 ? 0 : Now() + ClassicBoyLookTimeoutSeconds;
        if (sequence == 0) UnansweredClassicBoyLook();
    }

    /** A look refused for gold shows the native not-enough-gold page; any other refusal returns to the menu. */
    private void ObserveClassicBoyLook(AuthoritativeClientModel model)
    {
        if (classicBoyLookDeadline == 0) return;
        if (!classicStore.BoyLookPending) {
            classicBoyLookDeadline = 0;
            model.WatchCommandResult(0);
            return;
        }
        if (model.TakeWatchedCommandResult() is { Status: CommandStatus.Rejected } refused) {
            if (refused.RejectReason == CommandRejectReason.InsufficientResources) AnswerClassicBoyLook(paid: false);
            else UnansweredClassicBoyLook();
        } else if (Now() >= classicBoyLookDeadline) {
            model.WatchCommandResult(0);
            UnansweredClassicBoyLook();
        }
    }

    private void UnansweredClassicBoyLook()
    {
        classicBoyLookDeadline = 0;
        classicStore.BoyLookUnanswered();
        nativeTownStore?.QueueRedraw();
    }

    private void AnswerClassicBoyLook(bool paid)
    {
        classicBoyLookDeadline = 0;
        classicStore.BoyLookAnswered(paid);
        nativeTownStore?.QueueRedraw();
    }

    private void HandleClassicStoreEffect(NativeStoreEffect? effect)
    {
        nativeTownStore?.QueueRedraw();
        if (effect is not { } action) return;
        var item = action.Item?.Item;
        switch (action.Kind) {
        case NativeStoreEffectKind.OpenStore:
            if (currentPlayer?.ActiveStoreId != nativeStoreId) OpenStoreRequested?.Invoke(nativeStoreId);
            classicStorePending = action.Then;
            classicStoreKey = null;
            break;
        case NativeStoreEffectKind.Purchase:
            if (action.Item?.StoreSlot is not { } slot) break;
            if (action.Item.OfferId is { } offer) ClassicPurchaseRequested?.Invoke(nativeStoreId, slot, offer);
            else PurchaseRequested?.Invoke(nativeStoreId, slot);
            break;
        case NativeStoreEffectKind.PurchasePremium:
            if (action.Item?.StoreSlot is { } premiumSlot)
                ClassicPremiumPurchaseRequested?.Invoke(nativeStoreId, premiumSlot, action.Item.OfferId);
            break;
        case NativeStoreEffectKind.ViewBoyItem:
            ViewStoreItemRequested?.Invoke(nativeStoreId);
            break;
        case NativeStoreEffectKind.Sell when item is not null: SellItemRequested?.Invoke(item); break;
        case NativeStoreEffectKind.Repair when item is not null: RepairItemRequested?.Invoke(item); break;
        case NativeStoreEffectKind.Recharge when item is not null: RechargeItemRequested?.Invoke(item); break;
        case NativeStoreEffectKind.Identify when item is not null: IdentifyItemRequested?.Invoke(item); break;
        case NativeStoreEffectKind.RefillMana:
            // WitchRefillManaEnterImpl opens Adria's store, refills and closes it.
            if (currentPlayer?.ActiveStoreId != nativeStoreId) OpenStoreRequested?.Invoke(nativeStoreId);
            RefillManaRequested?.Invoke();
            CloseStoreRequested?.Invoke();
            break;
        case NativeStoreEffectKind.OpenStash:
            ResetNativeTownStore();
            OpenStashRequested?.Invoke();
            break;
        case NativeStoreEffectKind.Speech when action.Speech is { } speech:
            PlayNativeTownTopic(speech);
            break;
        case NativeStoreEffectKind.Close:
            CloseClassicStore();
            break;
        }
    }

    private void CloseClassicStore()
    {
        classicStore.Close();
        classicStorePending = NativeTalk.None;
        if (currentClientConnected && currentPlayer?.ActiveStoreId > 0) CloseStoreRequested?.Invoke();
        else ResetNativeTownStore();
    }

    /** CheckStoreBtn's outside click: StoreESC until the store is closed. */
    private void EscapeClassicStore()
    {
        for (var guard = 0; classicStore.IsOpen && guard < 8; guard++)
            if (classicStore.StoreESC() is { } effect) HandleClassicStoreEffect(effect);
        if (classicStore.IsOpen) CloseClassicStore();
    }

    private void ClassicStoreInput(InputEvent input)
    {
        if (!ClassicStoreActive) return;
        switch (input) {
        case InputEventMouseButton { ButtonIndex: MouseButton.WheelUp, Pressed: true }:
            InterfaceCue?.Invoke(NativeInterfaceCue.Focus);
            classicStore.StoreUp();
            break;
        case InputEventMouseButton { ButtonIndex: MouseButton.WheelDown, Pressed: true }:
            InterfaceCue?.Invoke(NativeInterfaceCue.Focus);
            classicStore.StoreDown();
            break;
        case InputEventMouseButton { ButtonIndex: MouseButton.Left, Pressed: true } click:
            var point = click.Position;
            switch (classicStore.CheckStoreBtn((int)Math.Floor(point.X), (int)Math.Floor(point.Y))) {
            case NativeStoreClick.Outside: EscapeClassicStore(); break;
            case NativeStoreClick.Enter:
                InterfaceCue?.Invoke(NativeInterfaceCue.Select);
                HandleClassicStoreEffect(classicStore.StoreEnter());
                break;
            case NativeStoreClick.ScrollUp:
                classicStoreScrollPressed = 0;
                InterfaceCue?.Invoke(NativeInterfaceCue.Focus);
                classicStore.StoreUp();
                break;
            case NativeStoreClick.ScrollDown:
                classicStoreScrollPressed = 1;
                InterfaceCue?.Invoke(NativeInterfaceCue.Focus);
                classicStore.StoreDown();
                break;
            }
            break;
        case InputEventMouseButton { ButtonIndex: MouseButton.Left, Pressed: false }:
            classicStoreScrollPressed = -1;
            break;
        case InputEventMouseButton:
            break;
        default:
            return;
        }
        nativeTownStore!.AcceptEvent();
        nativeTownStore.QueueRedraw();
    }

    /** PressKey's store keys: the arrows, Page Up, Page Down and Enter. Escape goes through StoreESC. */
    internal bool HandleClassicStoreKey(InputEventKey key)
    {
        if (!key.Pressed || !ClassicStoreActive || !classicStore.IsOpen) return false;
        switch (key.Keycode) {
        case Key.Up:
            InterfaceCue?.Invoke(NativeInterfaceCue.Focus);
            classicStore.StoreUp();
            break;
        case Key.Down:
            InterfaceCue?.Invoke(NativeInterfaceCue.Focus);
            classicStore.StoreDown();
            break;
        case Key.Pageup:
            InterfaceCue?.Invoke(NativeInterfaceCue.Focus);
            classicStore.StorePrior();
            break;
        case Key.Pagedown:
            InterfaceCue?.Invoke(NativeInterfaceCue.Focus);
            classicStore.StoreNext();
            break;
        case Key.Enter or Key.KpEnter when !key.AltPressed && !key.Echo:
            InterfaceCue?.Invoke(NativeInterfaceCue.Select);
            HandleClassicStoreEffect(classicStore.StoreEnter());
            break;
        default:
            return false;
        }
        nativeTownStore!.QueueRedraw();
        return true;
    }

    private void PlaceClassicStore(Rect2 main, float scale)
    {
        nativeTownStore!.Scale = new Vector2(scale, scale);
        nativeTownStore.Position = main.Position - new Vector2(0, NativeHudGeometry.SideHeight * scale);
        // The store owns the whole 640x480 screen: CheckStoreBtn takes every click, the control panel's included.
        nativeTownStore.Size = new Vector2(NativeHudGeometry.PanelWidth, NativeHudGeometry.SideHeight + NativeHudGeometry.PanelHeight);
    }

    /** DrawSText. */
    private void DrawClassicStore(Control canvas)
    {
        if (classicPainter is not { } painter || !classicStore.IsOpen) return;
        painter.Palette = nativePalette;
        var full = classicStore.IsTextFullSize;
        var box = full ? ClassicTextBox : ClassicTextBox2;
        // DrawQTextBack and DrawSTextBack.
        painter.DrawClx(canvas, box, 0, new NativeClxAnchor(full ? 24 : 344, 327));
        canvas.DrawRect(full ? new Rect2(27, 28, 585, 297) : new Rect2(347, 28, 265, 297), new Color(0, 0, 0, 0.5f));
        var lines = classicStore.Lines;
        for (var i = 0; i < lines.Count; i++) {
            if (lines[i].IsDivider) DrawClassicStoreLine(canvas, box, NativeStoreText.PaddingTop + i * NativeStoreText.SmallLineHeight
                + NativeStoreText.TextHeight / 2);
            else if (lines[i].HasText) PrintClassicStoreString(canvas, painter, i, lines[i].Text, lines[i].Flags, lines[i].Value);
        }
        if (classicStore.RenderGold)
            PrintClassicStoreString(canvas, painter, 1, $"Your gold: {NativeInfoBox.FormatInteger(classicStore.Gold)}",
                NativeUiFlags.ColorWhitegold | NativeUiFlags.AlignRight, 0, margin: 28);
        if (classicStore.HasScrollbar) DrawClassicStoreSlider(canvas, painter);
    }

    private void PrintClassicStoreString(Control canvas, NativeMenuPainter painter, int line, string text, NativeUiFlags flags,
        int price, int? margin = null)
    {
        var rect = classicStore.RowRect(line, margin);
        const int width = NativeHudGeometry.PanelWidth, height = 480;
        painter.DrawText(canvas, text, rect, flags, width, height);
        if (price > 0) painter.DrawText(canvas, NativeInfoBox.FormatInteger(price), rect, flags | NativeUiFlags.AlignRight, width, height);
        if (classicStore.CurrentLine != line || margin is not null) return;
        // DrawSelector: pentagrams 20 pixels left of the text and 5 pixels right of it.
        var lineWidth = NativeUiTextLayout.LineWidth(text, painter.Metrics(NativeUiFonts.Size(flags)));
        var centered = (flags & NativeUiFlags.AlignCenter) != 0;
        var left = rect.X - 20 + (centered ? (rect.Width - lineWidth) / 2 : 0);
        var right = centered ? rect.X + (rect.Width - lineWidth) / 2 + lineWidth + 5 : rect.X + rect.Width + 5;
        var frame = NativeMenuAnimation.PentSpinFrame(classicPentTicks);
        painter.DrawClx(canvas, NativeMenuArt.PentSpn2, frame, new NativeClxAnchor(left, rect.Y + 13));
        painter.DrawClx(canvas, NativeMenuArt.PentSpn2, frame, new NativeClxAnchor(right, rect.Y + 13));
    }

    /** DrawSLine copies three rows of the box's top border (screen y 25) to the divider row. */
    private void DrawClassicStoreLine(Control canvas, string box, int y)
    {
        if (nativeUi?.Frame(box, 0, nativePalette) is not { } texture) return;
        var full = classicStore.IsTextFullSize;
        var x = full ? 26 : 346;
        var width = full ? 587 : 267;
        var boxTop = 327 - texture.GetHeight() + 1;
        canvas.DrawTextureRectRegion(texture, new Rect2(x, y, width, 3),
            new Rect2(x - (full ? 24 : 344), 25 - boxTop, width, 3));
    }

    /** DrawSSlider(4, 20) at x 601. */
    private void DrawClassicStoreSlider(Control canvas, NativeMenuPainter painter)
    {
        const int top = 4 * 12 + 44, bottom = 20 * 12 + 44, x = 601;
        painter.DrawClx(canvas, ClassicTextSlider, classicStoreScrollPressed == 0 ? 11 : 9, new NativeClxAnchor(x, top));
        painter.DrawClx(canvas, ClassicTextSlider, classicStoreScrollPressed == 1 ? 10 : 8, new NativeClxAnchor(x, bottom));
        for (var y = top + 12; y < bottom; y += 12)
            painter.DrawClx(canvas, ClassicTextSlider, 13, new NativeClxAnchor(x, y));
        painter.DrawClx(canvas, ClassicTextSlider, 12, new NativeClxAnchor(x, top + 12 + classicStore.SliderThumbOffset()));
    }
}
