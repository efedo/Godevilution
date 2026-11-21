using System.Text.Json;
using Devilution.Engine;
using Devilution.Tests;
using Xunit;
using static Devilution.Diablo.Tests.CatacombsAiNativeOracle;

namespace Devilution.Diablo.Tests;

public sealed partial class NativeMonsterHitSoundOracleTests
{
    private static readonly string[] ReviewedCases = [
        "pvp-voice-after-steal",
        "pvp-block-no-voice",
        "pvp-shield-miss-no-voice",
        "wall-lethal-no-voice",
        "wall-lethal-shield-roll",
        "wall-survivor-voice",
        "full-pack-refusal-0",
        "full-pack-refusal-1",
        "full-pack-refusal-2",
        "full-pack-belt-space",
    ];

    [Fact(Explicit = true)]
    public void ReviewedNativeBoundariesMatchAtEveryTick()
    {
        var cases = Corpus.Value.RootElement.GetProperty("combatReviewTicks").EnumerateArray().ToArray();
        Assert.Equal(ReviewedCases.Order(), cases.Select(row => S(row, "name")).Order());
        NativeOracleCaseTable.Run(cases, row => S(row, "name"), CompareReviewedCase);
    }

    private static void CompareReviewedCase(JsonElement row)
    {
        var ticks = row.GetProperty("ticks").EnumerateArray().ToArray();
        Assert.Equal(3, ticks.Length);
        foreach (var audio in new[] { false, true }) {
            switch (S(row, "kind")) {
            case "pickup":
                CompareReviewedPickup(row, ticks, audio);
                break;
            case "pvp":
                CompareReviewedPvp(row, ticks, audio);
                break;
            case "wall":
                CompareReviewedWall(row, ticks, audio);
                break;
            default:
                throw new InvalidDataException($"Unrecognized native combat review lane {S(row, "name")}.");
            }
        }
    }

    [Theory]
    [InlineData(0u)]
    [InlineData(1u)]
    public void OlderReplaysStillMoveFullInventoryPickupToRecordedCursor(uint replayVersion)
    {
        const uint seed = 1;
        var (fixture, hero, item, _) = PreparePickup(seed, fullBelt: true);
        fixture.Rules.SoundRandomReplayVersion = replayVersion;
        Assert.True(fixture.Rules.Execute(hero, new DiabloPickupWorldItemIntent(item.EntityId), 2, [hero]).Succeeded);
        Assert.Equal(item.ItemSeed, hero.HeldItem?.ItemSeed);
        Assert.False(fixture.World.WorldItems.ContainsKey(item.EntityId));
        Assert.Equal(seed, fixture.Random.State);
    }

    private static void CompareReviewedPickup(JsonElement row, JsonElement[] ticks, bool audio)
    {
        var (fixture, hero, item, fullBelt) = PreparePickup(U(row, "seed"), B(row, "fullBelt"));
        if (audio) fixture.World.EnableNativeAudio();
        for (var index = 0; index < ticks.Length; index++) {
            using var sound = fixture.World.NativeAudio?.Begin((ulong)index + 1, [hero]);
            if (index == 1) {
                var result = fixture.Rules.Execute(hero, new DiabloPickupWorldItemIntent(item.EntityId), 2, [hero]);
                Assert.Equal(!fullBelt, result.Succeeded);
                if (fullBelt) Assert.Equal(DiabloRuleFailure.NotAllowed, result.Failure);
            }
            var native = ticks[index];
            CheckRandom(row, index, native, fixture.Random);
            Assert.Equal(B(native, "itemOnFloor"), fixture.World.WorldItems.ContainsKey(item.EntityId));
            Assert.Equal(B(native, "itemInHand"), hero.HeldItem is not null);
            Assert.Equal(N(native, "beltItems"), hero.Belt.Count);
            if (fixture.World.WorldItems.TryGetValue(item.EntityId, out var stillThere))
                Assert.Equal((item.PositionX, item.PositionY, item.ItemSeed), (stillThere.PositionX, stillThere.PositionY, stillThere.ItemSeed));
        }
        if (!audio) return;
        var cue = Assert.Single(fixture.World.DrainNativeAudio(hero.EntityId));
        var speech = DiabloNativeAudioCatalog.Variant("Warrior14", (int)U(row, "seed"));
        Assert.Equal(fullBelt ? "sfx/" + speech : "sfx/GrabItem", cue.SoundId);
        Assert.Equal(hero.EntityId, cue.RecipientId);
    }

    private static (NativeShrineTestFixture Fixture, AuthoritativePlayerState Hero, AuthoritativeWorldItem Item, bool FullBelt)
        PreparePickup(uint randomSeed, bool fullBelt)
    {
        const uint itemSeed = 145;
        var fixture = new NativeShrineTestFixture(5, 0, productionItemBindings: true);
        var definition = fixture.Items.Definitions.Single(item => item.NativeItemIndex == 24);
        var state = fixture.Items.Generate(definition.ItemId, itemSeed);
        var hero = new AuthoritativePlayerState(0, 0, 6000, 0, 0, PlayerAttributesState.Zero, [],
            Enumerable.Range(0, 40).ToArray(), [], 60, 50, 6400, 1, 5, 0, items: fixture.Items) { EntityId = 1 };
        for (var cell = 0; cell < 40; cell++)
            hero.Inventory.Add(new(0, 0, (uint)cell + 300, 1, 0, state));
        if (fullBelt)
            for (uint slot = 0; slot < 8; slot++) hero.Belt.Add(new(slot, slot + 400, state));
        var item = new AuthoritativeWorldItem(0x4000A000, 5, 60, 49, itemSeed, (uint)state.Value, state);
        fixture.World.AddWorldItem(item);
        fixture.Random.Restore(randomSeed);
        return (fixture, hero, item, fullBelt);
    }

    private static void CompareReviewedPvp(JsonElement row, JsonElement[] ticks, bool audio)
    {
        var (world, controller, random) = PreparePlayerHits(U(row, "seed"), audio);
        var damage = N(row, "damage");
        var attacker = ReviewPlayer(2, 59, 6000, 1, 20, 0);
        attacker.FriendlyMode = false;
        // Native test owner keeps fixed weapon damage and a zero level-1 strength modifier.
        attacker.Equipment.Add(new(4, 201, AuthoritativeItemState.Empty with {
            ItemType = 1, ItemClass = 1, MinDamage = damage, MaxDamage = damage, StatFlag = true,
        }));
        attacker.Equipment.Add(new(0, 202, AuthoritativeItemState.Empty with {
            StatFlag = true, Flags = AuthoritativeEquipmentAttackEffectRules.RandomStealLifeFlag,
        }));
        var victim = ReviewPlayer(1, 60, N(row, "life"), 10, N(row, "dexterity"), N(row, "armor"), B(row, "shield"));
        var players = new[] { attacker, victim };
        Assert.True(controller.Execute(attacker, new DiabloAttackIntent(victim.EntityId), 1, players).Succeeded);
        var effect = Assert.IsType<AuthoritativePlayerActionState>(attacker.CurrentAction).EffectTick;
        for (var index = 0; index < ticks.Length; index++) {
            var tick = effect - 1 + (ulong)index;
            using var sound = world.NativeAudio?.Begin(tick, players);
            controller.AdvanceTick(tick, players);
            var native = ticks[index];
            CheckRandom(row, index, native, random);
            Assert.Equal(N(native, "attackerLife"), attacker.Life);
            Assert.Equal(B(native, "block"), victim.CombatMode == DiabloPlayerCombatMode.Block);
            Assert.Equal(B(native, "recovery"), victim.CombatMode == DiabloPlayerCombatMode.GotHit);
            if (index == 1)
                Assert.Equal(B(native, "hit") && !B(native, "block"), victim.Life < N(row, "life"));
        }
        if (!audio) return;
        Assert.Equal(B(ticks[1], "hit") && !B(ticks[1], "block") ? 1 : 0,
            world.DrainNativeAudio(victim.EntityId).Count(cue => IsHitVoice(cue, victim)));
    }

    private static void CompareReviewedWall(JsonElement row, JsonElement[] ticks, bool audio)
    {
        var (world, controller, random) = PreparePlayerHits(U(row, "seed"), audio);
        var victim = ReviewPlayer(1, 60, N(row, "life"), 1, N(row, "dexterity"), N(row, "armor"), B(row, "shield"));
        var wall = new AuthoritativeProjectile(1234, victim.EntityId, 0, 12, 5, 60, 50, 60, 50, N(row, "damage"),
            AuthoritativeDamageType.Fire, 0, 100) { Behavior = AuthoritativeProjectileBehavior.FireWallSegment };
        world.Projectiles.Add(wall.EntityId, wall);
        for (var index = 0; index < ticks.Length; index++) {
            var tick = (ulong)index + 1;
            using var sound = world.NativeAudio?.Begin(tick, [victim]);
            controller.AdvanceTick(tick, [victim]);
            var native = ticks[index];
            CheckRandom(row, index, native, random);
            Assert.Equal(N(native, "life"), victim.Life);
            Assert.Equal(B(native, "death"), victim.CombatMode == DiabloPlayerCombatMode.Death);
            Assert.Equal(B(native, "recovery"), victim.CombatMode == DiabloPlayerCombatMode.GotHit);
        }
        if (!audio) return;
        var voiceCues = world.DrainNativeAudio(victim.EntityId).Where(cue => IsHitVoice(cue, victim)).ToArray();
        if (B(ticks[0], "death")) Assert.Empty(voiceCues);
        else Assert.Contains(voiceCues, cue => cue.Tick == 1);
    }

    private static (DiabloWorldState, DiabloCombatCommandProcessor, DeterministicLegacyRandom) PreparePlayerHits(uint seed, bool audible)
    {
        var fixture = new NativeShrineTestFixture(1, 0, nativeMovement: true);
        var geometry = new AuthoritativeWorld();
        geometry.AddLevel(new(5, 112, 112));
        var world = new DiabloWorldState(world: geometry);
        var random = new DeterministicLegacyRandom(seed);
        if (audible) world.EnableNativeAudio();
        var rules = AuthoritativeCombatRules.LoadTsv("combat.tsv", ReadShipped("combat.tsv"), 0);
        return (world, new DiabloCombatCommandProcessor(world, fixture.Spells, rules, random,
            playerClasses: fixture.Classes, playerAnimations: fixture.Simulation.PlayerAnimations, useNativePlayerActionTiming: true), random);
    }

    private static AuthoritativePlayerState ReviewPlayer(uint id, int x, int life, uint level, int dexterity, int armor, bool shield = false)
    {
        EquippedStoreItem[] equipment = shield
            ? [new(5, 205, AuthoritativeItemState.Empty with { ItemType = 5, StatFlag = true })]
            : [];
        return new(0, 0, life, 0, 0, new(new(30, 30), new(10, 10), new(dexterity, dexterity), new(25, 25)),
            equipment, Enumerable.Repeat(-1, 40).ToArray(), [], x, 50, 6400, level, 5, armor) { EntityId = id };
    }

    private static bool IsHitVoice(DiabloNativeAudioCue cue, AuthoritativePlayerState player)
        => cue.SourceId == player.EntityId && cue.SoundId.StartsWith("sfx/Warrior69", StringComparison.Ordinal);

    private static bool B(JsonElement value, string property) => value.GetProperty(property).GetBoolean();

    private static void CheckRandom(JsonElement row, int index, JsonElement native, DeterministicLegacyRandom managed)
        => Assert.True(U(native, "random") == managed.State,
            $"{S(row, "name")}, tick {index}: native RNG {U(native, "random")}, managed {managed.State}");
}
