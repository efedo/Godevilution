using Devilution.Client.PresentationAssets;
using Devilution.Client.Protocol;
using Devilution.Protocol.V1;
using Godot;

namespace Devilution.Client;

public partial class HudPresentation
{
    private Control? nativeCharacterSheet, nativeInventorySheet, nativeSpellbook, nativeQuestLog;
    private Control? nativeDialogue, nativeRightPanel;
    internal event Action? NativeDialogueDismissed;

    internal bool TryDismissNativeDialogue()
    {
        if (nativeDialogue?.Visible != true)
            return false;
        nativeDialogue.Hide();
        return true;
    }
    private Label? nativeDialogueText, nativeQuestText;
    private readonly List<Button> nativeSpellRows = [];
    private readonly List<Label> nativeSpellTitles = [], nativeSpellDetails = [];
    private readonly List<Label> nativeCharacterLabels = [];
    private readonly Button[] nativeStatButtons = new Button[4];
    private readonly Button[] nativeSpellTabs = new Button[4];
    private readonly Label[] nativeStatValues = new Label[8];
    private readonly Label[] nativeCombatValues = new Label[6];
    private Label? nativeIdentity, nativeClass, nativeLevel, nativeExperience, nativeNextExperience, nativeGold, nativeStatPoints;
    private Label? nativeLife, nativeMana, nativeCurrentLife, nativeCurrentMana;
    private int nativeSpellPage;
    private IReadOnlyList<AuthoritativeSpellSource> nativeSpellSources = [];
    private AuthoritativeSpellSource? nativeSelectedSpell;
    private (object Sources, string? Selected, int Page, uint Ability, bool Visible, bool Connected, string Palette,
        uint Level, uint CharacterLevel, int Mana, object? Equipment, bool SourcesVisible)? spellFrameKey;
    private GameEvent? nativeLastDialogue;
    private ulong nativeEventEnd;
    private static readonly uint[][] NativeSpellPages = [
        [0, 1, 30, 31, 2, 34, 20], [32, 6, 33, 3, 7, 4, 8],
        [10, 11, 29, 12, 15, 14, 13], [18, 21, 23, 24, 36, 35, 25],
    ];
    internal event Action<AuthoritativeSpellSource>? NativeSpellReadied;

    private void InstallNativeHudPages()
    {
        nativeLeftPanel = CreateNativeSidePanel("NativeLeftPanel");
        nativeRightPanel = CreateNativeSidePanel("NativeRightPanel");
        nativeCharacterSheet = AddNativeBoard(nativeLeftPanel, "NativeCharacterSheet", "data/charbg");
        nativeIdentity = NativeField(nativeCharacterSheet, new(9, 14, 150, 24));
        nativeClass = NativeField(nativeCharacterSheet, new(161, 14, 149, 24));
        nativeLevel = NativeField(nativeCharacterSheet, new(57, 52, 57, 24));
        nativeExperience = NativeField(nativeCharacterSheet, new(211, 52, 99, 24));
        nativeNextExperience = NativeField(nativeCharacterSheet, new(211, 80, 99, 24));
        nativeGold = NativeField(nativeCharacterSheet, new(211, 127, 99, 24));
        foreach (var caption in NativeCharacterPanelLayout.Captions) {
            var label = NativeField(nativeCharacterSheet, caption.Bounds);
            label.Text = caption.Text;
            label.ClipText = false;
            label.AutowrapMode = TextServer.AutowrapMode.Word;
            label.HorizontalAlignment = caption.Centered ? HorizontalAlignment.Center : HorizontalAlignment.Right;
            label.AddThemeConstantOverride("line_spacing", 0);
            label.AddThemeConstantOverride("shadow_offset_x", -2);
            label.AddThemeConstantOverride("shadow_offset_y", 2);
            label.AddThemeColorOverride("font_shadow_color", Colors.Black);
            label.AddThemeColorOverride("font_color", Colors.White);
            nativeCharacterLabels.Add(label);
        }
        string[] attributeNames = ["Strength", "Magic", "Dexterity", "Vitality"];
        PlayerAttribute[] attributes = [PlayerAttribute.Strength, PlayerAttribute.Magic, PlayerAttribute.Dexterity, PlayerAttribute.Vitality];
        for (var i = 0; i < attributeNames.Length; i++) {
            var y = NativeCharacterPanelLayout.AttributeRows[i];
            nativeStatValues[2 * i] = NativeField(nativeCharacterSheet, new(88, y, 45, 24));
            nativeStatValues[2 * i].Name = $"Native{attributeNames[i]}Base";
            nativeStatValues[2 * i + 1] = NativeField(nativeCharacterSheet, new(135, y, 45, 24));
            var attribute = attributes[i];
            var button = new Button { Name = $"NativeAllocate{attribute}", Flat = true, FocusMode = Control.FocusModeEnum.None,
                TooltipText = $"Increase {attribute}", Disabled = true, Visible = false };
            Place(button, NativeHudGeometry.StatButtons[i]);
            button.Pressed += () => AllocateAttributeRequested?.Invoke(attribute);
            button.ButtonDown += button.QueueRedraw;
            button.ButtonUp += button.QueueRedraw;
            var frame = 1 + i * 2;
            button.ZIndex = 1;
            button.Draw += () => DrawNativeFrame(button, "data/charbut", frame + (button.IsPressed() ? 1 : 0), Vector2.Zero);
            nativeCharacterSheet.AddChild(button);
            nativeStatButtons[i] = button;
        }
        nativeStatPoints = NativeField(nativeCharacterSheet, new(88, 248, 45, 24));
        nativeLife = NativeField(nativeCharacterSheet, new(88, 284, 45, 24));
        nativeMana = NativeField(nativeCharacterSheet, new(88, 312, 45, 24));
        nativeCurrentLife = NativeField(nativeCharacterSheet, new(135, 284, 45, 24));
        nativeCurrentMana = NativeField(nativeCharacterSheet, new(135, 312, 45, 24));
        for (var i = 0; i < nativeCombatValues.Length; i++)
            nativeCombatValues[i] = NativeField(nativeCharacterSheet, new(253, NativeCharacterPanelLayout.CombatRows[i], 57, 24));
        BuildNativeSpellbook();
        BuildNativeInventory();

        var trade = NativePageBody(2);
        trade.GetParent<ScrollContainer>().Draw += () => DrawNativeTextBorder(trade.GetParent<ScrollContainer>());
        InstallNativeStashBackground(NativePageBody(3));
        stashGrid.AddThemeConstantOverride("h_separation", 0);
        stashGrid.AddThemeConstantOverride("v_separation", 0);

        nativeQuestLog = AddNativeBoard(nativeLeftPanel, "NativeQuestLog", "data/quest");
        nativeQuestText = NativeField(nativeQuestLog, new(31, 45, 258, 280));
        nativeQuestText.HorizontalAlignment = HorizontalAlignment.Left;
        nativeQuestText.VerticalAlignment = VerticalAlignment.Top;
        nativeQuestText.AutowrapMode = TextServer.AutowrapMode.WordSmart;
        NativeField(nativeQuestLog, new(30, 14, 260, 24)).Text = "Quest Log";
        nativeQuestLog.Hide();
        BuildNativeDialogue();
        BuildNativeGoldSplit();
        BuildNativeTownStore();
    }

    private VBoxContainer NativePageBody(int page)
        => sections.GetChild<ScrollContainer>(page).GetChild<VBoxContainer>(0);

    private Control CreateNativeSidePanel(string name)
    {
        var panel = new Control {
            Name = name, Size = new Vector2(NativeHudGeometry.SideWidth, NativeHudGeometry.SideHeight),
            Visible = false, ZIndex = 2, TextureFilter = CanvasItem.TextureFilterEnum.Nearest,
        };
        AddChild(panel);
        return panel;
    }

    private Control AddNativeBoard(Control parent, string name, string? backdrop)
    {
        var board = new Control {
            Name = name, Size = new Vector2(NativeHudGeometry.SideWidth, NativeHudGeometry.SideHeight),
            MouseFilter = Control.MouseFilterEnum.Ignore,
        };
        if (backdrop is not null) board.Draw += () => DrawNativeFrame(board, backdrop, 0, Vector2.Zero);
        parent.AddChild(board);
        return board;
    }

    private void InstallNativeStashBackground(VBoxContainer page)
    {
        var scroll = page.GetParent<ScrollContainer>();
        scroll.Draw += () => DrawNativeFrame(scroll, "data/stash", 0, Vector2.Zero);
    }

    private void DrawNativeTextBorder(CanvasItem canvas)
    {
        // textbox2 supplies the frame, textslid supplies the native border segments.
        DrawNativeFrame(canvas, "data/textbox2", 0, new Vector2(14, 30));
        for (var i = 0; i < 10; i++) {
            DrawNativeFrame(canvas, "data/textslid", 0, new Vector2(0, i * 12));
            DrawNativeFrame(canvas, "data/textslid", 0, new Vector2(308, i * 12));
        }
    }

    private static Label NativeField(Control parent, NativeUiRect rect)
    {
        var field = new Label {
            HorizontalAlignment = HorizontalAlignment.Center, VerticalAlignment = VerticalAlignment.Center,
            MouseFilter = Control.MouseFilterEnum.Ignore, ClipText = true,
        };
        Place(field, rect);
        parent.AddChild(field);
        return field;
    }

    private void BuildNativeSpellbook()
    {
        nativeSpellbook = AddNativeBoard(nativeRightPanel!, "NativeSpellbook", "data/spellbk");
        nativeSpellbook.Hide();
        nativeSpellbook.Draw += () =>
            DrawNativeFrame(nativeSpellbook, "data/spellbkb", nativeSpellPage, ToRect(NativeSpellbookDetails.Tab(nativeSpellPage), 1).Position);
        for (var row = 0; row < 7; row++) {
            var i = row;
            var button = new Button {
                Name = $"NativeSpellRow{i}", Flat = true, Alignment = HorizontalAlignment.Left,
                ClipText = true, IconAlignment = HorizontalAlignment.Left, ExpandIcon = false,
                VerticalIconAlignment = VerticalAlignment.Center, FocusMode = Control.FocusModeEnum.None,
            };
            var bounds = NativeSpellbookDetails.Row(row);
            button.AddThemeStyleboxOverride("normal", new StyleBoxEmpty());
            Place(button, bounds.Icon);
            button.Pressed += () => {
                if (NativeBookSource(i) is { } source) NativeSpellReadied?.Invoke(source);
            };
            nativeSpellbook.AddChild(button);
            nativeSpellRows.Add(button);
            var title = NativeField(nativeSpellbook, bounds.Title);
            title.Name = $"NativeSpellTitle{i}";
            title.HorizontalAlignment = HorizontalAlignment.Left;
            nativeSpellTitles.Add(title);
            var detail = NativeField(nativeSpellbook, bounds.Detail);
            detail.HorizontalAlignment = HorizontalAlignment.Left;
            nativeSpellDetails.Add(detail);
        }
        for (var tab = 0; tab < nativeSpellTabs.Length; tab++) {
            var i = tab;
            var button = new Button { Name = $"NativeSpellbookPage{i + 1}", Flat = true, TooltipText = $"Spellbook page {i + 1}" };
            Place(button, NativeSpellbookDetails.Tab(tab));
            button.Pressed += () => {
                nativeSpellPage = i;
                ApplyNativeSpellFrames();
            };
            nativeSpellbook.AddChild(button);
            nativeSpellTabs[tab] = button;
        }
    }

    private AuthoritativeSpellSource? NativeBookSource(int row)
    {
        var id = NativeSpellPages[nativeSpellPage][row];
        if (id == 0) id = currentPlayer?.AbilitySpellId ?? 0;
        AuthoritativeSpellSource? remembered = null;
        foreach (var source in nativeSpellSources) {
            if (source.SpellId != id) continue;
            if (source.Kind is CastSourceKind.Ability or CastSourceKind.ChargedItem) return source;
            if (source.Kind == CastSourceKind.MemorizedSpell) remembered = source;
        }
        return remembered;
    }

    private void ObserveNativeSpellSources(IReadOnlyList<AuthoritativeSpellSource> sources, string? activeKey)
    {
        if (nativePanel is null) return;
        nativeSpellSources = sources;
        nativeSelectedSpell = sources.FirstOrDefault(source => source.Key == activeKey);
        ApplyNativeSpellFrames();
    }

    private void ApplyNativeSpellFrames()
    {
        if (nativeUi?.Catalog is not { } catalog) return;
        var key = ((object)nativeSpellSources, nativeSelectedSpell?.Key, nativeSpellPage, currentPlayer?.AbilitySpellId ?? 0,
            nativeSpellbook?.IsVisibleInTree() == true, currentClientConnected, nativePalette, currentPlayer?.LevelId ?? 0,
            currentPlayer?.CharacterLevel ?? 0, currentPlayer is { HasNativeMana: true } p ? p.NativeMana : currentPlayer?.Mana ?? 0,
            (object?)currentPlayer?.Equipment, spellSources.IsVisibleInTree());
        if (spellFrameKey == key) return;
        spellFrameKey = key;
        nativeSpellIcon = NativeSpellIcon(catalog, "data/spelicon", nativeSelectedSpell, spellbook: false);
        nativePanel?.QueueRedraw();
        if (spellSources.IsVisibleInTree() && spellSourceKeys.Count == nativeSpellSources.Count) {
            for (var i = 0; i < spellSourceKeys.Count; i++) {
                var source = nativeSpellSources[i];
                if (spellSourceKeys[i] == source.Key)
                    spellSources.SetItemIcon(i, NativeSpellIcon(catalog, "data/spelli2", source, spellbook: false));
            }
        }
        if (nativeSpellbook?.IsVisibleInTree() != true) return;
        for (var i = 0; i < nativeSpellRows.Count; i++) {
            var button = nativeSpellRows[i];
            var source = NativeBookSource(i);
            var detail = nativeSpellDetails[i];
            var title = nativeSpellTitles[i];
            button.Visible = title.Visible = detail.Visible = source is not null;
            button.Disabled = source is null || !currentClientConnected;
            if (source is not null && currentPlayer is { } player) {
                title.Text = NativeSpellbookDetails.Title(source);
                detail.Text = NativeSpellbookDetails.Describe(source, player, catalog.SpellInfo(source.SpellId));
                button.Icon = NativeSpellIcon(catalog, "data/spelli2", source, spellbook: true);
                button.TooltipText = $"{title.Text}\n{detail.Text}";
                if (source.Key == nativeSelectedSpell?.Key)
                    title.AddThemeColorOverride("font_color", highContrastToggle.ButtonPressed ? Colors.White : new Color("fff4ad"));
                else
                    title.RemoveThemeColorOverride("font_color");
            }
        }
        nativeSpellbook.QueueRedraw();
    }

    private Texture2D? NativeSpellIcon(NativeUiCatalog catalog, string id, AuthoritativeSpellSource? source, bool spellbook)
    {
        if (!catalog.TryGetSheet(id, out var sheet)) return null;
        var spellId = source?.SpellId ?? 0;
        var color = NativeSpellIconPresentation.Color(source, currentPlayer, catalog.SpellInfo(spellId), spellbook);
        return nativeUi!.Frame(id, NativeHudGeometry.SpellFrame(spellId, sheet.Frames.Count), nativePalette,
            NativeUiSpellColor.Id(color));
    }

    private void BuildNativeDialogue()
    {
        nativeDialogue = new Control {
            Name = "NativeDialogue", Size = new Vector2(591, 303), Visible = false, ZIndex = 8,
            TextureFilter = CanvasItem.TextureFilterEnum.Nearest,
        };
        nativeDialogue.VisibilityChanged += () => {
            if (!nativeDialogue.Visible)
                NativeDialogueDismissed?.Invoke();
        };
        nativeDialogue.Draw += () => DrawNativeFrame(nativeDialogue, "data/textbox", 0, Vector2.Zero);
        var scroll = new ScrollContainer { HorizontalScrollMode = ScrollContainer.ScrollMode.Disabled };
        Place(scroll, new(25, 21, 541, 250));
        nativeDialogueText = new Label {
            Name = "NativeDialogueText", AutowrapMode = TextServer.AutowrapMode.WordSmart, SizeFlagsHorizontal = Control.SizeFlags.ExpandFill,
            MouseFilter = Control.MouseFilterEnum.Ignore, Modulate = new Color("f0cc70"),
        };
        nativeDialogueText.AddThemeFontSizeOverride("font_size", 30);
        scroll.AddChild(nativeDialogueText);
        nativeDialogue.AddChild(scroll);
        var close = new Button { Name = "CloseNativeDialogue", Text = "Continue", Flat = true };
        Place(close, new(240, 271, 111, 24));
        close.Pressed += nativeDialogue.Hide;
        nativeDialogue.AddChild(close);
        AddChild(nativeDialogue);
    }

    private void ApplyNativeHudPages(Snapshot? snapshot, PlayerSnapshot? player, IReadOnlyList<GameEvent> events, ulong eventEnd)
    {
        if (nativeCharacterSheet?.IsVisibleInTree() == true) {
            nativeIdentity!.Text = player?.CharacterName ?? "";
            nativeClass!.Text = player?.CharacterClassId switch {
                0 => "Warrior", 1 => "Rogue", 2 => "Sorcerer", 3 => "Monk", 4 => "Bard", 5 => "Barbarian", _ => "",
            };
            nativeLevel!.Text = player?.CharacterLevel.ToString() ?? "";
            nativeExperience!.Text = player?.Experience.ToString("N0") ?? "";
            nativeNextExperience!.Text = player is null ? "" : player.CharacterLevel >= 50 ? "None"
                : nativeUi!.Catalog!.NextLevelExperience(player.CharacterLevel)?.ToString("N0") ?? "";
            nativeGold!.Text = player?.Gold.ToString("N0") ?? "";
            nativeLife!.Text = player is null ? "" : (player.LifeMaximum >> 6).ToString();
            nativeCurrentLife!.Text = player is null ? "" : (Math.Max(player.Life, 0) >> 6).ToString();
            nativeMana!.Text = player is null ? "" : ((player.HasNativeManaMaximum ? player.NativeManaMaximum : player.ManaMaximum) >> 6).ToString();
            nativeCurrentMana!.Text = player is null ? "" : ((player.HasNativeMana ? player.NativeMana : player.Mana) >> 6).ToString();
            nativeStatPoints!.Text = player?.StatPoints > 0 ? player.StatPoints.ToString() : "";
            var stats = player?.Attributes;
            var values = new[] { stats?.Strength, stats?.Magic, stats?.Dexterity, stats?.Vitality };
            for (var i = 0; i < values.Length; i++) {
                nativeStatValues[i * 2].Text = values[i]?.Base.ToString() ?? "";
                nativeStatValues[i * 2 + 1].Text = values[i]?.Current.ToString() ?? "";
                var available = currentClientConnected && player is { Life: > 0, StatPoints: > 0 };
                nativeStatButtons[i].Disabled = !available;
                nativeStatButtons[i].Visible = available;
            }
            if (player is not null) {
                var combat = NativeCharacterSheetStats.From(player);
                nativeCombatValues[0].Text = combat.Armor.ToString();
                nativeCombatValues[1].Text = $"{combat.Hit}%";
                nativeCombatValues[2].Text = $"{combat.MinimumDamage}-{combat.MaximumDamage}";
                nativeCombatValues[3].Text = $"{combat.MagicResistance}%";
                nativeCombatValues[4].Text = $"{combat.FireResistance}%";
                nativeCombatValues[5].Text = $"{combat.LightningResistance}%";
            } else foreach (var value in nativeCombatValues) value.Text = "";
            nativeCharacterSheet.QueueRedraw();
        }
        ApplyNativeInventoryEquipment(player);
        if (nativeQuestLog?.IsVisibleInTree() == true)
            nativeQuestText!.Text = string.Join("\n\n", snapshot?.Quests.Where(quest => quest.Logged && !quest.Unavailable)
                .OrderBy(quest => quest.Completed).ThenBy(quest => quest.LevelId).ThenBy(quest => quest.QuestId)
                .Select(quest => $"{nativeUi!.Catalog!.QuestTitle(quest.QuestId) ?? $"Quest {quest.QuestId}"}"
                    + (quest.Completed ? " (complete)" : "")) ?? []);
        ValidateNativeGoldSplit(player);
        ApplyNativeSpellFrames();
        if (eventEnd == nativeEventEnd) return;
        nativeEventEnd = eventEnd;
        var latest = events.LastOrDefault(message => message.EventCase == GameEvent.EventOneofCase.Dialogue);
        if (latest is null || ReferenceEquals(latest, nativeLastDialogue) || player is null) return;
        nativeLastDialogue = latest;
        nativeTalkText = AuthoritativeDialoguePresentation.Format(latest.Dialogue);
        if (nativeTalkOpen) nativePanel!.QueueRedraw();
        if (TryShowNativeResidentMenu(snapshot, player, latest.Dialogue) || player.ActiveStoreId != 0) return;
        ShowNativeDialogue(nativeTalkText);
    }

    private void ShowNativeDialogue(string text)
    {
        if (nativeDialogue is null) return;
        nativeDialogueText!.Text = text;
        if (nativeUi?.Font(30, nativePalette) is { } font)
            nativeDialogueText.AddThemeFontOverride("font", font);
        nativeDialogue.Show();
        layoutDirty = true;
    }
}
