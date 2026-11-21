using Devilution.Data;
using Devilution.Domain;
using Devilution.Server.Stores;
using Devilution.Tests;
using Xunit;

namespace Devilution.Diablo.Tests;

public sealed class NativeCampaignTownTests
{
    [Fact]
    public void NewGameUsesTheReservedDungeonStreamAndTheSeparateTownSeed()
    {
        // Native xoshiro128plusplus(uint32), multi.cpp NewGame and ReserveSeedSequence.
        var seeds = AuthoritativeNativeCampaign.CreateDungeonSeeds(0);
        Assert.Equal(4013228772U, seeds[0]);
        Assert.Equal(3853465007U, seeds[1]);
        Assert.Equal(687183380U, seeds[5]);
        Assert.Equal(1266720924U, seeds[9]);
        Assert.Equal(1232754914U, seeds[13]);
        Assert.Equal(3554146397U, seeds[15]);
        Assert.Equal(4152603976U, seeds[16]);
        var campaign = new AuthoritativeNativeCampaign(0, NativeQuestMode.Pooled, DiabloGameMode.SinglePlayer);
        Assert.Equal(new uint[] { 3002, 3005, 3008, 3010, 3013 },
            campaign.CreateInitialQuests().Where(quest => quest.Unavailable).Select(quest => quest.QuestId).Order());
    }

    [Theory]
    [InlineData(1457187811U, new uint[] { 3013, 3008, 3009, 3004, 3005 })]
    [InlineData(988045466U, new uint[] { 3007, 3001, 3002, 3005 })]
    [InlineData(4203210069U, new uint[] { 3013, 3008, 3009, 3004, 3012 })]
    [InlineData(2557708932U, new uint[] { 3013, 3008, 3001, 3002, 3012 })]
    [InlineData(1272442071U, new uint[] { 3013, 3003, 3001, 3004, 3005 })]
    [InlineData(509604U, new uint[] { 3014, 3003, 3001, 3004, 3005 })]
    [InlineData(0U, new uint[] { 3013, 3008, 3009, 3011, 3005 })]
    [InlineData(1U, new uint[] { 3013, 3007, 3010, 3004, 3012 })]
    public void LoadedNativePoolsSelectFromL15IncludingItsHistoricalDiscard(uint level15Seed, uint[] excluded)
    {
        // These are the loaded-table vectors in QuestTest.LoadedPoolsMatchLiteralSeededSelection.
        var seeds = AuthoritativeNativeCampaign.CreateDungeonSeeds(0);
        seeds[15] = level15Seed;
        var campaign = new AuthoritativeNativeCampaign(seeds, NativeQuestMode.Pooled, DiabloGameMode.SinglePlayer);
        var states = campaign.CreateInitialQuests();
        Assert.Equal(excluded.Order(), states.Where(quest => quest.Unavailable).Select(quest => quest.QuestId).Order());
        Assert.Equal(16, states.Count);
        Assert.All(states, quest => Assert.False(quest.Active || quest.Logged || quest.Completed));
        Assert.Equal(1, states.Single(quest => quest.QuestId == 3008).Variable1);
        Assert.Equal(excluded.Contains(3001U) ? 2 : 0, states.Single(quest => quest.QuestId == 3001).Variable2);
        Assert.Equal(excluded.Contains(3013U) ? 2 : 0, states.Single(quest => quest.QuestId == 3013).Variable2);
    }

    [Fact]
    public void FullAndStandardMultiplayerUseSeparateNativeInitializationRules()
    {
        var full = new AuthoritativeNativeCampaign(1, NativeQuestMode.Full, DiabloGameMode.SinglePlayer).CreateInitialQuests();
        Assert.Equal(16, full.Count);
        Assert.All(full, quest => Assert.False(quest.Unavailable || quest.Active || quest.Logged));
        Assert.Equal(63, full.Single(quest => quest.QuestId == 3007).MessageId);

        var standard = new AuthoritativeNativeCampaign(1, NativeQuestMode.Multiplayer, DiabloGameMode.Multiplayer).CreateInitialQuests();
        Assert.Equal(new uint[] { 3006, 3007, 3013, 3016 }, standard.Where(quest => !quest.Unavailable).Select(quest => quest.QuestId).Order());
        Assert.Equal(0U, standard.Single(quest => quest.QuestId == 3006).LevelId); // Native multiplayer depth is unset.
        Assert.Equal(2, standard.Single(quest => quest.QuestId == 3016).Variable1);
        Assert.Equal(1, new AuthoritativeNativeCampaign(1, NativeQuestMode.Full, DiabloGameMode.Multiplayer)
            .CreateInitialQuests().Single(quest => quest.QuestId == 3002).Variable1);
    }

    [Theory]
    [InlineData(NativeQuestMode.Pooled, 0U, true, true)]
    [InlineData(NativeQuestMode.Pooled, 1U, false, true)]
    [InlineData(NativeQuestMode.Pooled, 3U, true, false)]
    [InlineData(NativeQuestMode.Full, 1U, true, true)]
    public void TownConstructionUsesTheSelectedQuests(NativeQuestMode mode, uint seed, bool hasWounded, bool poisoned)
    {
        var initial = AuthoritativeNativeTownCatalogTests.LoadCatalog();
        var campaign = new AuthoritativeNativeCampaign(seed, mode, DiabloGameMode.SinglePlayer);
        var catalog = initial.ForCampaign(campaign);
        Assert.Equal(campaign.SeedForDepth(0), catalog.Settings.InitialRandomState);
        Assert.Equal(hasWounded, catalog.Roster.IsOccupied(24, 32));
        Assert.Equal(hasWounded ? 12 : 11, catalog.Roster.Residents.Count);
        Assert.Equal(poisoned ? AuthoritativeTownWaterQuestState.Init : AuthoritativeTownWaterQuestState.NotAvailable,
            catalog.CreateInitialGeometry().WaterQuestState);
        Assert.Equal(initial.Fingerprint, catalog.Fingerprint);
        Assert.Equal(11, initial.Roster.Residents.Count);
    }

    [Fact]
    public void PooledCampaignPublishesWoundedSpeechAndJournalAndRestoresWithNoStartupMode()
    {
        var active = Activate(NativeQuestMode.Pooled);
        var sim = active.Simulation;
        sim.WorldState.EnableNativeAudio();
        var runtime = CreateRuntime(active);
        var player = runtime.Read("quest-town", value => value);
        runtime.AdvanceTo(1); // The first Town tick builds the initial Witch stock.
        var start = sim.CaptureCohortState(runtime);
        Assert.Equal(3853465007U, start.Configuration.CathedralDepthWorldIdentity!.Levels.Single(level => level.Depth == 1).DungeonSeed);
        Assert.True(sim.WorldState.IsOccupied(0, 24, 32, [player], player.EntityId));
        var initial = start.Quests.Single(quest => quest.QuestId == 3007);
        Assert.False(initial.Logged);
        Assert.False(initial.Active);

        var result = sim.Execute(player, new DiabloTalkToTownerIntent(2), 1, [player]);
        Assert.True(result.Succeeded);
        var introduction = Assert.Single(result.Events);
        Assert.Equal((3007U, 63), (introduction.QuestId, introduction.MessageId));
        Assert.Contains(sim.WorldState.DrainNativeAudio(player.EntityId),
            sound => sound.SoundId == "sfx/WoundedTownsman" && sound.RecipientId == player.EntityId);
        Assert.True(sim.DialogueMessages!.TryGet(63, out var speech));
        Assert.Equal("TEXT_BUTCH9", speech.Symbol);
        var snapshot = sim.CaptureSnapshot(player, 1);
        Assert.Contains(snapshot.NativeTownResidents, resident => resident.TownerId == 2);
        Assert.Contains(snapshot.Quests, quest => quest.QuestId == 3007 && quest.Logged && quest.Variable1 == 1);

        var state = sim.CaptureCohortState(runtime);
        Assert.Equal(start.RandomState, state.RandomState);
        var codec = new DiabloCohortCodec();
        var bytes = codec.Serialize(state);
        var fresh = Activate(null).CohortCandidateFactory!(codec.Deserialize(bytes));
        var freshRuntime = fresh.CreateRuntime();
        fresh.Simulation.WorldState.EnableNativeAudio();
        Assert.Equal(bytes, codec.Serialize(fresh.Simulation.CaptureCohortState(freshRuntime)));
        var restored = freshRuntime.Read("quest-town", value => value);
        Assert.Empty(fresh.Simulation.WorldState.DrainNativeAudio(restored.EntityId));
        var repeat = fresh.Simulation.Execute(restored, new DiabloTalkToTownerIntent(2), 2, [restored]);
        Assert.True(repeat.Succeeded);
        Assert.Empty(repeat.Events);
        Assert.Contains(fresh.Simulation.WorldState.DrainNativeAudio(restored.EntityId),
            sound => sound.SoundId == "sfx/Warrior8");
    }

    [Fact]
    public void LegacyTownCohortOmitsQuestModeAndRestoresAsLegacyEvenInACampaignHost()
    {
        var legacy = Activate(null);
        var runtime = CreateRuntime(legacy);
        var state = legacy.Simulation.CaptureCohortState(runtime);
        Assert.Empty(state.Quests);
        Assert.Equal(11, legacy.Simulation.WorldState.NativeTownCatalog!.Roster.Residents.Count);
        var codec = new DiabloCohortCodec();
        var bytes = codec.Serialize(state);
        Assert.DoesNotContain("\"QuestMode\"", bytes);
        var campaignHost = Activate(NativeQuestMode.Full);
        var restored = campaignHost.CohortCandidateFactory!(codec.Deserialize(bytes));
        Assert.Equal(bytes, codec.Serialize(restored.Simulation.CaptureCohortState(restored.CreateRuntime())));
        Assert.Null(restored.Simulation.WorldState.NativeCampaign);
    }

    private static DiabloContentActivation Activate(NativeQuestMode? mode)
    {
        // Activate a real four-floor profile built from the archive-free Town and Cathedral inputs.
        var source = CavesRunTestFixture.Content.Manifest;
        var packs = source.Packs.Where(pack => !pack.Tables.Any(table =>
            table.SourcePath.StartsWith("native_catacombs_population/", StringComparison.Ordinal)
            || table.SourcePath.StartsWith("native_caves_population/", StringComparison.Ordinal))).ToArray();
        var content = ComposedContent.Compose(new(source.Id, source.Version, packs));
        return DiabloModule.Instance.CathedralNativeTownProgressionContentBootstrap
            .ActivateNativeTownClass(content, 0, 0, DiabloGameMode.SinglePlayer, mode);
    }

    private static Devilution.Engine.AuthoritativeSimulationRuntime<AuthoritativePlayerState, DiabloGameplayEvent> CreateRuntime(DiabloContentActivation activation)
    {
        var template = activation.PlayerLoadouts.CreateTemplate("quest-town", 0, null, null, null,
            startingLevelId: 0, startingPositionX: 24, startingPositionY: 31);
        var runtime = activation.Simulation.CreateRuntime(template);
        runtime.Write("quest-town", player => player.EntityId = 0x70000001);
        return runtime;
    }
}
