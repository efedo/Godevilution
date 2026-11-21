using Devilution.Data;
using Devilution.Engine;
using Devilution.Server.Gameplay;
using Xunit;

namespace Devilution.Server.Tests;

public sealed partial class NativeShrineStartupTests(ITestOutputHelper output)
{
    internal static Devilution.Diablo.AuthoritativePlayerState CreateWarriorL8()
    {
        var repository = FindRepository();
        var pack = ContentPackLoader.LoadManifestDirectory(Path.Combine(repository, "server/content/base"));
        var content = ComposedContent.Compose(new ContentManifest(pack.Id, pack.Version, [pack]));
        var activation = Devilution.Diablo.DiabloModule.Instance.ContentBootstrap.Activate(content);
        var test = NativeTestParticipant.Parse(File.ReadAllText(Path.Combine(repository, "tools/native-test-heroes/warrior-l8.json")))
            .ToTestStart(activation.Simulation.Items!);
        var player = activation.PlayerLoadouts.CreateTemplate("native-startup", 0, null, null, null, 0,
            startingPositionX: 75, startingPositionY: 68, testStart: test).CreatePlayer();
        player.EntityId = 1;
        return player;
    }

    private static string FindRepository()
    {
        var directory = new DirectoryInfo(AppContext.BaseDirectory);
        while (directory is not null && !Directory.Exists(Path.Combine(directory.FullName, "legacy-native"))) directory = directory.Parent;
        return directory?.FullName ?? throw new DirectoryNotFoundException("The repository is required.");
    }
    private sealed class TestClock : IAuthoritativeClock { public ulong CurrentTick => 32; }
}
