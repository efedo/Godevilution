using Devilution.Diablo;
using Devilution.Protocol.V1;
using Devilution.Server.Commands;
using Devilution.Server.Host;
using Devilution.Server.Stores;
using Devilution.Tests;
using Xunit;

namespace Devilution.Server.Tests;

/** Hold-to-run: half the native walk ticks per step, a host gate, and no change without the flag. */
public sealed class NativeRunTests
{
    private const string Session = "run";
    private const uint PlayerId = 0x70000001;
    private const AuthoritativeProtocolFeatures Native = AuthoritativeProtocolFeatures.TargetCellPathing
        | AuthoritativeProtocolFeatures.CommitBoundaryCommandSnapshots;

    [Theory]
    [InlineData(false, 8UL)]
    [InlineData(true, 4UL)]
    public void ARunningStepTakesHalfTheNativeWalkTicks(bool run, ulong expectedTicks)
    {
        var executor = Activate(Native | AuthoritativeProtocolFeatures.Running);
        var tick = checked(executor.GetSessionStateTick(Session) + 1);
        var result = executor.Execute(Session, new Command {
            MoveRequested = new MoveRequested { DirectionX = -1, Run = run },
        }, tick);
        Assert.True(result.Succeeded, result.RejectReason.ToString());
        var action = executor.CreateSnapshot(Session, PlayerId, tick).Players[0].CurrentAction;
        Assert.Equal(PlayerActionKind.Move, action.Kind);
        Assert.Equal(expectedTicks, action.EndTick - action.StartedAtTick);
        Assert.Equal(run, action.Running);
    }

    [Fact]
    public void ARunningPathSavesHalfOfEveryStep()
    {
        var walk = Arrival(run: false);
        var running = Arrival(run: true);
        // Three tiles, each four ticks shorter; the path's start-up ticks are unchanged.
        Assert.Equal(12UL, walk - running);
    }

    [Fact]
    public void AHostThatRefusesRunningRejectsTheFlagWithoutMoving()
    {
        var executor = Activate(Native);
        var before = executor.GetPlayerState(Session);
        var tickBefore = executor.GetSessionStateTick(Session);
        var result = executor.Execute(Session, new Command {
            MoveRequested = new MoveRequested { DirectionX = -1, Run = true },
        }, checked(tickBefore + 1));
        Assert.False(result.Succeeded);
        Assert.Equal(CommandRejectReason.NotAllowed, result.RejectReason);
        Assert.Equal(tickBefore, executor.GetSessionStateTick(Session));
        Assert.Equal((before.PositionX, before.PositionY), (executor.GetPlayerState(Session).PositionX, executor.GetPlayerState(Session).PositionY));
        // The same host still accepts an ordinary walk.
        Assert.True(executor.Execute(Session, new Command {
            MoveRequested = new MoveRequested { DirectionX = -1 },
        }, checked(tickBefore + 1)).Succeeded);
    }

    [Theory]
    [InlineData(AuthoritativeGameMode.SinglePlayer, true, true)]
    [InlineData(AuthoritativeGameMode.SinglePlayer, false, true)]
    [InlineData(AuthoritativeGameMode.Multiplayer, true, true)]
    [InlineData(AuthoritativeGameMode.Multiplayer, false, false)]
    public void SinglePlayerAlwaysRunsAndMultiplayerFollowsTheHostSetting(AuthoritativeGameMode mode, bool allowRun, bool expected)
        => Assert.Equal(expected, new AuthoritativePlayerStartConfiguration(null, null, null) { GameMode = mode, AllowRun = allowRun }.RunAllowed);

    [Fact]
    public void TheHostOptionDefaultsToAllowedAndParsesExplicitValues()
    {
        Assert.True(ServerHostOptions.TryParse([], out var defaults, out var error), error);
        Assert.True(defaults.AllowRun);
        Assert.True(ServerHostOptions.TryParse(["--allow-run", "false"], out var refused, out error), error);
        Assert.False(refused.AllowRun);
        Assert.False(ServerHostOptions.TryParse(["--allow-run", "maybe"], out _, out _));
    }

    [Fact]
    public void RunStepTicksHalveRoundingUp()
    {
        Assert.Equal(8UL, DiabloPlayerRun.StepTicks(8, false));
        Assert.Equal(4UL, DiabloPlayerRun.StepTicks(8, true));
        Assert.Equal(5UL, DiabloPlayerRun.StepTicks(9, true));
        Assert.Equal(1UL, DiabloPlayerRun.StepTicks(1, true));
    }

    [Theory]
    [InlineData(false, 4UL)]
    [InlineData(true, 2UL)]
    public void ARunningStepPlaysItsSecondFootstepAtTheHalvedFrameFour(bool run, ulong expectedGap)
    {
        // players.cpp DoWalk cues frames zero and four; a running step shows two frames a tick.
        var executor = Activate(Native | AuthoritativeProtocolFeatures.Running, out var world);
        world.EnableNativeAudio();
        var commands = new AuthoritativeCommandServer(executor);
        commands.AdvanceTo(1);
        Assert.Equal(CommandStatus.Accepted, commands.Process(Session, new Command {
            ClientSequence = 1, RequestedTick = 1, MoveRequested = new() { DirectionX = -1, Run = run },
        }, 1).Status);
        var steps = new List<ulong>();
        for (ulong tick = 2; tick <= 12; tick++) {
            commands.AdvanceTo(tick);
            steps.AddRange(world.DrainNativeAudio(PlayerId)
                .Where(cue => cue.SoundId == "sfx/Walk").Select(cue => cue.Tick));
        }
        Assert.Equal(2, steps.Count);
        Assert.Equal(expectedGap, steps[1] - steps[0]);
    }

    private static ulong Arrival(bool run)
    {
        var executor = Activate(Native | AuthoritativeProtocolFeatures.Running);
        var commands = new AuthoritativeCommandServer(executor);
        var start = executor.GetPlayerState(Session);
        var destination = (X: start.PositionX - 3, Y: start.PositionY);
        commands.AdvanceTo(1);
        var result = commands.Process(Session, new Command {
            ClientSequence = 1, RequestedTick = 1,
            MoveRequested = new() { TargetCell = true, FollowPath = true, TargetX = destination.X, TargetY = destination.Y, Run = run },
        }, 1);
        Assert.Equal(CommandStatus.Accepted, result.Status);
        for (ulong tick = 2; tick < 200; tick++) {
            commands.AdvanceTo(tick);
            var player = executor.CreateSnapshot(Session, PlayerId, tick).Players[0];
            if ((player.PositionX, player.PositionY) == destination && player.CurrentAction is null)
                return tick;
        }
        throw new Xunit.Sdk.XunitException("The walk never arrived.");
    }

    private static StoreSimulationExecutor Activate(AuthoritativeProtocolFeatures features) => Activate(features, out _);

    private static StoreSimulationExecutor Activate(AuthoritativeProtocolFeatures features, out DiabloWorldState world)
    {
        var activation = CavesRunTestFixture.Activate(legacy: true);
        world = activation.Simulation.WorldState;
        var template = activation.PlayerLoadouts.CreateTemplate(Session, 0, null, null, null, 0, 75, 68);
        var executor = new StoreSimulationExecutor(activation, (_, _) => template, null, features);
        executor.InitializeParticipant(Session, new AuthoritativeParticipantSelection(null) { EntityId = PlayerId });
        return executor;
    }
}
