using Devilution.Client.PresentationAssets;
using Devilution.Client.Protocol;
using Devilution.Protocol.V1;
using Godot;

namespace Devilution.Client;

public partial class Main
{
    internal NativeAudioMixer Audio { get; private set; } = null!;
    private readonly NativeInventoryCueReceipts inventoryCues = new();
    private readonly NativeWorldAudioPlayback worldAudio = new();
    private readonly NativeMusicTravel musicTravel = new();
    private NativeMusicScene? musicScene;
    private bool movieActive, gameplayPaused, audioFocused;
    private long nativeAudioGeneration;

    private void InstallNativeAudio()
    {
        Audio = new NativeAudioMixer { Name = "NativeAudio", ProcessMode = ProcessModeEnum.Always };
        AddChild(Audio);
        Audio.SetSettings(options.Audio);
        ApplyEffectVolumes();
        if (Audio.Diagnostic is { } failure)
            GD.PushWarning($"Native audio pack unavailable: {failure}");
        audioFocused = GetWindow().HasFocus();
        GetWindow().FocusEntered += OnAudioFocusEntered;
        GetWindow().FocusExited += OnAudioFocusExited;
        GetViewport().GuiFocusChanged += OnInterfaceFocusChanged;
        GetTree().NodeAdded += BindInterfaceButton;
        BindExistingInterfaceButtons(hud);
        if (hud is not null) hud.NativeDialogueDismissed += DismissNativeSpeech;
        UpdateNativeAudioScene();
        InstallNativeScreens();
    }

    private void ApplyEffectVolumes()
        => Audio.SetEffectVolumes(options.WalkingSound ? options.WalkingVolume : NativeAudioSettings.MinVolume, options.AutoEquipVolume);

    private void UnbindNativeAudio()
    {
        if (hud is not null) hud.NativeDialogueDismissed -= DismissNativeSpeech;
        GetTree().NodeAdded -= BindInterfaceButton;
        GetViewport().GuiFocusChanged -= OnInterfaceFocusChanged;
        GetWindow().FocusEntered -= OnAudioFocusEntered;
        GetWindow().FocusExited -= OnAudioFocusExited;
    }

    internal void ApplyAudioSettings(NativeAudioSettings settings) => SetClientOptions(options with { Audio = settings });

    private void OnAudioFocusEntered() { audioFocused = true; UpdateNativeAudioScene(); }
    private void OnAudioFocusExited() { audioFocused = false; UpdateNativeAudioScene(); }

    /** Movie playback owns its stream; title/gameplay music and world voices yield until it ends. */
    internal void SetNativeMovieAudioActive(bool active) { movieActive = active; UpdateNativeAudioScene(); }
    internal bool NativeMovieAudioMuted => movieActive && musicScene?.FocusMuted == true;
    internal void SetNativeGameplayPaused(bool paused) { gameplayPaused = paused; UpdateNativeAudioScene(); }

    public override void _Notification(int what)
    {
        if (Audio is not null && IsInsideTree() && (what == NotificationPaused || what == NotificationUnpaused))
            UpdateNativeAudioScene();
    }

    private void UpdateNativeAudioScene()
    {
        ResetNativeAudioForSession();
        var snapshot = model.Snapshot;
        var levelId = snapshot?.Players.FirstOrDefault()?.LevelId;
        var setLevel = snapshot?.LevelGeometry.FirstOrDefault(row => row.LevelId == levelId)?.NativeSetLevel;
        var level = (int?)(setLevel?.RenderDepth ?? levelId);
        var destination = musicTravel.Destination(snapshot, !sessionTransition && client?.IsConnected == true);
        if (level is null || sessionTransition) gameplayPaused = false;
        var next = new NativeMusicScene(level, client?.ServerGameMode ?? GameMode.Unspecified,
            sessionTransition, gameplayPaused || GetTree().Paused, movieActive, audioFocused, options.MuteOnFocusLoss,
            destination);
        if (musicScene == next) return;
        if (next.QuietWorld && musicScene?.QuietWorld != true) feedback?.StopLegacySounds();
        musicScene = next;
        Audio.SetScene(next);
    }

    private void ApplyNativeWorldAudio()
    {
        ObserveNativeScreens();
        // Keep the greeting queued if the server reaches its speech boundary while the movie fades out.
        if (betrayerMovie is { IsCompleted: false }) return;
        var player = model.Snapshot is { Players.Count: > 0 } snapshot ? snapshot.Players[0] : null;
        var listener = player is null ? default : world?.NativeMapPlayerPosition(player)
            ?? new ClientPresentationPosition(player.PositionX, player.PositionY);
        var live = client?.IsConnected == true && !sessionTransition && !Audio.WorldAudioQuiet && !Audio.EffectsMuted;
        worldAudio.Apply(model, listener, live, Audio, options.ItemPickupSound);
        feedback?.Apply(model, world, Audio, live, legacySounds: !ClassicInterface);
    }

    private void DismissNativeSpeech() => worldAudio.DismissSpeech(model, Audio);

    private void BindExistingInterfaceButtons(Node? node)
    {
        if (node is null) return;
        BindInterfaceButton(node);
        foreach (var child in node.GetChildren()) BindExistingInterfaceButtons(child);
    }

    private void BindInterfaceButton(Node node)
    {
        if (node is not BaseButton button || !IsAncestorOf(button)) return;
        button.Pressed += () => {
            if (!IsInstanceValid(button) || hud?.OwnsInventoryOrPanelButton(button) == true) return;
            PlayInterfaceCue(button.Name == "PreviousMenu" ? NativeInterfaceCue.Back :
                characterSetup?.Visible == true ? NativeInterfaceCue.Select : NativeInterfaceCue.Panel);
        };
    }

    private void OnInterfaceFocusChanged(Control control)
    {
        if (control is BaseButton or ItemList or TabBar && IsAncestorOf(control))
            PlayInterfaceCue(NativeInterfaceCue.Focus);
    }

    private void PlayInterfaceCue(NativeInterfaceCue cue) => Audio.PlayInterface(NativeInterfaceAudio.Effect(cue));

    private void ResetNativeAudioForSession()
    {
        if (nativeAudioGeneration == sessionGeneration) return;
        nativeAudioGeneration = sessionGeneration;
        inventoryCues.Clear();
        musicTravel.Clear();
    }

    private void RegisterNativeAudio(ulong sequence, Command command)
    {
        ResetNativeAudioForSession();
        if (NativeInterfaceAudio.CommandCue(command, model.Snapshot?.Players.FirstOrDefault()) is { } cue)
            inventoryCues.Register(sequence, cue.Id, cue.AutoEquip);
        else if (NativeInterfaceAudio.WorldPickupFallback(command, model.Snapshot, model.HasAuthoritativeAudio) is { } pickup)
            inventoryCues.Register(sequence, pickup, groundPickup: true);
        if (nativeScreens is not null) screenTravel.Queue(model.Snapshot, sequence, command);
        if (musicTravel.Queue(model.Snapshot, sequence, command)) UpdateNativeAudioScene();
    }

    partial void ObserveNativeAudioReceipt(CommandResult receipt, bool retryPending)
    {
        ResetNativeAudioForSession();
        if (!retryPending) hud?.ObserveClassicItemReceipt(receipt);
        musicTravel.Complete(receipt, retryPending);
        screenTravel.Complete(receipt, retryPending);
        if (inventoryCues.Complete(receipt, options.ItemPickupSound) is { } cue) Audio.PlayInterface(cue.Id, cue.AutoEquip);
    }

    partial void ObserveNativeAudioRetry(ulong previousSequence, ulong nextSequence)
    {
        ResetNativeAudioForSession();
        inventoryCues.Retry(previousSequence, nextSequence);
        hud?.RetryClassicItemCommand(previousSequence, nextSequence);
        musicTravel.Retry(previousSequence, nextSequence);
        screenTravel.Retry(previousSequence, nextSequence);
    }
}
