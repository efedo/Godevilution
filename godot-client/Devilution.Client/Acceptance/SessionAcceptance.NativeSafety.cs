using Devilution.Client.Protocol;
using Devilution.Protocol.V1;
using Godot;

namespace Devilution.Client.Acceptance;

public partial class SessionAcceptance
{
    private readonly NativeJourneySafety nativeJourneySafety = new();

    private NativeJourneySafety.Decision ObserveNativeJourneySafety(Main main, Snapshot? snapshot = null, int reserve = 0, uint? destination = null, bool adjacentOnly = false)
    {
        snapshot ??= main.ObservedSnapshot!;
        // Diablo's death ends combat and input; a potion or restock request then could only time out.
        if (snapshot.VictoryTriggered) return NativeJourneySafety.Decision.Continue;
        var level = snapshot.Players.Single().LevelId;
        return nativeJourneySafety.Observe(snapshot, IsNativeProgressionCombatFloor(level),
            nativeCavesCombatRecovery.IsEscaping, reserve, destination, adjacentOnly,
            warriorJourney: NativeJourneySafety.IsWarriorJourney(nativeWarriorTiming is not null, nativeShallowQuest, level));
    }

    private void RequireNativeJourneyReserve(Main main, NativeJourneySafety.Decision decision)
    {
        if (decision == NativeJourneySafety.Decision.Restock)
            throw new NativeWarriorRetreatException("Native journey potion reserve reached before another fight or descent; "
                + DescribeNativeWarriorSurroundings(main));
    }

    private async Task CheckNativeJourneySafetyAsync(Main main, int reserve = 0, uint? destination = null, bool adjacentOnly = false)
    {
        if (main.ObservedSnapshot!.VictoryTriggered) return; // The host refuses belt moves and potions from here on.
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
        await UnlessDiabloDiesAsync(main, () => WithNativeItemPanelAsync(sections, hud, () => UseNativeHealingPotionAsync(main)));
        // Return the new admitted position/resources to the caller, including a newly reached escape reserve.
        ObserveNativeJourneySafety(main, reserve: reserve, destination: destination, adjacentOnly: adjacentOnly);
    }

    /** Diablo's death can overtake a queued potion, swing or restock, which the host then refuses. The refusal may arrive before the victory snapshot. */
    private async Task UnlessDiabloDiesAsync(Main main, Func<Task> action)
    {
        try {
            await action();
        } catch (InvalidOperationException) when (main.ObservedSnapshot is { } snapshot
            && snapshot.Players.Single() is { Life: > 0, LevelId: NativeDiabloPresentation.Level }) {
            for (var frame = 0; frame < 60 && !main.ObservedSnapshot!.VictoryTriggered; frame++) await Frame();
            if (!main.ObservedSnapshot!.VictoryTriggered) throw;
            GD.Print("Diablo died while an action was in progress; the refused action is ignored.");
        }
    }
}
