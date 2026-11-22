using Devilution.Data;
using Devilution.Client.PresentationAssets;
using Devilution.Protocol;
using Devilution.Diablo;
using Devilution.Protocol.V1;
using Devilution.Server.Host;
using Devilution.Server.Protocol;
using Devilution.Server.Stores;
using Google.Protobuf;
using Xunit;

namespace Devilution.Client.Protocol.Tests;

public sealed class NativeLairMovieTests : LiveAuthoritativeTestBase
{
    private static uint Lair => AuthoritativeSetLevelMapCatalog.GetRuntimeLevelId(5, activeMap: true);

    [Theory]
    [InlineData(GameMode.SinglePlayer, true)]
    [InlineData(GameMode.Multiplayer, false)]
    public void OnlySinglePlayerCanPlayAFreshMovieCue(GameMode gameMode, bool plays)
    {
        var movie = new NativeBetrayerMovieCue();
        var snapshot = LairSnapshot(4, MonsterDialogueState.Inquiring);
        movie.Observe(snapshot, gameMode, epoch: 1);
        Assert.False(movie.TryTake());
        snapshot.Tick++;
        snapshot.Quests[0].Variable1 = 5;
        movie.Observe(snapshot, gameMode, epoch: 1);
        Assert.Equal(plays, movie.TryTake());
        Assert.Equal(plays ? snapshot.Tick : (ulong?)null, movie.ObservedTick);
        snapshot.Tick++;
        movie.Observe(snapshot, gameMode, epoch: 1);
        Assert.False(movie.TryTake());
    }

    [Theory]
    [InlineData(false, MonsterDialogueState.Inquiring)]
    [InlineData(false, MonsterDialogueState.Unspecified)]
    [InlineData(true, MonsterDialogueState.Inquiring)]
    [InlineData(true, MonsterDialogueState.Unspecified)]
    public void InitialAndReconnectedStageFiveAreBaselines(bool reconnect, MonsterDialogueState dialogue)
    {
        var movie = new NativeBetrayerMovieCue();
        var restored = LairSnapshot(5, dialogue);
        if (reconnect)
            movie.Observe(LairSnapshot(4, MonsterDialogueState.Inquiring), GameMode.SinglePlayer, epoch: 1);
        movie.Observe(restored, GameMode.SinglePlayer, epoch: 2);
        restored.Tick++;
        movie.Observe(restored, GameMode.SinglePlayer, epoch: 2);
        Assert.False(movie.TryTake());
        Assert.Null(movie.ObservedTick);
    }

    [Theory]
    [InlineData(false)]
    [InlineData(true)]
    public void GreetingNeverStartsAStaleMovie(bool sawMoviePhase)
    {
        var movie = new NativeBetrayerMovieCue();
        var snapshot = LairSnapshot(3, MonsterDialogueState.Inquiring);
        movie.Observe(snapshot, GameMode.SinglePlayer, epoch: 1);
        snapshot.Tick++;
        snapshot.Quests[0].Variable1 = 5;
        if (sawMoviePhase)
            movie.Observe(snapshot, GameMode.SinglePlayer, epoch: 1);
        snapshot.Tick++;
        snapshot.Monsters[0].DialogueState = MonsterDialogueState.Unspecified;
        movie.Observe(snapshot, GameMode.SinglePlayer, epoch: 1);

        Assert.False(movie.TryTake());
        Assert.False(NativeBetrayerMovieCue.PrecedesGreeting(movie.ObservedTick, snapshot.Tick - 1));
        Assert.Equal(sawMoviePhase, NativeBetrayerMovieCue.PrecedesGreeting(movie.ObservedTick, snapshot.Tick));
    }

    private static Snapshot LairSnapshot(int stage, MonsterDialogueState dialogue)
        => new() {
            Tick = 30,
            Players = { new PlayerSnapshot { LevelId = Lair, Life = 64 } },
            LevelGeometry = { new LevelGeometrySnapshot { LevelId = Lair, NativeSetLevel = new() { RenderDepth = 1 } } },
            Quests = { new QuestSnapshot { QuestId = NativeSetLevelPresentation.BetrayerQuestId, Variable1 = stage } },
            Monsters = { new MonsterSnapshot {
                LevelId = Lair, NativeUniqueType = 4, Alive = true, DialogueMessageId = 35, DialogueState = dialogue,
            } },
        };

    [Fact]
    public void ShippedLairDeclaresMetadataButHasNoPlayableQuestEncounter()
    {
        var (_, activation) = LoadShippedContent();
        var state = activation.Simulation.WorldState;
        Assert.True(activation.SetLevelMaps!.TryGet(5, out _));
        Assert.Null(state.FindLevelGeometry(Lair));
        Assert.DoesNotContain(state.World!.WarpTargets, warp => warp.TargetLevelId == Lair);
        Assert.DoesNotContain(state.Portals.Values, portal => portal.DestinationLevelId == Lair);
        Assert.DoesNotContain(state.CombatTargets.Values, target => target.UniqueIdentity == "Lazarus");
    }

    [Theory]
    [InlineData(4)]
    [InlineData(5)]
    public void AuthoredLairGreetingCannotOpenCombatWithoutTheNativeCinematicBoundary(int stage)
    {
        const string session = "betrayer";
        const uint player = 1, lazarus = 20;
        var (pack, activation) = LoadShippedContent();
        var world = new AuthoritativeWorld();
        world.AddLevel(new(Lair, 64, 64, isDefaultStart: true));
        var quest = activation.Simulation.WorldState.Quests[3016];
        Assert.Equal(6, quest.DialogueVariable1);
        quest.Active = true;
        quest.Variable1 = stage;

        // A custom authored encounter uses the existing monster and unique selectors.
        // Native GetUniqueMonstPosition places Lazarus at (32,46) in the set level.
        var catalog = AuthoritativeMonsterCatalog.LoadTsv("lair-monsters.tsv",
            "entity_id\tmonster_id\tlevel_id\tposition_x\tposition_y\thit_points\tmax_hit_points\tarmor_class\tnative_ai\tunique\tattack_damage\taggro_range\n"
            + $"{lazarus}\t110\t{Lair}\t32\t46\t600\t600\t0\tLazarus\t1\t30\t8\n");
        var identities = pack.Tables.Single(table => table.SourcePath == "unique_monsters.tsv");
        AuthoritativeUniqueMonsterCatalog.LoadTsv(identities.SourcePath, identities.ToCanonicalTsv()).ApplyTo(catalog.Targets);
        AuthoritativeMonsterCatalog.ValidateWorld(catalog.Targets, world);
        var target = Assert.Single(catalog.Targets);
        Assert.Equal(quest.CompletionUniqueIdentity, target.UniqueIdentity);
        target.DialogueMessageId = quest.MessageId;
        target.DialogueState = AuthoritativeMonsterDialogueState.Inquiring;
        var executor = new StoreSimulationExecutor(new StoreCatalog(), startingGold: 0, startingLife: 64,
            startingPositionX: 35, startingPositionY: 45, startingLevelId: Lair, startingWorld: world,
            startingCombatTargets: catalog.Targets, startingQuests: [quest]);
        executor.InitializeParticipant(session, new AuthoritativeParticipantSelection(null) { EntityId = player });
        var model = new AuthoritativeClientModel();

        void Publish(ulong tick)
        {
            var snapshot = executor.CreateSnapshot(session, player, tick);
            AuthoritativeSnapshotValidator.Validate(snapshot);
            model.Apply(new(Snapshot: Snapshot.Parser.ParseFrom(snapshot.ToByteArray())));
            if (executor.DrainEvents(session, player, tick) is { } events)
                model.Apply(new(Events: EventBatch.Parser.ParseFrom(events.ToByteArray())));
        }

        executor.AdvanceTo(1);
        Assert.True(executor.Execute(session, new Command { MoveRequested = new() { DirectionY = 1 } }, 2).Succeeded);
        executor.AdvanceTo(3);
        Publish(3);
        Assert.Equal(46, Assert.Single(model.Snapshot!.Players).PositionY);
        Assert.Equal(stage, Assert.Single(model.Snapshot.Quests).Variable1);
        Assert.DoesNotContain(model.RecentEvents, item => item.Dialogue is not null);

        executor.AdvanceTo(40);
        Publish(40);
        var monster = Assert.Single(model.Snapshot!.Monsters);
        Assert.Equal((32, 46), (monster.PositionX, monster.PositionY));
        Assert.Equal(64, Assert.Single(model.Snapshot.Players).Life);
        Assert.Empty(model.Snapshot.Projectiles);
    }

    private static (ContentPack Pack, DiabloContentActivation Activation) LoadShippedContent()
    {
        var pack = ContentPackLoader.LoadManifestDirectory(Path.Combine(FindRepositoryRoot(), "server", "content", "base"));
        return (pack, DiabloModule.Instance.ContentBootstrap.Activate(ComposedContent.Compose(new(pack.Id, pack.Version, [pack]))));
    }
}
