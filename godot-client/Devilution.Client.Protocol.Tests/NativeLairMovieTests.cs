using Devilution.Client.PresentationAssets;
using Devilution.Data;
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
    [Theory]
    [InlineData(false)]
    [InlineData(true)]
    public void ShippedLairQuestPublishesTheGreetingAfterTheNativeArrival(bool multiplayer)
    {
        const string session = "betrayer";
        const uint player = 1, lazarus = 20;
        var level = AuthoritativeSetLevelMapCatalog.GetRuntimeLevelId(5, activeMap: true);
        var world = new AuthoritativeWorld();
        world.AddLevel(new(level, 64, 64, isDefaultStart: true));
        var pack = ContentPackLoader.LoadManifestDirectory(Path.Combine(FindRepositoryRoot(), "server", "content", "base"));
        var activation = DiabloModule.Instance.ContentBootstrap.Activate(ComposedContent.Compose(new(pack.Id, pack.Version, [pack])));
        var quest = activation.Simulation.WorldState.Quests[3016];
        Assert.Equal(6, quest.DialogueVariable1);
        quest.Active = true;
        quest.Variable1 = 4; // The shipped Book of Vileness has fired.
        var target = new AuthoritativeCombatTarget(lazarus, 35, 48, 64, levelId: level,
            unique: true, nativeAi: "Lazarus", uniqueIdentity: quest.CompletionUniqueIdentity,
            dialogueMessageId: quest.MessageId, dialogueState: AuthoritativeMonsterDialogueState.Inquiring);
        var executor = new StoreSimulationExecutor(new StoreCatalog(), startingGold: 0, startingLife: 64,
            startingPositionX: 35, startingPositionY: 45, startingLevelId: level, startingWorld: world,
            startingCombatTargets: [target], startingQuests: [quest],
            gameMode: multiplayer ? DiabloGameMode.Multiplayer : DiabloGameMode.SinglePlayer);
        executor.InitializeParticipant(session, new AuthoritativeParticipantSelection(null) { EntityId = player });
        var mode = multiplayer ? GameMode.Multiplayer : GameMode.SinglePlayer;
        var model = new AuthoritativeClientModel();
        var presentation = new NativeScreenOutcomes();

        NativeScreenCues Publish(ulong tick)
        {
            var snapshot = executor.CreateSnapshot(session, player, tick);
            AuthoritativeSnapshotValidator.Validate(snapshot);
            model.Apply(new(Snapshot: Snapshot.Parser.ParseFrom(snapshot.ToByteArray())));
            if (executor.DrainEvents(session, player, tick) is { } events)
                model.Apply(new(Events: EventBatch.Parser.ParseFrom(events.ToByteArray())));
            return presentation.Observe(model.Snapshot, mode, model.RecentEvents, model.RecentEventsEndSequence);
        }

        executor.AdvanceTo(1);
        Assert.False(Publish(1).QuestMovie);
        Assert.Equal(4, Assert.Single(model.Snapshot!.Quests).Variable1);
        Assert.Equal(level, Assert.Single(model.Snapshot.Players).LevelId);
        Assert.Null(model.RecentEvents.SingleOrDefault()?.Dialogue);
        Assert.True(executor.Execute(session, new Command { MoveRequested = new() { DirectionY = 1 } }, 2).Succeeded);
        executor.AdvanceTo(3);
        Assert.Equal(!multiplayer, Publish(3).QuestMovie);
        Assert.Equal(46, Assert.Single(model.Snapshot!.Players).PositionY);
        Assert.Equal(multiplayer ? 4 : 6, Assert.Single(model.Snapshot.Quests).Variable1);
        if (!multiplayer) {
            var greeting = Assert.Single(model.RecentEvents, item => item.Dialogue is not null).Dialogue;
            Assert.Equal((3016U, 35, player, lazarus),
                (greeting.QuestId, greeting.MessageId, greeting.SourceEntityId, greeting.TargetEntityId));
            Assert.False(new NativeScreenOutcomes().Observe(model.Snapshot, mode,
                model.RecentEvents, model.RecentEventsEndSequence).QuestMovie); // Restored/initial observation.
        }
        executor.AdvanceTo(4);
        Assert.False(Publish(4).QuestMovie);
    }
}
