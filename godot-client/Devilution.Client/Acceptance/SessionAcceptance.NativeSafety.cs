using Devilution.Protocol.V1;
using Godot;

namespace Devilution.Client.Acceptance;

public partial class SessionAcceptance
{
    private readonly NativeJourneySafety nativeJourneySafety = new();

    private NativeJourneySafety.Decision ObserveNativeJourneySafety(Main main, Snapshot? snapshot = null, int reserve = 0, uint? destination = null, bool adjacentOnly = false)
    {
        snapshot ??= main.ObservedSnapshot!;
        var level = snapshot.Players.Single().LevelId;
        if (nativeWarriorTiming is not null) reserve = Math.Max(reserve, NativeJourneySafety.WarriorReserve(level));
        return nativeJourneySafety.Observe(snapshot, IsNativeProgressionCombatFloor(level),
            nativeCavesCombatRecovery.IsEscaping, reserve, destination, adjacentOnly);
    }

    private void RequireNativeJourneyReserve(Main main, NativeJourneySafety.Decision decision)
    {
        if (decision == NativeJourneySafety.Decision.Restock)
            throw new NativeWarriorRetreatException("Native journey potion reserve reached before another fight or descent; "
                + DescribeNativeWarriorSurroundings(main));
    }

    private bool NativeJourneyNeedsPause(Main main, uint? destination = null)
        => ObserveNativeJourneySafety(main, destination: destination) != NativeJourneySafety.Decision.Continue;

    private async Task CheckNativeJourneySafetyAsync(Main main, int reserve = 0, uint? destination = null, bool adjacentOnly = false)
    {
        var decision = ObserveNativeJourneySafety(main, reserve: reserve, destination: destination, adjacentOnly: adjacentOnly);
        RequireNativeJourneyReserve(main, decision);
        if (decision == NativeJourneySafety.Decision.Continue) {
            await RefillNativeHealingBeltIfSafeAsync(main);
            decision = ObserveNativeJourneySafety(main, reserve: reserve, destination: destination, adjacentOnly: adjacentOnly);
            RequireNativeJourneyReserve(main, decision);
        }
        if (decision != NativeJourneySafety.Decision.Heal) return;
        var sections = (TabContainer)main.FindChild("HudSections", true, false);
        var hud = main.GetChildren().OfType<HudPresentation>().Single();
        await AcceptanceControlLayout.OnPageAsync(() => sections.CurrentTab, page => SelectTab(sections, page),
            () => UseNativeHealingPotionAsync(main), hud.ClearItemSelection);
        // Return the new admitted position/resources to the caller, including a newly reached escape reserve.
        ObserveNativeJourneySafety(main, reserve: reserve, destination: destination, adjacentOnly: adjacentOnly);
    }
}
