using Devilution.Client.PresentationAssets;
using Devilution.Client.Protocol;

namespace Devilution.Client;

public partial class HudPresentation
{
    private NativeHudPreferences infoOptions;
    private bool showStoreItemGraphics = true;
    internal event Action<bool>? GroundLabelsChanged;

    partial void ApplyPartyInfoOption(ClientOptions options);

    internal void ApplyInformationOptions(ClientOptions options)
    {
        if (showStoreItemGraphics != options.ShowStoreItemGraphics) {
            showStoreItemGraphics = options.ShowStoreItemGraphics;
            storeChanges.Invalidate();
        }
        ApplyPartyInfoOption(options);
        var preferences = new NativeHudPreferences(options.FloatingItemInfo, options.GroundLabels, options.MonsterType,
            options.EnemyHealthBar, options.ResourceValues, options.ExperienceBar);
        if (preferences == infoOptions) return;
        infoOptions = preferences;
        nativePanel?.QueueRedraw();
        nativeLootCanvas?.QueueRedraw();
    }

    internal bool GroundLabelsVisible(bool altPressed, bool shiftPressed)
        => infoOptions.LabelsVisible(altPressed && !shiftPressed);

    // ToggleItemLabelHighlight changes the saved preference. Alt alone is the momentary override.
    internal bool TryToggleGroundLabels(bool shiftPressed)
    {
        if (!shiftPressed) return false;
        GroundLabelsChanged?.Invoke(!infoOptions.GroundLabels);
        return true;
    }
}
