using Devilution.Client.Protocol;
using Devilution.Diablo;
using Devilution.Protocol;
using Devilution.Protocol.V1;
using Devilution.Server.Commands;
using Devilution.Server.Host;
using Devilution.Server.Protocol;
using Devilution.Server.Stores;
using Devilution.Tests;
using Google.Protobuf;
using Xunit;

namespace Devilution.Server.Tests;

public sealed class NativeTownWalkPublicationTests
{
    [Fact]
    [Trait("Category", "Slow")]
    public void TownWalkKeepsReceiptsAndPresentationThroughStalledPollsAndFreshRestore()
    {
        const string session = "town-walk-repro";
        const uint playerId = 0x70000001;
        var source = Activate();
        source.InitializeParticipant(session, new AuthoritativeParticipantSelection(null) { EntityId = playerId });
        var commands = new AuthoritativeCommandServer(source);
        var cache = new AuthoritativeSnapshotGeometryCache(levelScopedIdleReferences: true);
        var model = new AuthoritativeClientModel();
        var clock = new AuthoritativePresentationClock();
        var previousPresentationTick = 0d;
        var idleReferences = 0;
        var movingGeometryReferences = 0;
        const double frameSeconds = 1d / 160;
        Publish(0);
        var player = Assert.Single(model.Snapshot!.Players);
        var origin = (player.PositionX, player.PositionY);
        var destination = (X: origin.PositionX - 3, Y: origin.PositionY);
        var walk = Move(1, 1, destination.X, destination.Y);
        var refused = Move(2, 64, 112, 63); // One tile outside the native map.
        model.TrackPredictedMoveTo(1, destination.X, destination.Y);
        var firstStep = new ClientPosition(origin.PositionX - 1, origin.PositionY);
        Assert.Equal(firstStep, model.LocalMovementTarget);
        Publish(0);
        Assert.Equal(firstStep, model.LocalMovementTarget);

        var accepted = Execute(commands, walk);
        Assert.Equal(CommandStatus.Accepted, accepted.Status);
        Assert.Equal((1UL, 1UL), (accepted.ClientSequence, accepted.AppliedTick));
        model.Apply(new AuthoritativeClientMessage(Acknowledgement: new CommandAck { Results = { accepted } }));
        Publish(1);
        Assert.True(Assert.Single(model.Snapshot!.Players).NativeWalkPathPending);
        var checkpoint = source.CaptureCohortState();
        var ledger = commands.CaptureCohortState();
        for (ulong tick = 2; tick < refused.RequestedTick; tick++) {
            commands.AdvanceTo(tick);
            if (tick is < 4 or >= 22) Publish(tick);
            AdvanceFrame();
        }
        Assert.Equal(destination, (model.Snapshot!.Players[0].PositionX, model.Snapshot.Players[0].PositionY));
        var invalidTarget = Execute(commands, refused);
        Assert.Equal(CommandStatus.Rejected, invalidTarget.Status);
        Assert.Equal(CommandRejectReason.InvalidTarget, invalidTarget.RejectReason);
        model.Apply(new AuthoritativeClientMessage(Acknowledgement: new CommandAck { Results = { invalidTarget } }));
        for (ulong tick = refused.RequestedTick; tick <= 130; tick++) {
            commands.AdvanceTo(tick);
            Publish(tick);
            AdvanceFrame();
        }
        Assert.True(model.AcceptedSnapshotRevision > 100);
        Assert.True(idleReferences > 0);
        Assert.True(movingGeometryReferences > 0);
        Assert.InRange(previousPresentationTick - model.CurrentTick, 0, 3);

        var fresh = Activate();
        using (var prepared = fresh.PrepareCohortRestore(checkpoint))
            fresh.CommitCohortRestore(prepared);
        Assert.Equal(checkpoint.SerializedState, fresh.CaptureCohortState().SerializedState);
        var replay = new AuthoritativeCommandServer(fresh);
        replay.InitializeCohortState(ledger);
        var duplicate = accepted.Clone();
        duplicate.Status = CommandStatus.Duplicate;
        Assert.Equal(duplicate, replay.Process(session, walk, 1));
        Assert.Equal(checkpoint.SerializedState, fresh.CaptureCohortState().SerializedState);
        Assert.Equal(invalidTarget, Execute(replay, refused));
        replay.AdvanceTo(model.CurrentTick);
        var freshModel = new AuthoritativeClientModel();
        freshModel.Apply(new AuthoritativeClientMessage(Snapshot: Wire(fresh, model.CurrentTick)));
        Assert.Equal(freshModel.Snapshot, model.Snapshot);
        Assert.Equal(source.CaptureCohortState().SerializedState, fresh.CaptureCohortState().SerializedState);

        void Publish(ulong tick)
        {
            var wire = cache.Project(Wire(source, tick));
            if (wire.StateUnchanged)
                idleReferences++;
            else if (wire.GeometryUnchanged && wire.Players.Any(value => value.CurrentAction?.Kind == PlayerActionKind.Move))
                movingGeometryReferences++;
            model.Apply(new AuthoritativeClientMessage(Snapshot: Snapshot.Parser.ParseFrom(wire.ToByteArray())) {
                LevelScopedIdleReferences = true,
            });
            Assert.Equal(tick, model.CurrentTick);
        }

        void AdvanceFrame()
        {
            var current = clock.Advance(model.Snapshot!, frameSeconds, 20);
            Assert.True(current >= previousPresentationTick, $"TownWalk presentation reversed at tick {model.CurrentTick}.");
            previousPresentationTick = current;
        }

        static CommandResult Execute(AuthoritativeCommandServer server, Command command)
        {
            server.AdvanceTo(command.RequestedTick);
            return server.Process(session, command, command.RequestedTick);
        }

        static Snapshot Wire(StoreSimulationExecutor executor, ulong tick)
        {
            var snapshot = executor.CreateSnapshot(session, playerId, tick);
            snapshot.ContentManifestHash = new string('a', 64);
            snapshot.RulesetIdentityHash = new string('b', 64);
            AuthoritativeSnapshotValidator.Validate(snapshot);
            return snapshot;
        }

        static Command Move(ulong sequence, ulong tick, int x, int y) => new() {
            ClientSequence = sequence, RequestedTick = tick,
            MoveRequested = new() { TargetCell = true, FollowPath = true, TargetX = x, TargetY = y },
        };

        static StoreSimulationExecutor Activate()
        {
            var activation = CavesRunTestFixture.Activate(legacy: true);
            var template = activation.PlayerLoadouts.CreateTemplate(session, 0, null, null, null, 0, 75, 68);
            return new(activation, (_, _) => template, null,
                AuthoritativeProtocolFeatures.TargetCellPathing | AuthoritativeProtocolFeatures.CommitBoundaryCommandSnapshots);
        }
    }
}
