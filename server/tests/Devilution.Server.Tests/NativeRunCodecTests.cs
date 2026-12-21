using Devilution.Diablo;
using Devilution.Server.Stores;
using Devilution.Tests;
using Xunit;

namespace Devilution.Server.Tests;

/** Hold-to-run in saves: a walk keeps the pre-run bytes (old saves load); a run round-trips. */
public sealed class NativeRunCodecTests
{
    private const string Session = "run-codec";

    [Theory]
    [InlineData(false)]
    [InlineData(true)]
    public void RunningIsOmittedWhenFalseAndRoundTripsWhenTrue(bool running)
    {
        var activation = CavesRunTestFixture.Activate(legacy: true);
        var simulation = activation.Simulation;
        var runtime = simulation.CreateRuntime(activation.PlayerLoadouts.CreateTemplate(Session, 0, null, null, null, 0, 75, 68));
        runtime.Write(Session, player => {
            player.EntityId = 0x70000001;
            player.CurrentAction = new AuthoritativePlayerActionState(DiabloPlayerActionKind.Move, 1, 1, 5, 5) {
                DirectionX = -1, Running = running,
            };
            player.NativeWalkPath = new DiabloNativeWalkPathState(player.LevelId, [2, 2], running);
        });
        var codec = new DiabloCohortCodec();
        var text = codec.Serialize(simulation.CaptureCohortState(runtime));

        // A walk writes no Running field, so its bytes are those of a pre-run save and load as such.
        Assert.Equal(running, text.Contains("\"Running\"", StringComparison.Ordinal));
        var restored = codec.Deserialize(text).Participants[0].Player;
        Assert.Equal(running, restored.CurrentAction!.Running);
        Assert.Equal(running, restored.NativeWalkPath!.Running);
        Assert.Equal(text, codec.Serialize(codec.Deserialize(text)));
    }
}
