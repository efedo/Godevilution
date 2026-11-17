using Devilution.Client.Acceptance;
using Devilution.Client.Protocol;
using Devilution.Protocol.V1;
using Xunit;

namespace Devilution.Client.Protocol.Tests;

public sealed class NativeCavesJourneyPolicyTests
{
    [Theory] [InlineData(8U, 49, 22, true)] [InlineData(12U, 18, 69, true)]
    [InlineData(16U, 41, 81, true)] [InlineData(16U, 18, 69, false)]
    [InlineData(12U, 49, 22, false)] [InlineData(8U, 18, 69, false)]
    public void TownWarpEvidenceUsesTheNativeArrivalForTheTargetFamily(uint target, int x, int y, bool valid)
        => Assert.Equal(valid, Record.Exception(() => NativeDepthResumeEvidence.VerifyReturnWarp(target, true, x, y)) is null);
    [Theory] [InlineData(8U, "catacombs")] [InlineData(9U, "caves")] [InlineData(12U, "caves")] [InlineData(13U, "hell")] [InlineData(16U, "hell")]
    public void DrawEvidenceExpectsTheReceivingFloorsNativeFamily(uint level, string location)
        => Assert.Equal(location, NativeDepthResumeEvidence.ExpectedSceneLocation(level));
    [Theory] [InlineData(false, 8U)] [InlineData(true, 16U)]
    public void CavesIsAnExplicitJourneyOption(bool caves, uint maximum)
        => Assert.Equal(maximum, NativeDepthResumeEvidence.MaximumJourneyDepth(caves));
    [Theory] [InlineData(8U, 5U)] [InlineData(9U, 9U)] [InlineData(12U, 9U)] [InlineData(13U, 13U)] [InlineData(16U, 13U)]
    public void JourneyAndResumeChooseTheSameReturnWarp(uint target, uint warp)
        => Assert.Equal(warp, NativeDepthResumeEvidence.ReturnWarpDepth(target));
    [Theory] [InlineData(false, true, 8U, 1U, true)] [InlineData(false, true, 9U, 1U, false)]
    [InlineData(true, false, 12U, 1U, false)] [InlineData(true, true, 12U, 13U, false)]
    [InlineData(true, true, 12U, 1U, true)] [InlineData(true, true, 13U, 1U, true)] [InlineData(true, true, 16U, 1U, true)] [InlineData(true, true, 17U, 1U, false)]
    public void InvalidOrImplicitCavesTargetsAreRefused(bool caves, bool allClass, uint target, uint first, bool valid)
    {
        var failure = Record.Exception(() => NativeDepthResumeEvidence.VerifyCavesOption(caves, allClass, target, first));
        Assert.Equal(valid, failure is null);
    }
    [Fact]
    public void CavesDoorFiringKeepsItsTriggerAndFreshOpeningProvenance()
    {
        var snapshot = new Snapshot { Tick = 100 };
        snapshot.Objects.Add(new ObjectSnapshot { EntityId = 10, LevelId = 9, NativeObjectId = 74 });
        snapshot.Objects.Add(new ObjectSnapshot { EntityId = 11, LevelId = 9, NativeObjectId = 53 });
        var opening = new NativeCatacombsDoorTrapObservation.Opening(snapshot, 10);
        snapshot.Tick = 103; snapshot.Objects[0].MissilePassable = true;
        snapshot.Objects[1].NativeTrapFiredTriggerEntityId = 10; snapshot.Objects[1].NativeTrapFiredTick = 102;
        var firing = opening.Find(snapshot, 101, 110);
        Assert.Equal((9U, 10U, 11U, 102UL), (firing!.Level, firing.DoorEntity, firing.TrapEntity, firing.Tick));
        snapshot.Objects[1].LevelId = 8;
        Assert.Null(opening.Find(snapshot, 101, 110));
    }
    [Theory] [InlineData(74U)] [InlineData(75U)]
    public void CavesDoorsAreSelectableIncludingTheirRogueTrapView(uint type)
    {
        var door = new ObjectSnapshot { EntityId = 10, NativeObjectId = type, LevelId = 9, PositionX = 30, PositionY = 31,
            PresentationKind = Devilution.Protocol.V1.ObjectPresentationKind.Generic };
        Assert.True(AuthoritativeObjectSelector.HasAuthoritativeInteraction(door));
        door.NativeTrapInteractable = true; door.TrapArmed = true; door.PresentationKind = Devilution.Protocol.V1.ObjectPresentationKind.Trap;
        Assert.True(AuthoritativeObjectSelector.IsValidNativeTrapInteraction(door));
        door.NativeChestInteractable = true;
        Assert.False(AuthoritativeObjectSelector.IsValidNativeTrapInteraction(door));
    }
}
