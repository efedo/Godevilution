using Devilution.Client.Protocol;
using Godot;

namespace Devilution.Client;

public partial class Main
{
    internal NativeAudioMixer Audio { get; private set; } = null!;

    private void InstallNativeAudio()
    {
        Audio = new NativeAudioMixer { Name = "NativeAudio" };
        AddChild(Audio);
        if (PersistAudioSettings) {
            var config = new ConfigFile();
            if (config.Load(SettingsPath) == Error.Ok)
                Audio.SetSettings(NativeAudioSettings.Load(new ConfigFileSettingsStore(config)));
        }
        if (Audio.Diagnostic is { } failure)
            GD.PushWarning($"Native audio pack unavailable: {failure}");
    }

    /** Menu options can apply both buses without depending on the pack or a connected session. */
    internal void ApplyAudioSettings(NativeAudioSettings settings)
    {
        Audio.SetSettings(settings);
        if (!PersistAudioSettings) return;
        var config = new ConfigFile();
        config.Load(SettingsPath);
        Audio.Settings.Save(new ConfigFileSettingsStore(config));
        config.Save(SettingsPath);
    }

    private static bool PersistAudioSettings
        => string.IsNullOrEmpty(System.Environment.GetEnvironmentVariable("GODEVILUTION_ACCEPTANCE_PHASE"));
}
