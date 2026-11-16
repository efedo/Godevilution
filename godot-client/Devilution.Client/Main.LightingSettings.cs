using Devilution.Client.Protocol;
using Godot;

namespace Devilution.Client;

public partial class Main
{
    private void LoadSmoothLighting()
    {
        var enabled = SmoothLightingSetting.Default;
        if (string.IsNullOrEmpty(System.Environment.GetEnvironmentVariable("GODEVILUTION_ACCEPTANCE_PHASE"))) {
            var settings = new ConfigFile();
            if (settings.Load(SettingsPath) == Error.Ok) enabled = SmoothLightingSetting.Load(new ConfigFileSettingsStore(settings));
        }
        world?.SetSmoothLighting(enabled); hud?.SetSmoothLighting(enabled);
    }

    private void ApplySmoothLighting(bool enabled)
    {
        hud?.SetSmoothLighting(enabled);
        if (world is null || world.SmoothLighting == enabled) return;
        world.SetSmoothLighting(enabled);
        if (string.IsNullOrEmpty(System.Environment.GetEnvironmentVariable("GODEVILUTION_ACCEPTANCE_PHASE"))) {
            var settings = new ConfigFile(); settings.Load(SettingsPath);
            SmoothLightingSetting.Save(new ConfigFileSettingsStore(settings), enabled); settings.Save(SettingsPath);
        }
    }
}
