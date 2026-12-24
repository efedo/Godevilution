using System.Globalization;
using Devilution.Protocol;
using Devilution.Protocol.V1;

namespace Devilution.Client.PresentationAssets;

/** A town portal endpoint on the current level and its owner's name (cursor.cpp CheckTown). */
internal readonly record struct NativeTownPortalSite(int X, int Y, string Owner);

/** The trigger text and the tile native moves cursPosition to, which a click then walks to. */
internal sealed record NativeTriggerTarget(NativeInfoBoxText Text, int X, int Y);

/**
 * cursor.cpp DisplayTriggerInfo: triggers.cpp CheckTrigForce (stairs, town warps and ForceQuests entrances by the
 * d-piece under the cursor), then CheckTown and CheckRportal, each overriding the previous text and cursPosition.
 * Hellfire's Hive and Crypt and the arenas are not ported.
 */
internal static class NativeTriggerHover
{
    internal static readonly ushort[] TownDownList = [715, 714, 718, 719, 720, 722, 723, 724, 725, 726];
    internal static readonly ushort[] TownWarp1List = [1170, 1171, 1172, 1173, 1174, 1175, 1176, 1177, 1178, 1180, 1182, 1184];
    internal static readonly ushort[] L1UpList = [126, 128, 129, 130, 131, 132, 134, 136, 137, 138, 139];
    internal static readonly ushort[] L1DownList = [105, 106, 107, 108, 109, 111, 113, 114, 117];
    internal static readonly ushort[] L2UpList = [265, 266];
    internal static readonly ushort[] L2DownList = [268, 269, 270, 271];
    internal static readonly ushort[] L2TWarpUpList = [557, 558];
    internal static readonly ushort[] L3UpList = [169, 170, 171, 172, 173, 174, 175, 176, 177, 178, 179, 180, 181, 182];
    internal static readonly ushort[] L3DownList = [161, 162, 163, 164, 165, 166, 167, 168];
    internal static readonly ushort[] L3TWarpUpList = [181, 547, 548, 549, 550, 551, 552, 553, 554, 555, 556, 557, 558, 559];
    internal static readonly ushort[] L4UpList = [81, 82, 89];
    internal static readonly ushort[] L4DownList = [119, 129, 130, 131, 132];
    internal static readonly ushort[] L4TWarpUpList = [420, 421, 428];
    internal static readonly ushort[] L4PentaList = [.. Enumerable.Range(352, 32).Select(piece => (ushort)piece)];
    // ForceTownTrig's caves and hell ranges.
    private const int TownCavesFirst = 1198, TownCavesLast = 1219, TownHellFirst = 1239, TownHellLast = 1254;

    /** EntranceBoundaryContains: the entrance and six tiles north and west of it. */
    internal static bool EntranceBoundaryContains(int entranceX, int entranceY, int x, int y)
    {
        ReadOnlySpan<(int X, int Y)> offsets = [(0, 0), (-1, 0), (0, -1), (-1, -1), (-2, -1), (-1, -2), (-2, -2)];
        foreach (var (dx, dy) in offsets)
            if (entranceX + dx == x && entranceY + dy == y) return true;
        return false;
    }

    /**
     * The trigger text under tile (x, y), or null. pieceAt answers the d-piece of any tile (null outside the level);
     * triggers are the level's warp triggers, which exist only while their warp is open.
     */
    internal static NativeInfoBoxText? Resolve(uint levelId, Func<int, int, uint?> pieceAt,
        IReadOnlyList<WarpTriggerSnapshot> triggers, IEnumerable<NativeTownPortalSite> townPortals, int x, int y)
        => ResolveTarget(levelId, pieceAt, triggers, townPortals, x, y)?.Text;

    /** Resolve with the tile native leaves in cursPosition: the trigger, portal or quest entrance. */
    internal static NativeTriggerTarget? ResolveTarget(uint levelId, Func<int, int, uint?> pieceAt,
        IReadOnlyList<WarpTriggerSnapshot> triggers, IEnumerable<NativeTownPortalSite> townPortals, int x, int y)
    {
        var open = triggers.Where(trigger => trigger.Available).ToArray();
        var target = CheckTrigForce(levelId, pieceAt, open, x, y);
        // CheckTown and CheckRportal test the boundary against the cursor tile, before any snap.
        foreach (var portal in townPortals)
            if (EntranceBoundaryContains(portal.X, portal.Y, x, y))
                target = new(NativeInfoBoxText.Of("Town Portal", NativeUiFlags.ColorWhite, Format("from {0}", portal.Owner)),
                    portal.X, portal.Y);
        foreach (var trigger in open)
            if (NativeSetLevelPresentation.IsBetrayerPortal(trigger.WarpId)
                && EntranceBoundaryContains(trigger.TriggerX, trigger.TriggerY, x, y))
                target = new(NativeInfoBoxText.Of("Portal to", NativeUiFlags.ColorWhite,
                    NativeSetLevelPresentation.IsSetLevel(levelId) ? "level 15" : "The Unholy Altar"),
                    (int)trigger.TriggerX, (int)trigger.TriggerY);
        return target;
    }

    private static NativeTriggerTarget? CheckTrigForce(uint levelId, Func<int, int, uint?> pieceAt,
        IReadOnlyList<WarpTriggerSnapshot> triggers, int x, int y)
    {
        var piece = pieceAt(x, y);
        Hit? hit = levelId switch {
            NativeSetLevelPresentation.LeoricLevelId => BackTo(piece, L1UpList, triggers),
            NativeSetLevelPresentation.BoneChamberLevelId => BackTo(piece, L2DownList, triggers),
            NativeSetLevelPresentation.PoisonedWaterLevelId => BackTo(piece, L3DownList, triggers),
            0 => TownTrig(piece, triggers),
            >= 1 and <= 4 => L1Trig((int)levelId, piece, triggers),
            >= 5 and <= 8 => L2Trig((int)levelId, piece, triggers, x, y),
            >= 9 and <= 12 => L3Trig((int)levelId, piece, pieceAt(x + 1, y), pieceAt(x + 2, y), triggers, x, y),
            >= 13 and <= 16 => L4Trig((int)levelId, piece, triggers, x, y),
            _ => null,
        };
        if (hit is null && levelId is >= 1 and <= 16) hit = ForceQuests(triggers, x, y);
        return hit is { } found ? new(NativeInfoBoxText.Of(found.Text), found.X, found.Y) : null;
    }

    private readonly record struct Hit(string Text, int X, int Y);

    private static Hit? At(string text, WarpTriggerSnapshot? trigger)
        => trigger is null ? null : new Hit(text, (int)trigger.TriggerX, (int)trigger.TriggerY);

    /** ForceTownTrig moves cursPosition to the fixed tile in front of each entrance. */
    private static Hit? TownTrig(uint? piece, IReadOnlyList<WarpTriggerSnapshot> triggers)
    {
        if (Contains(TownDownList, piece)) return new("Down to dungeon", 25, 29);
        if (WarpOpen(triggers, 5) && Contains(TownWarp1List, piece)) return new("Down to catacombs", 49, 21);
        if (WarpOpen(triggers, 9) && piece is >= TownCavesFirst and <= TownCavesLast) return new("Down to caves", 17, 69);
        if (WarpOpen(triggers, 13) && piece is >= TownHellFirst and <= TownHellLast) return new("Down to hell", 41, 80);
        return null;
    }

    private static Hit? L1Trig(int level, uint? piece, IReadOnlyList<WarpTriggerSnapshot> triggers)
    {
        if (Contains(L1UpList, piece) && Previous(triggers, level).FirstOrDefault() is { } up)
            return At(level > 1 ? UpTo(level) : "Up to town", up);
        if (Contains(L1DownList, piece)) return At(DownTo(level), Next(triggers, level).FirstOrDefault());
        return null;
    }

    private static Hit? L2Trig(int level, uint? piece, IReadOnlyList<WarpTriggerSnapshot> triggers, int x, int y)
    {
        if (Contains(L2UpList, piece) && Near(Previous(triggers, level), x, y) is { } up) return At(UpTo(level), up);
        if (Contains(L2DownList, piece) && Next(triggers, level).FirstOrDefault() is { } down) return At(DownTo(level), down);
        if (level == 5 && Contains(L2TWarpUpList, piece) && Near(TownWarp(triggers), x, y) is { } town) return At("Up to town", town);
        return null;
    }

    private static Hit? L3Trig(int level, uint? piece, uint? east1, uint? east2, IReadOnlyList<WarpTriggerSnapshot> triggers,
        int x, int y)
    {
        if (Contains(L3UpList, piece) && Near(Previous(triggers, level), x, y) is { } up) return At(UpTo(level), up);
        if ((Contains(L3DownList, piece) || Contains(L3DownList, east1) || Contains(L3DownList, east2))
            && Next(triggers, level).FirstOrDefault() is { } down)
            return At(DownTo(level), down);
        if (level == 9 && Contains(L3TWarpUpList, piece) && Near(TownWarp(triggers), x, y) is { } town) return At("Up to town", town);
        return null;
    }

    private static Hit? L4Trig(int level, uint? piece, IReadOnlyList<WarpTriggerSnapshot> triggers, int x, int y)
    {
        if (Contains(L4UpList, piece) && Previous(triggers, level).FirstOrDefault() is { } up) return At(UpTo(level), up);
        if (Contains(L4DownList, piece) && Next(triggers, level).FirstOrDefault() is { } down) return At(DownTo(level), down);
        if (level == 13 && Contains(L4TWarpUpList, piece) && Near(TownWarp(triggers), x, y) is { } town) return At("Up to town", town);
        if (level == 15 && Contains(L4PentaList, piece) && Next(triggers, level).FirstOrDefault() is { } diablo)
            return At("Down to Diablo", diablo);
        return null;
    }

    /** ForceSKingTrig, ForceSChambTrig and ForcePWaterTrig: Quests[]._qlevel is the return trigger's level. */
    private static Hit? BackTo(uint? piece, ushort[] list, IReadOnlyList<WarpTriggerSnapshot> triggers)
        => Contains(list, piece) && triggers.FirstOrDefault(trigger => trigger.TargetLevelId is >= 1 and <= 16) is { } back
            ? At(Format("Back to Level {0}", back.TargetLevelId), back) : null;

    /** ForceQuests: QuestTriggerNames by set level; the Betrayer's entrance is a red portal instead. */
    private static Hit? ForceQuests(IReadOnlyList<WarpTriggerSnapshot> triggers, int x, int y)
    {
        foreach (var trigger in triggers) {
            var name = trigger.TargetLevelId switch {
                NativeSetLevelPresentation.LeoricLevelId => "King Leoric's Tomb",
                NativeSetLevelPresentation.BoneChamberLevelId => "The Chamber of Bone",
                NativeSetLevelPresentation.PoisonedWaterLevelId => "A Dark Passage",
                _ => null,
            };
            if (name is not null && EntranceBoundaryContains(trigger.TriggerX, trigger.TriggerY, x, y))
                return At(Format("To {0}", name), trigger);
        }
        return null;
    }

    private static bool Contains(ushort[] list, uint? piece) => piece is { } value && value <= ushort.MaxValue && Array.IndexOf(list, (ushort)value) >= 0;
    private static bool WarpOpen(IReadOnlyList<WarpTriggerSnapshot> triggers, uint target) => triggers.Any(trigger => trigger.TargetLevelId == target);
    private static IEnumerable<WarpTriggerSnapshot> Previous(IReadOnlyList<WarpTriggerSnapshot> triggers, int level)
        => triggers.Where(trigger => trigger.TargetLevelId == level - 1 && !NativeSetLevelPresentation.IsBetrayerPortal(trigger.WarpId));
    private static IEnumerable<WarpTriggerSnapshot> Next(IReadOnlyList<WarpTriggerSnapshot> triggers, int level)
        => triggers.Where(trigger => trigger.TargetLevelId == level + 1 && !NativeSetLevelPresentation.IsBetrayerPortal(trigger.WarpId));
    private static IEnumerable<WarpTriggerSnapshot> TownWarp(IReadOnlyList<WarpTriggerSnapshot> triggers)
        => triggers.Where(trigger => trigger.TargetLevelId == 0);
    /** L2-L4 stairs and warps: the trigger must lie within three tiles of the cursor. */
    private static WarpTriggerSnapshot? Near(IEnumerable<WarpTriggerSnapshot> triggers, int x, int y)
        => triggers.FirstOrDefault(trigger => Math.Abs(trigger.TriggerX - x) < 4 && Math.Abs(trigger.TriggerY - y) < 4);
    private static string UpTo(int level) => Format("Up to level {0}", level - 1);
    private static string DownTo(int level) => Format("Down to level {0}", level + 1);
    private static string Format(string format, object value) => string.Format(CultureInfo.InvariantCulture, format, value);
}
