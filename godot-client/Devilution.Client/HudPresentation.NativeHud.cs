using Devilution.Client.PresentationAssets;
using Devilution.Protocol.V1;
using Godot;

namespace Devilution.Client;

public partial class HudPresentation
{
    private NativeUiAssets? nativeUi;
    private Control? nativePanel, nativeLeftPanel;
    private Label? nativeReconnectInfo;
    private string? nativeReconnectMessage;
    private readonly List<Button> nativePanelButtons = [];
    private string nativePalette = NativeUiCatalogFormat.TownPalette;
    private FontFile? nativeFont;
    private Texture2D? nativeSpellIcon;
    private bool nativeTalkOpen;
    private string nativeTalkText = "";
    private NativeHudService nativeService;
    private Vector2 nativeInventoryOrigin;
    private NativeUiRect nativeMainRect;
    private int? nativeDurabilityStart;
    private object? nativeDurabilityEquipment;
    private (int Life, int LifeMax, int Mana, int ManaMax, bool Hostile)? nativeFlaskKey;

    internal bool HasNativeHud => nativePanel is not null;
    internal event Action? ToggleFriendlyRequested;

    private void InstallNativeHud()
    {
        nativeUi = new NativeUiAssets();
        if (nativeUi.Catalog is null) return;

        nativePanel = new Control {
            Name = "NativeControlPanel", MouseFilter = Control.MouseFilterEnum.Stop,
            TextureFilter = CanvasItem.TextureFilterEnum.Nearest, ZIndex = 1,
        };
        nativePanel.Draw += DrawNativeControlPanel;
        AddChild(nativePanel);
        for (var i = 0; i < NativeHudGeometry.Buttons.Length; i++) {
            var index = i;
            var label = new[] { "Character", "Quests", "Automap", "Menu", "Inventory", "Spellbook", "Talk", "Friendly mode" }[i];
            var button = new Button {
                Name = $"Native{label.Replace(" ", "")}Button", TooltipText = Tip(label),
                Flat = true, FocusMode = Control.FocusModeEnum.None,
            };
            Place(button, NativeHudGeometry.Buttons[i]);
            button.Pressed += () => ActivateNativePanelButton(index);
            button.ButtonDown += nativePanel.QueueRedraw;
            button.ButtonUp += nativePanel.QueueRedraw;
            nativePanel.AddChild(button);
            nativePanelButtons.Add(button);
        }
        var spellButton = new Button {
            Name = "NativeReadiedSpell", Flat = true, TooltipText = Tip("Choose a spell"), FocusMode = Control.FocusModeEnum.None,
        };
        Place(spellButton, NativeHudGeometry.Spell);
        spellButton.Pressed += () => {
            InterfaceCue?.Invoke(NativeInterfaceCue.Panel);
            if (OpenClassicSpeedbook()) return;
            OpenNativeHudPage(0, spellSources);
        };
        nativePanel.AddChild(spellButton);

        combatBeltQuickUseRow.Reparent(nativePanel, keepGlobalTransform: false);
        combatBeltQuickUseRow.GetChild<Label>(0).Hide();
        combatBeltQuickUseRow.AddThemeConstantOverride("separation", 0);
        Place(combatBeltQuickUseRow, NativeHudGeometry.Belt);
        foreach (var button in combatBeltQuickUseButtons) {
            button.CustomMinimumSize = new Vector2(NativeHudGeometry.SlotSize, NativeHudGeometry.SlotSize);
            button.Flat = true;
            button.GuiInput += input => HandleNativeBeltPointer(button, input);
        }

        // The native info box has its own label. Generic session and command status cannot overwrite it.
        statusPanel.Hide();
        nativeReconnectInfo = new Label {
            Name = "NativeReconnectInfo", MouseFilter = Control.MouseFilterEnum.Ignore,
            AutowrapMode = TextServer.AutowrapMode.WordSmart, HorizontalAlignment = HorizontalAlignment.Center,
            VerticalAlignment = VerticalAlignment.Center, Visible = false,
        };
        Place(nativeReconnectInfo, NativeHudGeometry.Info);
        nativePanel.AddChild(nativeReconnectInfo);

        sessionWarning.Reparent(this, keepGlobalTransform: false);
        sessionWarning.MouseFilter = Control.MouseFilterEnum.Ignore;
        sessionWarning.ZIndex = 2;
        sidePanel!.Hide();
        sidePanel.ZIndex = 2;
        sidePanel.ClipContents = true;
        sidePanel.AddThemeStyleboxOverride("panel", new StyleBoxEmpty());
        sections.AddThemeStyleboxOverride("panel", new StyleBoxEmpty());
        for (var page = 0; page < sections.GetChildCount(); page++)
            sections.GetChild<ScrollContainer>(page).VerticalScrollMode = ScrollContainer.ScrollMode.ShowNever;
        sidePanel.TextureFilter = CanvasItem.TextureFilterEnum.Nearest;
        sections.SetMeta("native_menu_button", nativePanelButtons[3]);
        sections.TabChanged += _ => CloseNativeGoldSplit();
        nativePointerManaged = true;
        InstallNativeHudPages();
        InstallNativeMapAndPointer();
        InstallClassicPanel();
        ApplyNativeUiTheme();
    }

    private void ApplyNativeReconnectInfo(string? reconnect)
    {
        if (nativeReconnectInfo is not { } info || reconnect == nativeReconnectMessage) return;
        nativeReconnectMessage = reconnect;
        info.Text = reconnect ?? "";
        info.Visible = reconnect is not null;
    }

    private void ApplyNativeUiTheme()
    {
        if (nativeUi is null || nativePanel is null) return;
        nativeFont = nativeUi.Font(12, nativePalette);
        var theme = new Theme { DefaultFont = nativeFont, DefaultFontSize = 12 };
        var text = highContrastToggle.ButtonPressed ? Colors.White : nativeUi.PaletteColor(nativePalette, 148);
        foreach (var type in new[] { "Label", "Button", "OptionButton", "CheckButton", "LineEdit", "ItemList", "TabContainer", "TabBar", "PopupMenu" }) {
            theme.SetColor("font_color", type, text);
            theme.SetColor("font_hover_color", type, Colors.White);
            theme.SetColor("font_selected_color", type, Colors.White);
        }
        var surface = new StyleBoxFlat {
            BgColor = new Color(0.055f, 0.032f, 0.024f),
            BorderColor = highContrastToggle.ButtonPressed ? Colors.White : nativeUi.PaletteColor(nativePalette, 201),
            BorderWidthTop = 1, BorderWidthBottom = 1, BorderWidthLeft = 1, BorderWidthRight = 1,
            ContentMarginLeft = 4, ContentMarginRight = 4, ContentMarginTop = 3, ContentMarginBottom = 3,
        };
        var textBox = NativeTextBoxStyle();
        theme.SetStylebox("panel", "PanelContainer", (StyleBox?)textBox ?? surface);
        theme.SetStylebox("panel", "TabContainer", surface);
        theme.SetStylebox("panel", "ItemList", surface);
        theme.SetStylebox("normal", "LineEdit", surface);
        theme.SetStylebox("normal", "Button", surface);
        theme.SetStylebox("tab_selected", "TabContainer", surface);
        theme.SetStylebox("tab_unselected", "TabContainer", surface);
        nativePanel.Theme = theme;
        sidePanel!.Theme = theme;
        if (nativeLeftPanel is not null) nativeLeftPanel.Theme = theme;
        if (nativeRightPanel is not null) nativeRightPanel.Theme = theme;
        if (nativeTownStore is not null) nativeTownStore.Theme = theme;
        ApplyNativeStoreTheme();
        sessionWarning.Theme = theme;
        victory.Theme = theme;
        if (nativeGoldSplit is not null) nativeGoldSplit.Theme = theme;
        if (nativeDialogue is not null) nativeDialogue.Theme = theme;
    }

    private StyleBoxTexture? NativeTextBoxStyle()
    {
        if (nativeUi?.Frame("data/textbox2", 0, nativePalette) is not { } frame) return null;
        var style = new StyleBoxTexture { Texture = frame };
        foreach (var side in new[] { Side.Left, Side.Top, Side.Right, Side.Bottom }) {
            style.SetTextureMargin(side, 8);
            style.SetContentMargin(side, 8);
        }
        return style;
    }

    private void ActivateNativePanelButton(int index)
    {
        if (nativePanel is null || NativeTownStoreVisible) return;
        InterfaceCue?.Invoke(NativeInterfaceCue.Panel);
        if (OpenClassicPanelButton(index)) return;
        switch (index) {
        case 0: ToggleNativeLeftSheet(nativeCharacterSheet!); break;
        case 1: ToggleNativeLeftSheet(nativeQuestLog!); break;
        case 2: ToggleNativeAutomap(); break;
        case 3:
            if (sidePanel!.Visible) CloseNativeSidePanel();
            else OpenNativeHudPage(0);
            layoutDirty = true;
            hudChanges.Invalidate();
            spellChanges.Invalidate();
            break;
        case 4: ToggleNativeRightSheet(nativeInventorySheet!); break;
        case 5: ToggleNativeRightSheet(nativeSpellbook!); break;
        case 6:
            nativeTalkOpen = !nativeTalkOpen;
            nativePanel.QueueRedraw();
            break;
        case 7: ToggleFriendlyRequested?.Invoke(); break;
        }
    }

    private void ToggleNativeRightSheet(Control sheet)
    {
        if (sheet.IsVisibleInTree()) HideNativeRightPanel();
        else ShowNativeRightSheet(sheet);
    }

    private void ShowNativeRightSheet(Control sheet)
    {
        if (sidePanel!.Visible) HideNativeSidePanel();
        var inventory = ReferenceEquals(sheet, nativeInventorySheet);
        if (!inventory) {
            CloseClassicStash();
            nativeInventoryDrag = null;
            CloseNativeGoldSplit();
        }
        nativeInventorySheet!.Visible = inventory;
        nativeSpellbook!.Visible = !inventory;
        nativeRightPanel!.Show();
        layoutDirty = true;
        hudChanges.Invalidate();
        ApplyNativeSpellFrames();
    }

    private void HideNativeRightPanel()
    {
        // CloseInventory closes the stash too.
        CloseClassicStash();
        if (nativeRightPanel?.Visible != true) return;
        nativeRightPanel.Hide();
        nativeInventoryDrag = null;
        CloseNativeGoldSplit();
        layoutDirty = true;
        hudChanges.Invalidate();
    }

    private void CloseNativeSidePanel()
    {
        switch (nativeService.CloseIntent) {
        case Command.IntentOneofCase.CloseStoreRequested: CloseStoreRequested?.Invoke(); return;
        case Command.IntentOneofCase.CloseStashRequested: CloseStashRequested?.Invoke(); return;
        default: HideNativeSidePanel(); return;
        }
    }

    private void HideNativeSidePanel()
    {
        sidePanel!.Hide();
        CloseNativeGoldSplit();
        layoutDirty = true;
    }

    private void OpenNativeHudPage(int page, Control? scrollTo = null)
    {
        HideNativeRightPanel();
        sidePanel!.Show();
        sections.CurrentTab = page;
        layoutDirty = true;
        hudChanges.Invalidate();
        if (scrollTo is not null && sections.GetChild(page) is ScrollContainer scroll)
            scroll.CallDeferred(ScrollContainer.MethodName.EnsureControlVisible, scrollTo);
    }

    private void ToggleNativeLeftSheet(Control sheet)
    {
        CloseClassicStash();
        var opening = nativeLeftPanel!.Visible == false || !sheet.Visible;
        nativeCharacterSheet!.Visible = ReferenceEquals(sheet, nativeCharacterSheet);
        nativeQuestLog!.Visible = ReferenceEquals(sheet, nativeQuestLog);
        nativeLeftPanel.Visible = opening;
        layoutDirty = true;
        hudChanges.Invalidate();
    }

    private void UpdateNativeHudLayout(Vector2 size)
    {
        if (size.X <= 0 || size.Y <= 0) { layoutDirty = true; return; }
        var scale = Math.Min(1f, Math.Min(size.X / 640f, size.Y / 480f));
        var width = (int)(size.X / scale);
        var height = (int)(size.Y / scale);
        var geometry = NativeHudGeometry.Calculate(width, height);
        nativeMainRect = geometry.Main;
        LayoutClassicPanel(width, geometry.Main, geometry.Left);
        var main = ToRect(geometry.Main, scale);
        var leftOpen = nativeLeftPanel!.Visible;
        var rightOpen = sidePanel!.Visible || nativeRightPanel!.Visible;
        var durabilityStart = NativeHudGeometry.DurabilityStart(geometry.Main, geometry.Left, geometry.Right, leftOpen, rightOpen);
        if (nativeDurabilityStart != durabilityStart) {
            nativeDurabilityStart = durabilityStart;
            nativePanel!.QueueRedraw();
        }
        nativeInventoryOrigin = ToRect(geometry.Right, scale).Position;
        nativePanel!.Position = main.Position;
        nativePanel.Scale = new Vector2(scale, scale);
        nativePanel.Size = new Vector2(NativeHudGeometry.PanelWidth, NativeHudGeometry.PanelHeight);
        sessionWarning.Position = new(12, 12);
        sessionWarning.Size = new(Math.Max(1, size.X - 24), 0);
        if (leftOpen) {
            var left = ToRect(geometry.Left, scale);
            nativeLeftPanel.Position = left.Position;
            nativeLeftPanel.Scale = nativePanel.Scale;
        }
        nativeRightPanel!.Position = nativeInventoryOrigin;
        nativeRightPanel.Scale = nativePanel.Scale;
        if (sidePanel.Visible) {
            var side = ToRect(geometry.Right, scale);
            var tabHeight = Math.Max(0, sections.GetTabBar().GetCombinedMinimumSize().Y + 4);
            sidePanel.Scale = nativePanel.Scale;
            var top = Math.Max(0f, side.Position.Y - tabHeight * scale);
            sidePanel.Size = new Vector2(NativeHudGeometry.SideWidth,
                Math.Max(1, Math.Min(NativeHudGeometry.SideHeight + tabHeight, (main.Position.Y - top) / scale)));
            // The active tab's minimum can widen the panel beyond the native sheet.
            sidePanel.Position = new Vector2(HudViewportLayout.NativeSidePanelX(size.X, side.Position.X,
                sidePanel.Size.X * scale), top);
        } else {
            sidePanel.Position = new Vector2(size.X, 0);
            sidePanel.Size = Vector2.Zero;
        }
        PlayArea = ToRect(NativeHudGeometry.Viewport(width, height, leftOpen, rightOpen), scale);
        victory.Position = PlayArea.Position + new Vector2(0, 12);
        victory.Size = new Vector2(PlayArea.Size.X, 80);
        if (nativeMapCanvas is not null) nativeMapCanvas.Size = size;
        if (nativeLootCanvas is not null) nativeLootCanvas.Size = size;
        if (nativeGoldSplit is not null) {
            // control_gold.cpp::DrawGoldSplit bottom anchor is Inventory + (30,178).
            var origin = nativeInventorySheet?.IsVisibleInTree() == true
                ? nativeInventorySheet.GetGlobalRect().Position : nativeInventoryOrigin;
            nativeGoldSplit.Position = origin + new Vector2(30, 179 - nativeGoldSplit.Size.Y) * scale;
        }
        if (nativeDialogue is not null)
            nativeDialogue.Position = new Vector2((size.X - nativeDialogue.Size.X * scale) / 2, Math.Max(0, (main.Position.Y - nativeDialogue.Size.Y * scale) / 2));
        if (nativeGoldSplit is not null) nativeGoldSplit.Scale = nativePanel.Scale;
        if (nativeDialogue is not null) nativeDialogue.Scale = nativePanel.Scale;
        PlaceNativeTownStore(size, main, scale);
        PlaceClassicHelp(main, scale);
        nativeMapCanvas?.QueueRedraw();
    }

    internal bool BlocksNativeWorldPointer(Vector2 position)
    {
        if (!HasNativeHud || !Visible) return false;
        var scale = nativePanel!.Scale.X;
        var native = position / scale;
        return NativeHudGeometry.CoversFlaskDome(nativeMainRect, native.X, native.Y)
            || Covers(nativePanel) || Covers(sidePanel) || Covers(nativeLeftPanel)
            || Covers(nativeRightPanel) || NativeTownStoreVisible
            || Covers(nativeGoldSplit) || Covers(nativeDialogue);

        bool Covers(Control? panel) => panel?.IsVisibleInTree() == true && panel.GetGlobalRect().HasPoint(position);
    }

    private void ApplyNativeHudState(Snapshot? snapshot, PlayerSnapshot? player, IReadOnlyList<GameEvent> events, ulong eventEnd,
        string? worldPalette)
    {
        if (nativePanel is null) return;
        var palette = worldPalette ?? NativeUiAssets.PreviewPalette(player?.LevelId ?? 0);
        if (nativePalette != palette) {
            nativePalette = palette;
            ApplyNativeUiTheme();
            ApplyNativeSpellFrames();
            nativeFlaskKey = null;
            nativeDialogue?.QueueRedraw();
            nativeTownStore?.QueueRedraw();
            nativeInventorySheet?.QueueRedraw();
            nativeSpellbook?.QueueRedraw();
            nativeCharacterSheet?.QueueRedraw();
            foreach (var button in nativeStatButtons) button.QueueRedraw();
            nativeGoldSplit?.QueueRedraw();
            nativeMapCanvas?.QueueRedraw();
            nativeLootCanvas?.QueueRedraw();
        }
        var service = new NativeHudService(player?.ActiveStoreId ?? 0, player?.StashOpen == true);
        var nativeStoreReady = currentClientConnected && player is { LevelId: 0, Life: > 0 };
        if (NativeTownStorePresentation.ShowAdmittedStore(nativeStoreReady, service.StoreId, nativeStoreId,
                NativeTownStoreOpen, sidePanel!.Visible)) {
            ShowNativeStore(service.StoreId);
        } else if (service != nativeService && service.Page is { } page && !(ClassicInterface && page == 3)
            && (page != 2 || sidePanel.Visible || currentClientConnected && player?.LevelId != 0)) {
            OpenNativeHudPage(page);
        }
        if (nativeService.DismissesPage(service, sections.CurrentTab)) HideNativeSidePanel();
        if (nativeService.StoreId != 0 && service.StoreId == 0 && NativeTownStoreOpen)
            ResetNativeTownStore();
        nativeService = service;

        var flasks = (player?.Life ?? 0, player?.LifeMaximum ?? 0,
            player?.HasNativeMana == true ? player.NativeMana : player?.Mana ?? 0,
            player?.HasNativeManaMaximum == true ? player.NativeManaMaximum : player?.ManaMaximum ?? 0,
            player?.HostileMode == true);
        var experience = infoOptions.ExperienceBar ? (player?.Experience, player?.CharacterLevel) : default;
        if (nativeFlaskKey != flasks || !ReferenceEquals(nativeDurabilityEquipment, player?.Equipment)
            || nativeExperienceKey != experience) {
            nativeExperienceKey = experience;
            nativeFlaskKey = flasks;
            nativeDurabilityEquipment = player?.Equipment;
            nativePanel.QueueRedraw();
        }
        ObserveNativeTownTopics(snapshot, player);
        ApplyNativeHudPages(snapshot, player, events, eventEnd);
        ApplyNativeTownStore(snapshot?.ActiveStore, player);
        if (player is null) HideNativeRightPanel();
        if (player is null && (sidePanel!.Visible || nativeLeftPanel!.Visible)) {
            sidePanel.Hide();
            nativeLeftPanel!.Hide();
            layoutDirty = true;
        }
    }

    private (uint? Experience, uint? Level) nativeExperienceKey;

    private void DrawNativeControlPanel()
    {
        var canvas = nativePanel!;
        var panelSheet = nativeTalkOpen ? "ctrlpan/talkpanl" : "ctrlpan/panel8";
        DrawNativePart(canvas, panelSheet, 0, new(0, 16, 640, 128), Vector2.Zero);
        var (life, lifeMax, mana, manaMax, hostile) = nativeFlaskKey.GetValueOrDefault();
        DrawNativeFlask(canvas, 0, 96, life, lifeMax, panelSheet);
        DrawNativeFlask(canvas, 1, 464, mana, manaMax, panelSheet);
        for (var i = 0; i < 6; i++)
            if (nativePanelButtons[i].IsPressed())
                DrawNativeFrame(canvas, "ctrlpan/panel8bu", i, ToRect(NativeHudGeometry.Buttons[i], 1).Position);
        DrawNativeFrame(canvas, "ctrlpan/p8but2", nativePanelButtons[6].IsPressed() || nativeTalkOpen ? 1 : 0, new Vector2(87, 91));
        DrawNativeFrame(canvas, "ctrlpan/p8but2", (hostile ? 4 : 2) + (nativePanelButtons[7].IsPressed() ? 1 : 0), new Vector2(527, 91));
        if (nativeTalkOpen) {
            DrawNativeFrame(canvas, "ctrlpan/talkbutt", 0, new Vector2(175, 69));
            if (nativeFont is not null)
                canvas.DrawString(nativeFont, new Vector2(174, 50), nativeTalkText, HorizontalAlignment.Left, 290, 12, Colors.White);
        } else if (nativeSpellIcon is not null) {
            canvas.DrawTexture(nativeSpellIcon, ToRect(NativeHudGeometry.Spell, 1).Position);
        }
        if ((highContrastToggle.ButtonPressed || infoOptions.ResourceValues) && nativeFont is not null) {
            canvas.DrawString(nativeFont, new Vector2(98, 49), $"{Math.Max(0, life) >> 6}/{lifeMax >> 6}", HorizontalAlignment.Center, 88, 16, Colors.White);
            canvas.DrawString(nativeFont, new Vector2(464, 49), $"{Math.Max(0, mana) >> 6}/{Math.Max(0, manaMax) >> 6}", HorizontalAlignment.Center, 88, 16, Colors.White);
        }
        DrawExperienceBar(canvas);
        DrawNativeDurability(canvas);
        DrawClassicPanel(canvas);
    }

    private void DrawNativeFlask(CanvasItem canvas, int frame, int x, int current, int maximum, string panelSheet)
    {
        var (lowerEmpty, upperEmpty) = NativeHudGeometry.FlaskRows(current, maximum);
        DrawNativePart(canvas, "ctrlpan/p8bulbs", frame, new(0, 16, 88, lowerEmpty), new Vector2(x, 0));
        DrawNativePart(canvas, "ctrlpan/p8bulbs", frame, new(11, 3, 62, 13), new Vector2(x + 11, -13), skipIndexZero: true);
        DrawNativePart(canvas, panelSheet, 0, new(x + 11, 3 + upperEmpty, 62, 13 - upperEmpty), new Vector2(x + 11, upperEmpty - 13), skipIndexZero: true);
    }

    private void DrawNativeDurability(CanvasItem canvas)
    {
        if (currentPlayer is null || nativeDurabilityStart is not { } x) return;
        foreach (var slot in new uint[] { 0, 6, 4, 5 }) {
            var state = currentPlayer.Equipment.FirstOrDefault(item => item.Slot == slot)?.State;
            if (state is null || state.MaxDurability <= 0 || state.Durability > 5) continue;
            var icon = NativeEquipmentIcon(slot, state.ItemType);
            if (nativeUi?.Frame("items/duricons", icon, nativePalette) is not { } texture) continue;
            var height = texture.GetHeight();
            var goldRows = NativeHudGeometry.DurabilityGoldRows(height, state.Durability);
            var redRows = height - goldRows;
            DrawNativePart(canvas, "items/duricons", icon, new(0, 0, 32, redRows), new Vector2(x, -17 - height));
            DrawNativePart(canvas, "items/duricons", icon + 8, new(0, redRows, 32, goldRows), new Vector2(x, -17 - goldRows));
            x -= 32 + 8;
        }
    }

    private static int NativeEquipmentIcon(uint slot, int itemType) => slot switch {
        0 => 3, 6 => 2, _ => itemType switch { 1 => 1, 2 => 5, 3 => 6, 4 => 4, 10 => 7, _ => 0 },
    };

    private void DrawNativeFrame(CanvasItem canvas, string sheet, int frame, Vector2 position)
    {
        if (nativeUi?.Frame(sheet, frame, nativePalette) is { } texture) canvas.DrawTexture(texture, position);
    }

    private void DrawNativePart(CanvasItem canvas, string sheet, int frame, NativeUiRect source, Vector2 position,
        bool skipIndexZero = false)
    {
        if (source.Width <= 0 || source.Height <= 0
            || nativeUi?.TryGetFrame(sheet, frame, out var texture, out var region, nativePalette, skipIndexZero: skipIndexZero) != true) return;
        var src = ToRect(source, 1);
        src.Position += region.Position;
        canvas.DrawTextureRectRegion(texture, new Rect2(position, src.Size), src);
    }

    private static Rect2 ToRect(NativeUiRect rect, float scale) => new(rect.X * scale, rect.Y * scale, rect.Width * scale, rect.Height * scale);

    private static void Place(Control control, NativeUiRect rect)
    {
        control.Position = new Vector2(rect.X, rect.Y);
        control.Size = new Vector2(rect.Width, rect.Height);
    }
}
