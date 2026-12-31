using Devilution.Client.PresentationAssets;
using Devilution.Protocol;
using Devilution.Protocol.V1;
using Xunit;

namespace Devilution.Client.Protocol.Tests;

/** The client-side Classic gaps: hero slot order, game list refresh and trigger click snapping. */
public sealed class ClassicGapTests
{
    private static WarpTriggerSnapshot Warp(int x, int y, uint target, uint id = 1)
        => new() { WarpId = id, TriggerX = x, TriggerY = y, TargetLevelId = target, Available = true };

    private static NativeTriggerTarget? Target(uint level, uint piece, WarpTriggerSnapshot[] triggers, int x = 10, int y = 10,
        NativeTownPortalSite[]? portals = null)
        => NativeTriggerHover.ResolveTarget(level, (px, py) => px == x && py == y ? piece : 0, triggers, portals ?? [], x, y);

    [Fact]
    public void ANewHeroTakesTheSlotADeletedOneLeft()
    {
        var root = Directory.CreateTempSubdirectory("cg-slots-").FullName;
        try {
            var roster = new LocalHeroRoster(root);
            string[] Names(GameMode mode = GameMode.SinglePlayer) => new LocalHeroRoster(root).ListByNativeSlot(mode).Select(hero => hero.Name).ToArray();
            var born = roster.Create("Born", 0, GameMode.SinglePlayer);
            var aidan = roster.Create("Aidan", 1, GameMode.SinglePlayer);
            roster.Create("Cathan", 2, GameMode.SinglePlayer);
            roster.Create("Other", 0, GameMode.Multiplayer);
            // selhero_Init shows the highest save number first.
            Assert.Equal(["Cathan", "Aidan", "Born"], Names());

            roster.Delete(aidan);
            Assert.Equal(["Cathan", "Born"], Names());
            roster.Create("Vane", 0, GameMode.SinglePlayer);
            Assert.Equal(["Cathan", "Vane", "Born"], Names());
            // Two free slots: the lowest number goes first.
            roster.Delete(born);
            roster.Delete(roster.List(GameMode.SinglePlayer).Single(hero => hero.Name == "Vane"));
            roster.Create("Halbu", 0, GameMode.SinglePlayer);
            roster.Create("Lenalas", 0, GameMode.SinglePlayer);
            roster.Create("Rothat", 0, GameMode.SinglePlayer);
            Assert.Equal(["Rothat", "Cathan", "Lenalas", "Halbu"], Names());
            // Single and multiplayer heroes have their own numbers.
            Assert.Equal(["Other"], Names(GameMode.Multiplayer));
        } finally {
            Directory.Delete(root, recursive: true);
        }
    }

    [Theory]
    [InlineData(null)]
    [InlineData("not json")]
    [InlineData("{}")]
    public void ARosterWithoutSlotNumbersKeepsItsCreationOrder(string? sideFile)
    {
        var root = Directory.CreateTempSubdirectory("cg-old-slots-").FullName;
        try {
            var roster = new LocalHeroRoster(root);
            roster.Create("Born", 0, GameMode.SinglePlayer);
            var aidan = roster.Create("Aidan", 1, GameMode.SinglePlayer);
            roster.Create("Cathan", 2, GameMode.SinglePlayer);
            var bytes = File.ReadAllBytes(Path.Combine(root, "heroes.json"));
            var slots = Path.Combine(root, "hero-slots.json");
            if (sideFile is null) File.Delete(slots);
            else File.WriteAllText(slots, sideFile);
            Assert.Equal(["Cathan", "Aidan", "Born"], roster.ListByNativeSlot(GameMode.SinglePlayer).Select(hero => hero.Name));
            Assert.Equal(bytes, File.ReadAllBytes(Path.Combine(root, "heroes.json")));
            // Deleting numbers the older roster first, so the gap is known.
            roster.Delete(aidan);
            roster.Create("Vane", 0, GameMode.SinglePlayer);
            Assert.Equal(["Cathan", "Vane", "Born"], roster.ListByNativeSlot(GameMode.SinglePlayer).Select(hero => hero.Name));
        } finally {
            Directory.Delete(root, recursive: true);
        }
    }

    [Fact]
    public void GameListRefreshKeepsTheHighlightedGame()
    {
        NativeListedGame[] games = [new("Beta", GameDifficulty.Normal, false), new("Alpha", GameDifficulty.Normal, false)];
        // Create, Create Public, Join, spacer, heading, then the listed games.
        int[] values = [0, 1, 2, -1, -1, 3, 4];
        Assert.Equal(6, NativeGameSelection.SelectedItem(values, games, "Alpha", 5));
        Assert.Equal(5, NativeGameSelection.SelectedItem(values, games, "Beta", 6));
        // The game is gone: keep the index, clamped to the list.
        Assert.Equal(2, NativeGameSelection.SelectedItem(values, games, "Gone", 2));
        Assert.Equal(6, NativeGameSelection.SelectedItem(values, games, "Gone", 9));
        Assert.Equal(1, NativeGameSelection.SelectedItem(values, games, null, 1));
        Assert.Equal(0, NativeGameSelection.SelectedItem([0, 1, 2], [], null, -1));
        Assert.Equal(5000UL, NativeGameSelection.RefreshInterval);
    }

    [Fact]
    public void TownEntrancesSnapToTheirFixedTiles()
    {
        Assert.Equal(new(25, 29), Tile(Target(0, 715, [])));
        Assert.Equal(new(49, 21), Tile(Target(0, 1170, [Warp(49, 21, 5)])));
        Assert.Equal(new(17, 69), Tile(Target(0, 1200, [Warp(17, 69, 9)])));
        Assert.Equal(new(41, 80), Tile(Target(0, 1240, [Warp(41, 80, 13)])));
        Assert.Null(Target(0, 1170, []));
    }

    [Fact]
    public void DungeonStairsSnapToTheMatchingTrigger()
    {
        WarpTriggerSnapshot[] stairs = [Warp(40, 41, 0), Warp(50, 52, 2)];
        Assert.Equal(new(40, 41), Tile(Target(1, 128, stairs)));
        Assert.Equal(new(50, 52), Tile(Target(1, 114, stairs)));
        // L2-L4 up stairs and town warps take the trigger within three tiles.
        Assert.Equal(new(12, 13), Tile(Target(6, 265, [Warp(30, 30, 5, 2), Warp(12, 13, 5)])));
        Assert.Equal(new(70, 70), Tile(Target(6, 270, [Warp(70, 70, 7)])));
        Assert.Equal(new(11, 11), Tile(Target(9, 548, [Warp(11, 11, 0)])));
        Assert.Equal(new(30, 30), Tile(Target(15, 360, [Warp(30, 30, 16)])));
        Assert.Equal("Down to level 2", Target(1, 114, stairs)!.Text.Title);
        Assert.Null(Target(3, 1, stairs));
    }

    [Fact]
    public void PortalsAndQuestEntrancesSnapToTheirEntrance()
    {
        var portal = Target(0, 715, [], portals: [new(11, 11, "Aidan")]);
        Assert.Equal(new(11, 11), Tile(portal));
        Assert.Equal("Town Portal", portal!.Text.Title);
        // ForceQuests: the set-level entrance, by EntranceBoundaryContains.
        var tomb = Target(2, 0, [Warp(11, 11, NativeSetLevelPresentation.LeoricLevelId)]);
        Assert.Equal(new(11, 11), Tile(tomb));
    }

    [Fact]
    public void PartyPanelIsAnOffByDefaultMultiplayerOption()
    {
        Assert.False(new ClientOptions().PartyInfo);
        Assert.Equal(new("Y"), ClientBindings.Classic.Get(ClientInputDevice.Keyboard, ClientAction.PartyPanel));
        Assert.False(ClientBindings.Default.Get(ClientInputDevice.Keyboard, ClientAction.PartyPanel).Bound);
        Assert.True(NativePartyPanel.Visible(true, true, true, true, false, false, false));
        Assert.False(NativePartyPanel.Visible(false, true, true, true, false, false, false));
        Assert.False(NativePartyPanel.Visible(true, false, true, true, false, false, false));
        Assert.False(NativePartyPanel.Visible(true, true, false, true, false, false, false));
        // Hostile local player, character sheet, store or stash: hidden.
        Assert.False(NativePartyPanel.Visible(true, true, true, false, false, false, false));
        Assert.False(NativePartyPanel.Visible(true, true, true, true, true, false, false));
        Assert.False(NativePartyPanel.Visible(true, true, true, true, false, true, false));
        Assert.False(NativePartyPanel.Visible(true, true, true, true, false, false, true));
    }

    [Fact]
    public void PartyPortraitsFollowTheNativeLayout()
    {
        Assert.Equal(48, NativePartyPanel.Ticks(64, 64));
        Assert.Equal(24, NativePartyPanel.Ticks(32, 64));
        Assert.Equal(0, NativePartyPanel.Ticks(5, 0));
        Assert.Equal(0, NativePartyPanel.Ticks(-5, 64));
        Assert.Equal((-4, -18), NativePartyPanel.SpriteOffset(0, inTown: true, deadUnarmed: false));
        Assert.Equal((1, -20), NativePartyPanel.SpriteOffset(1, inTown: false, deadUnarmed: false));
        Assert.Equal((0, -50), NativePartyPanel.SpriteOffset(2, inTown: true, deadUnarmed: true));
        var member = new NativePartyMember(2, "Aidan", 0, true, 0, 64, 0, 64, false, Unarmed: true);
        // Dead and unarmed: the death offset, centred for a 128 pixel wide sprite.
        Assert.Equal((-64 + 24 - 6, -50), NativePartyPanel.PortraitPosition(member, 128));
        Assert.Equal((12, 0), NativePartyPanel.TagPosition(24));
        // Each portrait takes 7 + 48 + 7 + 20 pixels; a new column starts once it would reach the main panel.
        NativePartyMember[] members = [member, member with { EntityId = 3, Name = "Born" }, member with { EntityId = 4, Name = "Cathan" }];
        var ids = NativePlayerIds.Assign([1u, 2u, 3u, 4u]);
        var layout = NativePartyPanel.Layout(ids, members, 200, automap: false, _ => 60);
        Assert.Equal([(8, 8), (8, 90), (8 + 60 + 7, 8)], layout.Select(p => (p.X, p.Y)));
        Assert.Equal([1, 2, 3], layout.Select(p => p.DisplayId));
        Assert.Equal(8 + 60, NativePartyPanel.Layout(ids, members, 352, automap: true, _ => 10)[0].Y);
        Assert.Equal([0, 4, 3, 5, -1, 7, 1, 2, 6], new[] { (0, 0), (1, 0), (3, 0), (0, 1), (1, 1), (3, 1), (0, 3), (3, 3), (1, 3) }
            .Select(c => NativePartyPanel.FrameSprite(c.Item1, c.Item2)));
    }

    [Fact]
    public void PortraitStateIsTheStandFrameFacingSouth()
    {
        var player = new PlayerSnapshot { Life = 640, FacingDirection = PlayerDirection.West, CombatMode = PlayerCombatMode.Attack,
            CurrentAction = new PlayerActionSnapshot { Kind = PlayerActionKind.Attack } };
        var portrait = NativePlayerPresentation.PortraitState(player);
        Assert.Equal(PlayerDirection.South, portrait.FacingDirection);
        Assert.Equal(PlayerCombatMode.Stand, portrait.CombatMode);
        Assert.Null(portrait.CurrentAction);
        Assert.Equal(PlayerDirection.West, player.FacingDirection);
        var dead = NativePlayerPresentation.PortraitState(new PlayerSnapshot { Life = 0 });
        Assert.Equal(PlayerCombatMode.Death, dead.CombatMode);
        Assert.True(NativePlayerPresentation.IsUnarmed(new PlayerSnapshot()));
    }

    [Fact]
    public void PadDirectionsMoveBetweenSpeedbookIcons()
    {
        // Bottom-left corners; centres are (+28, -28): A (128, 172), B (184, 172), C (128, 228).
        NativeSpeedbookItem[] items = [
            new(100, 200, NativeSpellColor.Spell, 1, true), new(156, 200, NativeSpellColor.Spell, 2, false),
            new(100, 256, NativeSpellColor.Spell, 3, false),
        ];
        Assert.Equal((184, 172), NativeSpeedbook.Move(items, 128, 172, 1, 0));
        Assert.Equal((128, 228), NativeSpeedbook.Move(items, 128, 172, 0, 1));
        // Nothing further left or up: the cursor snaps to the nearest icon's centre.
        Assert.Equal((128, 172), NativeSpeedbook.Move(items, 130, 170, -1, 0));
        Assert.Equal((128, 172), NativeSpeedbook.Move(items, 128, 172, 0, -1));
        Assert.Equal((130, 170), NativeSpeedbook.Move(items, 130, 170, 0, 0));
    }

    [Fact]
    public void HeldSpeedbookDirectionsRepeatEvery200Milliseconds()
    {
        var repeater = new NativeAxisRepeater();
        Assert.Equal((1, 0), repeater.Get(1, 0, 0));
        Assert.Equal((0, 0), repeater.Get(1, 0, 150));
        Assert.Equal((1, 0), repeater.Get(1, 0, 200));
        // Reversing or adding an axis acts at once; releasing resets.
        Assert.Equal((-1, 1), repeater.Get(-1, 1, 210));
        Assert.Equal((0, 0), repeater.Get(-1, 1, 300));
        Assert.Equal((0, 0), repeater.Get(0, 0, 310));
        Assert.Equal((-1, 0), repeater.Get(-1, 0, 320));
    }

    [Fact]
    public void ThePadMovesTheSpeedbookAndADirectionHeldWhenItClosesDoesNotWalk()
    {
        Godot.Input.HeldKeys = [];
        Godot.Input.HeldButtons = [];
        Godot.Input.Axes = [];
        try {
            var input = new GodotClientBindings();
            input.Apply(ClientBindings.Classic);
            // D-pad up pressed while the speedbook is open: the pad edge is the walk binding, but the speedbook reads it.
            Godot.Input.HeldButtons.Add((0, Godot.JoyButton.DpadUp));
            input.Press(new Godot.InputEventJoypadButton { Device = 0, ButtonIndex = Godot.JoyButton.DpadUp, Pressed = true });
            Assert.Equal((0, -1), input.PadUiDirection());
            Godot.Input.Axes[(0, Godot.JoyAxis.LeftX)] = 1;
            Assert.Equal((1, -1), input.PadUiDirection());
            // The speedbook closes with both still held: neither walks, though the UI direction still reads them.
            input.LatchWalk();
            Assert.False(input.Held(ClientAction.WalkUp));
            Assert.Equal((0, 0), input.Walk());
            Assert.Equal((1, -1), input.PadUiDirection());
            // Released and pressed again, they walk.
            Godot.Input.HeldButtons.Clear();
            Godot.Input.Axes[(0, Godot.JoyAxis.LeftX)] = 0;
            Assert.Equal((0, 0), input.Walk());
            Godot.Input.HeldButtons.Add((0, Godot.JoyButton.DpadUp));
            input.Press(new Godot.InputEventJoypadButton { Device = 0, ButtonIndex = Godot.JoyButton.DpadUp, Pressed = true });
            Assert.True(input.Held(ClientAction.WalkUp));
            Godot.Input.Axes[(0, Godot.JoyAxis.LeftX)] = 1;
            Assert.NotEqual((0, 0), input.Walk());
        } finally {
            Godot.Input.HeldKeys = null;
            Godot.Input.HeldButtons = null;
            Godot.Input.Axes = null;
        }
    }

    [Fact]
    public void ALevelZeroSpellStaysReadiedOnlyForHumanClassicPlay()
    {
        var player = new PlayerSnapshot();
        player.ZeroLevelMemorizedSpells.Add(new PlayerSpellLevelSnapshot { SpellId = 6, Level = 0 });
        var kept = ZeroLevelReadiedSpell.Retain(player, [], 6, CastSourceKind.MemorizedSpell, humanClassic: true);
        Assert.Equal(6U, kept?.SpellId);
        Assert.Equal(CastSourceKind.MemorizedSpell, kept?.Kind);
        // Scripted runs and Debug keep the old behaviour: the spell is dropped.
        Assert.Null(ZeroLevelReadiedSpell.Retain(player, [], 6, CastSourceKind.MemorizedSpell, humanClassic: false));
        // Castable again, an unknown spell, or another source kind: nothing to keep.
        AuthoritativeSpellSource castable = new("memorized:6:1", "Spell", 6, 1, CastSourceKind.MemorizedSpell, null, default);
        Assert.Null(ZeroLevelReadiedSpell.Retain(player, [castable], 6, CastSourceKind.MemorizedSpell, humanClassic: true));
        Assert.Null(ZeroLevelReadiedSpell.Retain(player, [], 7, CastSourceKind.MemorizedSpell, humanClassic: true));
        Assert.Null(ZeroLevelReadiedSpell.Retain(player, [], 6, CastSourceKind.ConsumableItem, humanClassic: true));
        // The selector itself is unchanged: an unknown key still falls back to the first source.
        AuthoritativeSpellSource other = new("memorized:2:1", "Other", 2, 1, CastSourceKind.MemorizedSpell, null, default);
        Assert.Same(other, AuthoritativeSpellSourceSelector.Select([other], kept!.Key));
    }

    [Fact]
    public void UnusableItemsAreRedrawnThroughTheTranslation()
    {
        byte[] indices = [1, 2, 3, 4];
        var translation = Enumerable.Range(0, 256).Select(i => (byte)(255 - i)).ToArray();
        var rgb = Enumerable.Range(0, 768).Select(i => (byte)(i / 3)).ToArray();
        var pixels = NativeItemTint.Translate(indices, 2, (x, y) => !(x == 1 && y == 1), 0, 0, 2, 2, translation, rgb);
        Assert.Equal([254, 254, 254, 255], pixels[..4]);
        Assert.Equal([253, 253, 253, 255], pixels[4..8]);
        Assert.Equal([252, 252, 252, 255], pixels[8..12]);
        Assert.Equal([0, 0, 0, 0], pixels[12..16]);
        // A one-pixel region at (1, 0).
        Assert.Equal([253, 253, 253, 255], NativeItemTint.Translate(indices, 2, (_, _) => true, 1, 0, 1, 1, translation, rgb));
        Assert.Throws<ArgumentException>(() => NativeItemTint.Translate(indices, 2, (_, _) => true, 0, 0, 1, 1, [], rgb));
    }

    [Fact]
    public void ATwoHandedWeaponLeavesAGhostInTheRightHand()
    {
        var player = new PlayerSnapshot();
        var weapon = new ItemStateSnapshot { EquipLocation = NativeItemRules.LocTwoHand };
        player.Equipment.Add(new EquippedItemSnapshot { Slot = 4, State = weapon });
        Assert.Same(weapon, NativeItemTint.TwoHandedGhost(player));
        player.Equipment.Add(new EquippedItemSnapshot { Slot = 5, State = new ItemStateSnapshot { EquipLocation = 1 } });
        Assert.Null(NativeItemTint.TwoHandedGhost(player));
        var oneHanded = new PlayerSnapshot();
        oneHanded.Equipment.Add(new EquippedItemSnapshot { Slot = 4, State = new ItemStateSnapshot { EquipLocation = 1 } });
        Assert.Null(NativeItemTint.TwoHandedGhost(oneHanded));
        Assert.Null(NativeItemTint.TwoHandedGhost(null));
    }

    private static (int X, int Y)? Tile(NativeTriggerTarget? target) => target is { } hit ? (hit.X, hit.Y) : null;
}
