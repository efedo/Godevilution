using Devilution.Protocol.V1;
using Xunit;

namespace Devilution.Client.Protocol.Tests;

/** Hold-to-run: a free default in both profiles, and the flag only on walks while the key is held. */
public sealed class ClientRunTests
{
    [Theory]
    [InlineData(ClientInterface.Classic)]
    [InlineData(ClientInterface.Debug)]
    public void RunDefaultsToAFreeKeyAndPadButtonInBothProfiles(ClientInterface profile)
    {
        var bindings = ClientBindings.For(profile);
        Assert.Equal(new ClientBinding("T"), bindings.Get(ClientInputDevice.Keyboard, ClientAction.Run));
        Assert.Equal(new ClientBinding("RightStick"), bindings.Get(ClientInputDevice.Gamepad, ClientAction.Run));
        foreach (var device in Enum.GetValues<ClientInputDevice>()) {
            var run = bindings.Get(device, ClientAction.Run);
            Assert.Equal(ClientAction.Run, bindings.Find(device, run));
            var bound = Enum.GetValues<ClientAction>().Select(action => bindings.Get(device, action)).Where(value => value.Bound).ToArray();
            Assert.Equal(bound.Length, bound.Distinct().Count());
        }
        // Shift (stand ground), Ctrl (forced walk) and Alt (item labels) are not the run key.
        Assert.NotEqual(ClientAction.Run, bindings.Find(ClientInputDevice.Keyboard, new("Shift")));
        Assert.NotEqual(ClientAction.Run, bindings.Find(ClientInputDevice.Keyboard, new("Alt")));
        // The interface switch keeps `, and the Debug zoom keys (unbound in Classic) are never the run key.
        Assert.Equal(ClientAction.InterfaceToggle, bindings.Find(ClientInputDevice.Keyboard, new("Quoteleft")));
        foreach (var zoom in new[] { "Pageup", "Pagedown", "Home" })
            Assert.NotEqual(ClientAction.Run, bindings.Find(ClientInputDevice.Keyboard, new(zoom)));
    }

    [Fact]
    public void RunIsActiveOnlyWhenAllowedHeldAndInteractive()
    {
        Assert.True(ClientRun.Active(allowed: true, held: true, scripted: false));
        Assert.False(ClientRun.Active(allowed: false, held: true, scripted: false));
        Assert.False(ClientRun.Active(allowed: true, held: false, scripted: false));
        Assert.False(ClientRun.Active(allowed: true, held: true, scripted: true));
    }

    [Fact]
    public void OnlyWalksCarryTheRunFlag()
    {
        var click = ClientRun.Apply(new Command { MoveRequested = new MoveRequested { TargetCell = true, TargetX = 5, TargetY = 6 } }, true);
        Assert.True(click.MoveRequested.Run);
        var key = ClientRun.Apply(new Command { MoveRequested = new MoveRequested { DirectionX = 1 } }, true);
        Assert.True(key.MoveRequested.Run);
        // Releasing the key clears it on the next walk.
        Assert.False(ClientRun.Apply(new Command { MoveRequested = new MoveRequested { DirectionX = 1, Run = true } }, false).MoveRequested.Run);
        var attack = ClientRun.Apply(new Command { AttackRequested = new AttackRequested { TargetEntityId = 3 } }, true);
        Assert.Null(attack.MoveRequested);
        Assert.Equal(new Command { AttackRequested = new AttackRequested { TargetEntityId = 3 } }, attack);
    }

    [Fact]
    public void ARunKeyEdgeIsOnePressOrReleaseAndNotTheFirstObservation()
    {
        var edge = new ClientRunEdge();
        Assert.False(edge.Observe(false));
        Assert.False(edge.Observe(false));
        Assert.True(edge.Observe(true));
        Assert.False(edge.Observe(true));
        Assert.True(edge.Observe(false));
        Assert.False(new ClientRunEdge().Observe(true));
    }

    [Fact]
    public void AnEdgeResendsOnlyAnUnfinishedTargetWalk()
    {
        var walk = new MoveRequested { TargetCell = true, TargetX = 9, TargetY = 4, FollowPath = true };
        var again = Assert.IsType<Command>(ClientRun.Reissue(walk, walking: true, 5, 4));
        Assert.Equal(new MoveRequested { TargetCell = true, TargetX = 9, TargetY = 4, FollowPath = true }, again.MoveRequested);
        Assert.Null(ClientRun.Reissue(walk, walking: false, 5, 4));
        Assert.Null(ClientRun.Reissue(walk, walking: true, 9, 4));
        Assert.Null(ClientRun.Reissue(null, walking: true, 5, 4));
        Assert.Null(ClientRun.Reissue(new MoveRequested { DirectionX = 1 }, walking: true, 5, 4));
    }
}
