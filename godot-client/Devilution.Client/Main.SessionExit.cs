using Devilution.Client.Protocol;
using Devilution.Protocol.V1;

namespace Devilution.Client;

public partial class Main
{
    private bool leavingGame;

    internal bool ObservedRosterGameClosed => !menuBusy && ownedMenuHost is null && heroLease is null;
    internal bool ObservedMenuOperationPending => menuBusy || client?.SessionMenuRequestPending == true;

    internal async Task CleanupPresentationCaptureAsync()
    {
        try { await ExitCurrentGameAsync(); }
        finally { await CloseOwnedMenuHostAsync(); }
    }

    private async Task ExitCurrentGameAsync()
    {
        leavingGame = true;
        try {
            await LeaveCurrentGameAsync();
        } finally {
            leavingGame = false;
        }
    }

    private async Task LeaveCurrentGameAsync()
    {
        string? saveWarning = null;
        if (client is not null || cleanupClient is not null) {
            if (client is { IsConnected: true, PendingCommandCount: 0 } active
                && !sessionTransition && cleanupClient is null && localSessionWarning is null) {
                if (active.CanHandOffMultiplayerHero && activeMenuHero is { Mode: GameMode.Multiplayer } hero) {
                    saveWarning = await LeaveWithRosterHandoffAsync(hero, active);
                } else if (active.CanLeaveGame)
                    await ApplyMenuOperationAsync(SessionMenuOperation.LeaveGame);
                else if (active is { CanPauseSession: true, SessionPaused: true })
                    await ApplyMenuOperationAsync(SessionMenuOperation.Resume);
            }
            await BeginTrackedSessionReturn();
            if (client is not null || cleanupClient is not null)
                throw new InvalidOperationException(sessionStatusOverride ?? "The current session has not finished closing.");
        }
        await CloseOwnedMenuHostAsync();
        if (saveWarning is not null)
            throw new InvalidDataException(saveWarning);
    }

    private async Task<string?> LeaveWithRosterHandoffAsync(LocalMenuHero hero, AuthoritativeClient active)
    {
        using var timeout = CancellationTokenSource.CreateLinkedTokenSource(lifetime.Token);
        timeout.CancelAfter(TimeSpan.FromSeconds(15));
        RecordActiveHeroStats();
        return await heroRoster!.LeaveWithHandoffAsync(hero, active, timeout.Token);
    }

    /** Keeps the hero list's stat block current: the local player's level and base attributes. */
    private void RecordActiveHeroStats()
    {
        if (activeMenuHero is not { } hero || heroRoster is null || model.Snapshot?.Players.FirstOrDefault() is not { } local
            || local.Attributes is not { } attributes)
            return;
        heroRoster.RecordStats(hero, new(local.CharacterLevel, attributes.Strength?.Base ?? 0, attributes.Magic?.Base ?? 0,
            attributes.Dexterity?.Base ?? 0, attributes.Vitality?.Base ?? 0));
    }

    private async Task PrepareMultiplayerEndingAsync(AuthoritativeClient active)
    {
        leavingGame = true;
        try {
            if (active.CanHandOffMultiplayerHero && activeMenuHero is { Mode: GameMode.Multiplayer } hero) {
                if (await LeaveWithRosterHandoffAsync(hero, active) is { } warning)
                    throw new InvalidDataException(warning);
            } else if (active.CanLeaveGame) {
                await ApplyMenuOperationAsync(SessionMenuOperation.LeaveGame);
            }
            await BeginTrackedSessionReturn();
            if (client is not null || cleanupClient is not null)
                throw new InvalidOperationException(sessionStatusOverride ?? "The current session has not finished closing.");
        } finally {
            leavingGame = false;
        }
        // Keep the roster lease and local host until credits close. The handoff is already durable.
        ResetNativeScreensForSession();
    }

    private async Task CloseOwnedMenuHostAsync()
    {
        var host = ownedMenuHost;
        ownedMenuHost = null;
        try {
            if (host is not null) await host.DisposeAsync();
        } finally {
            activeMenuHero = null;
            heroLease?.Dispose();
            heroLease = null;
        }
    }

    private bool ConfirmTownRestart()
    {
        // PressKey in native diablo.cpp consumes Escape during death instead
        // of opening the pausing game menu before the restart prompt is ready.
        if (!CanRequestTownRestart()) return LocalPlayerIsDead;
        // Classic follows the original: Esc opens the game menu, whose Restart In Town (multiplayer) or Load Game and
        // New Game (single player) recover the hero.
        if (ClassicInterface) {
            if (sessionMenus is null) return RequestTownRestart();
            OpenGameMenu();
            return true;
        }
        if (sessionMenus is null) return RequestTownRestart();
        ConfirmMenuAction(SessionMenuConfirmation.RestartTown, "Restart in Town", "Return this hero to Town?", () => {
            RequestTownRestart();
            return Task.CompletedTask;
        });
        return true;
    }

    private bool RequestTownRestart()
    {
        if (!CanRequestTownRestart()) return false;
        routeTravel.Cancel();
        interactionTravel.Cancel();
        Queue(new Command { RestartTownRequested = new RestartTownRequested() });
        return true;
    }
}
