using Devilution.Client.Protocol;
using Devilution.Protocol;
using Devilution.Protocol.V1;
using Godot;
using Environment = System.Environment;

namespace Devilution.Client;

/**
 * Game speed (1x-20x): + and - step through GameSpeedLimits.Steps. The server paces its
 * authoritative clock at the chosen multiple, so only wall-clock pacing changes. The choice is
 * saved for later sessions; GODEVILUTION_GAME_SPEED overrides it for headless runs.
 */
public partial class Main
{
    private uint desiredGameSpeed = GameSpeedLimits.Minimum;
    private int reportedGameSpeedRevision;

    internal uint ObservedGameSpeed => client?.GameSpeedMultiplier ?? GameSpeedLimits.Minimum;

    private void LoadGameSpeed()
    {
        if (uint.TryParse(Environment.GetEnvironmentVariable("GODEVILUTION_GAME_SPEED"), out var configured)
            && GameSpeedLimits.IsValid(configured)) {
            desiredGameSpeed = configured;
            return;
        }
        desiredGameSpeed = options.GameSpeed;
    }

    /** A new client re-requests the saved speed once the server offers control. */
    private void ApplyDesiredGameSpeed(AuthoritativeClient target)
    {
        reportedGameSpeedRevision = 0;
        if (desiredGameSpeed != GameSpeedLimits.Minimum)
            target.RequestGameSpeed(desiredGameSpeed);
    }

    private ClientSpeedOption CurrentSpeedOption() => client is { } active
        ? new(active.ServerGameMode, active.IsConnected, active.CanControlGameSpeed, active.GameSpeedMultiplier)
        : new(GameMode.Unspecified, false, false, GameSpeedLimits.Minimum);

    private void SetOptionsGameSpeed(uint step)
    {
        if (CurrentSpeedOption().TryRequest(step, out var request)) RequestGameSpeed(request);
    }

    private void AdjustGameSpeed(int direction)
    {
        var capability = CurrentSpeedOption();
        if (capability.Connected && !capability.Editable) {
            hud?.SetStatus($"Game speed {capability.Applied}x is set by the host");
            return;
        }
        RequestGameSpeed(GameSpeedLimits.Step(desiredGameSpeed, direction));
    }

    private void RequestGameSpeed(uint speed)
    {
        desiredGameSpeed = speed;
        client?.RequestGameSpeed(speed);
        SetClientOptions(options with { GameSpeed = speed });
        hud?.SetStatus($"Game speed {speed}x requested (+ faster, - slower)");
    }

    /** Reports each acknowledgement once on the status line. */
    private void ReportGameSpeed()
    {
        if (client is not { } active || active.GameSpeedRevision == reportedGameSpeedRevision)
            return;
        reportedGameSpeedRevision = active.GameSpeedRevision;
        hud?.SetStatus(active.LastGameSpeedRejectReason switch {
            GameSpeedRejectReason.Unspecified => $"Game speed {active.GameSpeedMultiplier}x",
            GameSpeedRejectReason.HostControlled => $"Game speed {active.GameSpeedMultiplier}x is set by the host",
            _ => $"Game speed unavailable; running at {active.GameSpeedMultiplier}x",
        });
    }

    private static bool IsGameSpeedKey(Key key, out int direction)
    {
        direction = key switch {
            Key.Equal or Key.KpAdd => 1,
            Key.Minus or Key.KpSubtract => -1,
            _ => 0,
        };
        return direction != 0;
    }
}
