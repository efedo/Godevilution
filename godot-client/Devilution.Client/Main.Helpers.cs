using Devilution.Client.Protocol;
using Devilution.Client.PresentationAssets;
using Godot;

namespace Devilution.Client;

public partial class Main
{
    private void LoadHelperOverlays()
    {
        var enabled = HelperOverlaySetting.Default;
        if (string.IsNullOrEmpty(System.Environment.GetEnvironmentVariable("GODEVILUTION_ACCEPTANCE_PHASE"))) {
            var settings = new ConfigFile();
            if (settings.Load(SettingsPath) == Error.Ok) enabled = HelperOverlaySetting.Load(new ConfigFileSettingsStore(settings));
        }
        SetHelperOverlays(enabled, persist: false);
    }
    private void SetHelperOverlays(bool enabled, bool persist)
    {
        if (world is not null) world.ShowHelperOverlays = enabled;
        hud?.SetHelperOverlays(enabled);
        if (persist && string.IsNullOrEmpty(System.Environment.GetEnvironmentVariable("GODEVILUTION_ACCEPTANCE_PHASE"))) {
            var settings = new ConfigFile(); settings.Load(SettingsPath);
            HelperOverlaySetting.Save(new ConfigFileSettingsStore(settings), enabled); settings.Save(SettingsPath);
        }
    }
    internal void VerifyNativeWorldDraws() => world?.VerifyNativeWorldDraws();
    internal NativeWorldDrawSummary? CaptureNativeWorldDraws() => world?.CaptureNativeWorldDraws();
}
