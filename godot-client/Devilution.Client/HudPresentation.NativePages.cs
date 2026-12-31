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
    private readonly List<Label> nativeSpellTitles = [], nativeSpellDetails = [], nativeSpellLevels = [], nativeSpellPower = [];
    private readonly Texture2D?[] nativeBookIcons = new Texture2D?[7];
    private readonly bool[] nativeBookHighlighted = new bool[7];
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
        uint Level, uint CharacterLevel, int Mana, object? Equipment, object? Memorized, object? ZeroLevelMemorized,
        bool SourcesVisible, object? Inspected)? spellFrameKey;
    private GameEvent? nativeLastDialogue;
    private ulong nativeEventEnd;
    internal event Action<AuthoritativeSpellSource>? NativeSpellReadied;

    private void InstallNativeHudPages()
    {
        nativeLeftPanel = CreateNativeSidePanel("NativeLeftPanel");
        nativeRightPanel = CreateNativeSidePanel("NativeRightPanel");
        nativeCharacterSheet = AddNativeBoard(nativeLeftPanel, "NativeCharacterSheet", "data/char");
        nativeIdentity = NativeCharacterValue(new(9, 14, 150, 24));
        nativeClass = NativeCharacterValue(new(161, 14, 149, 24));
        nativeLevel = NativeCharacterValue(new(57, 52, 57, 24));
        nativeExperience = NativeCharacterValue(new(211, 52, 99, 24));
        nativeNextExperience = NativeCharacterValue(new(211, 80, 99, 24));
        nativeGold = NativeCharacterValue(new(211, 127, 99, 24));
        string[] attributeNames = ["Strength", "Magic", "Dexterity", "Vitality"];
        PlayerAttribute[] attributes = [PlayerAttribute.Strength, PlayerAttribute.Magic, PlayerAttribute.Dexterity, PlayerAttribute.Vitality];
        for (var i = 0; i < attributeNames.Length; i++) {
            var y = NativeCharacterPanelLayout.AttributeRows[i];
            nativeStatValues[2 * i] = NativeCharacterValue(new(88, y, 45, 24));
            nativeStatValues[2 * i].Name = $"Native{attributeNames[i]}Base";
            nativeStatValues[2 * i + 1] = NativeCharacterValue(new(135, y, 45, 24));
            var attribute = attributes[i];
            var button = new Button { Name = $"NativeAllocate{attribute}", Flat = true, FocusMode = Control.FocusModeEnum.None,
                TooltipText = Tip($"Increase {attribute}"), Disabled = true, Visible = false };
            Place(button, NativeHudGeometry.StatButtons[i]);
            var index = i;
            button.Pressed += () => AllocateNativeAttribute(attribute, index);
            button.ButtonDown += button.QueueRedraw;
            button.ButtonUp += button.QueueRedraw;
            var frame = 1 + i * 2;
            button.ZIndex = 1;
            button.Draw += () => DrawNativeFrame(button, "data/charbut", frame + (button.IsPressed() ? 1 : 0), Vector2.Zero);
            nativeCharacterSheet.AddChild(button);
            nativeStatButtons[i] = button;
        }
        nativeStatPoints = NativeCharacterValue(new(88, 248, 45, 24));
        nativeLife = NativeCharacterValue(new(88, 284, 45, 24));
        nativeMana = NativeCharacterValue(new(88, 312, 45, 24));
        nativeCurrentLife = NativeCharacterValue(new(135, 284, 45, 24));
        nativeCurrentMana = NativeCharacterValue(new(135, 312, 45, 24));
        for (var i = 0; i < nativeCombatValues.Length; i++)
            nativeCombatValues[i] = NativeCharacterValue(new(253, NativeCharacterPanelLayout.CombatRows[i], 57, 24));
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
        BuildClassicText();
    }

    /** ReleaseChrBtns: Shift spends every point the attribute can still take. */
    private void AllocateNativeAttribute(PlayerAttribute attribute, int index)
    {
        if (ClassicInterface && Input.IsKeyPressed(Key.Shift) && currentPlayer is { } player) {
            var points = NativeCharacterPanelText.SpendablePoints(player, index);
            if (points > 0)
                ClassicItemCommand?.Invoke(new Command {
                    AllocateAttributeRequested = new AllocateAttributeRequested { Attribute = attribute, Amount = (uint)points },
                });
            return;
        }
        AllocateAttributeRequested?.Invoke(attribute);
    }

    private VBoxContainer NativePageBody(int page)
        => sections.GetChild<ScrollContainer>(page).GetChild<VBoxContainer>(0);

    private Control CreateNativeSidePanel(string name)
    {
        var panel = new Control {
            Name = name, Size = new Vector2(NativeHudGeometry.SideWidth, NativeHudGeometry.SideHeight),
            Visible = false, ZIndex = 2, TextureFilter = CanvasItem.TextureFilterEnum.Nearest,
        };
        panel.GuiInput += input => HandleClassicSidePanelInput(panel, input);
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

    private Label NativeCharacterValue(NativeUiRect field)
    {
        var label = NativeField(nativeCharacterSheet!, NativeCharacterPanelLayout.ValueArea(field));
        label.AddThemeColorOverride("font_color", Colors.White);
        return label;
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
                FocusMode = Control.FocusModeEnum.None,
            };
            var bounds = NativeSpellbookDetails.Row(row);
            Place(button, bounds.Icon);
            button.Draw += () => {
                if (nativeBookIcons[i] is not { } icon) return;
                button.DrawTexture(icon, Vector2.Zero);
                if (nativeBookHighlighted[i]) {
                    var border = new Rect2(1, 1, icon.GetWidth() - 2, icon.GetHeight() - 2);
                    button.DrawRect(border, nativeUi!.PaletteColor(nativePalette, 146), false, 2);
                }
            };
            button.Pressed += () => {
                if (NativeBookSource(i) is { } source) NativeSpellReadied?.Invoke(source);
            };
            nativeSpellbook.AddChild(button);
            nativeSpellRows.Add(button);
            var title = NativeBookLine(bounds.Title, HorizontalAlignment.Left);
            title.Name = $"NativeSpellTitle{i}";
            nativeSpellTitles.Add(title);
            nativeSpellDetails.Add(NativeBookLine(bounds.Detail, HorizontalAlignment.Left));
            nativeSpellLevels.Add(NativeBookLine(bounds.Title, HorizontalAlignment.Right));
            nativeSpellPower.Add(NativeBookLine(bounds.Detail, HorizontalAlignment.Right));
        }
        for (var tab = 0; tab < nativeSpellTabs.Length; tab++) {
            var i = tab;
            var button = new Button { Name = $"NativeSpellbookPage{i + 1}", Flat = true, TooltipText = Tip($"Spellbook page {i + 1}") };
            Place(button, NativeSpellbookDetails.Tab(tab));
            button.Pressed += () => {
                nativeSpellPage = i;
                ApplyNativeSpellFrames();
            };
            nativeSpellbook.AddChild(button);
            nativeSpellTabs[tab] = button;
        }
    }

    private Label NativeBookLine(NativeUiRect bounds, HorizontalAlignment alignment)
    {
        var label = NativeField(nativeSpellbook!, bounds);
        label.HorizontalAlignment = alignment;
        label.AddThemeColorOverride("font_color", Colors.White);
        return label;
    }

    private AuthoritativeSpellSource? NativeBookSource(int row)
        => AuthoritativeSpellSourceSelector.GetSpellbookSource(SheetPlayer, InspectingPlayer ? inspectedSpellSources : nativeSpellSources,
            NativeSpellbookDetails.PageSpell(nativeSpellPage, row));

    private void ObserveNativeSpellSources(IReadOnlyList<AuthoritativeSpellSource> sources, string? activeKey,
        AuthoritativeSpellSource? uncastable = null)
    {
        if (nativePanel is null) return;
        nativeSpellSources = sources;
        nativeSelectedSpell = sources.FirstOrDefault(source => source.Key == activeKey)
            ?? (uncastable is not null && uncastable.Key == activeKey ? uncastable : null);
        ApplyNativeSpellFrames();
    }

    private void ApplyNativeSpellFrames()
    {
        if (nativeUi?.Catalog is not { } catalog) return;
        var key = ((object)nativeSpellSources, nativeSelectedSpell?.Key, nativeSpellPage, currentPlayer?.AbilitySpellId ?? 0,
            nativeSpellbook?.IsVisibleInTree() == true, currentClientConnected, nativePalette, currentPlayer?.LevelId ?? 0,
            currentPlayer?.CharacterLevel ?? 0, currentPlayer is { HasNativeMana: true } p ? p.NativeMana : currentPlayer?.Mana ?? 0,
            (object?)currentPlayer?.Equipment, (object?)currentPlayer?.MemorizedSpells,
            (object?)currentPlayer?.ZeroLevelMemorizedSpells, spellSources.IsVisibleInTree(), (object?)inspected.Player);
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
            var level = nativeSpellLevels[i];
            var power = nativeSpellPower[i];
            button.Visible = title.Visible = detail.Visible = level.Visible = power.Visible = source is not null;
            if (source is null || SheetPlayer is not { } player) {
                button.Disabled = true;
                continue;
            }
            button.Disabled = !currentClientConnected || InspectingPlayer
                || source.Kind == CastSourceKind.MemorizedSpell && NativeSpellbookDetails.EffectiveLevel(source, player) == 0;
            var info = catalog.SpellInfo(source);
            var lines = NativeSpellbookDetails.Describe(source, player, info);
            title.Text = NativeSpellbookDetails.Title(source);
            (detail.Text, level.Text, power.Text) = lines;
            nativeBookIcons[i] = NativeSpellIcon(catalog, "data/spelli2", source, spellbook: true);
            nativeBookHighlighted[i] = !InspectingPlayer && source.Key == nativeSelectedSpell?.Key;
            button.TooltipText = Tip(title.Text);
            button.QueueRedraw();
        }
        nativeSpellbook.QueueRedraw();
    }

    private Texture2D? NativeSpellIcon(NativeUiCatalog catalog, string id, AuthoritativeSpellSource? source, bool spellbook)
    {
        if (!catalog.TryGetSheet(id, out var sheet)) return null;
        var color = NativeSpellIconPresentation.Color(source, spellbook ? SheetPlayer : currentPlayer, source is null ? null : catalog.SpellInfo(source), spellbook);
        return nativeUi!.Frame(id, NativeSpellIconPresentation.Frame(source, sheet.Frames.Count), nativePalette,
            NativeUiSpellColor.Id(color));
    }

    private void ApplyNativeHudPages(Snapshot? snapshot, PlayerSnapshot? player, IReadOnlyList<GameEvent> events, ulong eventEnd)
    {
        var local = player;
        player = inspected.Player ?? player;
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
                var available = currentClientConnected && !InspectingPlayer && player is { Life: > 0, StatPoints: > 0 };
                nativeStatButtons[i].Disabled = !available;
                // DrawStatButtons: no button for an attribute at its class maximum. Debug shows all four.
                if (ClassicInterface && available) available = NativeCharacterPanelText.SpendablePoints(player!, i) > 0;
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
        player = local;
        if (nativeQuestLog?.IsVisibleInTree() == true)
            nativeQuestText!.Text = string.Join("\n\n", snapshot?.Quests.Where(quest => quest.Logged && !quest.Unavailable)
                .OrderBy(quest => quest.Completed).ThenBy(quest => quest.LevelId).ThenBy(quest => quest.QuestId)
                .Select(quest => $"{nativeUi!.Catalog!.QuestTitle(quest.QuestId) ?? $"Quest {quest.QuestId}"}"
                    + (quest.Completed ? " (complete)" : "")) ?? []);
        ValidateNativeGoldSplit(player);
        ApplyNativeSpellFrames();
        if (eventEnd == nativeEventEnd) return;
        ShowClassicShrineCues(snapshot, player, events, eventEnd > nativeEventEnd ? eventEnd - nativeEventEnd : eventEnd);
        nativeEventEnd = eventEnd;
        var latest = events.LastOrDefault(message => message.EventCase == GameEvent.EventOneofCase.Dialogue
            && !(ClassicInterface && NativeShrineCues.IsCue(message.Dialogue, snapshot)));
        if (latest is null || ReferenceEquals(latest, nativeLastDialogue) || player is null) return;
        nativeLastDialogue = latest;
        nativeTalkText = AuthoritativeDialoguePresentation.Format(latest.Dialogue);
        if (TryShowNativeResidentMenu(snapshot, player, latest.Dialogue)
            || NativeTownStorePresentation.ForGreeting(snapshot, player, latest.Dialogue) is not null) return;
        var speech = NativeTownDialogue.Speech(latest.Dialogue.MessageId);
        if (speech is { Scroll: false } && speech.Text.Trim() == latest.Dialogue.Text.Trim()) return;
        ShowNativeDialogue(latest.Dialogue.Text.Length != 0 ? latest.Dialogue.Text : nativeTalkText,
            speech is not null ? NativeSpeechDuration?.Invoke(speech.Symbol) : null);
    }

}
