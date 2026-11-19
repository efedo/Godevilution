using Devilution.Protocol.V1;

namespace Devilution.Client.Protocol;

public readonly record struct NativeOptionAvailability(GameMode Mode, bool Connected, bool HostCanPause, bool Hellfire = false)
{
    public bool CanPauseOnFocusLoss => Connected && Mode == GameMode.SinglePlayer && HostCanPause;
    public string? PauseUnavailableReason => CanPauseOnFocusLoss ? null : Mode == GameMode.Multiplayer
        ? "Pausing is only available in Single Player."
        : "The host does not advertise single-player pause support.";

    // Vanilla uses the same host-authority rule for all of these settings.
    public IEnumerable<string> HostSettings()
    {
        yield return "Run in Town";
        yield return "Friendly Fire";
        yield return "Full quests in Multiplayer";
        yield return "Randomize Quests";
        yield return "Auto Equip Weapons";
        yield return "Auto Equip Armor";
        yield return "Auto Equip Helms";
        yield return "Auto Equip Shields";
        yield return "Auto Equip Jewelry";
        yield return "Auto Refill Belt";
        yield return "Auto Gold Pickup";
        yield return "Auto Elixir Pickup";
        yield return "Auto Pickup in Town";
        yield return "Potion Pickup Limits";
        yield return "Disable Crippling Shrines";
        if (Hellfire) {
            yield return "Auto Oil Pickup";
            yield return "Theo Quest";
            yield return "Cow Quest";
            yield return "Test Bard";
            yield return "Test Barbarian";
        }
    }

    public const string HostUnavailableReason = "The host does not advertise this gameplay option.";
}

public enum NativeFocusPauseAction { None, Pause, Resume }

/** Reconcile focus-owned pause with the host acknowledgement, allowing bounded retries. */
public sealed class NativeFocusPause
{
    private const int MaximumAttempts = 3;
    private const double RetrySeconds = 0.25;
    private bool? wantedPause;
    private int attempts;
    private double retryDelay;
    private bool unconfirmedPause;
    private NativeFocusPauseAction inFlight;

    public bool OwnsPause { get; private set; }

    public NativeFocusPauseAction Observe(double delta, bool enabled, bool focused, bool busy,
        bool supported, bool paused, bool menuOwnsPause)
    {
        retryDelay = Math.Max(0, retryDelay - delta);
        if (menuOwnsPause) {
            OwnsPause = unconfirmedPause = false;
            return NativeFocusPauseAction.None;
        }
        if (inFlight != NativeFocusPauseAction.None || !supported)
            return NativeFocusPauseAction.None;
        if (unconfirmedPause && !busy) {
            OwnsPause = paused;
            unconfirmedPause = false;
        } else if (!paused) {
            OwnsPause = false;
        }

        var want = enabled && !focused;
        if (want != wantedPause) {
            wantedPause = want;
            attempts = 0;
            retryDelay = 0;
        }

        var action = Decide(enabled, focused, busy: false, supported, paused, OwnsPause);
        if (action == NativeFocusPauseAction.None) {
            attempts = 0;
            return action;
        }
        if (busy || attempts >= MaximumAttempts || retryDelay > 0)
            return NativeFocusPauseAction.None;

        attempts++;
        return inFlight = action;
    }

    public void Complete(bool connected, bool accepted, bool paused, bool awaitingAcknowledgement)
    {
        if (inFlight == NativeFocusPauseAction.Pause) {
            OwnsPause = connected && accepted && paused;
            // A late ACK or reconnect hello can still confirm the outstanding Pause.
            unconfirmedPause = !connected || awaitingAcknowledgement;
        } else if (connected && !paused) {
            OwnsPause = false;
        }
        inFlight = NativeFocusPauseAction.None;
        retryDelay = RetrySeconds;
    }

    public void Reconnected(bool paused)
    {
        OwnsPause = paused && (OwnsPause || unconfirmedPause);
        unconfirmedPause = false;
        attempts = 0;
        retryDelay = 0;
    }

    public static NativeFocusPauseAction Decide(bool enabled, bool focused, bool busy, bool supported, bool paused, bool owned)
    {
        if (!supported || busy) return NativeFocusPauseAction.None;
        if (enabled && !focused && !paused) return NativeFocusPauseAction.Pause;
        if ((!enabled || focused) && paused && owned) return NativeFocusPauseAction.Resume;
        return NativeFocusPauseAction.None;
    }
}

/** world_renderer.cpp Zoom doubles the world pixels within the viewport. HUD uses the original scale. */
public readonly record struct NativeWorldZoom(int Scale, float OffsetX, float OffsetY)
{
    public static NativeWorldZoom Resolve(bool enabled, float width, float height)
        => enabled ? new(2, -width / 2, -height / 2) : new(1, 0, 0);
}
