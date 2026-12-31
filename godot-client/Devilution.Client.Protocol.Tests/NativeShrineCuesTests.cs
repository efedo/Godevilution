using Devilution.Client.PresentationAssets;
using Devilution.Protocol.V1;
using Xunit;

namespace Devilution.Client.Protocol.Tests;

/** OperateShrine shows its message to the player who used the shrine; Spooky and Tainted have a second one for the others. */
public sealed class NativeShrineCuesTests
{
    private const uint Local = 1, Other = 2, Shrine = 50;

    private static DialogueEvent Cue(uint source, int message = 15, uint target = Shrine)
        => new() { SourceEntityId = source, TargetEntityId = target, MessageId = message, Text = "text" };

    [Theory]
    [InlineData(15, Local, true)]
    [InlineData(15, Other, false)]
    [InlineData(30, Local, true)] // "Where avarice fails, patience gains reward"
    [InlineData(30, Other, false)]
    [InlineData(31, Other, true)] // "Blessed by a benevolent companion!"
    [InlineData(31, Local, false)]
    [InlineData(38, Local, true)]
    [InlineData(39, Other, true)] // "Generosity brings its own rewards"
    [InlineData(39, Local, false)]
    public void OnlyTheNativeAudienceSeesAMessage(int message, uint source, bool shown)
        => Assert.Equal(shown ? "text" : null, NativeShrineCues.Message(Cue(source, message), Local));

    [Theory]
    [InlineData(59u, true)]
    [InlineData(60u, true)]
    [InlineData(79u, true)] // Goat shrine.
    [InlineData(80u, true)] // Cauldron.
    [InlineData(61u, false)]
    public void OnlyShrineObjectsRaiseCues(uint nativeObject, bool cue)
    {
        var snapshot = new Snapshot { Objects = { new ObjectSnapshot { EntityId = Shrine, NativeObjectId = nativeObject } } };
        Assert.Equal(cue, NativeShrineCues.IsCue(Cue(Local), snapshot));
        Assert.False(NativeShrineCues.IsCue(Cue(Local, target: 51), snapshot));
        Assert.False(NativeShrineCues.IsCue(Cue(Local, message: 40), snapshot));
        Assert.False(NativeShrineCues.IsCue(Cue(Local, message: 11), snapshot));
        Assert.False(NativeShrineCues.IsCue(Cue(Local), null));
    }
}
