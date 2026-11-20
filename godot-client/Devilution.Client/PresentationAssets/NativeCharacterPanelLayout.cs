namespace Devilution.Client.PresentationAssets;

internal readonly record struct NativeCharacterCaption(string Text, NativeUiRect Bounds, bool Centered = false);

internal static class NativeCharacterPanelLayout
{
    internal static readonly int[] AttributeRows = [135, 163, 191, 219];
    internal static readonly int[] CombatRows = [163, 191, 219, 256, 284, 313];

    // charpanel.cpp::DrawShadowString wraps from the right edge, three pixels before the field.
    internal static readonly NativeCharacterCaption[] Captions = [
        Before("Level", 57, 52, 45),
        Before("Experience", 211, 52, 91),
        Before("Next level", 211, 80, 198),
        new("Base", new(88, 112, 44, 24), Centered: true),
        new("Now", new(135, 112, 44, 24), Centered: true),
        new("Gold", new(211, 106, 98, 24), Centered: true),
        Before("Strength", 88, AttributeRows[0], 76),
        Before("Magic", 88, AttributeRows[1], 76),
        Before("Dexterity", 88, AttributeRows[2], 76),
        Before("Vitality", 88, AttributeRows[3], 76),
        Before("Points to distribute", 88, 248, 76),
        Before("Life", 88, 284, 76),
        Before("Mana", 88, 312, 76),
        Before("Armor class", 253, CombatRows[0], 68),
        Before("Chance To Hit", 253, CombatRows[1], 68),
        Before("Damage", 253, CombatRows[2], 68),
        Before("Resist magic", 253, CombatRows[3], 68),
        Before("Resist fire", 253, CombatRows[4], 68),
        Before("Resist lightning", 253, CombatRows[5], 68),
    ];

    private static NativeCharacterCaption Before(string text, int x, int y, int width)
        => new(text, new(x - width - 3, y, width, 24));
}
