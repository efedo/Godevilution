using Devilution.Protocol.V1;

namespace Devilution.Client.Protocol;

public enum SessionMenuPage { Main, Heroes, CreateHero, SinglePlayerGame, MultiplayerGame, CreateGame, JoinGame }
public enum SessionMenuConfirmation { None, DeleteHero, RestartTown, LoadGame, ExitToMainMenu, QuitGame }
public enum LocalGameStart { New, Load }

public readonly record struct GameMenuAvailability(
    GameMode Mode, bool CanPause, bool CanSave, bool HasSave, bool Living, bool EmptyCursor)
{
    public bool ShowPersistence => Mode == GameMode.SinglePlayer;
    public bool PauseAuthority => ShowPersistence && CanPause;
    public bool SaveEnabled => PauseAuthority && CanSave && Living && EmptyCursor;
    public bool LoadEnabled => PauseAuthority && CanSave && HasSave;
}

/** Navigation and confirmation state shared by the temporary controls and native screen hooks. */
public sealed class SessionMenuFlow
{
    public SessionMenuPage Page { get; private set; }
    public GameMode Mode { get; private set; }
    public SessionMenuConfirmation Confirmation { get; private set; }
    public bool InGameMenu { get; private set; }
    public bool InOptions { get; private set; }
    public bool BlocksGameInput => InGameMenu || InOptions || Confirmation != SessionMenuConfirmation.None;
    public ClientConnectionOptions? DirectConnection { get; private set; }

    public void RememberDirectConnection(ClientConnectionOptions defaults, bool returningFromRoster)
    {
        if (!returningFromRoster || DirectConnection is null)
            DirectConnection = defaults;
    }

    public void OpenMain()
    {
        Page = SessionMenuPage.Main;
        Mode = GameMode.Unspecified;
        Confirmation = SessionMenuConfirmation.None;
        InGameMenu = InOptions = false;
    }

    public void ChooseMode(GameMode mode)
    {
        if (mode is not (GameMode.SinglePlayer or GameMode.Multiplayer))
            throw new ArgumentOutOfRangeException(nameof(mode));
        Mode = mode;
        Page = SessionMenuPage.Heroes;
    }

    public void CreateHero() => Page = SessionMenuPage.CreateHero;
    public void ShowHeroes() => Page = SessionMenuPage.Heroes;

    public void ChooseHero()
        => Page = Mode == GameMode.SinglePlayer ? SessionMenuPage.SinglePlayerGame : SessionMenuPage.MultiplayerGame;

    public void MultiplayerSetup(bool create) => Page = create ? SessionMenuPage.CreateGame : SessionMenuPage.JoinGame;

    public void Back()
    {
        Page = Page switch {
            SessionMenuPage.CreateGame or SessionMenuPage.JoinGame => SessionMenuPage.MultiplayerGame,
            SessionMenuPage.CreateHero or SessionMenuPage.SinglePlayerGame or SessionMenuPage.MultiplayerGame => SessionMenuPage.Heroes,
            _ => SessionMenuPage.Main,
        };
    }

    public void OpenGameMenu(GameMode mode) { Mode = mode; InGameMenu = true; }
    public void CloseGameMenu() { InGameMenu = InOptions = false; Confirmation = SessionMenuConfirmation.None; }
    public void OpenOptions() => InOptions = true;
    public void CloseOptions() => InOptions = false;

    public void RequestConfirmation(SessionMenuConfirmation action) => Confirmation = action;
    public SessionMenuConfirmation ResolveConfirmation(bool accepted)
    {
        var action = Confirmation;
        Confirmation = SessionMenuConfirmation.None;
        return accepted ? action : SessionMenuConfirmation.None;
    }

    /** Native game selection gates multiplayer difficulty by level and local support. */
    public static bool AllowsDifficulty(GameDifficulty difficulty, GameMode mode, uint heroLevel, bool hostSupportsDifficulty)
        => hostSupportsDifficulty && difficulty switch {
            GameDifficulty.Normal => true,
            GameDifficulty.Nightmare => mode == GameMode.SinglePlayer || heroLevel >= 20,
            GameDifficulty.Hell => mode == GameMode.SinglePlayer || heroLevel >= 30,
            _ => false,
        };
}
