namespace Devilution.Client.PresentationAssets;

internal static class NativeCharacterPanelLayout
{
    internal static readonly int[] AttributeRows = [135, 163, 191, 219];
    internal static readonly int[] CombatRows = [163, 191, 219, 256, 284, 313];

    // charpanel.cpp::DrawChr insets the number from the rim of each character field.
    internal static NativeUiRect ValueArea(NativeUiRect field)
        => new(field.X + 5, field.Y + 3, field.Width - 10, field.Height - 6);
}
