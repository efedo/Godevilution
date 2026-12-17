using Devilution.Client.PresentationAssets;
using Devilution.Protocol;
using Devilution.Protocol.V1;
using Xunit;

namespace Devilution.Client.Protocol.Tests;

/** cursor.cpp DisplayTriggerInfo: CheckTrigForce, CheckTown and CheckRportal hover text. */
public sealed class NativeTriggerHoverTests
{
    private static WarpTriggerSnapshot Warp(int x, int y, uint target, bool available = true, uint id = 1)
        => new() { WarpId = id, TriggerX = x, TriggerY = y, TargetLevelId = target, Available = available };

    private static string? Hover(uint level, uint piece, WarpTriggerSnapshot[] triggers, int x = 10, int y = 10,
        NativeTownPortalSite[]? portals = null)
        => NativeTriggerHover.Resolve(level, (px, py) => px == x && py == y ? piece : 0, triggers, portals ?? [], x, y)?.Text;

    [Fact]
    public void CathedralStairsNameTheNextAndPreviousLevel()
    {
        WarpTriggerSnapshot[] stairs = [Warp(40, 40, 0), Warp(50, 50, 2)];
        Assert.Equal("Up to town", Hover(1, 128, stairs));
        Assert.Equal("Down to level 2", Hover(1, 114, stairs));
        WarpTriggerSnapshot[] level3 = [Warp(40, 40, 2), Warp(50, 50, 4)];
        Assert.Equal("Up to level 2", Hover(3, 126, level3));
        Assert.Equal("Down to level 4", Hover(3, 105, level3));
        // No trigger of that kind: trigflag stays false and the info box is cleared.
        Assert.Null(Hover(3, 105, [Warp(40, 40, 2)]));
        Assert.Null(Hover(3, 105, [Warp(40, 40, 2), Warp(50, 50, 4, available: false)]));
        Assert.Null(Hover(3, 1, level3));
    }

    [Fact]
    public void CatacombsAndCavesUpStairsAndTownWarpsMustBeNearTheirTrigger()
    {
        Assert.Equal("Up to level 5", Hover(6, 265, [Warp(12, 13, 5)]));
        Assert.Null(Hover(6, 265, [Warp(14, 10, 5)]));
        Assert.Equal("Down to level 7", Hover(6, 270, [Warp(70, 70, 7)]));
        Assert.Equal("Up to town", Hover(5, 558, [Warp(9, 9, 0)]));
        Assert.Null(Hover(6, 558, [Warp(9, 9, 0)]));
        Assert.Equal("Up to level 8", Hover(9, 170, [Warp(10, 10, 8)]));
        Assert.Equal("Up to town", Hover(9, 548, [Warp(11, 11, 0)]));
        // L3 down stairs also match one and two tiles east of the cursor.
        Assert.Equal("Down to level 11", NativeTriggerHover.Resolve(10, (x, y) => x == 12 && y == 10 ? 167u : 0u,
            [Warp(70, 70, 11)], [], 10, 10)?.Text);
    }

    [Fact]
    public void HellStairsWarpAndPentagram()
    {
        Assert.Equal("Up to level 12", Hover(13, 82, [Warp(10, 10, 12)]));
        Assert.Equal("Down to level 14", Hover(13, 119, [Warp(10, 10, 14)]));
        Assert.Equal("Up to town", Hover(13, 421, [Warp(12, 12, 0)]));
        Assert.Equal("Down to Diablo", Hover(15, 360, [Warp(30, 30, 16)]));
        Assert.Null(Hover(14, 360, [Warp(30, 30, 15)]));
    }

    [Fact]
    public void TownStairsAndOpenWarps()
    {
        Assert.Equal("Down to dungeon", Hover(0, 715, []));
        Assert.Null(Hover(0, 1170, []));
        Assert.Equal("Down to catacombs", Hover(0, 1170, [Warp(49, 21, 5)]));
        Assert.Null(Hover(0, 1170, [Warp(49, 21, 5, available: false)]));
        Assert.Equal("Down to caves", Hover(0, 1210, [Warp(17, 69, 9)]));
        Assert.Equal("Down to hell", Hover(0, 1239, [Warp(41, 80, 13)]));
    }

    [Fact]
    public void QuestEntrancesAndSetLevelExits()
    {
        var tomb = Warp(30, 30, NativeSetLevelPresentation.LeoricLevelId);
        Assert.Equal("To King Leoric's Tomb", Hover(3, 1, [tomb], 28, 28));
        Assert.Equal("To King Leoric's Tomb", Hover(3, 1, [tomb], 29, 30));
        Assert.Null(Hover(3, 1, [tomb], 31, 30));
        Assert.Equal("To The Chamber of Bone", Hover(6, 1, [Warp(5, 5, NativeSetLevelPresentation.BoneChamberLevelId)], 5, 5));
        Assert.Equal("To A Dark Passage", Hover(2, 1, [Warp(5, 5, NativeSetLevelPresentation.PoisonedWaterLevelId)], 4, 5));
        // Stairs win over a quest entrance, as ForceQuests runs only when no stair matched.
        Assert.Equal("Down to level 4", Hover(3, 114, [tomb, Warp(50, 50, 4)], 30, 30));
        Assert.Equal("Back to Level 3", Hover(NativeSetLevelPresentation.LeoricLevelId, 128, [Warp(83, 45, 3)]));
        Assert.Equal("Back to Level 6", Hover(NativeSetLevelPresentation.BoneChamberLevelId, 268, [Warp(70, 39, 6)]));
        Assert.Equal("Back to Level 2", Hover(NativeSetLevelPresentation.PoisonedWaterLevelId, 161, [Warp(30, 83, 2)]));
        Assert.Null(Hover(NativeSetLevelPresentation.LeoricLevelId, 114, [Warp(83, 45, 3)]));
    }

    [Fact]
    public void PortalsOverrideTheTriggerText()
    {
        var text = NativeTriggerHover.Resolve(0, (_, _) => 715, [], [new(11, 11, "Aidan")], 10, 10);
        Assert.Equal("Town Portal", text!.Title);
        Assert.Equal(["from Aidan"], text.Lines);
        var altar = Warp(20, 20, NativeSetLevelPresentation.BetrayerLevelId, id: NativeSetLevelPresentation.BetrayerEntrance);
        Assert.Equal("Portal to\nThe Unholy Altar", Hover(15, 1, [altar], 19, 19));
        var back = Warp(20, 20, 15, id: NativeSetLevelPresentation.BetrayerReturn);
        Assert.Equal("Portal to\nlevel 15", Hover(NativeSetLevelPresentation.BetrayerLevelId, 1, [back], 20, 20));
        // The Betrayer's return is a red portal, not stairs to level 15.
        Assert.Null(Hover(NativeSetLevelPresentation.BetrayerLevelId, 1, [back], 25, 25));
    }
}
