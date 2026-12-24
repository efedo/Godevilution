using System.Text.RegularExpressions;
using Xunit;

namespace Devilution.Client.Protocol.Tests;

/**
 * A set level's ID differs from its art depth. Two binders that disagreed on it discarded and reloaded every monster
 * sheet each frame, which cut Lazarus's lair to about six frames a second.
 */
public sealed partial class NativeActorArtBindingTests
{
    // The arguments run to the end of the statement, so a call with nested parentheses is counted too.
    [GeneratedRegex(@"(?<!void )BindNative(?:Monster|Item|Missile)Art\((?<arguments>[^;]*)\);")]
    private static partial Regex Bindings();

    [Fact]
    public void ActorArtIsOnlyEverBoundToTheSharedArtDepthOrCleared()
    {
        var directory = new DirectoryInfo(AppContext.BaseDirectory);
        while (directory is not null && !File.Exists(Path.Combine(directory.FullName, "AGENTS.md"))) directory = directory.Parent;
        var calls = Directory.GetFiles(Path.Combine(directory!.FullName, "godot-client", "Devilution.Client"), "WorldPresentation*.cs")
            .SelectMany(path => Bindings().Matches(File.ReadAllText(path)))
            .Select(match => match.Groups["arguments"].Value).ToArray();
        Assert.Equal(3, calls.Count(call => call == "nativeObjectContentIdentity, NativeArtDepth"));
        Assert.Equal(3, calls.Count(call => call == "null, 0"));
        Assert.Equal(6, calls.Length);
    }
}
