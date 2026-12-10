using Devilution.Engine;
using Devilution.Server.Protocol;
using Devilution.Tests;
using Xunit;

namespace Devilution.Diablo.Tests;

public sealed class NativeGameplayAudioTests
{
    [Theory]
    [InlineData(1, 0, false)]
    [InlineData(8, 0, true)]
    [InlineData(8, 75, false)]
    public void PvpFireboltConsumesTheVoiceEvenWithoutHitRecovery(int damage, int resistance, bool recovery)
    {
        // Native Plr2PlrMHit draws hit, damage and ArghClang; no shield is equipped.
        Assert.Equal((2156045615U, recovery), RunFirebolt(damage, resistance, audible: false));
        Assert.Equal((2156045615U, recovery), RunFirebolt(damage, resistance, audible: true));
    }

    internal static (uint Random, bool Recovery) RunFirebolt(int damage, int resistance, bool audible)
    {
        var assets = new NativeShrineTestFixture(1, 0, nativeMovement: true);
        var geometry = new AuthoritativeWorld();
        geometry.AddLevel(new(5, 112, 112));
        var world = new DiabloWorldState(world: geometry);
        var random = new DeterministicLegacyRandom(0);
        var rules = AuthoritativeCombatRules.LoadTsv("combat.tsv", CatacombsAiNativeOracle.ReadShipped("combat.tsv"), 0);
        var processor = new DiabloCombatCommandProcessor(world, assets.Spells, rules, random,
            playerClasses: assets.Classes, playerAnimations: assets.Simulation.PlayerAnimations, useNativePlayerActionTiming: true);
        var owner = SolidObjectMovementTests.Player(5, 39, 40);
        owner.EntityId = 8;
        owner.FriendlyMode = false;
        owner.Attributes = owner.Attributes with { Magic = new(100, 100) };
        var target = SolidObjectMovementTests.Player(5, 40, 40);
        target.Equipment.Clear();
        if (resistance != 0) target.Equipment.Add(new(0, 12, AuthoritativeItemState.Empty with {
            StatFlag = true, Magical = 1, Identified = true, PlusFireResistance = resistance,
        }));
        var projectile = new AuthoritativeProjectile(1234, owner.EntityId, target.EntityId, 1, 5, 40, 40, 40, 40,
            damage, AuthoritativeDamageType.Fire, 0, 5) { Behavior = AuthoritativeProjectileBehavior.Firebolt };
        world.Projectiles.Add(projectile.EntityId, projectile);
        if (audible) world.EnableNativeAudio();
        using var sound = world.NativeAudio?.Begin(1, [owner, target]);
        processor.AdvanceTick(1, [owner, target]);
        Assert.True(target.Life < target.LifeMaximum);
        if (audible) {
            var voice = Assert.Single(world.DrainNativeAudio(target.EntityId),
                cue => cue.SourceId == target.EntityId && cue.SoundId.StartsWith("sfx/Warrior69", StringComparison.Ordinal));
            Assert.Equal(DiabloNativeAudioCatalog.Variant("Warrior69", new DeterministicLegacyRandom(22695478).GenerateRnd(2)),
                voice.SoundId["sfx/".Length..]);
        }
        return (random.State, target.CombatMode == DiabloPlayerCombatMode.GotHit);
    }

    [Theory]
    [InlineData(0)]
    [InlineData(1)]
    public void NativeWalkingEmitsOnlyTheTwoAdmittedFootsteps(uint level)
    {
        var fixture = new NativeShrineTestFixture(1, 0, nativeMovement: true);
        var geometry = new AuthoritativeWorld();
        geometry.AddLevel(new(level, 12, 12));
        var simulation = DiabloSimulationFactory.Instance.Create(new(new StoreCatalog(), DiabloModule.Instance.Rules) {
            World = geometry, PlayerClasses = fixture.Classes,
            PlayerAnimations = fixture.Simulation.PlayerAnimations, UseNativePlayerActionTiming = true,
        });
        simulation.WorldState.EnableNativeAudio();
        var hero = SolidObjectMovementTests.Player((int)level, 5, 5);
        var other = SolidObjectMovementTests.Player((int)level, 9, 9);
        other.EntityId = 2;
        var players = new[] { hero, other };

        // A refused move never starts a walk animation or emits a cue.
        Assert.False(simulation.Execute(hero, new DiabloMoveIntent(0, 0), 1, players).Succeeded);
        simulation.AdvanceTick(1, players);
        Assert.Empty(simulation.WorldState.DrainNativeAudio(hero.EntityId));

        Assert.True(simulation.Execute(hero, new DiabloMoveIntent(1, 0), 2, players).Succeeded);
        var endTick = Assert.IsType<AuthoritativePlayerActionState>(hero.CurrentAction).EndTick;
        var frames = (ulong)simulation.PlayerAnimations!.GetRequired(hero.CharacterClassId).WalkingFrames;
        for (ulong tick = 2; tick <= endTick + 1; tick++)
            simulation.AdvanceTick(tick, players);
        var cues = simulation.WorldState.DrainNativeAudio(hero.EntityId);
        Assert.Equal([endTick - frames + 1, endTick - frames + 5], cues.Select(cue => cue.Tick));
        Assert.All(cues, cue => {
            Assert.Equal("sfx/Walk", cue.SoundId);
            Assert.Equal((level, 5, 5, hero.EntityId), (cue.LevelId, cue.X, cue.Y, cue.SourceId));
        });
        Assert.Equal(cues, simulation.WorldState.DrainNativeAudio(other.EntityId));
        Assert.Equal(6, hero.PositionX);
    }

    [Theory]
    [InlineData(1, 48, "sfx/Sarcophagus")]
    [InlineData(1, 5, "sfx/ChestOpen")]
    [InlineData(5, 61, "sfx/ItemScroll")]
    [InlineData(5, 66, "sfx/OperateFountain")]
    [InlineData(5, 79, "sfx/OperateGoatShrine")]
    [InlineData(5, 80, "sfx/OperateCaldron")]
    public void OnlyACommittedNativeOperationEmitsItsCue(int depth, int type, string sound)
    {
        var fixture = new NativeShrineTestFixture(depth, 0, nativeObjectType: type,
            sarcophagusTrapMissile: type == 48 ? 0 : null, nativeMovement: type == 5);
        var hero = type == 5 ? SolidObjectMovementTests.Player(depth, 49, 50) : Player(fixture, (uint)depth, 1);
        var obj = fixture.Shrine;
        fixture.World.EnableNativeAudio();
        var intent = new DiabloOperateObjectIntent(obj.EntityId);
        hero.PositionX = 20;
        Assert.False(fixture.Simulation.Execute(hero, intent, 1, [hero]).Succeeded);
        Assert.Empty(fixture.World.DrainNativeAudio(hero.EntityId));
        hero.PositionX = obj.PositionX - 1;
        hero.PositionY = obj.PositionY;
        var result = fixture.Simulation.Execute(hero, intent, 2, [hero]);
        Assert.True(result.Succeeded, $"Native operation refused: {result.Failure}");
        var cue = Assert.Single(fixture.World.DrainNativeAudio(hero.EntityId), cue => cue.SoundId == sound);
        Assert.Equal(2UL, cue.Tick);
        Assert.Equal(obj.EntityId, cue.SourceId);
        Assert.Equal((obj.PositionX, obj.PositionY), (cue.X, cue.Y));
        Assert.Equal(type == 66 ? hero.EntityId : 0, cue.RecipientId);
    }

    [Fact]
    public void ShrinePublishesTheVariantFromTheExistingDrawAndPreservesGameplay()
    {
        var baseline = new NativeShrineTestFixture(5, 13);
        var audible = new NativeShrineTestFixture(5, 13);
        var hero = Player(audible, 5, 1);
        var plain = Player(baseline, 5, 1);
        var onFloor = Player(audible, 5, 2);
        var offFloor = Player(audible, 4, 3);
        audible.World.EnableNativeAudio();
        var oracle = new DeterministicLegacyRandom(baseline.Simulation.RandomState);
        var expected = oracle.GenerateRnd(2) == 0 ? "sfx/OperateShrine" : "sfx/OperateShrine1";

        var intent = new DiabloOperateObjectIntent(NativeShrineTestFixture.ShrineEntityId);
        Assert.True(audible.Simulation.Execute(hero, intent, 1, [hero, onFloor, offFloor]).Succeeded);
        Assert.True(baseline.Simulation.Execute(plain, intent, 1, [plain]).Succeeded);
        var cue = Assert.Single(audible.World.DrainNativeAudio(hero.EntityId));
        Assert.Equal(expected, cue.SoundId);
        Assert.Equal(cue, Assert.Single(audible.World.DrainNativeAudio(onFloor.EntityId)));
        Assert.Empty(audible.World.DrainNativeAudio(offFloor.EntityId));
        Assert.Equal(oracle.State, audible.Simulation.RandomState);
        Assert.Equal(baseline.Simulation.RandomState, audible.Simulation.RandomState);
        Assert.Equal(plain.Attributes, hero.Attributes);
        Assert.Empty(audible.World.DrainNativeAudio(hero.EntityId));
    }

    [Fact]
    public void CampaignShrineMessagesStayUnvoiced()
    {
        // objects.cpp OperateShrine uses InitDiabloMsg (EMSG numbering, no speech), even when the
        // campaign catalog holds a textdat line with the same number (Eerie 25 is TEXT_VILE3).
        var fixture = new NativeShrineTestFixture(5, 13);
        var catalog = DiabloNativeAudioCatalog.IncludeNativeQuestDialogue(null);
        Assert.True(catalog.TryGet(25, out _));
        typeof(DiabloSimulation).GetField("<DialogueMessages>k__BackingField",
            System.Reflection.BindingFlags.Instance | System.Reflection.BindingFlags.NonPublic)!.SetValue(fixture.Simulation, catalog);
        var hero = Player(fixture, 5, 1);
        fixture.World.EnableNativeAudio();
        var result = fixture.Simulation.Execute(hero, new DiabloOperateObjectIntent(NativeShrineTestFixture.ShrineEntityId), 1, [hero]);
        Assert.True(result.Succeeded);
        Assert.Contains(result.Events, value => value.Kind == DiabloGameplayEventKind.Dialogue && value.MessageId == 25 && value.Text.Length > 0);
        var cue = Assert.Single(fixture.World.DrainNativeAudio(hero.EntityId));
        Assert.StartsWith("sfx/OperateShrine", cue.SoundId, StringComparison.Ordinal);
    }

    [Theory]
    [InlineData("Firebolt", "SpellFirebolt", "SpellFireHit")]
    [InlineData("Fireball", "SpellFirebolt", "SpellFireHit")]
    [InlineData("ThinLightning", "", "")]
    [InlineData("BloodStar", "", "")]
    [InlineData("Inferno", "SpellInferno", "")]
    public void MissileCuesComeFromNativeMisdat(string missile, string cast, string hit)
    {
        Assert.Equal(cast, DiabloNativeAudioCatalog.Missile(missile, impact: false) ?? "");
        Assert.Equal(hit, DiabloNativeAudioCatalog.Missile(missile, impact: true) ?? "");
    }

    internal static void NativeSpellHeroItemAndDialogueTablesKeepTheOriginalSoundIds()
    {
        Assert.Equal("CastFire", DiabloNativeAudioCatalog.Spell(1));
        Assert.Equal("CastHealing", DiabloNativeAudioCatalog.Spell(2));
        Assert.Equal("WarriorDeath", DiabloNativeAudioCatalog.Hero(0, "AuughUh"));
        Assert.Equal("Sorceror69", DiabloNativeAudioCatalog.Hero(2, "ArghClang"));
        Assert.Equal("LeoricGreeting", DiabloNativeAudioCatalog.Dialogue("TEXT_KING11"));
        Assert.Equal("ItemGold", DiabloNativeAudioCatalog.Item(4, drop: true));
        Assert.Equal("ItemPotion", DiabloNativeAudioCatalog.Item(32, drop: false));
        Assert.Equal("ItemPotionFlip", DiabloNativeAudioCatalog.Item(32, drop: true));
    }

    [Fact]
    public void ConsumedPotionEmitsItsInventoryCueOnlyForTheOwner()
    {
        var fixture = new NativeShrineTestFixture(5, 0, productionItemBindings: true);
        var hero = Player(fixture, 5, 1);
        var other = Player(fixture, 5, 2);
        var potion = fixture.Items.Definitions.First(item => item.ItemActionKind == DiabloItemActionKind.RestoreFullLife);
        hero.Life = 128;
        const uint seed = 123;
        hero.Belt.Add(new BeltStoreItem(0, seed, fixture.Items.Generate(potion.ItemId, seed)));
        var intent = new DiabloUseConsumableIntent(new DiabloPlayerItemReference(DiabloPlayerItemLocation.Belt, 0, potion.ItemId));
        fixture.World.EnableNativeAudio();

        Assert.True(fixture.Simulation.Execute(hero, intent, 1).Succeeded);
        Assert.Equal(hero.LifeMaximum, hero.Life);
        var sound = Assert.Single(fixture.World.DrainNativeAudio(hero.EntityId));
        Assert.Equal("sfx/ItemPotion", sound.SoundId);
        Assert.Equal(hero.EntityId, sound.RecipientId);
        Assert.Empty(fixture.World.DrainNativeAudio(other.EntityId));
        Assert.False(fixture.Simulation.Execute(hero, intent, 2).Succeeded);
        Assert.Empty(fixture.World.DrainNativeAudio(hero.EntityId));
    }

    [Fact]
    public void TownerDialogueUsesTheNativeVoiceAndOnlyTheTalkingParticipantReceivesIt()
    {
        var town = new AuthoritativeWorld();
        town.AddLevel(new(0, 12, 12));
        var simulation = DiabloSimulationFactory.Instance.Create(new(new StoreCatalog(), DiabloModule.Instance.Rules) {
            World = town,
            TownerGreetings = new([new(4, 0, 5, 5, 11)]),
            DialogueMessages = new([new(11, "TEXT_KING11", "Prepare yourself, mortal.")]),
        });
        var template = DiabloPlayerTemplate.CreateDefault(0, 200, 0, 0);
        var hero = template.CreatePlayer();
        hero.EntityId = 7;
        hero.PositionX = 4;
        hero.PositionY = 5;
        var other = template.CreatePlayer();
        other.EntityId = 8;
        simulation.WorldState.EnableNativeAudio();

        Assert.True(simulation.Execute(hero, new DiabloTalkToTownerIntent(4), 4, [hero, other]).Succeeded);
        var cue = Assert.Single(simulation.WorldState.DrainNativeAudio(hero.EntityId));
        Assert.Equal("sfx/LeoricGreeting", cue.SoundId);
        Assert.Equal((5, 5), (cue.X, cue.Y));
        Assert.Equal(hero.EntityId, cue.RecipientId);
        Assert.Empty(simulation.WorldState.DrainNativeAudio(other.EntityId));
    }

    [Theory]
    [InlineData(0, 188, "Griswold44")]
    [InlineData(1, 169, "Pepin37")]
    [InlineData(3, 160, "Ogden36")]
    [InlineData(4, 150, "Cain25")]
    [InlineData(5, 200, "Farnham27")]
    [InlineData(6, 212, "Adria38")]
    [InlineData(7, 179, "Gillian31")]
    [InlineData(8, 224, "Wirt32")]
    public void QuestDisabledTownGreetingsSupplyTextAndNativeSpeech(int townerId, int messageId, string voice)
    {
        var town = new AuthoritativeWorld();
        town.AddLevel(new(0, 12, 12));
        var simulation = DiabloSimulationFactory.Instance.Create(new(new StoreCatalog(), DiabloModule.Instance.Rules) {
            World = town,
            TownerGreetings = new([new(townerId, 0, 5, 5, messageId)]),
            // Like the shipped profile, the authored quest text need not contain a Town greeting.
            DialogueMessages = new([new(11, "TEXT_KING11", "Prepare yourself, mortal.")]),
        });
        var hero = DiabloPlayerTemplate.CreateDefault(0, 200, 0, 0).CreatePlayer();
        hero.EntityId = 7;
        hero.PositionX = 4;
        hero.PositionY = 5;
        simulation.WorldState.EnableNativeAudio();

        var result = simulation.Execute(hero, new DiabloTalkToTownerIntent(townerId), 4, [hero]);
        Assert.True(result.Succeeded);
        var dialogue = Assert.Single(result.Events);
        Assert.Equal(DiabloGameplayEventKind.Dialogue, dialogue.Kind);
        Assert.Equal(messageId, dialogue.MessageId);
        var batch = DiabloProtocolMapper.ToProtocolEventBatch(result.Events, hero.EntityId, 4,
            simulation.DialogueMessages);
        var published = Assert.Single(batch!.Events).Dialogue;
        Assert.Equal(messageId, published.MessageId);
        Assert.False(string.IsNullOrWhiteSpace(published.Text));
        if (townerId == 4)
            Assert.Equal("Hello, my friend. Stay awhile and listen...", published.Text);
        var cue = Assert.Single(simulation.WorldState.DrainNativeAudio(hero.EntityId));
        Assert.Equal($"sfx/{voice}", cue.SoundId);
        Assert.Equal((5, 5), (cue.X, cue.Y));
        Assert.Equal(hero.EntityId, cue.RecipientId);
    }

    private static AuthoritativePlayerState Player(NativeShrineTestFixture fixture, uint level, uint id)
        => new(0, 0, 3200, 3200, 3200, PlayerAttributesState.Zero, [], [], [],
            fixture.Shrine.PositionX - 1, fixture.Shrine.PositionY, 3200, 1, level, 0,
            items: fixture.Items, playerClass: fixture.Classes.GetRequired(0)) { EntityId = id };
}
