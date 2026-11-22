using Devilution.Data;
using Devilution.Domain;
using Devilution.Engine;
using Devilution.Server.Gameplay;
using Devilution.Server.Host;
using Devilution.Server.Protocol;
using Devilution.Server.Stores;
using Devilution.Tests;
using Xunit;
using static Devilution.Diablo.AuthoritativeHellQuests;

namespace Devilution.Diablo.Tests;

public sealed class NativeCampaignHellTests
{
    private const string HeroId = "quest-hell";
    private static readonly string Repository = HellMetadataTestFixture.RepositoryRoot();
    private static readonly TsvTable Speech = TsvTable.Parse(NativeCampaignContent.HellSpeechTable,
        "warlord_ticks\tlachdanan_ticks\n3\t4\n");
    private static readonly ContentPack QuestPack = CampaignPack();
    private static readonly Lazy<ContentPack> CampaignCatacombs = new(() => CavesRunTestFixture.Catacombs(
        NativeShrineTestFixture.CreateCathedralMetadata(),
        new[] { 0U, 1U }.SelectMany(seed => Enumerable.Range(5, 4).Select(depth => AuthoritativeCatacombsGenerator.Generate(
            depth, AuthoritativeNativeCampaign.CreateDungeonSeeds(seed)[depth], AuthoritativeCatacombsEntry.Main)))));

    [Theory]
    [InlineData(0U, Warlord)]
    [InlineData(1U, Lachdanan)]
    public void NativePoolChoosesOnlyOneHellQuest(uint seed, uint selected)
    {
        var campaign = new AuthoritativeNativeCampaign(seed, NativeQuestMode.Pooled, DiabloGameMode.SinglePlayer);
        Assert.Equal(selected == Warlord, campaign.IsSelected(Warlord));
        Assert.Equal(selected == Lachdanan, campaign.IsSelected(Lachdanan));
    }

    [Theory]
    [InlineData(AuthoritativeHellEntry.Main, 72, 38)]
    [InlineData(AuthoritativeHellEntry.Previous, 33, 41)]
    [InlineData(AuthoritativeHellEntry.TownWarpDown, 36, 88)]
    public void SelectedArmoryMatchesTheBundledNativeDungeon(AuthoritativeHellEntry entry, int x, int y)
    {
        const uint seed = 594689775;
        var expected = AuthoritativeHellGeneratorTests.Words($"diablo/13-{seed}.dun");
        var generation = AuthoritativeHellGenerator.GenerateCampaign(13, seed, entry,
            AuthoritativeHellGeneratorTests.SetPieces.Value, null, AuthoritativeHellNativeDepths.RoutingPolicy, warlord: true);
        Assert.Equal(expected.Skip(2).Take(1600), generation.MegaTiles);
        Assert.Equal(new(x, y), generation.EntryPosition);
        Assert.NotEqual(generation.MegaTiles, generation.ReplacementMegaTiles);
        var closed = new AuthoritativeHellPopulationLayout(generation, AuthoritativeHellGeneratorTests.SetPieces.Value, Warlord: true);
        Assert.Equal(new[] { 90, 89, 89, 90 }, closed.ArmoryObjects().Select(placement => placement.Type));
        Assert.Equal(7, closed.Monsters().Count());
    }

    [Fact]
    public void SteelTomeOpensArmoryAndLeavesNativeRacksAndWarlordsDeathInTheCheckpoint()
    {
        var f = new Campaign(0);
        f.Enter(13);
        var world = f.Simulation.WorldState;
        var quest = world.Quests[Warlord];
        Assert.True(world.Quests[Lachdanan].Unavailable);
        var owner = world.NativePopulationForLevel(13)!;
        var armory = owner.HellArmory!;
        var tome = world.Objects[armory.BookId];
        var initialFrame = tome.AnimationFrame;
        var closed = world.FindLevelGeometry(13)!;
        Assert.NotEqual(closed.NativePieceLayer, armory.OpenLevel.NativePieceLayer);
        var warlord = f.Actor(WarlordUnique);
        Assert.Equal(WarlordTaunt, warlord.DialogueMessageId);
        Assert.Equal(0, quest.Variable1);
        var line = Assert.Single(f.Operate(tome).Events);
        Assert.Equal(238, line.MessageId);
        Assert.True(quest.Logged);
        Assert.Equal(initialFrame + 1, world.Objects[tome.EntityId].AnimationFrame);
        Assert.Equal(armory.OpenLevel.NativePieceLayer, world.FindLevelGeometry(13)!.NativePieceLayer);
        Assert.Equal(238, Assert.Single(f.Operate(tome).Events).MessageId);

        var rack = world.Objects.Values.First(value => value.NativeObjectId is 89 or 90);
        var before = world.WorldItems.Keys.ToHashSet();
        Assert.True(f.Operate(rack).Succeeded);
        Assert.True(rack.Activated);
        Assert.Single(world.WorldItems.Keys, id => !before.Contains(id));

        f.StandBy(warlord.PositionX, warlord.PositionY);
        f.Advance(1);
        Assert.Equal(WarlordTalking, quest.Variable1);
        Assert.Equal(AuthoritativeMonsterDialogueState.Unspecified, warlord.DialogueState);
        f.Resume();
        world = f.Simulation.WorldState;
        warlord = f.Actor(WarlordUnique);
        Assert.InRange(warlord.AvoidanceDelayTicks, 1, 3);
        Assert.Equal(WarlordTaunt, warlord.DialogueMessageId);
        f.Advance(5);
        Assert.Equal(WarlordAttacking, world.Quests[Warlord].Variable1);
        Assert.Equal(0, warlord.DialogueMessageId);
        f.Defeat(warlord);
        Assert.True(world.Quests[Warlord].Completed);
        f.Resume();
        world = f.Simulation.WorldState;
        Assert.True(world.Quests[Warlord].Completed);
        Assert.DoesNotContain(world.CombatTargets.Values, actor => actor.NativeInitialization?.Binding.NativeUniqueId == WarlordUnique);
        Assert.Contains(warlord.EntityId, world.Corpses.Keys);
        Assert.Equal(armory.OpenFrame, world.Objects[tome.EntityId].AnimationFrame);
        Assert.True(world.Objects[rack.EntityId].Activated);
        Assert.Equal(armory.OpenLevel.NativePieceLayer, world.FindLevelGeometry(13)!.NativePieceLayer);
    }

    [Fact]
    public void PetrifiedWarlordCannotStartOrFinishHisTaunt()
    {
        var f = new Campaign(0);
        f.Enter(13);
        var actor = f.Actor(WarlordUnique);
        var quest = f.Simulation.WorldState.Quests[Warlord];
        f.StandBy(actor.PositionX, actor.PositionY);
        actor.IsPetrified = true;
        f.Advance(5);
        Assert.Equal(0, quest.Variable1);
        Assert.Equal(AuthoritativeMonsterDialogueState.Inquiring, actor.DialogueState);

        actor.IsPetrified = false;
        f.Advance(1);
        Assert.Equal(WarlordTalking, quest.Variable1);
        actor.IsPetrified = true;
        f.Advance(5);
        Assert.Equal(WarlordTalking, quest.Variable1);
        Assert.Equal(WarlordTaunt, actor.DialogueMessageId);
        Assert.Equal(0, actor.AvoidanceDelayTicks);

        actor.IsPetrified = false;
        f.Advance(1);
        Assert.Equal(WarlordAttacking, quest.Variable1);
        Assert.Equal(0, actor.DialogueMessageId);
    }

    [Fact]
    public void PetrifiedLachdananCannotDepartEvenAfterTheThanksEnds()
    {
        var f = new Campaign(1);
        f.Enter(13);
        f.Enter(14);
        Assert.Equal(LachdananRequest, f.Speak().MessageId);
        f.Enter(15);
        f.PickUp(GoldenElixir);
        f.Enter(14);
        Assert.Equal(LachdananThanks, f.Speak().MessageId);
        var actor = f.Actor(LachdananUnique);
        var quest = f.Simulation.WorldState.Quests[Lachdanan];
        actor.IsPetrified = true;
        f.Advance(10);
        Assert.False(quest.Completed);
        Assert.True(actor.HitPoints > 0);
        Assert.Equal(LachdananThanks, actor.DialogueMessageId);
        Assert.Equal(0, actor.AvoidanceDelayTicks);

        actor.IsPetrified = false;
        f.Advance(1);
        Assert.True(quest.Completed);
        Assert.Equal(0, actor.HitPoints);
    }

    [Theory]
    [InlineData(false)]
    [InlineData(true)]
    public void RevisitedL15SpawnsTheElixirFromItsRetainedInitialization(bool cold)
    {
        var f = new Campaign(1);
        f.Enter(13);
        f.Enter(14);
        f.Enter(15);
        Assert.DoesNotContain(f.Simulation.WorldState.WorldItems.Values, item => item.State.ItemIndex == GoldenElixir);
        f.Enter(14);
        Assert.Equal(LachdananRequest, f.Speak().MessageId);
        if (cold)
            f.Resume();

        // Seed 1's L15 InitGolems/InitMonsters boundary with the original floor's one trigger.
        const uint beforeResync = 2889722469;
        Assert.Equal(beforeResync, f.Simulation.WorldState.NativePopulationForLevel(15)!.RetainedElixirRandomState);
        Assert.NotEqual(beforeResync, f.Simulation.RandomState);
        // SpawnQuestItem rejects 34 5x5 areas in the retained map, then rolls item attributes and resets to the item seed.
        var expected = new DeterministicLegacyRandom(beforeResync);
        expected.Discard(2 * 34);
        var tile = (X: expected.GenerateRnd(112), Y: expected.GenerateRnd(112));
        Assert.Equal((55, 79), tile);
        expected.Discard(1);
        var seed = expected.AdvanceSeed();

        f.Enter(15, settle: false);
        var elixir = f.Item(GoldenElixir);
        Assert.Equal((tile.X, tile.Y, seed, seed),
            (elixir.PositionX, elixir.PositionY, elixir.ItemSeed, f.Simulation.RandomState));
    }

    [Theory]
    [InlineData(true)]
    [InlineData(false)]
    public void GoldenElixirPickupQueuesTheThirtyTickLocalLineOnlyForAnAvailableQuest(bool available)
    {
        var f = new Campaign(1);
        f.Enter(13);
        f.Enter(14);
        Assert.Equal(LachdananRequest, f.Speak().MessageId);
        f.Enter(15);
        f.Simulation.WorldState.EnableNativeAudio();
        if (!available) {
            var quest = f.Simulation.WorldState.Quests[Lachdanan];
            quest.Active = quest.Logged = false;
            quest.Unavailable = true;
        }
        f.PickUp(GoldenElixir);
        var expectedTick = f.Tick + 30;
        var expectedSound = "sfx/" + DiabloNativeAudioCatalog.Hero(f.Player.CharacterClassId, "INeedToGetThisToLachdanan");
        f.Advance(29);
        Assert.DoesNotContain(f.Simulation.WorldState.DrainNativeAudio(f.Player.EntityId), cue => cue.SoundId == expectedSound);

        f.Advance(1);
        var audible = f.Simulation.WorldState.DrainNativeAudio(f.Player.EntityId);
        if (!available) {
            Assert.DoesNotContain(audible, cue => cue.SoundId == expectedSound);
            return;
        }
        var line = Assert.Single(audible, cue => cue.SoundId == expectedSound);
        Assert.Equal((expectedTick, 15U, f.Player.EntityId, f.Player.EntityId), (line.Tick, line.LevelId, line.SourceId, line.RecipientId));
        f.Advance(1);
        Assert.DoesNotContain(f.Simulation.WorldState.DrainNativeAudio(f.Player.EntityId), cue => cue.SoundId == expectedSound);
    }

    [Fact]
    public void SinglePlayerResyncSpawnsOneElixirAndLachdanansExactRewardSurvivesColdRestore()
    {
        var f = new Campaign(1);
        f.Enter(13);
        Assert.Null(f.Simulation.WorldState.NativePopulationForLevel(13)!.HellArmory);
        f.Enter(14);
        f.Enter(15);
        Assert.False(f.Simulation.WorldState.Quests[Lachdanan].Logged);
        Assert.DoesNotContain(f.Simulation.WorldState.WorldItems.Values, value => value.State.ItemIndex == GoldenElixir);
        f.Enter(14);
        Assert.Equal(LachdananRequest, f.Speak().MessageId);
        Assert.True(f.Simulation.WorldState.Quests[Lachdanan].Logged);
        f.Enter(15);
        var elixir = f.Item(GoldenElixir);
        Assert.Equal(GoldenElixirStableId, elixir.State.StableItemId);
        Assert.Equal(1, f.Simulation.WorldState.Quests[Lachdanan].Variable1);
        f.Resume();
        Assert.Equal(elixir.State, f.Item(GoldenElixir).State);
        f.PickUp(GoldenElixir);
        f.Enter(14);
        Assert.Equal(LachdananThanks, f.Speak().MessageId);
        var reward = f.Item(VeilOfSteel);
        Assert.Equal((VeilStableId, VeilUnique), (reward.State.StableItemId, reward.State.UniqueId));
        Assert.Equal((15, 15, 50, 50, 50, -2, -30 * 64),
            (reward.State.PlusStrength, reward.State.PlusVitality, reward.State.PlusFireResistance,
                reward.State.PlusLightningResistance, reward.State.PlusMagicResistance, reward.State.PlusLight, reward.State.PlusMana));
        Assert.DoesNotContain(f.Player.Inventory, value => IsElixir(value.State));
        Assert.Equal(VeilSpawned, f.Simulation.WorldState.Quests[Lachdanan].Variable2);
        f.Resume();
        Assert.Equal(reward.State, f.Item(VeilOfSteel).State);
        Assert.False(f.Simulation.WorldState.Quests[Lachdanan].Completed);
        Assert.False(f.Talk().Succeeded);
        f.Advance(10);
        Assert.True(f.Simulation.WorldState.Quests[Lachdanan].Completed);
        f.Advance(20);
        f.PickUp(VeilOfSteel);
        f.Enter(15);
        Assert.DoesNotContain(f.Simulation.WorldState.WorldItems.Values, value => value.State.ItemIndex == GoldenElixir);
        f.Enter(14);
        f.Resume();
        Assert.Throws<InvalidOperationException>(() => f.Actor(LachdananUnique));
        Assert.Equal(reward.ItemSeed, Assert.Single(f.Player.Inventory, item => item.State.ItemIndex == VeilOfSteel).ItemSeed);
        Assert.DoesNotContain(f.Simulation.WorldState.WorldItems.Values, value => value.State.ItemIndex == VeilOfSteel);
    }

    [Fact]
    public void MultiplayerInitItemsPregeneratesTheSelectedElixirBeforeThePotions()
    {
        var campaign = new AuthoritativeNativeCampaign(1, NativeQuestMode.Full, DiabloGameMode.Multiplayer) {
            HellQuestSpeech = AuthoritativeHellQuestSpeech.Read(Speech),
        };
        var result = AuthoritativeHellPopulationGenerator.GenerateCampaign(HellMetadataTestFixture.RoutingMetadata,
            15, campaign.SeedForDepth(15), 0x13579BDF, new(11776, 1664, 10, 10, new(30, 31), true),
            AuthoritativeHellEntry.Main, null, null, DiabloGameMode.Multiplayer, 1_000_000,
            AuthoritativeHellNativeDepths.RoutingPolicy, campaign);
        var items = result.InitialItems;
        var elixir = items.Items[items.ActiveItemIds[0]];
        Assert.Equal(GoldenElixir, elixir.ItemIndex);
        Assert.Equal(0x8000, elixir.CreateInfo);
        Assert.False(elixir.AnimFlag);
        uint rng = result.Encounters.FinalRandomState;
        var old = AuthoritativeHellPopulationGenerator.Generate(HellMetadataTestFixture.RoutingMetadata,
            15, campaign.SeedForDepth(15), 0x13579BDF, new(11776, 1664, 10, 10, new(30, 31), true),
            gameMode: DiabloGameMode.Multiplayer, generationPolicy: AuthoritativeHellNativeDepths.RoutingPolicy);
        Assert.Equal(rng, old.Encounters.FinalRandomState);
        Assert.DoesNotContain(old.InitialItems.ActiveItemIds.Take(old.InitialItems.ActiveItemCount).Select(i => old.InitialItems.Items[i]),
            item => item.ItemIndex == GoldenElixir);
    }

    [Theory]
    [InlineData(NativeQuestMode.Pooled)]
    [InlineData(null)]
    public void Schema22ProfileResumesWithExactBytesAndKeepsItsOriginalHellRules(NativeQuestMode? mode)
    {
        var old = new Campaign(0, mode, oldProfile: true);
        old.Enter(13);
        var world = old.Simulation.WorldState;
        Assert.Null(world.NativePopulationForLevel(13)!.HellArmory);
        old.Resume();
        Assert.Null(old.Simulation.WorldState.NativePopulationForLevel(13)!.HellArmory);
    }

    [Fact]
    public void FreshHostSelectsTheEarlierPrivateManifestByItsSavedHash()
    {
        var directory = Directory.CreateTempSubdirectory("native-hell-quest-alias-");
        try {
            NativeCampaignCathedralTests.WriteQuestPack(directory.FullName);
            var root = Path.Combine(directory.FullName, AuthoritativeCathedralQuestPieces.SidecarDirectory);
            var current = ContentPackLoader.LoadManifestDirectory(root);
            var ordinary = new ContentManifest("native-hell-alias", "1.0.0", [new("native-hell-alias", "1.0.0", [])]);
            var earlier = NativeCampaignContent.RetainedQuestPacks(current).ToArray();
            Assert.Equal(2, earlier.Length);
            foreach (var pack in earlier) {
                var saved = new ContentManifest(ordinary.Id, ordinary.Version, [.. ordinary.Packs, pack]);
                var restored = BuiltInAuthoritativeGameHostAdapters.LoadCampaignContent(ordinary, root, null, saved.Sha256);
                Assert.Equal(saved.Sha256, restored!.Sha256);
                Assert.DoesNotContain(restored.Packs.SelectMany(value => value.Tables),
                    table => table.SourcePath == NativeCampaignContent.HellSpeechTable);
            }
        } finally {
            directory.Delete(recursive: true);
        }
    }

    [Fact]
    public void NewGameImportsTheQ5HeroAgainstItsSavedContentAndStartsTheQ6Campaign()
    {
        var directory = Directory.CreateTempSubdirectory("native-hell-quest-new-game-");
        try {
            NativeCampaignCathedralTests.WriteQuestPack(directory.FullName);
            var root = Path.Combine(directory.FullName, AuthoritativeCathedralQuestPieces.SidecarDirectory);
            var current = ContentPackLoader.LoadManifestDirectory(root);
            var ordinary = new ContentManifest("native-hell-import", "1.0.0", [new("native-hell-import", "1.0.0", [])]);
            var saved = new ContentManifest(ordinary.Id, ordinary.Version,
                [.. ordinary.Packs, NativeCampaignContent.RetainedQuestPacks(current).First()]);

            var (world, hero) = BuiltInAuthoritativeGameHostAdapters.SelectSessionContent(
                ordinary, root, AuthoritativeQuestMode.Pooled, savedWorldHash: null, importedHeroHash: saved.Sha256);
            Assert.Equal(saved.Sha256, hero!.Sha256);
            Assert.NotEqual(saved.Sha256, world.Sha256);
            Assert.Contains(world.Packs.SelectMany(pack => pack.Tables), table => table.SourcePath == NativeCampaignContent.HellSpeechTable);

            var (loaded, _) = BuiltInAuthoritativeGameHostAdapters.SelectSessionContent(
                ordinary, root, null, savedWorldHash: saved.Sha256, importedHeroHash: null);
            Assert.Equal(saved.Sha256, loaded.Sha256);
            var (off, retainedHero) = BuiltInAuthoritativeGameHostAdapters.SelectSessionContent(
                ordinary, root, null, savedWorldHash: null, importedHeroHash: saved.Sha256);
            Assert.Same(ordinary, off);
            Assert.Equal(saved.Sha256, retainedHero!.Sha256);
        } finally {
            directory.Delete(recursive: true);
        }
    }

    private static ContentPack CampaignPack()
    {
        var cathedralSpeech = TsvTable.Parse(AuthoritativeCathedralQuestPieces.SpeechTable,
            "gharbad_ticks\tsnotspill_ticks\n3\t4\n");
        var pack = AuthoritativeCathedralQuestPieces.CreatePack(path => File.ReadAllBytes(Path.Combine(Repository, "test/fixtures", path)),
            cathedralSpeech, includeCaves: true);
        return new(pack.Id, pack.Version, pack.Tables.Append(Speech).ToArray(), pack.Dependencies, pack.Overlays,
            pack.Schema, pack.DependencyConstraints, pack.Assets);
    }

    private static DiabloContentActivation Activate(uint seed, NativeQuestMode? mode, bool oldProfile = false)
    {
        var source = HellRoutingTestFixture.Content.Manifest;
        var pack = oldProfile ? NativeCampaignContent.RetainedQuestPacks(QuestPack).First() : QuestPack;
        var packs = source.Packs.Select(value => value.Id switch {
            AuthoritativeCatacombsPopulationMetadata.ProfileSidecarPackId => CampaignCatacombs.Value,
            AuthoritativeHellPopulationMetadata.ProfileSidecarPackId => HellMetadataTestFixture.QuestRoutingMetadata.ToProfileSidecar(),
            _ => WithQuestFootprints(value),
        }).Append(pack).ToArray();
        return new DiabloContentBootstrap(DiabloSimulationFactory.Instance,
            AuthoritativeQuestPoolSelectionOrder.LegacyQuestIdSortedV1, enableCaves: true, enableHell: true)
            .ActivateNativeTownClass(ComposedContent.Compose(new(source.Id, source.Version, packs)), 0, seed,
                DiabloGameMode.SinglePlayer, mode);
    }

    private static ContentPack WithQuestFootprints(ContentPack pack)
    {
        var footprints = pack.Tables.SingleOrDefault(table => table.SourcePath.EndsWith("native-rogue-l1-inventory.tsv", StringComparison.Ordinal));
        if (footprints is null) return pack;
        var rows = NativeShrineTestFixture.CreateCathedralMetadata().Items.Catalog.Items;
        int[] requested = [6, 12, 13, 14, 15, 16, 17, 18, 19, 20, 32];
        var added = requested.Where(index => !footprints.Rows.Any(row => row.RequiredInt32("native_item_index") == index));
        var table = TsvTable.Parse(footprints.SourcePath, footprints.ToCanonicalTsv()
            + string.Concat(added.Select(index => $"{index}\t{rows.Single(item => item.NativeItemIndex == index).CursorGraphic + 12}\t28\t28\t1\t1\n")));
        return new(pack.Id, pack.Version, pack.Tables.Select(value => value == footprints ? table : value).ToArray(),
            pack.Dependencies, pack.Overlays, pack.Schema, pack.DependencyConstraints, pack.Assets);
    }

    private sealed class Campaign
    {
        private AuthoritativeSimulationRuntime<AuthoritativePlayerState, DiabloGameplayEvent> runtime;
        private readonly DiabloContentActivation activation;
        private ulong tick = 1;
        internal DiabloSimulation Simulation { get; private set; }
        internal AuthoritativePlayerState Player => runtime.Read(HeroId, value => value);
        private DiabloWorldState World => Simulation.WorldState;

        internal Campaign(uint seed, NativeQuestMode? mode = NativeQuestMode.Pooled, bool oldProfile = false)
        {
            activation = Activate(seed, mode, oldProfile);
            Simulation = activation.Simulation;
            var fixture = NativeTestParticipant.Parse(File.ReadAllText(Path.Combine(Repository, "tools/native-test-heroes/warrior-l16.json")));
            var template = activation.PlayerLoadouts.CreateTemplate(HeroId, 0, null, null, null,
                startingLevelId: 0, startingPositionX: 24, startingPositionY: 31, testStart: fixture.ToTestStart(Simulation.Items!, activation));
            runtime = Simulation.CreateRuntime(template);
            runtime.Write(HeroId, player => player.EntityId = 0x70000001);
            World.RestoreNativeHeroTownWarpUnlocks(fixture.TownWarpUnlocks);
        }

        internal AuthoritativeCombatTarget Actor(int unique) => World.CombatTargets.Values.Single(
            actor => actor.NativeInitialization?.Binding.NativeUniqueId == unique);
        internal AuthoritativeWorldItem Item(int index) => World.WorldItems.Values.Single(item => item.State.ItemIndex == index);
        internal ulong Tick => tick;
        internal void Advance(ulong count) => runtime.AdvanceTo(tick += count);
        internal void Enter(uint depth, bool settle = true)
        {
            var player = Player;
            var route = World.World!.WarpTargets.Single(warp => warp.SourceLevelId == player.LevelId && warp.TargetLevelId == depth);
            player.Life = player.LifeMaximum;
            player.CurrentAction = null;
            player.NativeWalkPath = null;
            player.CombatMode = DiabloPlayerCombatMode.Stand;
            player.CombatModeEndTick = 0;
            player.PositionX = route.TriggerX;
            player.PositionY = route.TriggerY;
            var result = AuthoritativeCavesRoutingTests.Commands(Simulation).ExecuteLevelTrigger(player, ++tick, [player]);
            Assert.True(result.Succeeded, $"L{route.SourceLevelId}->L{depth}: {result.Failure}");
            if (settle)
                Advance(12);
        }

        internal void StandBy(int x, int y)
        {
            var player = Player;
            var tile = (from dx in new[] { 0, -1, 1 } from dy in new[] { -1, 1, 0 }
                        where (dx != 0 || dy != 0) && World.IsWalkable(player.LevelId, x + dx, y + dy)
                            && !World.IsOccupied(player.LevelId, x + dx, y + dy, [player], player.EntityId)
                        select (X: x + dx, Y: y + dy)).First();
            player.PositionX = tile.X;
            player.PositionY = tile.Y;
        }

        internal DiabloWorldIntentResult Operate(AuthoritativeWorldObject obj)
        {
            StandBy(obj.PositionX, obj.PositionY);
            return Simulation.Execute(Player, new DiabloOperateObjectIntent(obj.EntityId), tick, [Player]);
        }

        internal DiabloWorldIntentResult Talk()
        {
            var actor = Actor(LachdananUnique);
            StandBy(actor.PositionX, actor.PositionY);
            return Simulation.Execute(Player, new DiabloTalkToQuestIntent(Lachdanan, actor.EntityId), ++tick, [Player]);
        }

        internal DiabloGameplayEvent Speak() => Assert.Single(Talk().Events);

        internal void PickUp(int index)
        {
            var item = Item(index);
            StandBy(item.PositionX, item.PositionY);
            var result = Simulation.Execute(Player, new DiabloPickupWorldItemIntent(item.EntityId), ++tick, [Player]);
            Assert.True(result.Succeeded, result.Failure.ToString());
            Assert.Single(Player.Inventory, item => item.State.ItemIndex == index);
        }

        internal void Defeat(AuthoritativeCombatTarget boss)
        {
            boss.RestoreHitPointsQ6(64, boss.MaxHitPointsQ6);
            for (var attempt = 0; attempt < 16 && World.CombatTargets.ContainsKey(boss.EntityId); attempt++) {
                Player.Life = Player.LifeMaximum;
                StandBy(boss.FuturePositionX, boss.FuturePositionY);
                _ = Simulation.Execute(Player, new DiabloAttackIntent(boss.EntityId), ++tick, [Player]);
                Advance(16);
            }
            Assert.Contains(boss.EntityId, World.Corpses.Keys);
        }

        internal void Resume()
        {
            runtime.AdvanceTo(tick);
            var snapshot = DiabloProtocolMapper.ToProtocolSnapshot(Simulation.CaptureSnapshot(Player, tick),
                spells: Simulation.Spells, items: Simulation.Items, levelGeometry: World.CapturePresentationLevelGeometry(),
                warpTargets: World.World!.WarpTargets);
            AuthoritativeSnapshotValidator.Validate(snapshot);
            var codec = new DiabloCohortCodec();
            var bytes = codec.Serialize(Simulation.CaptureCohortState(runtime));
            var restored = activation.CohortCandidateFactory!(codec.Deserialize(bytes));
            runtime = restored.CreateRuntime();
            Simulation = restored.Simulation;
            Assert.Equal(bytes, codec.Serialize(Simulation.CaptureCohortState(runtime)));
        }
    }
}
