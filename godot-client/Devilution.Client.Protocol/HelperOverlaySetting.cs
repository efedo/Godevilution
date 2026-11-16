namespace Devilution.Client.Protocol;

/** One persisted option for diagnostics with no native world counterpart; native art is unaffected. */
public static class HelperOverlaySetting
{
    public const string Section = "graphics";
    public const string Key = "show_helper_overlays";
    public const bool Default = false;
    public static bool Load(IClientSettingsStore store) => store.TryGetInt(Section, Key, out var value) && value == 1;
    public static void Save(IClientSettingsStore store, bool enabled) => store.SetInt(Section, Key, enabled ? 1 : 0);
}

public enum HelperOverlayKind
{
    PlayerResources, PlayerStatus, RemotePlayer, CurrentAction, MonsterHealth, MonsterStatus,
    TrapArmed, ItemSearch, TargetPreview, FloatingCombatNumbers,
}

public static class HelperOverlayPolicy
{
    // The authored grid/debug renderer keeps its existing cues.
    public static bool ShouldDraw(bool nativeScene, bool enabled, HelperOverlayKind kind) => !nativeScene || enabled;
}
