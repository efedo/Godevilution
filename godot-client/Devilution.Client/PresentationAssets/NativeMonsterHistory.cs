using System.Globalization;
using Devilution.Protocol.V1;

namespace Devilution.Client.PresentationAssets;

/** monsters.cpp PrintMonstHistory: what the player has learned about an ordinary monster type from its deaths. */
internal static class NativeMonsterHistory
{
    internal const int KillsForHitPoints = 30, KillsForResistances = 15;
    internal const int ResistMagic = 1, ResistFire = 2, ResistLightning = 4, ImmuneMagic = 8, ImmuneFire = 16, ImmuneLightning = 32;

    /** monstdat.tsv hitPointsMinimum, hitPointsMaximum, resistance and resistanceHell (without acid), by _monster_id. */
    internal static readonly (int MinimumHitPoints, int MaximumHitPoints, int Resistance, int HellResistance)[] Types = [
        (4, 7, 8, 8), (7, 11, 8, 8), (15, 25, 8, 10), (25, 40, 8, 12), (1, 4, 0, 0), (4, 8, 0, 0),
        (12, 24, 0, 2), (20, 36, 0, 4), (2, 4, 8, 8), (4, 7, 8, 8), (8, 12, 10, 24), (12, 20, 12, 12),
        (2, 5, 0, 0), (5, 9, 0, 0), (16, 24, 0, 2), (24, 36, 0, 4), (3, 6, 0, 2), (12, 24, 0, 4),
        (24, 36, 0, 2), (28, 40, 1, 4), (2, 4, 8, 8), (8, 16, 8, 8), (10, 24, 10, 24), (15, 45, 12, 12),
        (3, 6, 8, 8), (12, 20, 8, 8), (16, 30, 10, 24), (35, 50, 12, 12), (278, 278, 7, 7), (8, 24, 0, 0),
        (30, 45, 0, 0), (35, 50, 1, 8), (40, 60, 3, 10), (160, 200, 6, 49), (30, 45, 0, 0), (40, 55, 1, 8),
        (50, 65, 2, 16), (55, 70, 1, 8), (3, 6, 0, 0), (12, 28, 0, 0), (28, 36, 1, 1), (20, 35, 33, 33),
        (20, 35, 0, 0), (30, 40, 1, 8), (40, 50, 2, 16), (50, 65, 1, 8), (40, 66, 0, 8), (60, 85, 0, 8),
        (80, 110, 1, 12), (100, 150, 17, 24), (140, 140, 14, 56), (320, 320, 6, 49), (60, 80, 0, 2), (100, 125, 0, 32),
        (135, 160, 8, 12), (160, 200, 17, 24), (60, 90, 1, 1), (75, 110, 1, 1), (100, 140, 3, 3), (125, 200, 3, 3),
        (50, 70, 10, 24), (55, 75, 24, 24), (60, 80, 24, 24), (70, 85, 24, 24), (40, 80, 0, 2), (50, 90, 0, 2),
        (60, 100, 12, 12), (70, 110, 12, 56), (70, 70, 8, 8), (96, 96, 24, 24), (110, 110, 40, 40), (130, 130, 14, 14),
        (30, 45, 24, 24), (40, 55, 24, 24), (50, 65, 28, 28), (60, 80, 28, 28), (55, 110, 12, 40), (60, 120, 33, 40),
        (75, 135, 33, 40), (90, 150, 33, 40), (120, 160, 6, 7), (45, 60, 10, 24), (60, 90, 12, 40), (75, 125, 24, 28),
        (90, 150, 40, 42), (120, 140, 17, 17), (140, 160, 17, 17), (160, 180, 17, 21), (180, 200, 17, 21), (100, 150, 8, 8),
        (120, 170, 10, 24), (140, 180, 12, 12), (160, 200, 6, 42), (150, 150, 5, 33), (165, 165, 3, 17), (180, 180, 21, 28),
        (200, 200, 42, 42), (70, 90, 6, 6), (135, 240, 28, 28), (110, 200, 28, 28), (135, 240, 49, 49), (120, 150, 1, 10),
        (135, 175, 4, 12), (150, 200, 33, 28), (140, 225, 21, 56), (70, 70, 7, 7), (85, 85, 21, 28), (120, 120, 35, 42),
        (145, 145, 42, 56), (1, 1, 0, 0), (1666, 1666, 14, 14), (160, 160, 7, 56),
    ];

    internal static IReadOnlyList<string> Lines(uint monsterType, long kills, string? monsterClass, GameDifficulty difficulty, bool multiplayer)
    {
        var lines = new List<string> {
            monsterClass is null ? Format("Total kills: {0}", kills) : Format("Type: {0}  Kills: {1}", monsterClass, kills),
        };
        if (monsterType >= Types.Length) return lines;
        var type = Types[monsterType];
        if (kills >= KillsForHitPoints) {
            int Scale(int hitPoints)
            {
                hitPoints = Math.Max(multiplayer ? hitPoints : hitPoints / 2, 1);
                return difficulty switch {
                    GameDifficulty.Nightmare => 3 * hitPoints + 100,
                    GameDifficulty.Hell => 4 * hitPoints + 200,
                    _ => hitPoints,
                };
            }
            lines.Add(Format("Hit Points: {0}-{1}", Scale(type.MinimumHitPoints), Scale(type.MaximumHitPoints)));
        }
        if (kills < KillsForResistances) return lines;
        var resistance = difficulty == GameDifficulty.Hell ? type.HellResistance : type.Resistance;
        if (resistance == 0) lines.Add("No magic resistance");
        Append("Resists:", ResistMagic, ResistFire, ResistLightning);
        Append("Immune:", ImmuneMagic, ImmuneFire, ImmuneLightning);
        return lines;

        void Append(string title, int magic, int fire, int lightning)
        {
            if ((resistance & (magic | fire | lightning)) == 0) return;
            lines.Add(title + ((resistance & magic) != 0 ? " Magic" : "") + ((resistance & fire) != 0 ? " Fire" : "")
                + ((resistance & lightning) != 0 ? " Lightning" : ""));
        }
    }

    private static string Format(string format, params object[] args) => string.Format(CultureInfo.InvariantCulture, format, args);
}
