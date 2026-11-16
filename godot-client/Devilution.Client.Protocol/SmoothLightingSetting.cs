namespace Devilution.Client.Protocol;

/** Optional graphics/smooth_lighting in the existing per-user settings file; native lighting is the default. */
public static class SmoothLightingSetting
{
    public const string Section = "graphics";
    public const string Key = "smooth_lighting";
    public const bool Default = false;

    public static bool Load(IClientSettingsStore store)
        => store.TryGetInt(Section, Key, out var value) && value == 1;

    public static void Save(IClientSettingsStore store, bool enabled) => store.SetInt(Section, Key, enabled ? 1 : 0);
}
