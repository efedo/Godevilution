using Devilution.Client.PresentationAssets;
using Devilution.Client.Protocol;
using Devilution.Protocol.V1;
using Godot;

namespace Devilution.Client;

public partial class HudPresentation
{
    private Control? nativeCharacterSheet, nativeInventorySheet, nativeSpellbook, nativeQuestLog;
    private Control? nativeDialogue;
    internal event Action? NativeDialogueDismissed;

    internal bool TryDismissNativeDialogue()
    {
        if (nativeDialogue?.Visible != true)
            return false;
        nativeDialogue.Hide();
        return true;
    }
    private Label? nativeDialogueText, nativeQuestText;
    private readonly List<Button> nativeEquipmentButtons = [], nativeSpellRows = [];
    private readonly Button[] nativeSpellTabs = new Button[4];
    private readonly Label[] nativeStatValues = new Label[8];
    private readonly Label[] nativeCombatValues = new Label[6];
    private Label? nativeIdentity, nativeClass, nativeLevel, nativeExperience, nativeNextExperience, nativeGold, nativeLife, nativeMana, nativeStatPoints;
    private bool nativeShowSpells;
    private int nativeSpellPage;
    private IReadOnlyList<AuthoritativeSpellSource> nativeSpellSources = [];
    private AuthoritativeSpellSource? nativeSelectedSpell;
    private (object Sources, string? Selected, int Page, uint Ability, bool Visible, bool Connected, string Palette,
        uint Level, uint CharacterLevel, int Mana, object? Equipment, bool SourcesVisible)? spellFrameKey;
    private GameEvent? nativeLastDialogue;
    private ulong nativeEventEnd;
    private RepeatedFieldKey? nativeEquipmentKey;
    private static readonly uint[][] NativeSpellPages = [
        [0, 1, 30, 31, 2, 34, 20], [32, 6, 33, 3, 7, 4, 8],
        [10, 11, 29, 12, 15, 14, 13], [18, 21, 23, 24, 36, 35, 25],
    ];
    private readonly record struct RepeatedFieldKey(object? Equipment, uint? Selected, string Palette);

    private void InstallNativeHudPages()
    {
        var hero = NativePageBody(0);
        nativeCharacterSheet = AddNativeBoard(hero, "NativeCharacterSheet", "data/charbg");
        nativeIdentity = NativeField(nativeCharacterSheet, new(9, 14, 150, 24));
        nativeClass = NativeField(nativeCharacterSheet, new(161, 14, 149, 24));
        nativeLevel = NativeField(nativeCharacterSheet, new(57, 52, 57, 24));
        nativeExperience = NativeField(nativeCharacterSheet, new(211, 52, 99, 24));
        nativeNextExperience = NativeField(nativeCharacterSheet, new(211, 80, 99, 24));
        NativeField(nativeCharacterSheet, new(109, 80, 99, 24)).Text = "Next level";
        nativeGold = NativeField(nativeCharacterSheet, new(211, 127, 99, 24));
        NativeField(nativeCharacterSheet, new(5, 52, 49, 24)).Text = "Level";
        NativeField(nativeCharacterSheet, new(109, 52, 99, 24)).Text = "Experience";
        NativeField(nativeCharacterSheet, new(211, 104, 99, 20)).Text = "Gold";
        NativeField(nativeCharacterSheet, new(88, 108, 45, 24)).Text = "Base";
        NativeField(nativeCharacterSheet, new(135, 108, 45, 24)).Text = "Now";
        var attributeNames = new[] { "Strength", "Magic", "Dexterity", "Vitality" };
        var pointsY = new[] { 135, 163, 191, 219 };
        var statButtons = new[] { allocateStrength, allocateMagic, allocateDexterity, allocateVitality };
        for (var i = 0; i < pointsY.Length; i++) {
            var y = pointsY[i];
            NativeField(nativeCharacterSheet, new(0, y, 88, 24)).Text = attributeNames[i];
            nativeStatValues[2 * i] = NativeField(nativeCharacterSheet, new(88, y, 45, 24));
            nativeStatValues[2 * i].Name = $"Native{attributeNames[i]}Base";
            nativeStatValues[2 * i + 1] = NativeField(nativeCharacterSheet, new(135, y, 45, 24));
            var button = statButtons[i];
            button.Reparent(nativeCharacterSheet, keepGlobalTransform: false);
            button.Text = "";
            button.Flat = true;
            Place(button, NativeHudGeometry.StatButtons[i]);
            button.ButtonDown += nativeCharacterSheet.QueueRedraw;
            button.ButtonUp += nativeCharacterSheet.QueueRedraw;
        }
        nativeStatPoints = NativeField(nativeCharacterSheet, new(88, 248, 45, 24));
        NativeField(nativeCharacterSheet, new(2, 248, 86, 24)).Text = "Stat points";
        NativeField(nativeCharacterSheet, new(6, 284, 82, 24)).Text = "Life";
        NativeField(nativeCharacterSheet, new(6, 312, 82, 24)).Text = "Mana";
        nativeLife = NativeField(nativeCharacterSheet, new(88, 284, 92, 24));
        nativeMana = NativeField(nativeCharacterSheet, new(88, 312, 92, 24));
        string[] combatNames = ["Armor class", "Chance to hit", "Damage", "Resist magic", "Resist fire", "Resist lightning"];
        int[] combatRows = [163, 191, 219, 256, 284, 313];
        for (var i = 0; i < combatRows.Length; i++) {
            NativeField(nativeCharacterSheet, new(180, combatRows[i], 73, 24)).Text = combatNames[i];
            nativeCombatValues[i] = NativeField(nativeCharacterSheet, new(253, combatRows[i], 57, 24));
        }
        nativeCharacterSheet.Draw += () => {
            for (var i = 0; i < statButtons.Length; i++)
                if (!statButtons[i].Disabled)
                    DrawNativeFrame(nativeCharacterSheet, "data/charbut", 1 + i * 2 + (statButtons[i].IsPressed() ? 1 : 0),
                        ToRect(NativeHudGeometry.StatButtons[i], 1).Position);
        };
        attributes.Hide();
        BuildNativeSpellbook(hero);

        var items = NativePageBody(1);
        nativeInventorySheet = AddNativeBoard(items, "NativeInventorySheet", null);
        nativeInventorySheet.Draw += () => DrawNativeFrame(nativeInventorySheet,
            NativeHudGeometry.InventorySheet(currentPlayer?.CharacterClassId ?? 0), 0, Vector2.Zero);
        inventoryGrid.Reparent(nativeInventorySheet, keepGlobalTransform: false);
        inventoryGrid.AddThemeConstantOverride("h_separation", 0);
        inventoryGrid.AddThemeConstantOverride("v_separation", 0);
        var cell = NativeHudGeometry.InventoryCell(0);
        Place(inventoryGrid, cell with { Width = 290, Height = 116 });
        for (var i = 0; i < NativeHudGeometry.Equipment.Length; i++) {
            var slot = (uint)i;
            var button = new Button { Name = $"NativeEquipment{i}", Flat = true, TooltipText = $"Equipment slot {i}" };
            Place(button, NativeHudGeometry.Equipment[i]);
            button.Pressed += () => SelectEquipmentSlot(slot);
            nativeInventorySheet.AddChild(button);
            nativeEquipmentButtons.Add(button);
        }

        var trade = NativePageBody(2);
        trade.GetParent<ScrollContainer>().Draw += () => DrawNativeTextBorder(trade.GetParent<ScrollContainer>());
        InstallNativeStashBackground(NativePageBody(3));
        stashGrid.AddThemeConstantOverride("h_separation", 0);
        stashGrid.AddThemeConstantOverride("v_separation", 0);

        var world = NativePageBody(4);
        nativeQuestLog = AddNativeBoard(world, "NativeQuestLog", "data/quest", first: false);
        nativeQuestText = NativeField(nativeQuestLog, new(31, 45, 258, 280));
        nativeQuestText.HorizontalAlignment = HorizontalAlignment.Left;
        nativeQuestText.VerticalAlignment = VerticalAlignment.Top;
        nativeQuestText.AutowrapMode = TextServer.AutowrapMode.WordSmart;
        NativeField(nativeQuestLog, new(30, 14, 260, 24)).Text = "Quest Log";
        nativeLeftPanel = new Control {
            Name = "NativeLeftPanel", Size = new Vector2(320, 352), Visible = false, ZIndex = 2,
            MouseFilter = Control.MouseFilterEnum.Stop, TextureFilter = CanvasItem.TextureFilterEnum.Nearest,
        };
        AddChild(nativeLeftPanel);
        nativeCharacterSheet.Reparent(nativeLeftPanel, keepGlobalTransform: false);
        nativeQuestLog.Reparent(nativeLeftPanel, keepGlobalTransform: false);
        Place(nativeCharacterSheet, new(0, 0, 320, 352));
        Place(nativeQuestLog, new(0, 0, 320, 352));
        nativeQuestLog.Hide();
        BuildNativeDialogue();
        BuildNativeGoldSplit();
    }

    private VBoxContainer NativePageBody(int page)
        => sections.GetChild<ScrollContainer>(page).GetChild<VBoxContainer>(0);

    private Control AddNativeBoard(VBoxContainer page, string name, string? backdrop, bool first = true)
    {
        var board = new Control {
            Name = name, CustomMinimumSize = new Vector2(320, 352), MouseFilter = Control.MouseFilterEnum.Ignore,
            SizeFlagsHorizontal = Control.SizeFlags.ShrinkBegin, TextureFilter = CanvasItem.TextureFilterEnum.Nearest,
        };
        if (backdrop is not null) board.Draw += () => DrawNativeFrame(board, backdrop, 0, Vector2.Zero);
        page.AddChild(board);
        if (first) page.MoveChild(board, 0);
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

    private void BuildNativeSpellbook(VBoxContainer hero)
    {
        nativeSpellbook = AddNativeBoard(hero, "NativeSpellbook", "data/spellbk", first: false);
        hero.MoveChild(nativeSpellbook, 1);
        nativeSpellbook.Hide();
        nativeSpellbook.Draw += () =>
            DrawNativeFrame(nativeSpellbook, "data/spellbkb", nativeSpellPage, new Vector2(7 + 76 * nativeSpellPage, 320));
        for (var row = 0; row < 7; row++) {
            var i = row;
            var button = new Button {
                Name = $"NativeSpellRow{i}", Flat = true, Alignment = HorizontalAlignment.Left,
                ClipText = true, IconAlignment = HorizontalAlignment.Left, ExpandIcon = false,
            };
            Place(button, new(11, 18 + row * 43, 287, 38));
            button.Pressed += () => {
                if (NativeBookSource(i) is { } source) SpellSourceSelected?.Invoke(source.Key);
            };
            nativeSpellbook.AddChild(button);
            nativeSpellRows.Add(button);
        }
        for (var tab = 0; tab < nativeSpellTabs.Length; tab++) {
            var i = tab;
            var button = new Button { Name = $"NativeSpellbookPage{i + 1}", Flat = true, TooltipText = $"Spellbook page {i + 1}" };
            Place(button, new(7 + tab * 76, 320, 76, 29));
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
            button.Visible = source is not null;
            button.Disabled = source is null || !currentClientConnected;
            if (source is not null) {
                button.Text = source.DisplayName;
                button.Icon = NativeSpellIcon(catalog, "data/spelli2", source, spellbook: true);
                button.TooltipText = source.DisplayName;
                if (source.Key == nativeSelectedSpell?.Key)
                    button.AddThemeColorOverride("font_color", highContrastToggle.ButtonPressed ? Colors.White : new Color("fff4ad"));
                else
                    button.RemoveThemeColorOverride("font_color");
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
            nativeLife!.Text = player is null ? "" : $"{player.LifeMaximum >> 6}    {Math.Max(player.Life, 0) >> 6}";
            nativeMana!.Text = player is null ? "" : $"{player.ManaMaximum >> 6}    {player.Mana >> 6}";
            nativeStatPoints!.Text = player?.StatPoints > 0 ? player.StatPoints.ToString() : "";
            var stats = player?.Attributes;
            var values = new[] { stats?.Strength, stats?.Magic, stats?.Dexterity, stats?.Vitality };
            for (var i = 0; i < values.Length; i++) {
                nativeStatValues[i * 2].Text = values[i]?.Base.ToString() ?? "";
                nativeStatValues[i * 2 + 1].Text = values[i]?.Current.ToString() ?? "";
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
        if (nativeInventorySheet?.IsVisibleInTree() == true) {
            var key = new RepeatedFieldKey(player?.Equipment, selectedEquipmentSlot, nativePalette);
            if (key != nativeEquipmentKey) {
                nativeEquipmentKey = key;
                for (var i = 0; i < nativeEquipmentButtons.Count; i++) {
                    var button = nativeEquipmentButtons[i];
                    var item = player?.Equipment.FirstOrDefault(item => item.Slot == i)?.State;
                    button.Disabled = player is null || !currentClientConnected;
                    button.TooltipText = item is null ? "Empty equipment slot" : DescribeItem(item);
                    NativeCellIcon(button, item);
                    if (itemCellIcons.TryGetValue(button, out var icon))
                        icon.Position = (button.Size - icon.Size) / 2;
                }
                nativeInventorySheet.QueueRedraw();
            }
        }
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
        if (player.ActiveStoreId != 0 || nativeDialogue is null) return;
        nativeDialogueText!.Text = nativeTalkText;
        if (nativeUi?.Font(30, nativePalette) is { } font)
            nativeDialogueText.AddThemeFontOverride("font", font);
        nativeDialogue.Show();
        layoutDirty = true;
    }
}
