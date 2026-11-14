#if DEVILUTION_CLIENT_PRESENTATION
namespace Devilution.Client.Protocol;
#else
namespace Devilution.Diablo;
#endif

/** Native tables/misdat.h identifiers; presentation only, never part of simulation state identity. */
public enum NativeMissileGraphic
{
    Arrow = 0,
    Fireball = 1,
    Guardian = 2,
    Lightning = 3,
    FireWall = 4,
    MagmaBallExplosion = 5,
    TownPortal = 6,
    FlashBottom = 7,
    FlashTop = 8,
    ManaShield = 9,
    BloodHit = 10,
    BoneHit = 11,
    MetalHit = 12,
    FireArrow = 13,
    DoomSerpents = 14,
    Golem = 15,
    Spurt = 16,
    ApocalypseBoom = 17,
    StoneCurseShatter = 18,
    BigExplosion = 19,
    Inferno = 20,
    ThinLightning = 21,
    BloodStar = 22,
    BloodStarExplosion = 23,
    MagmaBall = 24,
    Krull = 25,
    ChargedBolt = 26,
    HolyBolt = 27,
    HolyBoltExplosion = 28,
    LightningArrow = 29,
    FireArrowExplosion = 30,
    Acid = 31,
    AcidSplat = 32,
    AcidPuddle = 33,
    Etherealize = 34,
    Elemental = 35,
    Resurrect = 36,
    BoneSpirit = 37,
    RedPortal = 38,
    DiabloApocalypseBoom = 39,
    BloodStarBlue = 40,
    BloodStarBlueExplosion = 41,
    BloodStarYellow = 42,
    BloodStarYellowExplosion = 43,
    BloodStarRed = 44,
    BloodStarRedExplosion = 45,
    HorkSpawn = 46,
    Reflect = 47,
    OrangeFlare = 48,
    BlueFlare = 49,
    RedFlare = 50,
    YellowFlare = 51,
    Rune = 52,
    YellowFlareExplosion = 53,
    BlueFlareExplosion = 54,
    RedFlareExplosion = 55,
    BlueFlare2 = 56,
    OrangeFlareExplosion = 57,
    BlueFlareExplosion2 = 58,
    None = 59,
}

/** Open missile_sprites.tsv metadata shared with the client via the existing presentation-only source-link pattern. */
public sealed class NativeMissileGraphicDefinition(int id, string symbol, string name, int width, int width2, int groups, bool animated, int[] delays, int[] lengths)
{
    public int Id { get; } = id;
    public string Symbol { get; } = symbol;
    public string Name { get; } = name;
    public int Width { get; } = width;
    public int Width2 { get; } = width2;
    public int Groups { get; } = groups;
    public bool Animated { get; } = animated;
    public IReadOnlyList<int> Delays { get; } = Array.AsReadOnly(delays);
    public IReadOnlyList<int> Lengths { get; } = Array.AsReadOnly(lengths);
    private readonly int[] offsets = Offsets(lengths, groups);
    public int Offset(int direction) => offsets[direction];
    private static int[] Offsets(int[] lengths, int groups) { var r = new int[groups]; for (var i = 1; i < groups; i++) r[i] = r[i - 1] + lengths[i - 1]; return r; }
}

public static class NativeMissileGraphics
{
    // tables/misdat.cpp LoadMissileSpriteData. A zero delay advances once per ProcessMissiles tick.
    private static readonly NativeMissileGraphicDefinition[] Definitions = [
        new(0, "Arrow", "arrows", 96, 16, 1, false, [0,0,0,0,0,0,0,0,0,0,0,0,0,0,0,0], [16,16,16,16,16,16,16,16,16,16,16,16,16,16,16,16]),
        new(1, "Fireball", "fireba", 96, 16, 16, true, [0,0,0,0,0,0,0,0,0,0,0,0,0,0,0,0], [14,14,14,14,14,14,14,14,14,14,14,14,14,14,14,14]),
        new(2, "Guardian", "guard", 96, 16, 3, true, [1,1,1,1,1,1,1,1,1,1,1,1,1,1,1,1], [15,14,3,0,0,0,0,0,0,0,0,0,0,0,0,0]),
        new(3, "Lightning", "lghning", 96, 16, 1, true, [0,0,0,0,0,0,0,0,0,0,0,0,0,0,0,0], [8,8,8,8,8,8,8,8,8,8,8,8,8,8,8,8]),
        new(4, "FireWall", "firewal", 128, 32, 2, true, [0,0,0,0,0,0,0,0,0,0,0,0,0,0,0,0], [13,11,0,0,0,0,0,0,0,0,0,0,0,0,0,0]),
        new(5, "MagmaBallExplosion", "magblos", 128, 32, 1, true, [1,1,1,1,1,1,1,1,1,1,1,1,1,1,1,1], [10,10,10,10,10,10,10,10,10,10,10,10,10,10,10,10]),
        new(6, "TownPortal", "portal", 96, 16, 2, true, [0,1,0,0,0,0,0,0,0,0,0,0,0,0,0,0], [16,16,16,16,16,16,16,16,16,16,16,16,16,16,16,16]),
        new(7, "FlashBottom", "bluexfr", 160, 48, 1, true, [0,0,0,0,0,0,0,0,0,0,0,0,0,0,0,0], [19,19,19,19,19,19,19,19,19,19,19,19,19,19,19,19]),
        new(8, "FlashTop", "bluexbk", 160, 48, 1, true, [0,0,0,0,0,0,0,0,0,0,0,0,0,0,0,0], [19,19,19,19,19,19,19,19,19,19,19,19,19,19,19,19]),
        new(9, "ManaShield", "manashld", 96, 16, 1, false, [0,0,0,0,0,0,0,0,0,0,0,0,0,0,0,0], [1,1,1,1,1,1,1,1,1,1,1,1,1,1,1,1]),
        new(10, "BloodHit", "", 96, 16, 4, true, [0,0,0,0,0,0,0,0,0,0,0,0,0,0,0,0], [15,15,15,15,15,15,15,15,15,15,15,15,15,15,15,15]),
        new(11, "BoneHit", "", 128, 32, 3, true, [2,2,2,2,2,2,2,2,2,2,2,2,2,2,2,2], [8,8,8,8,8,8,8,8,8,8,8,8,8,8,8,8]),
        new(12, "MetalHit", "", 96, 16, 3, true, [2,2,2,2,2,2,2,2,2,2,2,2,2,2,2,2], [10,10,10,10,10,10,10,10,10,10,10,10,10,10,10,10]),
        new(13, "FireArrow", "farrow", 96, 16, 16, true, [0,0,0,0,0,0,0,0,0,0,0,0,0,0,0,0], [4,4,4,4,4,4,4,4,4,4,4,4,4,4,4,4]),
        new(14, "DoomSerpents", "doom", 96, 16, 9, true, [1,1,1,1,1,1,1,1,1,1,1,1,1,1,1,1], [15,15,15,15,15,15,15,15,15,15,15,15,15,15,15,15]),
        new(15, "Golem", "", 0, 0, 1, true, [0,0,0,0,0,0,0,0,0,0,0,0,0,0,0,0], [0,0,0,0,0,0,0,0,0,0,0,0,0,0,0,0]),
        new(16, "Spurt", "", 128, 32, 2, true, [2,2,2,2,2,2,2,2,2,2,2,2,2,2,2,2], [8,8,8,8,8,8,8,8,8,8,8,8,8,8,8,8]),
        new(17, "ApocalypseBoom", "newexp", 96, 16, 1, true, [1,1,1,1,1,1,1,1,1,1,1,1,1,1,1,1], [15,15,15,15,15,15,15,15,15,15,15,15,15,15,15,15]),
        new(18, "StoneCurseShatter", "shatter1", 128, 32, 1, true, [1,1,1,1,1,1,1,1,1,1,1,1,1,1,1,1], [12,12,12,12,12,12,12,12,12,12,12,12,12,12,12,12]),
        new(19, "BigExplosion", "bigexp", 160, 48, 1, true, [0,0,0,0,0,0,0,0,0,0,0,0,0,0,0,0], [15,15,15,15,15,15,15,15,15,15,15,15,15,15,15,15]),
        new(20, "Inferno", "inferno", 96, 16, 1, true, [0,0,0,0,0,0,0,0,0,0,0,0,0,0,0,0], [20,20,20,20,20,20,20,20,20,20,20,20,20,20,20,20]),
        new(21, "ThinLightning", "thinlght", 96, 16, 1, true, [0,0,0,0,0,0,0,0,0,0,0,0,0,0,0,0], [8,8,8,8,8,8,8,8,8,8,8,8,8,8,8,8]),
        new(22, "BloodStar", "flare", 128, 32, 1, true, [0,0,0,0,0,0,0,0,0,0,0,0,0,0,0,0], [16,16,16,16,16,16,16,16,16,16,16,16,16,16,16,16]),
        new(23, "BloodStarExplosion", "flareexp", 128, 32, 1, true, [0,0,0,0,0,0,0,0,0,0,0,0,0,0,0,0], [7,7,7,7,7,7,7,7,7,7,7,7,7,7,7,7]),
        new(24, "MagmaBall", "magball", 128, 32, 8, true, [1,1,1,1,1,1,1,1,1,1,1,1,1,1,1,1], [16,16,16,16,16,16,16,16,16,16,16,16,16,16,16,16]),
        new(25, "Krull", "krull", 96, 16, 1, true, [0,0,0,0,0,0,0,0,0,0,0,0,0,0,0,0], [14,14,14,14,14,14,14,14,14,14,14,14,14,14,14,14]),
        new(26, "ChargedBolt", "miniltng", 64, 0, 1, true, [1,1,1,1,1,1,1,1,1,1,1,1,1,1,1,1], [8,8,8,8,8,8,8,8,8,8,8,8,8,8,8,8]),
        new(27, "HolyBolt", "holy", 96, 16, 16, true, [1,0,0,0,0,0,0,0,0,0,0,0,0,0,0,0], [14,14,14,14,14,14,14,14,14,14,14,14,14,14,14,14]),
        new(28, "HolyBoltExplosion", "holyexpl", 160, 48, 1, true, [0,0,0,0,0,0,0,0,0,0,0,0,0,0,0,0], [8,8,8,8,8,8,8,8,8,8,8,8,8,8,8,8]),
        new(29, "LightningArrow", "larrow", 96, 16, 16, true, [0,0,0,0,0,0,0,0,0,0,0,0,0,0,0,0], [4,4,4,4,4,4,4,4,4,4,4,4,4,4,4,4]),
        new(30, "FireArrowExplosion", "", 64, 0, 1, true, [0,0,0,0,0,0,0,0,0,0,0,0,0,0,0,0], [6,6,6,6,6,6,6,6,6,6,6,6,6,6,6,6]),
        new(31, "Acid", "acidbf", 96, 16, 16, true, [0,0,0,0,0,0,0,0,0,0,0,0,0,0,0,0], [8,8,8,8,8,8,8,8,8,8,8,8,8,8,8,8]),
        new(32, "AcidSplat", "acidspla", 96, 16, 1, true, [0,0,0,0,0,0,0,0,0,0,0,0,0,0,0,0], [8,8,8,8,8,8,8,8,8,8,8,8,8,8,8,8]),
        new(33, "AcidPuddle", "acidpud", 96, 16, 2, true, [0,0,0,0,0,0,0,0,0,0,0,0,0,0,0,0], [9,4,0,0,0,0,0,0,0,0,0,0,0,0,0,0]),
        new(34, "Etherealize", "", 96, 16, 1, true, [0,0,0,0,0,0,0,0,0,0,0,0,0,0,0,0], [1,1,1,1,1,1,1,1,1,1,1,1,1,1,1,1]),
        new(35, "Elemental", "firerun", 96, 16, 8, true, [1,1,1,1,1,1,1,1,1,1,1,1,1,1,1,1], [12,12,12,12,12,12,12,12,12,12,12,12,12,12,12,12]),
        new(36, "Resurrect", "ressur1", 96, 16, 1, true, [0,0,0,0,0,0,0,0,0,0,0,0,0,0,0,0], [16,16,16,16,16,16,16,16,16,16,16,16,16,16,16,16]),
        new(37, "BoneSpirit", "sklball", 96, 16, 9, true, [1,1,1,1,1,1,1,1,1,1,1,1,1,1,1,1], [16,16,16,16,16,16,16,16,8,0,0,0,0,0,0,0]),
        new(38, "RedPortal", "rportal", 96, 16, 2, true, [0,0,0,0,0,0,0,0,0,0,0,0,0,0,0,0], [16,16,16,16,16,16,16,16,16,16,16,16,16,16,16,16]),
        new(39, "DiabloApocalypseBoom", "fireplar", 160, 48, 1, true, [1,1,1,1,1,1,1,1,1,1,1,1,1,1,1,1], [17,17,17,17,17,17,17,17,17,17,17,17,17,17,17,17]),
        new(40, "BloodStarBlue", "scubmisb", 96, 16, 1, true, [0,0,0,0,0,0,0,0,0,0,0,0,0,0,0,0], [16,16,16,16,16,16,16,16,16,16,16,16,16,16,16,16]),
        new(41, "BloodStarBlueExplosion", "scbsexpb", 128, 32, 1, true, [0,0,0,0,0,0,0,0,0,0,0,0,0,0,0,0], [6,6,6,6,6,6,6,6,6,6,6,6,6,6,6,6]),
        new(42, "BloodStarYellow", "scubmisc", 96, 16, 1, true, [0,0,0,0,0,0,0,0,0,0,0,0,0,0,0,0], [16,16,16,16,16,16,16,16,16,16,16,16,16,16,16,16]),
        new(43, "BloodStarYellowExplosion", "scbsexpc", 128, 32, 1, true, [0,0,0,0,0,0,0,0,0,0,0,0,0,0,0,0], [6,6,6,6,6,6,6,6,6,6,6,6,6,6,6,6]),
        new(44, "BloodStarRed", "scubmisd", 96, 16, 1, true, [0,0,0,0,0,0,0,0,0,0,0,0,0,0,0,0], [16,16,16,16,16,16,16,16,16,16,16,16,16,16,16,16]),
        new(45, "BloodStarRedExplosion", "scbsexpd", 128, 32, 1, true, [0,0,0,0,0,0,0,0,0,0,0,0,0,0,0,0], [6,6,6,6,6,6,6,6,6,6,6,6,6,6,6,6]),
    ];
    public static IReadOnlyList<NativeMissileGraphicDefinition> All { get; } = Array.AsReadOnly(Definitions);
    public static bool TryGet(int graphic, out NativeMissileGraphicDefinition definition)
    {
        definition = null!;
        if ((uint)graphic >= Definitions.Length || Definitions[graphic].Name.Length == 0) return false;
        definition = Definitions[graphic]; return true;
    }
    public static bool TryGet(string? name, out NativeMissileGraphicDefinition definition)
    {
        foreach (var d in Definitions) if (d.Symbol == name && d.Name.Length != 0) { definition = d; return true; }
        definition = null!; return false;
    }
    /** missiles.cpp GetDirection16: integer native thresholds, not a screen-space atan2 approximation. */
    public static int Direction16(int startX, int startY, int targetX, int targetY)
    {
        var dx = (long)targetX - startX; var dy = (long)targetY - startY;
        var x = Math.Abs(dx); var y = Math.Abs(dy); var flipY = dx != x; var flipX = dy != y; var median = false;
        if (x > y) { (x, y) = (y, x); median = true; }
        var result = 0;
        if (3 * x <= 2 * y) result = 5 * x < y ? 2 : 1;
        var pivot = 0;
        if (flipY) { result = Flip(result, 2); pivot = Flip(pivot, 2); }
        if (flipX) { result = Flip(result, 14); pivot = Flip(pivot, 14); }
        if (median) result = Flip(result, pivot);
        return result;
    }
    private static int Flip(int value, int pivot) => (2 * pivot + 16 - value) % 16;
    /** engine/math/point.hpp GetDirection: native eight-way sheet order. */
    public static int Direction8(int startX, int startY, int targetX, int targetY)
    {
        var x = (long)targetX - startX; var y = (long)targetY - startY; int result;
        if (x >= 0) {
            if (y >= 0) { if (5 * x <= 2 * y) return 1; result = 0; }
            else { y = -y; if (5 * x <= 2 * y) return 5; result = 6; }
            if (5 * y <= 2 * x) result = 7;
        } else {
            x = -x;
            if (y >= 0) { if (5 * x <= 2 * y) return 1; result = 2; }
            else { y = -y; if (5 * x <= 2 * y) return 5; result = 4; }
            if (5 * y <= 2 * x) result = 3;
        }
        return result;
    }
}
