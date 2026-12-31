using System.Linq;
using Devilution.Client.PresentationAssets;
using Devilution.Client.Protocol;
using Devilution.Protocol.V1;
using Godot;

namespace Devilution.Client;

/** Godot input owner for a negotiated native-shaped held entity attack. */
public partial class Main
{
    private readonly HeldEntityAttackController heldEntityAttack = new();
    private AuthoritativeClient? heldEntityAttackOwnerClient;
    private long heldEntityAttackOwnerGeneration;
    private long heldEntityAttackOwnerAttemptEpoch;
    private Window? heldEntityAttackFocusWindow;
    private bool heldEntityAttackExitHooked;
    private bool heldBoundAttack;
    private uint? heldPadAttackTarget;

    private bool BeginCombatTargetAttack(uint? target, bool viaBinding = false, bool pad = false)
    {
        heldEntityAttack.Reset();
        heldBoundAttack = viaBinding;
        heldPadAttackTarget = pad ? target : null;
        if (target is not { } id || client is not { } active) return false;
        var canRepeat = active.SupportsQueuedRangedAttacks && active.PendingCommandCount == 0
            && (pad || !IsHeldEntityAttackGuiCaptured(GetViewport()))
            && model.Snapshot?.Players.FirstOrDefault() is { Life: > 0, ActiveStoreId: 0, StashOpen: false };
        var before = model.Snapshot is { } snapshot
            ? ObserveHeldEntityAttackState(active, snapshot) with { RightButtonHeld = true } : default;
        var sequence = Queue(new Command { AttackRequested = new AttackRequested { TargetEntityId = id } });
        if (canRepeat && before.PlayerEntityId != 0) {
            EnsureHeldEntityAttackFocusMonitor();
            heldEntityAttack.Begin(before.SessionGeneration, before.ConnectionAttemptEpoch, sequence, id, before);
        }
        return true;
    }

    public override void _Input(InputEvent @event)
    {
        var inputStarted = FrameCostTimestamp();
        var inputAllocation = FrameCostAllocation();
        try {
            clientBindings.ObserveRelease(@event);
            if (HandleTalkInput(@event)) {
                GetViewport().SetInputAsHandled();
                return;
            }
            if (HandleInterfaceToggleInput(@event)) {
                GetViewport().SetInputAsHandled();
                return;
            }
            if (BlocksInputWhileNativePaused(@event)) {
                GetViewport().SetInputAsHandled();
                return;
            }
            if (@event is InputEventMouse mouse)
                lastPointerPosition = mouse.Position;
            if (HandleClassicGameMenuInput(@event) || HandleClassicWheel(@event)) {
                GetViewport().SetInputAsHandled();
                return;
            }
            if (@event is InputEventMouseButton {
                ButtonIndex: MouseButton.Right,
                Pressed: false,
            } && !heldBoundAttack)
                heldEntityAttack.Release();
            else if (@event is InputEventMouseButton { Pressed: true, ButtonIndex: MouseButton.Left }) {
                heldEntityAttack.Release();
                heldSpell = NativeHeldSpell.None;
            }
        } finally {
            inputMilliseconds += FrameCostElapsed(inputStarted);
            inputAllocated += FrameCostAllocationSince(inputAllocation);
        }
    }

    private void EnsureHeldEntityAttackFocusMonitor()
    {
        var window = GetWindow();
        if (!heldEntityAttackExitHooked) {
            TreeExiting += StopHeldEntityAttackFocusMonitor;
            heldEntityAttackExitHooked = true;
        }
        if (ReferenceEquals(heldEntityAttackFocusWindow, window))
            return;

        if (heldEntityAttackFocusWindow is not null)
            heldEntityAttackFocusWindow.FocusExited -= OnHeldEntityAttackFocusExited;
        heldEntityAttackFocusWindow = window;
        heldEntityAttackFocusWindow.FocusExited += OnHeldEntityAttackFocusExited;
    }

    private void StopHeldEntityAttackFocusMonitor()
    {
        if (heldEntityAttackFocusWindow is not null)
            heldEntityAttackFocusWindow.FocusExited -= OnHeldEntityAttackFocusExited;
        heldEntityAttackFocusWindow = null;
        if (heldEntityAttackExitHooked) {
            TreeExiting -= StopHeldEntityAttackFocusMonitor;
            heldEntityAttackExitHooked = false;
        }
        heldEntityAttack.Reset();
        heldEntityAttackOwnerClient = null;
        heldEntityAttackOwnerAttemptEpoch = 0;
    }

    private void OnHeldEntityAttackFocusExited() => heldEntityAttack.Release();

    private void DriveHeldEntityAttack()
    {
        var activeClient = client;
        var snapshot = model.Snapshot;
        if (NativeScreensBlockGameplay || NativeMenuScreenOpen || OptionsOpen || SessionMenuBlocksGameInput
            || activeClient?.IsConnected != true || snapshot is null) {
            heldEntityAttack.Reset();
            return;
        }

        var player = snapshot.Players.FirstOrDefault();
        var viewport = GetViewport();
        if (player is null || player.Life <= 0 || player.ActiveStoreId != 0 || player.StashOpen
            || (heldPadAttackTarget is null && IsHeldEntityAttackGuiCaptured(viewport))) {
            heldEntityAttack.Release();
            return;
        }

        var mousePosition = PointerPosition(viewport);
        var targetEntityId = heldPadAttackTarget is { } controllerTarget
            ? LivePadAttackTarget(snapshot, controllerTarget)
            : IsWorldPointer(mousePosition) ? world?.CombatTargetEntityIdAt(world.ScreenToTile(mousePosition)) : null;
        var observation = ObserveHeldEntityAttackState(activeClient, snapshot);
        if (!observation.RightButtonHeld)
            heldEntityAttack.Release();

        if (!heldEntityAttack.TryPrepareFollowUp(observation, targetEntityId, out var followUp))
            return;

        var sequence = Queue(new Command {
            AttackRequested = new AttackRequested { TargetEntityId = followUp.TargetEntityId },
        }, automaticInput: true);
        heldEntityAttack.RegisterQueued(followUp, sequence);
    }

    private uint? LivePadAttackTarget(Snapshot snapshot, uint entity)
    {
        foreach (var monster in snapshot.Monsters) {
            if (monster.EntityId != entity || !monster.Alive) continue;
            return world?.CombatTargetEntityIdAt(new(monster.PositionX, monster.PositionY)) == entity ? entity : null;
        }
        return null;
    }

    private HeldEntityAttackObservation ObserveHeldEntityAttackState(
        AuthoritativeClient activeClient,
        Snapshot snapshot)
    {
        var player = snapshot.Players.FirstOrDefault();
        var action = player?.CurrentAction;
        var attemptEpoch = activeClient.InitialConnectionObservation?.AttemptEpoch ?? 0;
        return new HeldEntityAttackObservation(
            GetHeldEntityAttackOwnerGeneration(activeClient, attemptEpoch),
            attemptEpoch,
            activeClient.IsConnected,
            activeClient.SupportsQueuedRangedAttacks,
            heldBoundAttack ? clientBindings.Held(ClientAction.Attack) : Input.IsMouseButtonPressed(MouseButton.Right),
            activeClient.PendingCommandCount,
            player?.EntityId ?? 0,
            player?.Life ?? 0,
            player?.LevelId ?? 0,
            snapshot.Tick,
            player?.CombatMode ?? PlayerCombatMode.Stand,
            action is not null,
            action?.Kind ?? PlayerActionKind.Unspecified,
            action?.EffectApplied ?? false,
            action?.StartedAtTick ?? 0,
            action?.ReadyTick ?? 0,
            action?.TargetEntityId ?? 0);
    }

    private long GetHeldEntityAttackOwnerGeneration(AuthoritativeClient activeClient, long attemptEpoch)
    {
        if (!ReferenceEquals(heldEntityAttackOwnerClient, activeClient)
            || heldEntityAttackOwnerAttemptEpoch != attemptEpoch) {
            heldEntityAttackOwnerClient = activeClient;
            heldEntityAttackOwnerAttemptEpoch = attemptEpoch;
            heldEntityAttackOwnerGeneration = checked(heldEntityAttackOwnerGeneration + 1);
            heldEntityAttack.Reset();
        }
        return heldEntityAttackOwnerGeneration;
    }

    private bool IsHeldEntityAttackGuiCaptured(Viewport viewport)
    {
        var hovered = viewport.GuiGetHoveredControl();
        var pointerCaptured = hovered is not null
            && hovered.MouseFilter == Control.MouseFilterEnum.Stop
            && !ReferenceEquals(hovered, worldFrame)
            && !worldFrame.IsAncestorOf(hovered);
        var textEntryFocused = viewport.GuiGetFocusOwner() is LineEdit or TextEdit;
        return pointerCaptured || textEntryFocused;
    }
}
