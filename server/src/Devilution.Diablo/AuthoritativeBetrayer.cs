using Devilution.Data;
using Devilution.Domain;
using Devilution.Shared;

namespace Devilution.Diablo;

/** Native LazarusAi waits for Fprst3 playback and LazarusGreeting, in original 20 Hz units. */
public sealed record NativeBetrayerTiming(int MovieTicks, int GreetingTicks)
{
    public const string FileName = "betrayer_timing.tsv";

    public static NativeBetrayerTiming Read(TsvTable table)
    {
        var row = table.Rows.Single();
        var movie = row.RequiredInt32("movie_ticks");
        var greeting = row.RequiredInt32("greeting_ticks");
        if (movie is < 1 or > NativeCompatibilityLimits.MaximumNativeMonsterAiTimerTicks
            || greeting is < 1 or > NativeCompatibilityLimits.MaximumNativeMonsterAiTimerTicks)
            throw new InvalidDataException("Invalid private Betrayer movie or speech duration.");
        return new(movie, greeting);
    }
}

public static class AuthoritativeBetrayer
{
    internal const uint QuestId = NativeSetLevelPresentation.BetrayerQuestId, DiabloQuestId = 3006;
    public const int LazarusType = 108, GuardType = 103, Lazarus = 4, RedVex = 5, BlackJade = 6;
    internal const int StaffStand = 95, StaffIndex = 33;
    internal const uint StaffStableId = 34;
    internal const int CainIntroduction = 23, CainCompletion = 25, Greeting = 35;
    internal static bool IsEncounterUnique(int id) => id is Lazarus or RedVex or BlackJade;
    internal static string UniqueIdentity(int id) => $"native-cathedral-unique-{id:D3}";

    internal static AuthoritativeCathedralItemContentBinding StaffBinding(AuthoritativeItemCatalog items,
        AuthoritativeCathedralThemeItemCatalog native, AuthoritativeCathedralNativeItemSidecars sidecars)
    {
        var stable = items.GetRequired(StaffStableId);
        var row = native.Items.Single(value => value.NativeItemIndex == StaffIndex);
        if (stable.NativeItemIndex != StaffIndex || stable.StableSymbol != "lazarus_staff" || row.SpellId != 0 || row.DropRate != 0
            || row.CursorGraphic != 155 || stable.NativeCursorGraphic != 155
            || !sidecars.Footprints.TryGetValue(StaffIndex, out var footprint) || footprint.NativeCursorId != row.CursorGraphic + 12)
            throw new InvalidDataException("Lazarus's staff has no exact native item and cursor binding.");
        return new(StaffIndex, StaffStableId, stable.StableSymbol, footprint.InventoryWidth, footprint.InventoryHeight,
            DiabloItemSpellSourceKind.None, DiabloItemActionKind.None);
    }

    internal static bool IsLairActor(AuthoritativeCombatTarget target, NativeQuestMode mode)
        => target.NativeInitialization?.Binding is { } native && IsEncounterUnique(native.NativeUniqueId)
            && target.LevelId == (mode == NativeQuestMode.Multiplayer ? 15U : NativeSetLevelPresentation.BetrayerLevelId);
}
