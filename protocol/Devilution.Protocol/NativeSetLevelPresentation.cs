#if DEVILUTION_DOMAIN
namespace Devilution.Domain;
#else
namespace Devilution.Protocol;
#endif

public static class NativeSetLevelPresentation
{
    public const uint LeoricLevelId = 0x8000_0003;
    public const uint BoneChamberLevelId = 0x8000_0005;
    public const uint PoisonedWaterLevelId = 0x8000_0009;

    public const uint BetrayerLevelId = 0x8000_000B;
    public const uint BetrayerQuestId = 3016;
    public const uint BetrayerEntrance = 0x4000_010A;
    public const uint BetrayerReturn = BetrayerEntrance + 1;

    public static bool IsSetLevel(uint levelId)
        => levelId is LeoricLevelId or BoneChamberLevelId or PoisonedWaterLevelId or BetrayerLevelId;

    public static bool IsBetrayerPortal(uint id) => id is BetrayerEntrance or BetrayerReturn;

    public static bool BetrayerEntranceAvailable(bool unavailable, bool active, bool completed, int stage)
        => !unavailable && (active || completed) && stage >= 3;

    public static bool Matches(uint levelId, uint renderDepth) => (levelId, renderDepth) switch {
        (LeoricLevelId or BetrayerLevelId, 1) or (BoneChamberLevelId, 5) or (PoisonedWaterLevelId, 9) => true,
        _ => false,
    };

    public static bool IsDoor(uint type) => type is 1 or 2 or 42 or 43 or 74 or 75;
    public static bool CanOperate(uint type, bool activated, uint levelId = 0)
        => IsDoor(type) || !activated && (type is 4 or 5 or 6 or 7 or 28 || type == 25 && levelId == BetrayerLevelId);

#if !DEVILUTION_DOMAIN
    public static bool IsValid(V1.LevelGeometrySnapshot level)
        => level.NativeSetLevel is not { } set || Matches(level.LevelId, set.RenderDepth)
            && (set.PaletteVariant == 2 || level.LevelId == PoisonedWaterLevelId && set.PaletteVariant == 1)
            && level.Width == 112 && level.Height == 112 && level.NativePieceLayer.Count == 112 * 112
            && set.AutomapTiles.Count == 1600 && set.AutomapTiles.All(tile => tile <= byte.MaxValue);

    public static bool IsValid(V1.ObjectSnapshot item, IEnumerable<V1.LevelGeometrySnapshot> geometry)
        => !item.NativeSetLevelInteractable || CanOperate(item.NativeObjectId, item.Activated, item.LevelId)
            && item.CathedralDoor is null && !item.Destroyed
            && geometry.Any(level => level.LevelId == item.LevelId && level.NativeSetLevel is not null);
#endif
}
