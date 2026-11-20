using Godot;

namespace Devilution.Client.Acceptance;

public partial class SessionAcceptance
{
    private static uint NativeWarriorFirstFloor => NativeDepthJourneySection.StartDepth(
        System.Environment.GetEnvironmentVariable("GODEVILUTION_NATIVE_DEPTH_SECTION"));

    private sealed record NativeSectionEntry(uint From, uint Target, bool EntranceAvailable, ulong Sequence);

    private async Task<NativeSectionEntry> EnterNativeWarriorSectionAsync(Main main, string directory, bool flee = false)
    {
        var start = NativeWarriorFirstFloor;
        var from = main.ObservedSnapshot!.Players.Single().LevelId;
        var available = NativeWarriorTownWarpOpen(main, start);
        await NativeTownWarpJourney.EnterSectionAsync(start,
            () => ObserveNativeWarriorTownWarp(main, start),
            level => TravelNativeWarriorAsync(main, directory, level, flee));
        return new(from, start, available, main.ObservedLastQueuedSequence);
    }

    /** Restock and retained revisits use the section's Town entrance, never another family's floors. */
    private async Task ReturnNativeWarriorSectionToTownAsync(Main main, string directory, Action? retained = null, bool flee = false)
    {
        var level = main.ObservedSnapshot!.Players.Single().LevelId;
        for (var transitions = 0; level != 0 && transitions < 5; transitions++) {
            Require(level >= NativeWarriorFirstFloor && level <= NativeWarriorFirstFloor + 3,
                $"The section return left its own floors: L{level}.");
            var destination = level == NativeWarriorFirstFloor ? 0 : level - 1;
            await TravelNativeWarriorAsync(main, directory, destination, flee);
            retained?.Invoke();
            level = main.ObservedSnapshot!.Players.Single().LevelId;
        }
        Require(level == 0, "The section return did not reach Town within five transitions.");
    }

    private async Task ReturnNativeWarriorToSectionFloorAsync(Main main, string directory, uint destination, bool flee = false)
    {
        await EnterNativeWarriorSectionAsync(main, directory, flee);
        for (var down = NativeWarriorFirstFloor + 1; down <= destination; down++)
            await TravelNativeWarriorAsync(main, directory, down, flee);
    }

    private async Task RegroupNativeShallowWarriorAsync(Main main, string directory, uint depth, string reason)
    {
        using var escape = nativeCavesCombatRecovery.BeginEscape(true);
        GD.Print($"Native Warrior regrouping from L{depth}: {reason}");
        var returnedByPortal = await RestockViaNativeTownPortalAsync(main);
        if (!returnedByPortal) {
            await ReturnNativeWarriorSectionToTownAsync(main, directory, flee: true);
            await VisitNativeWarriorTownAsync(main);
        }
        Require(NativeHealingSupply(main.ObservedSnapshot!.Players.Single()) > NativeWarriorPotionReserveOn(depth),
            $"Town could not replenish the Warrior's L{depth} healing reserve.");
        if (!returnedByPortal)
            await ReturnNativeWarriorToSectionFloorAsync(main, directory, depth, flee: true);
    }

    private async Task WithNativeObjectRecoveryAsync(Main main, string directory, Func<Task> approach)
    {
        using var objective = nativeJourneySafety.ProtectShallowReserve();
        for (var retreats = 0; ; retreats++) {
            try {
                await approach();
                return;
            } catch (NativeWarriorRetreatException retreat) when (retreats < NativeWarriorRetreats
                && main.ObservedSnapshot!.Players.Single().LevelId is > 0 and < 9) {
                await RegroupNativeShallowWarriorAsync(main, directory, main.ObservedSnapshot!.Players.Single().LevelId,
                    retreat.Message);
            }
        }
    }
}
