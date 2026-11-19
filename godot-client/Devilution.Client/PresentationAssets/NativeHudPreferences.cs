using Devilution.Protocol.V1;

namespace Devilution.Client.PresentationAssets;

internal readonly record struct NativeHudPreferences(bool FloatingItemInfo, bool GroundLabels, bool MonsterType,
    bool EnemyHealthBar, bool ResourceValues, bool ExperienceBar)
{
    public bool LabelsVisible(bool temporaryHighlight) => GroundLabels != temporaryHighlight;

    public static string MonsterClass(MonsterSnapshot monster) => monster switch {
        { IsUndead: true } => "Undead",
        { IsDemon: true } => "Demon",
        { IsAnimal: true } => "Animal",
        _ => "",
    };

    public static float Fraction(long current, long minimum, long end)
        => end <= minimum ? 0 : (float)Math.Clamp((current - minimum) / (double)(end - minimum), 0, 1);
}
