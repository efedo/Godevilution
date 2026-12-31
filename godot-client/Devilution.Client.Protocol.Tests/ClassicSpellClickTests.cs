using Devilution.Client.PresentationAssets;
using Devilution.Client.Protocol;
using Devilution.Protocol.V1;
using Xunit;

namespace Devilution.Client.Protocol.Tests;

/** RightMouseDown, TryIconCurs, RepeatPlayerAction and PerformSpellAction through the production Main methods. */
public sealed class ClassicSpellClickTests
{
    private const uint Hero = 1, Friend = 2, Monster = 18, Chest = 30, Firebolt = 1, FireWall = 6;
    private const NativeSelectionRegion Region = NativeCursorPick.BottomMiddle;

    private static readonly AuthoritativeSpellSource Bolt = new("staff", "Firebolt", Firebolt, 1, CastSourceKind.ChargedItem, null) {
        TargetingKind = SpellTargetingKind.CombatEntity,
    };
    private static readonly AuthoritativeSpellSource Disarm = new("ability", "Trap Disarm", NativeSpellCursor.TrapDisarm, 1, CastSourceKind.Ability, null);

    private static Snapshot Scene(bool hostile = false, ulong tick = 10, bool trapped = false, bool casting = false, uint spell = Firebolt, bool walking = false)
    {
        var hero = new PlayerSnapshot {
            EntityId = Hero, Life = 50, LevelId = 1, PositionX = 20, PositionY = 20, HostileMode = hostile, CombatMode = PlayerCombatMode.Stand,
            AbilitySpellId = NativeSpellCursor.TrapDisarm, AbilityKind = PlayerAbilityKind.TrapDisarm,
        };
        foreach (var (slot, id) in new[] { (0u, spell), (1u, NativeSpellCursor.HealOther) })
            hero.Belt.Add(new BeltItemSnapshot { Slot = slot, ItemSeed = 5 + slot, State = new() {
                StableItemId = 90 + slot, SpellId = (int)id, SpellSourceKind = ItemSpellSourceKind.ConsumableItem, StatFlag = true, ItemIndex = 25,
                SpellTargetingKind = id == NativeSpellCursor.HealOther ? SpellTargetingKind.Player : SpellTargetingKind.CombatEntity,
            } });
        if (casting) {
            hero.CombatMode = PlayerCombatMode.Spell;
            hero.CombatModeEndTick = 17;
            hero.CurrentAction = new() {
                Kind = PlayerActionKind.Cast, StartedAtTick = 9, EffectTick = 10, ReadyTick = 15, EndTick = 17, EffectApplied = true,
                Cast = new() { SpellId = spell, TargetX = 25, TargetY = 20 },
            };
        }
        // Item 0 is a second scroll of the belt's spell, in the inventory.
        hero.Inventory.Add(new ItemSnapshot { ItemSeed = 70, State = hero.Belt[0].State.Clone() });
        hero.Inventory[0].State.StableItemId = 70;
        // A step south-east from (20, 20), from tick 8 to 16, with more of the path to come.
        if (walking) Step(hero, 8, 16);
        return new() {
            Tick = tick, Players = { hero, new PlayerSnapshot { EntityId = Friend, Life = 40, LevelId = 1, PositionX = 23, PositionY = 20 } },
            Objects = { new ObjectSnapshot { EntityId = Chest, ObjectId = 1, LevelId = 1, PositionX = 20, PositionY = 21, TrapArmed = trapped } },
        };
    }

    private static void Step(PlayerSnapshot hero, ulong from, ulong to, int x = 20, bool more = true)
    {
        hero.PositionX = x;
        hero.NativeWalkPathPending = more;
        hero.CombatMode = PlayerCombatMode.WalkSideways;
        hero.CombatModeEndTick = to;
        hero.CurrentAction = new() {
            Kind = PlayerActionKind.Move, StartedAtTick = from, EffectTick = to, ReadyTick = to, EndTick = to, DirectionX = 1,
        };
    }

    private static Main Begin(Snapshot snapshot, out Main.SpellScene scene)
    {
        var main = new Main();
        scene = main.BeginSpellTest(snapshot);
        return main;
    }

    private static AuthoritativeSpellSource Source(Snapshot snapshot, uint spell)
        => AuthoritativeSpellSourceSelector.GetSources(snapshot).First(value => value.SpellId == spell);

    private static NativePickCandidate At(NativeHoverKind kind, uint id, int x, int y) => new(kind, id, x, y, Region);

    [Fact]
    public async Task ASpellArmedForDebugsLeftClickNeverSwallowsAClassicClick()
    {
        var snapshot = Scene();
        await using var main = Begin(snapshot, out var scene);
        scene.Tile = (25, 20);
        main.ArmForLeftClick(Source(snapshot, Firebolt));
        Assert.True(main.SpellArmed);
        // The left click walks and the spell is no longer armed.
        Assert.False(main.LeftClick());
        Assert.False(main.SpellArmed);
        Assert.Single(scene.PrimaryClicks);
        // The right click casts it at once.
        main.ArmForLeftClick(Source(snapshot, Firebolt));
        Assert.True(main.RightClick());
        Assert.False(main.SpellArmed);
        Assert.Equal((25, 20, 0u), (main.ScreenCommand!.CastRequested.TargetX, main.ScreenCommand.CastRequested.TargetY,
            main.ScreenCommand.CastRequested.TargetEntityId));
    }

    [Fact]
    public async Task RightClickCastsAtTheMonsterAndShiftAtItsTile()
    {
        var snapshot = Scene();
        await using var main = Begin(snapshot, out var scene);
        scene.Entities.Add(At(NativeHoverKind.Monster, Monster, 25, 20));
        scene.Tile = (25, 20);
        var source = Source(snapshot, Firebolt);
        main.ReadySpell(source);
        Assert.True(main.RightClick());
        Assert.Equal(Monster, main.ScreenCommand!.CastRequested.TargetEntityId);
        scene.Shift = true;
        Assert.True(main.RightClick());
        Assert.Equal((25, 20, 0u), (main.ScreenCommand!.CastRequested.TargetX, main.ScreenCommand.CastRequested.TargetY,
            main.ScreenCommand.CastRequested.TargetEntityId));
        Assert.Empty(scene.Said);
    }

    [Fact]
    public void FriendlyHeroesCastAtAnotherPlayersTile()
    {
        var friend = At(NativeHoverKind.Player, Friend, 23, 20);
        var monster = At(NativeHoverKind.Monster, Monster, 23, 20);
        foreach (var kind in new[] { SpellTargetingKind.CombatEntity, SpellTargetingKind.Player, SpellTargetingKind.Unspecified }) {
            Assert.Equal(0u, NativeSpellCursor.CastTarget(friend, kind, friendly: true, tileOnly: false));
            Assert.Equal(Friend, NativeSpellCursor.CastTarget(friend, kind, friendly: false, tileOnly: false));
            Assert.Equal(0u, NativeSpellCursor.CastTarget(friend, kind, friendly: false, tileOnly: true));
            Assert.Equal(0u, NativeSpellCursor.CastTarget(friend with { Dead = true }, kind, friendly: false, tileOnly: false));
        }
        // Friendly mode is about players only.
        Assert.Equal(Monster, NativeSpellCursor.CastTarget(monster, SpellTargetingKind.CombatEntity, friendly: true, tileOnly: false));
        Assert.Equal(0u, NativeSpellCursor.CastTarget(monster, SpellTargetingKind.Tile, friendly: true, tileOnly: false));
        Assert.Equal(0u, NativeSpellCursor.CastTarget(null, SpellTargetingKind.CombatEntity, friendly: false, tileOnly: false));
    }

    [Fact]
    public async Task HealOthersCursorWalksPastAMonsterBesideTheFriend()
    {
        var snapshot = Scene();
        await using var main = Begin(snapshot, out var scene);
        scene.Entities.Add(At(NativeHoverKind.Monster, Monster, 25, 20));
        scene.Entities.Add(At(NativeHoverKind.Player, Friend, 23, 20));
        main.ReadySpell(Source(snapshot, NativeSpellCursor.HealOther));
        scene.Tile = (25, 20);
        Assert.True(main.RightClick());
        Assert.True(main.SpellArmed);
        Assert.Null(main.ScreenCommand);
        // On the monster: an ordinary walk to that tile, and the cursor stays.
        Assert.True(main.LeftClick());
        Assert.Equal((new MapPoint(25, 20), (uint?)null), Assert.Single(scene.PrimaryClicks));
        Assert.True(main.SpellArmed);
        // On the friend: the cast, and the hand returns.
        scene.Tile = (23, 20);
        Assert.True(main.LeftClick());
        Assert.Equal((NativeSpellCursor.HealOther, Friend), (main.ScreenCommand!.CastRequested.SpellId, main.ScreenCommand.CastRequested.TargetEntityId));
        Assert.False(main.SpellArmed);
        // With the hand again the same click attacks the monster.
        scene.Tile = (25, 20);
        Assert.False(main.LeftClick());
        Assert.Equal(Monster, scene.PrimaryClicks[^1].Attack);
    }

    [Fact]
    public async Task DisarmsLeftClickIsAnObjectClickAndItsRightClickOnlyReturnsTheHand()
    {
        // ACTION_DISARM: TryDisarm finds no trap, then OperateObject opens the object all the same.
        await using var main = Begin(Scene(), out var scene);
        scene.Entities.Add(At(NativeHoverKind.Object, Chest, 20, 21));
        scene.Tile = (20, 21);
        main.ReadySpell(Source(Scene(), NativeSpellCursor.TrapDisarm));
        Assert.True(main.RightClick());
        Assert.True(main.SpellArmed);
        Assert.True(main.RightClick());
        Assert.False(main.SpellArmed);
        Assert.Empty(scene.PrimaryClicks);
        Assert.True(main.RightClick());
        Assert.True(main.LeftClick());
        Assert.Equal(new MapPoint(20, 21), Assert.Single(scene.PrimaryClicks).Tile);
        Assert.False(main.SpellArmed);
        Assert.Null(main.ScreenCommand);
    }

    [Fact]
    public async Task AHeldRightButtonRepeatsTheCastWhenTheHeroCanActAgain()
    {
        var active = new AuthoritativeClient(new("127.0.0.1", 1, "test", "test", "test"));
        await using var main = Begin(Scene(), out var scene);
        main.AttachTravelForTest(active, Scene());
        scene.Entities.Add(At(NativeHoverKind.Monster, Monster, 25, 20));
        scene.Tile = (25, 20);
        scene.RightHeld = true;
        main.ReadySpell(Source(Scene(), Firebolt));
        main.RightClick();
        var first = main.ScreenCommand;
        main.HoldSpell();
        var second = main.ScreenCommand;
        Assert.NotSame(first, second);
        // Not before the cast's action frame.
        main.ApplySpellTest(Scene(tick: 11, casting: true));
        main.HoldSpell();
        Assert.Same(second, main.ScreenCommand);
        main.ApplySpellTest(Scene(tick: 15, casting: true));
        // A monster cast waits until a monster is under the cursor again, and over a panel.
        scene.Tile = (40, 40);
        main.HoldSpell();
        scene.Tile = (25, 20);
        scene.OverPanel = true;
        main.HoldSpell();
        Assert.Same(second, main.ScreenCommand);
        scene.OverPanel = false;
        main.HoldSpell();
        Assert.NotSame(second, main.ScreenCommand);
        // Letting go ends it for good.
        var last = main.ScreenCommand;
        scene.RightHeld = false;
        main.HoldSpell();
        scene.RightHeld = true;
        main.HoldSpell();
        Assert.Same(last, main.ScreenCommand);
    }

    [Theory]
    [InlineData(CommandRejectReason.InvalidTarget, false)]
    [InlineData(CommandRejectReason.InsufficientResources, false)]
    [InlineData(CommandRejectReason.NotAllowed, true)]
    [InlineData(CommandRejectReason.TooLate, true)]
    public async Task AHeldCastEndsUnlessTheHeroWasOnlyBusy(CommandRejectReason reason, bool repeats)
    {
        await using var main = Begin(Scene(), out var scene);
        scene.Tile = (25, 20);
        scene.RightHeld = true;
        main.ReadySpell(Source(Scene(), Firebolt));
        main.RightClick();
        main.Answer(reason);
        main.HoldSpell();
        Assert.Equal(repeats ? 2 : 1, scene.Sent.Count);
    }

    [Theory]
    [InlineData(PlayerItemLocation.Inventory, 0u, 70u)]
    [InlineData(PlayerItemLocation.Belt, 0u, 90u)]
    public async Task AUsedScrollAimsThenCastsFromItsOwnSlot(PlayerItemLocation location, uint slot, uint stable)
    {
        const uint townPortal = 39;
        var snapshot = Scene(spell: townPortal);
        await using var main = Begin(snapshot, out var scene);
        var hero = snapshot.Players[0];
        Assert.True(main.UseItemScroll(location, slot, location == PlayerItemLocation.Belt ? hero.Belt[0].State : hero.Inventory[0].State));
        Assert.True(main.SpellArmed);
        Assert.Empty(scene.Sent);
        scene.Tile = (22, 21);
        Assert.True(main.LeftClick());
        var cast = Assert.Single(scene.Sent).CastRequested;
        Assert.Equal((townPortal, CastSourceKind.ConsumableItem, 22, 21), (cast.SpellId, cast.Source, cast.TargetX, cast.TargetY));
        Assert.Equal((location, slot, stable), (cast.SourceItem.Location, cast.SourceItem.Slot, cast.SourceItem.StableItemId));
        Assert.False(main.SpellArmed);
    }

    [Fact]
    public async Task AnUntargetedScrollCastsAtOnceAndNovaStopsAtTheWall()
    {
        const uint nova = 18;
        var snapshot = Scene(spell: nova);
        await using var main = Begin(snapshot, out var scene);
        scene.Tile = (30, 20);
        scene.Walls.Add((24, 20));
        Assert.True(main.UseItemScroll(PlayerItemLocation.Inventory, 0, snapshot.Players[0].Inventory[0].State));
        Assert.False(main.SpellArmed);
        var cast = Assert.Single(scene.Sent).CastRequested;
        Assert.Equal((nova, 24, 20, 70u), (cast.SpellId, cast.TargetX, cast.TargetY, cast.SourceItem.StableItemId));
    }

    [Fact]
    public async Task AWaitingScrollThatIsGoneCastsNothing()
    {
        var snapshot = Scene();
        await using var main = Begin(snapshot, out var scene);
        Assert.True(main.UseItemScroll(PlayerItemLocation.Inventory, 0, snapshot.Players[0].Inventory[0].State));
        // The belt still holds one of the same spell.
        snapshot = Scene(tick: 11);
        snapshot.Players[0].Inventory.Clear();
        main.ApplySpellTest(snapshot);
        Assert.True(main.LeftClick());
        Assert.Equal(PlayerItemLocation.Belt, Assert.Single(scene.Sent).CastRequested.SourceItem.Location);

        main.ApplySpellTest(Scene(tick: 12));
        Assert.True(main.UseItemScroll(PlayerItemLocation.Inventory, 0, snapshot.Players[0].Belt[0].State));
        snapshot = Scene(tick: 13);
        snapshot.Players[0].Inventory.Clear();
        snapshot.Players[0].Belt.RemoveAt(0);
        main.ApplySpellTest(snapshot);
        Assert.True(main.LeftClick());
        Assert.Single(scene.Sent);
        Assert.False(main.SpellArmed);
        Assert.Empty(scene.PrimaryClicks);
    }

    [Fact]
    public async Task AWalkingHeroStopsThenCasts()
    {
        var snapshot = Scene(walking: true);
        await using var main = Begin(snapshot, out var scene);
        scene.Tile = (25, 20);
        main.ReadySpell(Source(snapshot, Firebolt));
        Assert.True(main.RightClick());
        // The walk ends on the tile he is stepping onto, once, and the cast waits.
        var stop = Assert.Single(scene.Sent).MoveRequested;
        Assert.Equal((true, 21, 20), (stop.TargetCell, stop.TargetX, stop.TargetY));
        main.WaitForHero();
        Assert.Single(scene.Sent);
        main.ApplySpellTest(Scene(tick: 11));
        scene.Pending = 1;
        main.WaitForHero();
        Assert.Single(scene.Sent);
        scene.Pending = 0;
        main.WaitForHero();
        Assert.Equal(25, scene.Sent[1].CastRequested.TargetX);
        main.WaitForHero();
        Assert.Equal(2, scene.Sent.Count);
        // The button is up again: the next frame ends the repeat.
        main.HoldSpell();
        // Refused because he was busy after all: it waits and goes once more, not forever.
        main.Answer(CommandRejectReason.NotAllowed);
        main.WaitForHero();
        Assert.Equal(3, scene.Sent.Count);
        main.Answer(CommandRejectReason.NotAllowed);
        main.WaitForHero();
        Assert.Equal(3, scene.Sent.Count);
    }

    [Theory]
    // Applied before the step ends at tick 16, with one tick to spare: he stops.
    [InlineData(10, 12, true)]
    [InlineData(13, 15, true)]
    // At the end or past it the host may already be on the next step.
    [InlineData(14, 16, false)]
    [InlineData(15, 17, false)]
    [InlineData(10, 40, false)]
    public async Task TheWalkIsStoppedOnlyWhileTheStepLasts(int tick, int applies, bool stops)
    {
        var snapshot = Scene(tick: (ulong)tick, walking: true);
        await using var main = Begin(snapshot, out var scene);
        scene.NextCommandTick = (ulong)applies;
        main.ReadySpell(Source(snapshot, Firebolt));
        main.RightClick();
        main.WaitForHero();
        Assert.Equal(stops ? 1 : 0, scene.Sent.Count);
        if (stops) return;
        // The next step's snapshot names the next tile.
        snapshot = Scene(tick: 17);
        Step(snapshot.Players[0], 16, 24, x: 21);
        main.ApplySpellTest(snapshot);
        scene.NextCommandTick = 19;
        main.WaitForHero();
        Assert.Equal(22, Assert.Single(scene.Sent).MoveRequested.TargetX);
    }

    [Fact]
    public async Task BetweenStepsNothingIsSent()
    {
        var snapshot = Scene();
        snapshot.Players[0].NativeWalkPathPending = true;
        await using var main = Begin(snapshot, out var scene);
        scene.NextCommandTick = 12;
        main.ReadySpell(Source(snapshot, Firebolt));
        main.RightClick();
        main.WaitForHero();
        Assert.Empty(scene.Sent);
    }

    [Theory]
    [InlineData(null)]
    [InlineData(CommandRejectReason.InvalidTarget)]
    public async Task AFailedStopIsTriedAgainAFewTimes(CommandRejectReason? refused)
    {
        var snapshot = Scene(walking: true);
        await using var main = Begin(snapshot, out var scene);
        main.ReadySpell(Source(snapshot, Firebolt));
        main.RightClick();
        for (var step = 1; step <= 5; step++) {
            // Nothing more until the host has answered and a snapshot from then on still shows the path.
            var sent = scene.Sent.Count;
            main.WaitForHero();
            var began = (ulong)(8 + 8 * step);
            main.Answer(refused, tick: began + 1);
            snapshot = Scene(tick: began);
            Step(snapshot.Players[0], began, began + 8, x: 20 + step);
            main.ApplySpellTest(snapshot);
            main.WaitForHero();
            Assert.Equal(sent, scene.Sent.Count);
            snapshot = Scene(tick: began + 2);
            Step(snapshot.Players[0], began, began + 8, x: 20 + step);
            main.ApplySpellTest(snapshot);
            main.WaitForHero();
            Assert.Equal(Math.Min(3, step + 1), scene.Sent.Count);
        }
        Assert.All(scene.Sent, command => Assert.NotNull(command.MoveRequested));
        Assert.Equal([21, 22, 23], scene.Sent.Select(command => command.MoveRequested.TargetX));
        // He walks to the end of his path and casts there.
        main.ApplySpellTest(Scene(tick: 60));
        main.WaitForHero();
        Assert.NotNull(scene.Sent[^1].CastRequested);
    }

    /**
     * A stand-in for the host's walk: steps of 8 ticks, a step's end before that tick's commands and those before the
     * next step, a stop planned from the tile being stepped onto. Snapshots arrive late and commands take their time.
     */
    [Theory]
    [InlineData(0, 2)]
    [InlineData(1, 2)]
    [InlineData(2, 3)]
    [InlineData(3, 4)]
    [InlineData(5, 6)]
    [InlineData(6, 12)]
    public async Task TheHeroNeverStepsBack(int snapshotDelay, int commandDelay)
    {
        for (var click = 1; click <= 9; click++) {
            int x = 20, remaining = 5, begun = 0;
            var stepping = false;
            var history = new List<Snapshot>();
            var due = new List<(int Tick, ulong Sequence, Command Command)>();
            await using var main = Begin(Scene(tick: 100), out var scene);
            main.ReadySpell(Source(Scene(), Firebolt));
            var cast = false;
            int? castAt = null;
            for (var tick = 0; tick < 80; tick++) {
                if (stepping && tick == begun + 8) (stepping, x) = (false, x + 1);
                foreach (var (_, sequence, command) in due.Where(entry => entry.Tick == tick).ToArray()) {
                    if (command.CastRequested is not null) {
                        Assert.False(stepping);
                        castAt = x;
                        remaining = 0;
                    } else {
                        var from = stepping ? x + 1 : x;
                        Assert.Equal(from, command.MoveRequested.TargetX);
                        remaining = 0;
                    }
                    main.Answer(sequence: sequence, tick: 101 + (ulong)tick);
                    scene.Pending--;
                }
                due.RemoveAll(entry => entry.Tick == tick);
                if (!stepping && remaining > 0) (stepping, begun, remaining) = (true, tick, remaining - 1);

                var snapshot = Scene(tick: 101 + (ulong)tick);
                snapshot.Players[0].PositionX = x;
                if (stepping) Step(snapshot.Players[0], 101 + (ulong)begun, 109 + (ulong)begun, x, remaining > 0);
                history.Add(snapshot);
                if (tick < snapshotDelay) continue;
                main.ApplySpellTest(history[tick - snapshotDelay]);
                // Main asks the client's clock, which knows both delays.
                scene.NextCommandTick = 101 + (ulong)(tick + commandDelay);
                var before = scene.Sent.Count;
                if (!cast && tick >= click + snapshotDelay) {
                    cast = true;
                    main.RightClick();
                } else {
                    main.WaitForHero();
                }
                for (var i = before; i < scene.Sent.Count; i++) {
                    due.Add((tick + commandDelay, main.LastSequence, scene.Sent[i]));
                    scene.Pending++;
                }
            }
            Assert.NotNull(castAt);
            // Quick links cut the walk short; one slower than a step lets it finish.
            if (snapshotDelay + commandDelay < 6) Assert.True(castAt < 25);
        }
    }

    [Fact]
    public async Task ALateRefusalNeverRevivesAReplacedCast()
    {
        var snapshot = Scene();
        await using var main = Begin(snapshot, out var scene);
        main.ReadySpell(Source(snapshot, Firebolt));

        ulong Cast()
        {
            main.RightClick();
            main.HoldSpell();
            return main.LastSequence;
        }
        void RefusedLate(ulong sequence, int sent)
        {
            main.Answer(CommandRejectReason.NotAllowed, sequence);
            main.WaitForHero();
            Assert.Equal(sent, scene.Sent.Count);
        }

        // The player walks off, or attacks, before the answer arrives.
        var cast = Cast();
        main.SendOther(new() { MoveRequested = new() { TargetCell = true, TargetX = 5, TargetY = 5 } });
        RefusedLate(cast, 2);
        cast = Cast();
        main.SendOther(new() { AttackRequested = new() { TargetEntityId = Monster } });
        RefusedLate(cast, 4);
        // A potion replaces nothing: the cast goes again, also under the number of a resent command.
        cast = Cast();
        main.SendOther(new() { UseConsumableRequested = new() });
        main.Renumber(cast, 900);
        RefusedLate(900, 7);
        // Another session never sees it.
        cast = Cast();
        main.NewSession();
        main.ApplySpellTest(Scene());
        RefusedLate(cast, 8);
    }

    [Fact]
    public async Task AWaitingCastEndsWithTheHeroOrTheLevel()
    {
        foreach (var dies in new[] { true, false }) {
            var snapshot = Scene(casting: true);
            await using var main = Begin(snapshot, out var scene);
            main.ReadySpell(Source(snapshot, Firebolt));
            main.RightClick();
            Assert.Empty(scene.Sent);
            var next = Scene(tick: 20);
            if (dies) next.Players[0].Life = 0;
            else next.Players[0].LevelId = 2;
            main.ApplySpellTest(next);
            main.WaitForHero();
            main.ApplySpellTest(Scene(tick: 21));
            main.WaitForHero();
            Assert.Empty(scene.Sent);
        }
        Assert.True(NativeSpellCursor.ReplacesAction(Command.IntentOneofCase.MoveRequested));
        Assert.False(NativeSpellCursor.ReplacesAction(Command.IntentOneofCase.UseConsumableRequested));
    }

    [Fact]
    public void HeldSpellsKeepTheirFirstKindOfTarget()
    {
        var friend = At(NativeHoverKind.Player, Friend, 23, 20);
        var monster = At(NativeHoverKind.Monster, Monster, 23, 20);
        Assert.Equal(NativeHeldSpell.Monster, NativeSpellCursor.Held(Firebolt, monster, false, false));
        Assert.Equal(NativeHeldSpell.Tile, NativeSpellCursor.Held(FireWall, monster, false, false));
        Assert.Equal(NativeHeldSpell.Tile, NativeSpellCursor.Held(Firebolt, monster, false, true));
        Assert.Equal(NativeHeldSpell.Player, NativeSpellCursor.Held(Firebolt, friend, false, false));
        Assert.Equal(NativeHeldSpell.Tile, NativeSpellCursor.Held(Firebolt, friend, true, false));
        Assert.False(NativeSpellCursor.Repeats(NativeHeldSpell.None, monster, false));
        Assert.False(NativeSpellCursor.Repeats(NativeHeldSpell.Monster, friend, false));
        Assert.False(NativeSpellCursor.Repeats(NativeHeldSpell.Player, friend, true));
        Assert.True(NativeSpellCursor.Repeats(NativeHeldSpell.Player, friend, false));
        Assert.True(NativeSpellCursor.Repeats(NativeHeldSpell.Tile, null, true));
    }

    [Fact]
    public async Task GamepadHealOtherNeedsAPlayerAndNoMonster()
    {
        var snapshot = Scene();
        await using var main = Begin(snapshot, out var scene);
        var heal = Source(snapshot, NativeSpellCursor.HealOther);
        Assert.True(main.PadCast(heal));
        Assert.Equal((Friend, 23, 20), (main.ScreenCommand!.CastRequested.TargetEntityId, main.ScreenCommand.CastRequested.TargetX,
            main.ScreenCommand.CastRequested.TargetY));
        Assert.Empty(scene.Said);
        // CheckPlayerNearby gives way to a selected monster.
        Assert.True(main.PadCast(heal, monsterSelected: true));
        snapshot = Scene(tick: 11);
        snapshot.Players[1].Life = 0;
        main.ApplySpellTest(snapshot);
        Assert.True(main.PadCast(heal));
        Assert.True(main.PadCast(heal with { SpellId = NativeSpellCursor.Resurrect }));
        Assert.Equal(Enumerable.Repeat(NativeHeroSpeech.ICantCastThatHere, 3), scene.Said);
        // Other spells keep their own path.
        Assert.False(main.PadCast(Bolt));
    }

    [Theory]
    [InlineData(true)]
    [InlineData(false)]
    public async Task GamepadTrapDisarmNeedsAnObjectBesideTheHero(bool trapped)
    {
        await using var main = Begin(Scene(trapped: trapped), out var scene);
        Assert.True(main.PadCast(Disarm));
        Assert.Equal([NativeHeroSpeech.ICantCastThatHere], scene.Said);
        Assert.Null(main.ScreenCommand);
        main.PlaceTestObject(20, 21, Chest);
        scene.Entities.Add(At(NativeHoverKind.Object, Chest, 20, 21));
        Assert.True(main.PadCast(Disarm));
        Assert.Equal(trapped ? Command.IntentOneofCase.DisarmTrapRequested : Command.IntentOneofCase.OperateObjectRequested,
            main.ScreenCommand!.IntentCase);
    }

    [Fact]
    public void GamepadTargetsPreferNearThenFacing()
    {
        const int south = 0;
        Assert.Equal(-1, NativePadTargets.Turns(5, 5, south, 5, 5));
        Assert.Equal((0, 4, 1, 1), (NativePadTargets.Turns(5, 5, south, 6, 6), NativePadTargets.Turns(5, 5, south, 4, 4),
            NativePadTargets.Turns(5, 5, south, 5, 6), NativePadTargets.Turns(5, 5, 7, 6, 6) is 1 or 3 ? 1 : 0));
        Assert.Null(NativePadTargets.Player(5, 5, south, []));
        Assert.Equal(2u, NativePadTargets.Player(5, 5, south, [new(1, 9, 9), new(2, 4, 4)])!.Value.Id);
        Assert.Equal(3u, NativePadTargets.Player(5, 5, south, [new(2, 4, 4), new(3, 6, 6)])!.Value.Id);
        Assert.Equal(3u, NativePadTargets.Player(5, 5, south, [new(3, 6, 6), new(2, 4, 4)])!.Value.Id);
        Assert.Null(NativePadTargets.Object(5, 5, south, (_, _) => null));
        Assert.Equal((6, 6), (NativePadTargets.Object(5, 5, south, (x, y) => (uint)(x * 10 + y) is 66 or 44 ? 7u : null)!.Value.X, 6));
    }

    [Fact]
    public void TheClassicWheelTurnsPanelsThenTheMapThenQuickSpells()
    {
        Assert.Equal(NativeWheelTarget.QuickSpells, NativeWheel.Route(true, true, false, false, false));
        Assert.Equal(NativeWheelTarget.Automap, NativeWheel.Route(true, true, false, false, ctrl: true));
        Assert.Equal(NativeWheelTarget.Panel, NativeWheel.Route(true, true, false, panelScrolls: true, ctrl: true));
        Assert.Equal(NativeWheelTarget.None, NativeWheel.Route(true, true, blocked: true, true, true));
        Assert.Equal(NativeWheelTarget.None, NativeWheel.Route(true, wheelPressed: false, false, true, true));
        Assert.Equal(NativeWheelTarget.None, NativeWheel.Route(classic: false, true, false, true, true));
    }
}
