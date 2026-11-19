using Devilution.Client.PresentationAssets;
using Devilution.Client.Protocol;
using Godot;

namespace Devilution.Client;

public partial class HudPresentation
{
    internal event Action? OptionsRequested;
    internal event Action<bool, bool>? AccessibilityChanged;
    internal bool OptionsOpen { get; set; }

    private NativeHudPreferences infoOptions;
    private (string Name, string Detail, float? Fraction, Vector2? ItemAnchor)? hoverInformation;

    internal void SetAccessibility(bool highContrast, bool showDiagnostics)
    {
        highContrastToggle.SetPressedNoSignal(highContrast);
        diagnosticsToggle.SetPressedNoSignal(showDiagnostics);
        diagnostics.Visible = showDiagnostics;
        ApplyAccessibility();
        nativePanel?.QueueRedraw();
    }

    internal void ApplyInformationOptions(ClientOptions options)
    {
        var preferences = new NativeHudPreferences(options.FloatingItemInfo, options.GroundLabels, options.MonsterType,
            options.EnemyHealthBar, options.ResourceValues, options.ExperienceBar);
        if (preferences == infoOptions) return;
        infoOptions = preferences;
        nativePanel?.QueueRedraw();
        nativeLootCanvas?.QueueRedraw();
    }

    private void UpdateHoverInformation(WorldPresentation world, bool ownsPointer, Vector2 mouse)
    {
        (string Name, string Detail, float? Fraction, Vector2? ItemAnchor)? next = null;
        if (ownsPointer && nativeFont is not null && nativeWorldSnapshot is { } snapshot) {
            if (infoOptions.FloatingItemInfo && nativeHoverItem is { } itemId) {
                foreach (var item in snapshot.WorldItems) {
                    if (item.EntityId != itemId || item.State is not { } state) continue;
                    next = (ItemPresentationStyle.ResolveName(state),
                        state.MaxDamage > 0 ? $"Damage {state.MinDamage}-{state.MaxDamage}" :
                        state.ArmorClass > 0 ? $"Armor {state.ArmorClass}" : "", null,
                        world.ScreenPositionForTile(item.PositionX, item.PositionY));
                    break;
                }
            }
            if (next is null && (infoOptions.MonsterType || infoOptions.EnemyHealthBar)
                && world.CombatTargetEntityIdAt(world.ScreenToTile(mouse)) is { } target) {
                foreach (var monster in snapshot.Monsters) {
                    if (monster.EntityId != target) continue;
                    var type = infoOptions.MonsterType ? NativeHudPreferences.MonsterClass(monster) : "";
                    var life = infoOptions.EnemyHealthBar ? NativeHudPreferences.Fraction(monster.HitPoints, 0, monster.MaxHitPoints) : (float?)null;
                    if (life is not null) next = ($"{monster.HitPoints}/{monster.MaxHitPoints} HP", type, life, null);
                    else if (type.Length != 0) next = (type, "", null, null);
                    break;
                }
            }
        }
        if (hoverInformation == next) return;
        hoverInformation = next;
        nativeLootCanvas!.QueueRedraw();
    }

    private void DrawHoverInformation()
    {
        if (hoverInformation is not { } info || nativeFont is not { } font || nativeLootCanvas is not { } canvas) return;
        const int width = 220;
        var height = info.Detail.Length == 0 ? 22 : 36;
        var center = info.ItemAnchor ?? new Vector2(PlayArea.GetCenter().X, PlayArea.Position.Y + 18);
        var x = Math.Clamp(center.X - width / 2, PlayArea.Position.X, Math.Max(PlayArea.Position.X, PlayArea.End.X - width));
        var y = info.ItemAnchor.HasValue
            ? Math.Clamp(center.Y - 36 - height, PlayArea.Position.Y, Math.Max(PlayArea.Position.Y, PlayArea.End.Y - height))
            : center.Y;
        var rect = new Rect2(x, y, width, height);
        canvas.DrawRect(rect, new Color(0, 0, 0, 0.85f));
        if (info.Fraction is { } ratio)
            canvas.DrawRect(new Rect2(rect.Position + new Vector2(2, 2), new Vector2((width - 4) * ratio, rect.Size.Y - 4)),
                new Color(0.52f, 0.09f, 0.08f));
        canvas.DrawString(font, rect.Position + new Vector2(0, 15), info.Name, HorizontalAlignment.Center, width, 12, Colors.White);
        if (info.Detail.Length != 0)
            canvas.DrawString(font, rect.Position + new Vector2(0, 29), info.Detail, HorizontalAlignment.Center, width, 12, Colors.White);
    }

    private void DrawExperienceBar(CanvasItem canvas)
    {
        if (!infoOptions.ExperienceBar || currentPlayer is not { } player || nativeUi?.Catalog is not { } catalog
            || catalog.NextLevelExperience(player.CharacterLevel) is not { } next) return;
        var previous = player.CharacterLevel > 1 ? catalog.NextLevelExperience(player.CharacterLevel - 1) ?? 0 : 0;
        var ratio = NativeHudPreferences.Fraction(player.Experience, previous, next);
        canvas.DrawRect(new Rect2(209, 118, 222, 5), new Color(0.12f, 0.07f, 0.02f));
        canvas.DrawRect(new Rect2(210, 119, 220 * ratio, 3), new Color(0.83f, 0.63f, 0.19f));
    }
}
