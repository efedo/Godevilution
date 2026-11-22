using Devilution.Data;
using Devilution.Shared;

namespace Devilution.Diablo;

/** Private setup speech durations in native 20 Hz updates. */
public sealed record AuthoritativeHellQuestSpeech(int WarlordTicks, int LachdananTicks)
{
    public static AuthoritativeHellQuestSpeech Read(TsvTable table)
    {
        var row = table.Rows.Single();
        var warlord = row.RequiredInt32("warlord_ticks");
        var lachdanan = row.RequiredInt32("lachdanan_ticks");
        if (warlord is < 1 or > NativeCompatibilityLimits.MaximumNativeMonsterAiTimerTicks
            || lachdanan is < 1 or > NativeCompatibilityLimits.MaximumNativeMonsterAiTimerTicks)
            throw new InvalidDataException("Native Hell speech duration exceeds the supported dialogue timer.");
        return new(warlord, lachdanan);
    }
}

public static class AuthoritativeHellQuests
{
    internal const uint Warlord = 3012, Lachdanan = 3005;
    internal const int WarlordUnique = 8, LachdananUnique = 7, WarlordType = 95, LachdananType = 96;
    internal const int SteelTome = 88, GoldenElixir = 15, VeilOfSteel = 14, VeilUnique = 6;
    internal const uint GoldenElixirStableId = 2137, VeilStableId = 117;

    // quests.hpp QS_WARLORD and QS_VEIL; the variables use the native values.
    internal const int TomeRead = 1, WarlordTalking = 2, WarlordAttacking = 3;
    internal const int EarlyReturn = 1, VeilSpawned = 2;
    internal const int WarlordTaunt = 110, LachdananRequest = 81, LachdananReminder = 82, LachdananThanks = 83;

    public static bool IsSideQuestUnique(uint depth, int uniqueId)
        => (depth, uniqueId) is (13, WarlordUnique) or (14, LachdananUnique);

    internal static string UniqueIdentity(int id) => $"native-hell-unique-{id:D3}";
    internal static bool HasWarlord(AuthoritativeNativeCampaign? campaign, int depth)
        => depth == 13 && campaign?.HellQuestSpeech is not null && campaign.IsSelected(Warlord);
    internal static bool HasLachdanan(AuthoritativeNativeCampaign? campaign, int depth)
        => depth == 14 && campaign?.HellQuestSpeech is not null && campaign.IsSelected(Lachdanan);
    internal static int TomeMessage(uint classId) => classId switch { 1 => 246, 2 => 242, _ => 238 };

    internal static bool IsElixir(AuthoritativeItemState state)
        => state.ItemIndex == GoldenElixir && state.StableItemId == GoldenElixirStableId;
}
