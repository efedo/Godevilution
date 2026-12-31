using Devilution.Diablo;
using Devilution.Protocol.CommandLog;
using Devilution.Protocol.V1;
using Devilution.Server.Commands;
using Devilution.Server.Host;
using Devilution.Server.Stores;
using Devilution.Tests;
using Xunit;

namespace Devilution.Server.Tests;

public sealed class NativeSoundCommandLogTests
{
    [Theory]
    [InlineData(0u)]
    [InlineData(1u)]
    [InlineData(2u)]
    [InlineData(3u)]
    [InlineData(4u)]
    [InlineData(5u)]
    [InlineData(6u)]
    [InlineData(7u)]
    [InlineData(8u)]
    [InlineData(9u)]
    [InlineData(10u)]
    [InlineData(11u)]
    [InlineData(12u)]
    [InlineData(HostCommandLog.CurrentReplayVersion)]
    public void ReplayKeepsItsRecordedSwingDrawOrder(uint version)
    {
        var fixture = new NativeShrineTestFixture(1, 0, nativeMovement: true);
        const uint targetId = 17;
        StoreSimulationExecutor CreateAdapter() => new(new StoreCatalog(), 0, startingLife: 6400,
            startingMana: 6400, startingLevelId: 1, startingPositionX: 5, startingPositionY: 5,
            startingCombatTargets: [new AuthoritativeCombatTarget(targetId, 5, 6, 100, levelId: 1)],
            startingPlayerClasses: fixture.Classes, startingPlayerAnimations: fixture.Simulation.PlayerAnimations,
            useNativePlayerActionTiming: true, startingRandomSeed: 0);
        var module = CreateAdapter();
        var commands = new AuthoritativeCommandServer(module);
        const uint hero = 1;
        var session = new string('a', 64);
        module.InitializeParticipant(session, new AuthoritativeParticipantSelection(null) { EntityId = hero });
        var identity = new AuthoritativeCohortIdentity(module.CohortModuleId, module.CohortFormatVersion, "0.2.0",
            new string('b', 64), new string('c', 64), 20, AuthoritativeGameMode.SinglePlayer);
        AuthoritativeCohortDocument Checkpoint(ulong generation) => AuthoritativeTcpServer.ComposeCohortDocument(
            generation, identity, module.CaptureCohortState(), commands.CaptureCohortState(), 2, [new(session, hero)]);

        var directory = Directory.CreateTempSubdirectory("native-swing-replay-").FullName;
        try {
            using (var log = new HostCommandLog(directory, [], 0)) {
                log.RecordCheckpoint(Checkpoint(1));
                var command = new Command { ClientSequence = 1, RequestedTick = 1, AttackRequested = new() { TargetEntityId = targetId } };
                var result = commands.Process(session, command, 1);
                Assert.Equal(CommandStatus.Accepted, result.Status);
                log.RecordCommand(session, command, 1, result);
                var action = module.CreateSnapshot(session, hero, 1).Players[0].CurrentAction;
                Assert.NotNull(action);
                commands.AdvanceTo(action.EffectTick - 1);
                var afterSwing = Checkpoint(2);
                var codec = new DiabloCohortCodec();
                var state = codec.Deserialize(afterSwing.SerializedModuleState);
                Assert.Equal(1U, state.RandomState);
                // The old host had not made any draws by this checkpoint. Its other state is identical.
                log.RecordCheckpoint(version == 0 ? afterSwing with { SerializedModuleState = codec.Serialize(state with {
                    RandomState = 0,
                }) } : afterSwing);
            }
            var path = Path.Combine(directory, HostCommandLog.LogFileName);
            var records = CommandLogReader.ReadAll(path);
            Assert.Equal(HostCommandLog.CurrentReplayVersion, records[0].Header.ReplayVersion);
            if (version != HostCommandLog.CurrentReplayVersion) {
                records[0].Header.ReplayVersion = version;
                File.Delete(path);
                using var appender = new CommandLogAppender(path);
                foreach (var record in records) appender.Append(record);
            }
            var restored = CreateAdapter();
            var replay = AuthoritativeCommandLogReplay.Run(directory, null, null, restored, restored, new(restored));
            Assert.True(replay.Matches, replay.Message);
            Assert.Equal(1, replay.CommandsApplied);
        } finally {
            Directory.Delete(directory, recursive: true);
        }
    }
}
