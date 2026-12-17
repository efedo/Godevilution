using Devilution.Client.Protocol;
using Devilution.Client.PresentationAssets;
using Devilution.Protocol.V1;
using Godot;

namespace Devilution.Client;

/** Audio and transient combat feedback driven by authoritative events. */
public partial class PresentationFeedback : Node
{
    private sealed class FloatingNumber(Label label, float remainingSeconds)
    {
        public Label Label { get; } = label;
        public float RemainingSeconds { get; set; } = remainingSeconds;
    }

    private readonly AudioStreamPlayer damage = new();
    private readonly AudioStreamPlayer healing = new();
    private readonly AudioStreamPlayer commandRejected = new();
    private readonly List<FloatingNumber> floatingNumbers = [];
    private readonly AssetPalette assets = new();
    private ulong appliedEventSequence;
    private (ulong Sequence, CommandStatus Status, ulong Tick)? appliedCommandResult;

    public override void _Ready()
    {
        if (AudioServer.GetBusIndex(NativeAudioMixer.SoundEffectsBus) >= 0) {
            damage.Bus = healing.Bus = commandRejected.Bus = NativeAudioMixer.SoundEffectsBus;
        }
        AddChild(damage);
        AddChild(healing);
        AddChild(commandRejected);
        damage.Stream = assets.GetAudio("damage");
        healing.Stream = assets.GetAudio("healing");
        commandRejected.Stream = assets.GetAudio("command_rejected");
    }

    public override void _Process(double delta)
    {
        for (var index = floatingNumbers.Count - 1; index >= 0; index--) {
            var floating = floatingNumbers[index];
            floating.RemainingSeconds -= (float)delta;
            floating.Label.Position += Vector2.Up * (float)(delta * 24);
            if (floating.RemainingSeconds > 0)
                continue;
            floating.Label.QueueFree();
            floatingNumbers.RemoveAt(index);
        }
    }

    internal void StopLegacySounds()
    {
        if (damage.Playing) damage.Stop();
        if (healing.Playing) healing.Stop();
        if (commandRejected.Playing) commandRejected.Stop();
    }

    /** Classic plays only native cues; the generic damage and healing sounds belong to the Debug interface. */
    internal void Apply(AuthoritativeClientModel model, WorldPresentation? world, NativeAudioMixer audio, bool soundsEnabled,
        bool legacySounds = true)
    {
        if (world is { HelpersVisible: false } && floatingNumbers.Count != 0) {
            foreach (var floating in floatingNumbers) floating.Label.QueueFree();
            floatingNumbers.Clear();
        }
        if (!soundsEnabled) StopLegacySounds();
        if (appliedEventSequence < model.RecentEventsStartSequence)
            appliedEventSequence = model.RecentEventsStartSequence;
        if (appliedEventSequence > model.RecentEventsEndSequence)
            appliedEventSequence = model.RecentEventsEndSequence;
        var firstIndex = checked((int)(appliedEventSequence - model.RecentEventsStartSequence));
        for (var index = firstIndex; index < model.RecentEvents.Count; index++) {
            var timing = model.RecentEventAudioAt(index);
            if (soundsEnabled && model.Snapshot is { } snapshot && timing.Tick > snapshot.Tick)
                break;
            var gameEvent = model.RecentEvents[index];
            var legacySound = gameEvent.EventCase switch {
                GameEvent.EventOneofCase.Damage => damage,
                GameEvent.EventOneofCase.Healing => healing,
                _ => null,
            };
            if (soundsEnabled && legacySounds && legacySound?.Stream is not null
                && model.CanPlayEventAudio(timing.Tick)
                && !NativeWorldAudioPlayback.UsesNativeFeedback(model, index, audio))
                legacySound.Play();
            if (world is not null && world.HelpersVisible
                && AuthoritativeCombatFeedbackMapper.Resolve(gameEvent) is { } feedback
                && world.ScreenPositionForEntity(feedback.TargetEntityId) is { } position
                && world.AllowHelperOverlay(HelperOverlayKind.FloatingCombatNumbers))
                AddFloatingNumber(feedback, position);
            appliedEventSequence++;
        }

        var result = model.LastCommandResult;
        if (result is null)
            return;
        var resultKey = (result.ClientSequence, result.Status, result.AppliedTick);
        if (resultKey == appliedCommandResult)
            return;
        appliedCommandResult = resultKey;
        if (!NativeInterfaceAudio.IsRejection(result)) return;
        var cue = NativeInterfaceAudio.Effect(NativeInterfaceCue.Rejected);
        if (audio.Catalog?.TryGetClip(cue, out _) == true) audio.PlayInterface(cue);
        else if (soundsEnabled && commandRejected.Stream is not null) commandRejected.Play();
    }

    private void AddFloatingNumber(
        AuthoritativeCombatFeedback feedback,
        Vector2 position)
    {
        var localizationKey = feedback.Kind switch {
            AuthoritativeCombatFeedbackKind.Damage => "feedback.damage",
            AuthoritativeCombatFeedbackKind.Healing => "feedback.healing",
            _ => "feedback.other",
        };
        var localizedPrefix = assets.Localize($"{localizationKey}.prefix", string.Empty);
        var text = string.IsNullOrWhiteSpace(feedback.Text)
            ? assets.Localize(localizationKey, "?")
            : feedback.Text;
        if (!string.IsNullOrWhiteSpace(localizedPrefix)
            && !string.IsNullOrWhiteSpace(text))
            text = $"{localizedPrefix} {text}";
        var label = new Label {
            Text = text,
            Position = position + new Vector2(-18, -22),
            MouseFilter = Control.MouseFilterEnum.Ignore,
            ZIndex = 20,
        };
        label.Modulate = feedback.Kind switch {
            AuthoritativeCombatFeedbackKind.Damage => new Color("ff8a8a"),
            AuthoritativeCombatFeedbackKind.Healing => new Color("8aff9a"),
            _ => new Color("ffe38a"),
        };
        label.AddThemeFontSizeOverride("font_size", 16);
        AddChild(label);
        floatingNumbers.Add(new FloatingNumber(label, 0.9f));
    }

    internal PresentationPackObservation ObservePresentationPack()
        => assets.ObservePack();
}
