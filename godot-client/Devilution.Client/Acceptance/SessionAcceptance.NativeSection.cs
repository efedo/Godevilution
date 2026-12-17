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
        // A shallow quest walks from the Cathedral into the Catacombs without a Town entrance between them.
        var lastFloor = nativeShallowQuest ? 8 : NativeWarriorFirstFloor + 3;
        var limit = lastFloor - NativeWarriorFirstFloor + 2;
        for (var transitions = 0; level != 0 && transitions < limit; transitions++) {
            Require(level >= NativeWarriorFirstFloor && level <= lastFloor,
                $"The section return left its own floors: L{level}.");
            var destination = level == NativeWarriorFirstFloor ? 0 : level - 1;
            await TravelNativeWarriorAsync(main, directory, destination, flee);
            retained?.Invoke();
            level = main.ObservedSnapshot!.Players.Single().LevelId;
        }
        Require(level == 0, "The section return did not reach Town within its floor transitions.");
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
        if (await RestockViaNativeTownPortalAsync(main, depth)) return;
        await ReturnNativeWarriorSectionToTownAsync(main, directory, flee: true);
        await VisitNativeWarriorTownAsync(main, depth);
        await ReturnNativeWarriorToSectionFloorAsync(main, directory, depth, flee: true);
    }

    /** One rule for L1-L8 quest approaches and unique fights: restock in Town at the reserve, then try again. */
    private Task WithShallowQuestRecoveryAsync(Main main, Func<Task> objective)
        => nativeShallowQuest && !nativeCavesCombatRecovery.IsEscaping
            && main.ObservedSnapshot!.Players.Single().LevelId is > 0 and <= 8
            ? WithNativeObjectRecoveryAsync(main, System.Environment.GetEnvironmentVariable("GODEVILUTION_ACCEPTANCE_DIRECTORY")!, objective)
            : objective();

    /** Quest boss fights keep the journey's restock path instead of fighting on with an empty belt. */
    private Task WithNativeQuestFightRecoveryAsync(Main main, Func<Task> objective, bool deepRestock = false)
    {
        var level = main.ObservedSnapshot!.Players.Single().LevelId;
        var directory = System.Environment.GetEnvironmentVariable("GODEVILUTION_ACCEPTANCE_DIRECTORY")!;
        return NativeJourneySafety.ForQuestFight(level, nativeShallowQuest, nativeCavesCombatRecovery.IsEscaping, deepRestock) switch {
            NativeJourneySafety.QuestFightRecovery.ShallowRegroup => WithShallowQuestRecoveryAsync(main, objective),
            NativeJourneySafety.QuestFightRecovery.DeepRestock => WithNativeObjectRecoveryAsync(main, directory, objective),
            NativeJourneySafety.QuestFightRecovery.TownPortal => NativeJourneySafety.FinishObjectiveAsync(objective,
                () => main.ObservedSnapshot!.Players.Single() is { Life: > 0 } hero && hero.LevelId == level, async retreat => {
                    GD.Print($"Native quest fight L{level}: {retreat.Message}; leaving by Town Portal to restock.");
                    if (!await RestockViaNativeTownPortalAsync(main))
                        throw new InvalidOperationException($"Native quest fight L{level} needed a Town Portal restock but could not open one: {retreat.Message}");
                }, NativeWarriorRetreats),
            _ => objective(),
        };
    }

    private async Task WithNativeObjectRecoveryAsync(Main main, string directory, Func<Task> approach)
    {
        using var objective = nativeJourneySafety.ProtectShallowReserve();
        await NativeJourneySafety.FinishObjectiveAsync(approach,
            () => main.ObservedSnapshot!.Players.Single() is { LevelId: > 0, Life: > 0 }, async retreat => {
                var level = main.ObservedSnapshot!.Players.Single().LevelId;
                if (!NativeCavesCombatRecovery.SupportsLevel(level)) {
                    await RegroupNativeShallowWarriorAsync(main, directory, level, retreat.Message);
                    return;
                }
                GD.Print($"Native quest objective L{level}: {retreat.Message}; retreating to Town to restock.");
                await CancelNativeCavesRouteAsync(main, guard: null);
                await nativeCavesCombatRecovery.RestockAsync(level,
                    (destination, escaping) => TravelNativeWarriorAsync(main, directory, destination, escaping),
                    () => VisitNativeWarriorTownAsync(main),
                    () => RetreatNativeWarriorToTownAsync(main, directory), () => RestockViaNativeTownPortalAsync(main));
            }, NativeWarriorRetreats);
    }
}
