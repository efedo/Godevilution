using System.Globalization;
using Devilution.Client.Protocol;
using Devilution.Protocol;
using Devilution.Protocol.V1;

namespace Devilution.Client.PresentationAssets;

/**
 * The Classic multiplayer front end's steps, in the order of multi.cpp InitMulti: the connection (selconn), the
 * hero (selhero), then selgame's action list and its create and join steps. Godevilution's quest campaign step takes
 * the place of selgame's game speed step, and a game name step comes before the password, as the host advertises it.
 */
internal enum NativeMultiplayerStep { None, Connection, Heroes, Actions, Difficulty, Campaign, GameName, Password, Address, Connecting }

/** selgame_selectedGame: 0 Create Game, 1 Create Public Game, 2 Join Game, 3 and up a listed game. */
internal enum NativeGameAction { Create = 0, CreatePublic = 1, Join = 2, Listed = 3, Resume = -2 }

/** The step flow and the Esc rules of connection_selection.cpp, hero_selection.cpp and game_selection.cpp. */
internal sealed class NativeMultiplayerFlow
{
    public NativeMultiplayerStep Step { get; private set; }
    public NativeGameAction Action { get; private set; }
    public bool ListedPrivate { get; private set; }
    public bool CampaignStep { get; private set; }
    /** The Select Action item to focus when the list reopens (HighlightedItem). */
    public int HighlightedAction { get; set; }

    /** MAINMENU_MULTIPLAYER: UiSelectProvider. */
    public void Start() => Step = NativeMultiplayerStep.Connection;

    /** SelconnSelect: SNetInitializeProvider runs the hero dialog. */
    public void ChooseConnection() => Step = NativeMultiplayerStep.Heroes;

    /** A remembered direct session; Godevilution's addition to the connection list. */
    public void Resume()
    {
        Action = NativeGameAction.Resume;
        Step = NativeMultiplayerStep.Connecting;
    }

    /** SelheroListEsc: SNetInitializeProvider fails and the connection list reloads. */
    public void HeroesEscape() => Step = NativeMultiplayerStep.Connection;

    /** The hero dialog ends: UiSelectGame starts with the first action highlighted. */
    public void ChooseHero()
    {
        HighlightedAction = 0;
        Step = NativeMultiplayerStep.Actions;
    }

    /** selgame_GameSelection_Esc: UiSelectGame fails and InitMulti shows the connection list again. */
    public void ActionsEscape() => Step = NativeMultiplayerStep.Connection;

    /** selgame_GameSelection_Select. A public listed game joins at once; a private one asks for its password. */
    public void ChooseAction(NativeGameAction action, bool listedPrivate = false)
    {
        Action = action;
        ListedPrivate = listedPrivate;
        Step = action switch {
            NativeGameAction.Create or NativeGameAction.CreatePublic => NativeMultiplayerStep.Difficulty,
            NativeGameAction.Join => NativeMultiplayerStep.Address,
            NativeGameAction.Listed when listedPrivate => NativeMultiplayerStep.Password,
            _ => NativeMultiplayerStep.Connecting,
        };
    }

    /** selgame_Diff_Esc: back to the action list with its first item highlighted. */
    public void DifficultyEscape()
    {
        HighlightedAction = 0;
        Step = NativeMultiplayerStep.Actions;
    }

    /** selgame_Diff_Select; the campaign step stands where the speed step is. */
    public void ChooseDifficulty(bool campaignStep)
    {
        CampaignStep = campaignStep;
        Step = campaignStep ? NativeMultiplayerStep.Campaign : NativeMultiplayerStep.GameName;
    }

    /** selgame_Speed_Esc returns to the difficulty. */
    public void CampaignEscape() => Step = NativeMultiplayerStep.Difficulty;

    public void ChooseCampaign() => Step = NativeMultiplayerStep.GameName;

    public void GameNameEscape() => Step = CampaignStep ? NativeMultiplayerStep.Campaign : NativeMultiplayerStep.Difficulty;

    /** selgame_Speed_Select: a public game is created without a password. */
    public void ChooseGameName()
        => Step = Action == NativeGameAction.Create ? NativeMultiplayerStep.Password : NativeMultiplayerStep.Connecting;

    /** The address edit's Esc is selgame_GameSelection_Init. */
    public void AddressEscape() => Step = NativeMultiplayerStep.Actions;

    public void ChooseAddress() => Step = NativeMultiplayerStep.Password;

    /** selgame_Password_Esc: Join Game returns to the address; a created game to the step before. */
    public void PasswordEscape() => Step = Action switch {
        NativeGameAction.Join => NativeMultiplayerStep.Address,
        NativeGameAction.Create => NativeMultiplayerStep.GameName,
        _ => NativeMultiplayerStep.Actions,
    };

    public void ChoosePassword() => Step = NativeMultiplayerStep.Connecting;

    /** Joining allows an empty password (selgame_Password_Init's allowEmpty). */
    public bool PasswordAllowsEmpty => Action is NativeGameAction.Join or NativeGameAction.Listed;

    /** The first snapshot arrived: the front end is done. */
    public void Connected() => Step = NativeMultiplayerStep.None;

    /**
     * The progress dialog covers whichever page started the connection: Resume Session connects from the
     * connection list on the hero page. Main means the connection ended and selgame's step comes back instead.
     */
    public bool ShowsProgress(SessionMenuPage page) => Step == NativeMultiplayerStep.Connecting && page != SessionMenuPage.Main;

    /**
     * The connection ended before the game: a failed join returns to its password (or the list for a public
     * listed game), a failed create to its last entry, a cancelled one to the action list (msg_wait_resync).
     * A remembered session returns to the connection list either way.
     */
    public void ConnectionEnded(bool cancelled)
    {
        if (Action == NativeGameAction.Resume) {
            Step = NativeMultiplayerStep.Connection;
            return;
        }
        Step = cancelled ? NativeMultiplayerStep.Actions : Action switch {
            NativeGameAction.Join or NativeGameAction.Create => NativeMultiplayerStep.Password,
            NativeGameAction.Listed when ListedPrivate => NativeMultiplayerStep.Password,
            NativeGameAction.CreatePublic => NativeMultiplayerStep.GameName,
            _ => NativeMultiplayerStep.Actions,
        };
    }
}

/** ui/menu/multi/connection_selection.cpp, with the connections this client has. */
internal static class NativeConnectionSelection
{
    internal const string Background = "ui_art/selconn";
    internal const string Title = "Multi Player Game";
    /** ConnectionNames[SELCONN_TCP]: the client joins an authoritative server over TCP. */
    internal const string TcpName = "Client-Server (TCP)";
    /** Godevilution's addition: the session this client left, kept by its resume token. */
    internal const string ResumeName = "Resume Session";
    internal const int Tcp = 1;
    internal const int ResumeValue = 2;
    internal const int DescriptionWidth = 205;
    /** MAX_PLRS. */
    internal const int MaxPlayers = 4;
    private const NativeUiFlags TitleFlags = NativeUiFlags.AlignCenter | NativeUiFlags.FontSize30 | NativeUiFlags.ColorUiSilver;
    private const NativeUiFlags SmallFlags = NativeUiFlags.FontSize12 | NativeUiFlags.ColorUiSilverDark;
    private const NativeUiFlags ButtonFlags = NativeUiFlags.AlignCenter | NativeUiFlags.VerticalCenter | NativeUiFlags.FontSize30
        | NativeUiFlags.ColorUiGold;

    internal sealed record Screen(IReadOnlyList<NativeMenuElement> Elements, NativeMenuList List, NativeMenuArtText MaxPlayers,
        NativeMenuArtText Description);

    /** SelconnLoad: the texts at the left, "Select Connection" and its list at the right, OK and Cancel. */
    internal static Screen Build(bool resumable, bool hasWidescreen, Action ok, Action cancel)
    {
        var items = new List<NativeMenuListItem> { new(TcpName, Tcp) };
        if (resumable) items.Add(new(ResumeName, ResumeValue));
        var maxPlayers = new NativeMenuArtText("", new(35, 218, DescriptionWidth, 21), SmallFlags);
        var description = new NativeMenuArtText("", new(35, 275, DescriptionWidth, 66), SmallFlags, 1, 16);
        var list = new NativeMenuList(items, items.Count, 305, 256, 285, 26,
            NativeUiFlags.AlignCenter | NativeUiFlags.FontSize12 | NativeUiFlags.VerticalCenter | NativeUiFlags.ColorUiGoldDark);
        var elements = new List<NativeMenuElement>(NativeMenuCanvasLayout.Background(Background, hasWidescreen)) {
            NativeMenuCanvasLayout.AddLogo(),
            new NativeMenuArtText(Title, new(24, 161, 590, 35), TitleFlags, 3),
            maxPlayers,
            new NativeMenuArtText("Requirements:", new(35, 256, DescriptionWidth, 21), SmallFlags),
            description,
            new NativeMenuArtText("no gateway needed", new(30, 356, 220, 31),
                NativeUiFlags.AlignCenter | NativeUiFlags.FontSize24 | NativeUiFlags.ColorUiSilver, 0),
            new NativeMenuArtText("", new(35, 393, DescriptionWidth, 21), NativeUiFlags.AlignCenter | SmallFlags),
            new NativeMenuArtText("Select Connection", new(300, 211, 295, 33), TitleFlags, 3),
            new NativeMenuArtTextButton("Change Gateway", () => { }, new(16, 427, 250, 35), ButtonFlags | NativeUiFlags.ElementHidden),
            list,
            new NativeMenuArtTextButton("OK", ok, new(299, 427, 140, 35), ButtonFlags),
            new NativeMenuArtTextButton("Cancel", cancel, new(454, 427, 144, 35), ButtonFlags),
        };
        return new(elements, list, maxPlayers, description);
    }

    /** SelconnFocus: "Players Supported" and the unwrapped requirement text. */
    internal static (string MaxPlayers, string Description) Focus(int value, string? resumeEndpoint)
        => ($"Players Supported: {MaxPlayers}", value == ResumeValue
            ? $"The session this client left on {resumeEndpoint} must still be running."
            : "All computers must be connected to a TCP-compatible network.");
}

/** A game the local discovery directory lists, as the selgame list shows it. */
internal readonly record struct NativeListedGame(string Name, GameDifficulty Difficulty, bool Private);

/** ui/menu/multi/game_selection.cpp: the action list, the address and password edits and their messages. */
internal static class NativeGameSelection
{
    internal const string Background = "ui_art/selgame";
    internal const string ErrorTitle = "Multi Player Game";
    internal const string UnknownError = "Unknown network error";
    internal const string CreateTitle = "Create Game";
    internal static readonly string JoinTitle = $"Join {NativeConnectionSelection.TcpName} Games";
    /** UiEdit sizes, the terminating byte included: 127-byte addresses and 14-byte passwords, as native. */
    internal const int AddressLength = 128;
    internal const int PasswordLength = 15;
    /** The host advertises names of 1 to 31 printable characters (LocalMenuHost.IsGameName). */
    internal const int GameNameLength = 32;
    /** Not native: Godevilution lists the games hosted on this computer, where ZeroTier lists public games. */
    internal const string ListedHeading = "Local Games";
    private const NativeUiFlags TitleFlags = NativeUiFlags.AlignCenter | NativeUiFlags.FontSize30 | NativeUiFlags.ColorUiSilver;
    private const NativeUiFlags DescriptionFlags = NativeUiFlags.FontSize12 | NativeUiFlags.ColorUiSilverDark;
    private const NativeUiFlags ButtonFlags = NativeUiFlags.AlignCenter | NativeUiFlags.VerticalCenter | NativeUiFlags.FontSize30
        | NativeUiFlags.ColorUiGold;
    private const NativeUiFlags EditFlags = NativeUiFlags.FontSize24 | NativeUiFlags.ColorUiGold;

    internal sealed record Screen(IReadOnlyList<NativeMenuElement> Elements, NativeMenuList? List, NativeMenuArtText Description,
        NativeMenuEdit? Edit);

    private static List<NativeMenuElement> Common(string title, bool hasWidescreen)
        => new(NativeMenuCanvasLayout.Background(Background, hasWidescreen)) {
            NativeMenuCanvasLayout.AddLogo(),
            new NativeMenuArtText(title, new(24, 161, 590, 35), TitleFlags, 3),
        };

    private static NativeMenuArtText DescriptionText(string text)
        => new(text, new(35, 256, NativeGameSetup.DescriptionWidth, 192), DescriptionFlags, 1, 16);

    private static void AddButtons(List<NativeMenuElement> elements, Action ok, Action cancel)
    {
        elements.Add(new NativeMenuArtTextButton("OK", ok, new(299, 427, 140, 35), ButtonFlags));
        elements.Add(new NativeMenuArtTextButton("CANCEL", cancel, new(449, 427, 140, 35), ButtonFlags));
    }

    /**
     * UiInitGameSelectionList: Create Game, Create Public Game and Join Game, then, as ZeroTier's public games are,
     * an empty row, the disabled heading and the listed games or "None".
     */
    internal static Screen Actions(IReadOnlyList<NativeListedGame>? games, bool hasWidescreen, Action ok, Action cancel)
    {
        var items = new List<NativeMenuListItem> {
            new("Create Game", (int)NativeGameAction.Create, NativeUiFlags.ColorUiGold),
            new("Create Public Game", (int)NativeGameAction.CreatePublic, NativeUiFlags.ColorUiGold),
            new("Join Game", (int)NativeGameAction.Join, NativeUiFlags.ColorUiGold),
        };
        if (games is not null) {
            items.Add(new("", -1, NativeUiFlags.ElementDisabled));
            items.Add(new(ListedHeading, -1, NativeUiFlags.ElementDisabled | NativeUiFlags.ColorWhitegold));
            if (games.Count == 0)
                items.Add(new("None", -1, NativeUiFlags.ElementDisabled | NativeUiFlags.ColorUiSilver));
            for (var i = 0; i < games.Count; i++)
                items.Add(new(games[i].Name, (int)NativeGameAction.Listed + i, NativeUiFlags.ColorUiGold));
        }
        var elements = Common(NativeConnectionSelection.TcpName, hasWidescreen);
        elements.Insert(elements.Count - 1, new NativeMenuScrollbar(new(590, 244, 25, 178)));
        var description = DescriptionText("");
        var list = new NativeMenuList(items, 6, 305, 255, 285, 26, NativeUiFlags.AlignCenter | NativeUiFlags.FontSize24);
        elements.Add(new NativeMenuArtText("Description:", new(35, 211, 205, 192), NativeUiFlags.FontSize24 | NativeUiFlags.ColorUiSilver));
        elements.Add(description);
        elements.Add(new NativeMenuArtText("Select Action", new(300, 211, 295, 33), TitleFlags, 3));
        elements.Add(list);
        AddButtons(elements, ok, cancel);
        return new(elements, list, description, null);
    }

    /** RefreshGameList's update interval, in milliseconds. */
    internal const ulong RefreshInterval = 5000;

    /**
     * UiInitGameSelectionList(search): the item of the game named `search` when it is still listed, otherwise the
     * highlighted index, clamped to the list.
     */
    internal static int SelectedItem(IReadOnlyList<int> values, IReadOnlyList<NativeListedGame> games, string? search, int highlighted)
    {
        if (search is { Length: > 0 }) {
            for (var i = 0; i < values.Count; i++) {
                var game = values[i] - (int)NativeGameAction.Listed;
                if (game >= 0 && game < games.Count && games[game].Name == search) return i;
            }
        }
        return Math.Max(0, Math.Min(highlighted, values.Count - 1));
    }

    /** selgame_GameSelection_Focus: the unwrapped description of an action or a listed game. */
    internal static string ActionDescription(int value, IReadOnlyList<NativeListedGame> games)
    {
        switch (value) {
        case (int)NativeGameAction.Create: return "Create a new game with a difficulty setting of your choice.";
        case (int)NativeGameAction.CreatePublic:
            return "Create a new public game that anyone can join with a difficulty setting of your choice.";
        case (int)NativeGameAction.Join: return "Enter an IP or a hostname to join a game already in progress.";
        }
        if (value < (int)NativeGameAction.Listed || value - (int)NativeGameAction.Listed >= games.Count) return "";
        var game = games[value - (int)NativeGameAction.Listed];
        // Not native: a password-protected game on this computer is listed too.
        var first = game.Private ? "Join the private game already in progress." : "Join the public game already in progress.";
        return $"{first}\n\nDifficulty: {DifficultyName(game.Difficulty)}";
    }

    internal static string DifficultyName(GameDifficulty difficulty) => difficulty switch {
        GameDifficulty.Nightmare => "Nightmare",
        GameDifficulty.Hell => "Hell",
        _ => "Normal",
    };

    /** The Join Game address edit: "Enter address" and a 128-byte edit, the previous address prefilled. */
    internal static Screen Address(string previous, string description, bool hasWidescreen, Action ok, Action cancel)
    {
        const string hint = "Enter address";
        var elements = Common(JoinTitle, hasWidescreen);
        var text = DescriptionText(description);
        var edit = new NativeMenuEdit(hint, previous, AddressLength, false, new(305, 314, 285, 33), EditFlags);
        elements.Add(new NativeMenuArtText("", new(34, 211, 205, 33), TitleFlags, 3));
        elements.Add(text);
        elements.Add(new NativeMenuArtText(hint, new(305, 211, 285, 33), TitleFlags, 3));
        elements.Add(edit);
        AddButtons(elements, ok, cancel);
        return new(elements, null, text, edit);
    }

    /** selgame_Password_Init: the connection title, "Description:", and a 15-byte password edit. */
    internal static Screen Password(bool allowEmpty, string description, bool hasWidescreen, Action ok, Action cancel)
        => Entry(NativeConnectionSelection.TcpName, "Enter Password", "", PasswordLength, allowEmpty, description, hasWidescreen,
            ok, cancel);

    /** The game name the host advertises, entered like the password; prefilled with the hero's game. */
    internal static Screen GameName(string value, string description, bool hasWidescreen, Action ok, Action cancel)
        => Entry(CreateTitle, "Enter Game Name", value, GameNameLength, false, description, hasWidescreen, ok, cancel);

    private static Screen Entry(string title, string heading, string value, int length, bool allowEmpty, string description,
        bool hasWidescreen, Action ok, Action cancel)
    {
        var elements = Common(title, hasWidescreen);
        var text = DescriptionText(description);
        var edit = new NativeMenuEdit(heading, value, length, allowEmpty, new(305, 314, 285, 33), EditFlags);
        elements.Add(new NativeMenuArtText("Description:", new(35, 211, 205, 192), NativeUiFlags.FontSize24 | NativeUiFlags.ColorUiSilver));
        elements.Add(text);
        elements.Add(new NativeMenuArtText(heading, new(305, 211, 285, 33), TitleFlags, 3));
        elements.Add(edit);
        AddButtons(elements, ok, cancel);
        return new(elements, null, text, edit);
    }

    internal static string DefaultGameName(string heroName)
    {
        var name = $"{heroName}'s Game";
        return name[..Math.Min(name.Length, GameNameLength - 1)];
    }

    /** IsDifficultyAllowed: the native level gate, or null when the hero may enter. */
    internal static string? LevelGate(GameDifficulty difficulty, uint heroLevel)
        => difficulty switch {
            GameDifficulty.Nightmare when heroLevel < NativeMultiplayerDifficulty.MinimumLevel(difficulty)
                => "Your character must reach level 20 before you can enter a multiplayer game of Nightmare difficulty.",
            GameDifficulty.Hell when heroLevel < NativeMultiplayerDifficulty.MinimumLevel(difficulty)
                => "Your character must reach level 30 before you can enter a multiplayer game of Hell difficulty.",
            _ => null,
        };

    /**
     * The address edit names a host and, optionally, a port: "host", "host:port", "[v6]" or "[v6]:port". A bare IPv6
     * address has no port. The port defaults to the configured one.
     */
    internal static bool TryParseAddress(string text, int defaultPort, out string host, out int port)
    {
        host = "";
        port = defaultPort;
        var value = text.Trim();
        if (value.Length == 0) return false;
        string? portText = null;
        if (value[0] == '[') {
            var close = value.IndexOf(']');
            if (close < 2) return false;
            host = value[1..close];
            var rest = value[(close + 1)..];
            if (rest.Length > 0) {
                if (rest[0] != ':') return false;
                portText = rest[1..];
            }
        } else {
            var colon = value.IndexOf(':');
            if (colon >= 0 && colon == value.LastIndexOf(':')) {
                host = value[..colon];
                portText = value[(colon + 1)..];
            } else {
                host = value;
            }
        }
        if (host.Length == 0 || host.Any(char.IsWhiteSpace)) return false;
        if (portText is null) return true;
        return int.TryParse(portText, NumberStyles.None, CultureInfo.InvariantCulture, out port) && port is >= 1 and <= 65535;
    }

    /** The address shown again in the edit: IPv6 hosts in brackets, the port when it is not the default. */
    internal static string FormatAddress(string host, int port, int defaultPort)
    {
        var shown = host.Contains(':') ? $"[{host}]" : host;
        return port == defaultPort ? shown : $"{shown}:{port.ToString(CultureInfo.InvariantCulture)}";
    }
}

/** ui/menu/progress.cpp over a black screen, with the original's caption above the bar. */
internal static class NativeProgressDialog
{
    /** spopup as the pack keeps it for progress.cpp: drawn without the colour key. */
    internal const string PopupSheet = "ui_art/progress-popup";
    internal const string BarSheet = "ui_art/prog_bg";
    internal const string FillSheet = "ui_art/prog_fil";
    internal const string Connecting = "Connecting...";
    /** GetCenterOffset(280) and GetCenterOffset(144) on the 640x480 surface. */
    internal const int X = 180, Y = 168;
    /** GetCenterOffset(227), 52 pixels below the popup. */
    internal const int BarX = 206, BarY = Y + 52, BarWidth = 227;

    internal enum Phase { StartingHost, Connecting, Admitting }

    internal sealed record Screen(IReadOnlyList<NativeMenuElement> Elements, NativeMenuImage Fill);

    /** ProgressRenderBackground and ProgressLoadForeground: popup, bar, fill and the Cancel button at (265, 267). */
    internal static Screen Build(string caption, Action cancel)
    {
        var fill = new NativeMenuImage(FillSheet, new(BarX, BarY, BarWidth, 0)) { ClipRight = BarX };
        return new([
            new NativeMenuImage(PopupSheet, new(X, Y, 280, 140)),
            new NativeMenuImage(BarSheet, new(BarX, BarY, BarWidth, 0)),
            fill,
            // Not in DevilutionX's progress.cpp: the original dialog named what it waits for.
            new NativeMenuDialogText(caption, new(X + 20, Y + 20, 240, 20), NativeUiFlags.AlignCenter | NativeUiFlags.ColorDialogWhite),
            new NativeMenuButton("Cancel", cancel, new(265, 267, NativeMenuButton.DialogButtonWidth, NativeMenuButton.DialogButtonHeight)),
        ], fill);
    }

    /** The client has no turn count to wait for; the bar stands at the phase of the connection. */
    internal static int Progress(Phase phase) => phase switch {
        Phase.StartingHost => 0,
        Phase.Connecting => 40,
        _ => 80,
    };

    /** ProgressRenderForeground: the fill is cut at 227 * progress / 100. */
    internal static void SetProgress(Screen screen, int progress)
        => screen.Fill.ClipRight = BarX + BarWidth * Math.Clamp(progress, 0, 100) / 100;
}
