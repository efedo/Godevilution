using Devilution.Client.Acceptance;
using Devilution.Protocol.V1;
using Xunit;

namespace Devilution.Client.Protocol.Tests;

public sealed class NativeQuestResumeTests
{
    private const ulong Saved = 639;

    [Fact]
    public void AFreshHostMatchesThroughItsRestoredCursorAlthoughTheNewClientQueuedNothing()
        => Assert.Null(NativeQuestResume.Differences(Fresh(), Saved, Saved,
            [new("level", 0U, 0U), new("position", (57, 71), (57, 71)), new("content", "abc", "abc")]));

    [Fact]
    public void EveryDifferenceIsNamedWithBothValues()
    {
        var changed = NativeQuestResume.Differences(Fresh(), Saved - 1, Saved,
            [new("level", 0U, 0U), new("position", (57, 71), (57, 72)), new("Black Mushroom step", 5, 4)]);
        Assert.NotNull(changed);
        Assert.Contains("position saved=(57, 71), restored=(57, 72)", changed);
        Assert.Contains("Black Mushroom step saved=5, restored=4", changed);
        Assert.Contains("command cursor saved=639, restored=638", changed);
        Assert.DoesNotContain("level saved", changed);
    }

    [Fact]
    public void AnUnresumedSessionOrAnEarlierCommandIsADifference()
    {
        Assert.Contains("restored=none", NativeQuestResume.Differences(Fresh(), null, Saved, []));
        var sent = Fresh() with { LastQueuedSequence = Saved, PendingCount = 1 };
        Assert.Contains("queued=639", NativeQuestResume.Differences(sent, Saved, Saved, []));
    }

    private static AcceptanceCommandBoundary.Observation Fresh()
    {
        var snapshot = new Snapshot { Tick = 12 };
        snapshot.Players.Add(new PlayerSnapshot { EntityId = 1, Life = 64, LifeMaximum = 64, CombatMode = PlayerCombatMode.Stand });
        return new(snapshot, null, 0, 0);
    }
}
