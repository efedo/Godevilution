using Devilution.Client.PresentationAssets;
using Devilution.Client.Protocol;
using Devilution.Protocol.V1;
using Godot;

namespace Devilution.Client;

/**
 * Classic control-panel behaviour: the info box (control_infobox.cpp), the level-up button, the pause text,
 * diablo_msg notifications and the hover target of the world. The Debug interface draws none of it.
 */
public partial class HudPresentation
{
    private NativeMenuPainter? classicPainter;
    private Control? classicOverlay;
    private Button? classicLevelButton, classicSpellButton;
    private NativeInfoBoxText? classicInfo, externalInfoBoxHover, classicTriggerInfo;
    private NativeTriggerTarget? classicTriggerTarget;

    /** The tile DisplayTriggerInfo moved cursPosition to for the hovered trigger, or null. */
    internal MapPoint? ClassicTriggerTile => ClassicInterface && classicTriggerTarget is { } trigger ? new(trigger.X, trigger.Y) : null;
    private NativeDiabloMessages? diabloMessages;
    private bool classicPaused;
    private NativeHoverTarget classicHover = NativeHoverTarget.None;
    private NativeUiRect classicLeftRect;
    private int classicScreenWidth = NativeHudGeometry.PanelWidth;
    private readonly NativeShrineObserver classicShrines = new();
    private Snapshot? classicShrineSnapshot;

    /** True when the session is multiplayer; the talk and friendly-mode buttons only exist there. */
    internal bool MultiplayerSession { get; set; }
    /** SpellSelectFlag: the speedbook is open. It hides the level-up button and the panel hover text. */
    internal bool SpeedbookOpen => NativeSpeedbookOpen;
    internal NativeHoverTarget ClassicHoverTarget => classicHover;
    internal NativeInfoBoxText? ClassicInfoBox => classicInfo;
    internal bool ClassicPauseShown => classicPaused;
    internal string? CurrentDiabloMessage => diabloMessages?.Current;

    /**
     * Text a speedbook or another panel shows in the info box while it owns the cursor, as when the native speedbook
     * sets InfoString. It takes precedence over panel and world hover; null hands the box back.
     */
    internal void SetExternalInfoBoxHover(NativeInfoBoxText? text)
    {
        if (externalInfoBoxHover == text) return;
        externalInfoBoxHover = text;
        nativePanel?.QueueRedraw();
    }

    /** gmenu_draw_pause over the game view. Death takes precedence and the caller passes false then. */
    internal void SetNativePause(bool paused)
    {
        if (classicPaused == paused) return;
        classicPaused = paused;
        classicOverlay?.QueueRedraw();
    }

    /** InitDiabloMsg(text, duration). Classic only. */
    internal void ShowDiabloMessage(string text, uint duration = NativeDiabloMessages.DefaultDuration)
    {
        if (!ClassicInterface || diabloMessages is null || text.Length == 0) return;
        diabloMessages.Add(text, Time.GetTicksMsec(), duration);
        classicOverlay?.QueueRedraw();
    }

    private void InstallClassicPanel()
    {
        if (nativeUi is null || nativePanel is null) return;
        classicPainter = new NativeMenuPainter(nativeUi) { InGame = true, Palette = nativePalette };
        diabloMessages = new NativeDiabloMessages(classicPainter.Metrics(12));
        classicSpellButton = nativePanel.GetNodeOrNull<Button>("NativeReadiedSpell");
        classicOverlay = new Control {
            Name = "ClassicScreenOverlay", MouseFilter = Control.MouseFilterEnum.Ignore, Visible = false,
            TextureFilter = CanvasItem.TextureFilterEnum.Nearest,
        };
        classicOverlay.Draw += DrawClassicOverlay;
        nativePanel.AddChild(classicOverlay);
        classicLevelButton = new Button {
            Name = "NativeLevelUpButton", Flat = true, FocusMode = Control.FocusModeEnum.None, Visible = false,
        };
        Place(classicLevelButton, NativeLevelButton.Rect);
        classicLevelButton.Draw += () => DrawNativeFrame(classicLevelButton, NativeLevelButton.Sheet,
            NativeLevelButton.Frame(classicLevelButton.IsPressed()), Vector2.Zero);
        classicLevelButton.ButtonDown += classicLevelButton.QueueRedraw;
        classicLevelButton.ButtonUp += classicLevelButton.QueueRedraw;
        // CheckLevelButtonUp: releasing inside the button opens the character sheet.
        classicLevelButton.Pressed += OpenNativeCharacterSheet;
        nativePanel.AddChild(classicLevelButton);
        BuildClassicStash();
        InstallClassicCursor();
    }

    /** OpenCharPanel: shows the character sheet, replacing the quest log. */
    private void OpenNativeCharacterSheet()
    {
        if (nativeCharacterSheet is null) return;
        InterfaceCue?.Invoke(NativeInterfaceCue.Panel);
        if (!nativeCharacterSheet.IsVisibleInTree()) ToggleNativeLeftSheet(nativeCharacterSheet);
    }

    /** The overlay covers the screen above the main panel, in the panel's unscaled coordinates. */
    private void LayoutClassicPanel(int width, NativeUiRect main, NativeUiRect left)
    {
        classicScreenWidth = width;
        classicLeftRect = left;
        classicMainRect = main;
        LayoutClassicGameMenu();
        if (classicOverlay is null) return;
        classicOverlay.Position = new Vector2(-main.X, -main.Y);
        classicOverlay.Size = new Vector2(width, main.Y);
    }

    /** Per frame, after the ground pass. Returns the floor item that keeps its hover, or null when another target wins. */
    private uint? UpdateClassicHover(WorldPresentation world, Snapshot? snapshot, bool ownsPointer, Vector2 mouse,
        uint? hoverItem, bool labelHover)
    {
        var player = snapshot?.Players.FirstOrDefault();
        UpdateClassicStash(player);
        if (classicCursor.Active) ApplyNativeHeldItem(currentPlayer);
        ApplyClassicCursorHiding();
        if (!ClassicInterface) {
            ClearClassicPanel(world);
            return hoverItem;
        }
        ObserveClassicShrines(snapshot, player);
        var target = NativeHoverTarget.None;
        classicTriggerInfo = null;
        classicTriggerTarget = null;
        if (ownsPointer && player is not null && snapshot is not null) {
            var tile = world.ScreenToTile(mouse);
            var town = player.LevelId == 0;
            uint? Picked(NativePickCandidate? pick, NativeHoverKind kind) => pick is { } hit && hit.Kind == kind ? hit.Id : null;
            // The native picker (sprites, then CheckCursorActions tile offsets); the exact tile without a native scene.
            target = labelHover && hoverItem is { } labelled ? new(NativeHoverKind.Item, labelled)
                : world.TryNativeCursorPick(mouse, monsters: true, out var pick)
                ? NativeHoverTargets.Select(town, NativeIdentifyAiming, playerOnlySpell: false,
                    town && world.NativeTownResidentAt(mouse) is { } nativeResident ? (uint)nativeResident.ResidentSlot : null,
                    Picked(pick, NativeHoverKind.Monster), Picked(pick, NativeHoverKind.Player), Picked(pick, NativeHoverKind.Object),
                    hoverItem ?? Picked(pick, NativeHoverKind.Item))
                : NativeHoverTargets.Select(town, NativeIdentifyAiming, playerOnlySpell: false,
                    town && world.NativeTownResidentAt(mouse) is { } resident ? (uint)resident.ResidentSlot : null,
                    town ? null : AuthoritativeTargetSelector.SelectMonsterTarget(snapshot, player.EntityId, tile.X, tile.Y),
                    NativeHoverTargets.SelectPlayer(snapshot.Players.Skip(1).Where(other => other.LevelId == player.LevelId)
                        .Select(other => (other.EntityId, other.PositionX, other.PositionY, other.Life > 0)), tile.X, tile.Y),
                    world.HoverObjectEntityIdAt(tile), hoverItem);
            // DisplayTriggerInfo runs only when CheckCursorActions selected nothing.
            if (target.Kind == NativeHoverKind.None) {
                classicTriggerTarget = ClassicTriggerTarget(world, snapshot, player, tile);
                classicTriggerInfo = classicTriggerTarget?.Text;
            }
        }
        classicHover = target;
        var slotIndex = target.Kind == NativeHoverKind.Player && snapshot is not null
            ? snapshot.Players.Select((row, index) => (row, index)).FirstOrDefault(pair => pair.row.EntityId == target.Id).index : 0;
        var outline = NativeHoverTargets.OutlineColor(target.Kind, slotIndex);
        world.SetNativeHoverOutline(target, outline ?? 0, outline is { } index ? nativeUi!.PaletteColor(nativePalette, index) : default);
        SetClassicInfo(ResolveClassicInfo(snapshot, player, target));
        if (classicPainter is not null) classicPainter.Palette = nativePalette;
        UpdateClassicLevelButton(player);
        if (classicOverlay is not null) {
            classicOverlay.Visible = true;
            if (classicPaused || diabloMessages?.Available == true) classicOverlay.QueueRedraw();
        }
        return target.Kind is NativeHoverKind.Item or NativeHoverKind.None ? hoverItem : null;
    }

    private void ClearClassicPanel(WorldPresentation world)
    {
        classicHover = NativeHoverTarget.None;
        world.SetNativeHoverOutline(NativeHoverTarget.None, 0, default);
        SetClassicInfo(null);
        diabloMessages?.Clear();
        classicShrines.Clear();
        if (classicLevelButton is not null) classicLevelButton.Visible = false;
        if (classicOverlay is not null) classicOverlay.Visible = false;
    }

    private void SetClassicInfo(NativeInfoBoxText? info)
    {
        if (info is { IsEmpty: true }) info = null;
        if (classicInfo?.Text == info?.Text && classicInfo?.Color == info?.Color) return;
        classicInfo = info;
        nativePanel?.QueueRedraw();
    }

    /** DrawInfoBox and CheckPanelInfo with the cursor's current control or world target. */
    private NativeInfoBoxText? ResolveClassicInfo(Snapshot? snapshot, PlayerSnapshot? player, NativeHoverTarget target)
    {
        if (externalInfoBoxHover is { } external) return external;
        if (player is null) return null;
        var hovered = GetViewport().GuiGetHoveredControl();
        var panel = ReferenceEquals(hovered, classicStashBoard) ? ClassicStashInfo(player) : ClassicControlInfo(player, hovered);
        // A held item replaces the panel text, as DrawInfoBox runs after CheckPanelInfo.
        if ((player.HeldItem?.State ?? ClassicHeldItem?.State) is { } held) return NativeInfoBox.HeldItem(held);
        if (panel is not null) return panel;
        if (snapshot is null) return null;
        switch (target.Kind) {
        case NativeHoverKind.Item:
            return snapshot.WorldItems.FirstOrDefault(item => item.EntityId == target.Id)?.State is { } floor
                ? NativeInfoBox.FloorItem(floor) : null;
        case NativeHoverKind.Object:
            return snapshot.Objects.FirstOrDefault(row => row.EntityId == target.Id) is { } worldObject
                ? NativeInfoBox.Object(NativeInfoBox.ObjectName((int)worldObject.NativeObjectId,
                        worldObject.CathedralDoor?.DoorState ?? (worldObject.Activated ? 1 : 0), (int)worldObject.NativeShrineType),
                    player.AbilityKind == PlayerAbilityKind.TrapDisarm, worldObject.TrapArmed, disabled: false) : null;
        case NativeHoverKind.Monster:
            return snapshot.Monsters.FirstOrDefault(row => row.EntityId == target.Id) is { } monster
                ? NativeInfoBox.Monster(monster, infoOptions.MonsterType) : null;
        case NativeHoverKind.Towner:
            return snapshot.NativeTownResidents.FirstOrDefault(row => row.ResidentSlot == target.Id) is { } resident
                ? NativeInfoBox.Towner(resident.TownerId) : null;
        case NativeHoverKind.Player:
            return snapshot.Players.FirstOrDefault(row => row.EntityId == target.Id) is { } other
                ? NativeInfoBox.Player(other.CharacterName, NativeInfoBox.ClassName(other.CharacterClassId),
                    other.CharacterLevel, other.Life, other.LifeMaximum) : null;
        default:
            return classicTriggerInfo;
        }
    }

    private static NativeTriggerTarget? ClassicTriggerTarget(WorldPresentation world, Snapshot snapshot, PlayerSnapshot player, Vector2I tile)
    {
        var portals = new List<NativeTownPortalSite>();
        foreach (var portal in snapshot.Portals)
            if (AuthoritativePortalPresentation.Resolve(portal, player.LevelId) is { } endpoint
                && snapshot.Players.FirstOrDefault(row => row.EntityId == portal.OwnerEntityId) is { } owner)
                portals.Add(new(endpoint.X, endpoint.Y, owner.CharacterName));
        return NativeTriggerHover.ResolveTarget(world.CurrentLevelId, world.NativePieceAt, world.CurrentWarpTriggers, portals, tile.X, tile.Y);
    }

    /** CheckPanelInfo and CheckInvHLight for a hovered panel button, the spell button, a belt or inventory cell. */
    private NativeInfoBoxText? ClassicControlInfo(PlayerSnapshot player, Control? hovered)
    {
        if (hovered is not Button button || !button.IsVisibleInTree()) return null;
        var panelIndex = nativePanelButtons.IndexOf(button);
        if (panelIndex >= 0)
            return panelIndex < (MultiplayerSession ? 8 : 6) ? NativeInfoBox.PanelButton(panelIndex, !player.HostileMode) : null;
        if (ReferenceEquals(button, classicSpellButton))
            return SpeedbookOpen ? null : ClassicSpellButtonInfo(player);
        var floating = infoOptions.FloatingItemInfo;
        var belt = combatBeltQuickUseButtons.IndexOf(button);
        if (belt >= 0)
            return player.Belt.FirstOrDefault(item => item.Slot == belt)?.State is { } beltItem
                ? NativeInfoBox.CarriedItem(beltItem, floating) : null;
        var cell = nativeInventoryCells.IndexOf(button);
        if (cell >= 0) {
            var index = cell < inventoryLayout.Occupants.Count ? inventoryLayout.Occupants[cell] : -1;
            return index >= 0 && index < player.Inventory.Count && player.Inventory[index].State is { } carried
                ? NativeInfoBox.CarriedItem(carried, floating) : null;
        }
        var slot = nativeEquipmentButtons.IndexOf(button);
        if (slot < 0) return null;
        var equipped = player.Equipment.FirstOrDefault(item => item.Slot == slot)?.State;
        // The right-hand cell shows a two-handed left-hand weapon.
        if (slot == 5 && player.Equipment.FirstOrDefault(item => item.Slot == 4)?.State is { EquipLocation: 2 } twoHanded)
            equipped = twoHanded;
        return equipped is null ? null : NativeInfoBox.CarriedItem(equipped, floating);
    }

    private NativeInfoBoxText ClassicSpellButtonInfo(PlayerSnapshot player)
    {
        if (nativeSelectedSpell is not { SpellId: > 0 } spell)
            return NativeInfoBox.SpellButton(null, "", 0, 0);
        var name = NativeInfoBoxNames.At(NativeInfoBoxNames.Spells, spell.SpellId);
        return spell.Kind switch {
            CastSourceKind.Ability => NativeInfoBox.SpellButton(NativeSpellHoverType.Skill, name, 0, 0),
            CastSourceKind.MemorizedSpell => NativeInfoBox.SpellButton(NativeSpellHoverType.Spell, name, (int)spell.Level, 0),
            CastSourceKind.ConsumableItem => NativeInfoBox.SpellButton(NativeSpellHoverType.Scroll, name, 0,
                player.Inventory.Select(item => item.State).Concat(player.Belt.Select(item => item.State))
                    .Count(state => state is { MiscId: NativeInfoBox.MiscScroll or NativeInfoBox.MiscScrollT } && state.SpellId == spell.SpellId)),
            CastSourceKind.ChargedItem => NativeInfoBox.SpellButton(NativeSpellHoverType.Charges, name, 0,
                player.Equipment.FirstOrDefault(item => item.Slot == 4)?.State?.Charges ?? 0),
            _ => NativeInfoBox.SpellButton(null, name, 0, 0),
        };
    }

    private void UpdateClassicLevelButton(PlayerSnapshot? player)
    {
        if (classicLevelButton is null) return;
        var visible = player is not null && NativeLevelButton.Visible(player.StatPoints, SpeedbookOpen,
            nativeCharacterSheet?.IsVisibleInTree() == true,
            player.ActiveStoreId != 0 || player.StashOpen || NativeTownStoreVisible,
            nativeQuestLog?.IsVisibleInTree() == true, classicLeftRect, nativeMainRect);
        if (classicLevelButton.Visible == visible) return;
        classicLevelButton.Visible = visible;
        nativePanel?.QueueRedraw();
    }

    /** The local player asked to operate an object; only its own shrines show OperateShrine's message. */
    internal void NoteLocalOperateRequest(uint objectEntityId) => classicShrines.Requested(objectEntityId);

    /** OperateShrine's message for the local player: a shrine it operated stops being usable. */
    private void ObserveClassicShrines(Snapshot? snapshot, PlayerSnapshot? player)
    {
        if (ReferenceEquals(classicShrineSnapshot, snapshot)) return;
        classicShrineSnapshot = snapshot;
        if (snapshot is null || player is null) {
            classicShrines.Clear();
            return;
        }
        foreach (var shrineType in classicShrines.Observe(player.LevelId, snapshot.Objects))
            if (NativeDiabloMessages.ShrineMessage(shrineType, DateTime.Now.Hour) is { } message)
                ShowDiabloMessage(message);
    }

    /** DrawInfoBox's PrintInfo and DrawLevelButton's text, on the control panel canvas. */
    private void DrawClassicPanel(CanvasItem canvas)
    {
        if (!ClassicInterface || classicPainter is null) return;
        classicPainter.Palette = nativePalette;
        DrawClassicBeltKeys(canvas);
        if (classicLevelButton?.Visible == true)
            classicPainter.DrawText(canvas, NativeLevelButton.Text, NativeLevelButton.TextRect, NativeLevelButton.TextFlags,
                NativeHudGeometry.PanelWidth, NativeHudGeometry.PanelHeight);
        if (talk.Open || classicInfo is not { } info) return;
        var text = info.Text;
        var (rect, lineHeight) = NativeInfoBox.Layout(text);
        classicPainter.DrawText(canvas, text, rect, info.Color | NativeInfoBox.LayoutFlags,
            NativeHudGeometry.PanelWidth, NativeHudGeometry.PanelHeight, NativeInfoBox.Spacing, lineHeight);
    }

    /** gmenu_draw_pause, then DrawDiabloMsg, on the surface above the main panel. */
    private void DrawClassicOverlay()
    {
        if (classicOverlay is not { } canvas || classicPainter is null || !ClassicInterface) return;
        var width = classicScreenWidth;
        var height = (int)canvas.Size.Y;
        classicPainter.Palette = nativePalette;
        DrawClassicPartyPanel(canvas, height);
        if (classicPaused)
            classicPainter.DrawText(canvas, "Pause", new NativeUiRect(0, 0, width, height), NativeGameMenu.PauseFlags,
                width, height, NativeGameMenu.TextSpacing);
        if (diabloMessages is { Available: true } messages && messages.Layout(width, height) is { } layout) {
            foreach (var part in layout.Border)
                classicPainter.DrawSprite(canvas, NativeDiabloMessageLayout.Sheet, part.Frame, part.X, part.Y, null,
                    part.ClipRight, part.ClipBottom);
            canvas.DrawRect(new Rect2(layout.Inner.X, layout.Inner.Y, layout.Inner.Width, layout.Inner.Height), new Color(0, 0, 0, 0.5f));
            for (var i = 0; i < layout.Lines.Count; i++)
                classicPainter.DrawText(canvas, messages.Lines[i], layout.Lines[i], NativeUiFlags.AlignCenter, width, height,
                    lineHeight: NativeDiabloMessages.LineHeight);
            messages.Expire(Time.GetTicksMsec());
        }
        DrawClassicPlayerMessages(canvas, width, height);
    }
}
