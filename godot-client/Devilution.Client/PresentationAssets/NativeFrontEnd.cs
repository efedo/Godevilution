namespace Devilution.Client.PresentationAssets;

internal enum NativeMainMenuChoice { SinglePlayer, MultiPlayer, Settings, ReplayIntro, ShowCredits, ExitDiablo }

/**
 * mainmenu.cpp MainmenuLoad. The list is the original game's (Single Player, Multi Player, Replay Intro, Show Credits,
 * Exit Diablo) plus DevilutionX's Settings entry in its DevilutionX place; DevilutionX also
 * lists six rows, the last reaching the left-aligned version line's band.
 */
internal static class NativeMainMenu
{
    internal const string Background = "ui_art/mainmenu";
    internal const NativeUiFlags ListFlags = NativeUiFlags.FontSize42 | NativeUiFlags.ColorUiGold | NativeUiFlags.AlignCenter;
    internal const NativeUiFlags VersionFlags = NativeUiFlags.FontSize12 | NativeUiFlags.ColorUiSilverDark;

    internal static readonly IReadOnlyList<(string Text, NativeMainMenuChoice Choice)> Items = [
        ("Single Player", NativeMainMenuChoice.SinglePlayer),
        ("Multi Player", NativeMainMenuChoice.MultiPlayer),
        ("Settings", NativeMainMenuChoice.Settings),
        ("Replay Intro", NativeMainMenuChoice.ReplayIntro),
        ("Show Credits", NativeMainMenuChoice.ShowCredits),
        ("Exit Diablo", NativeMainMenuChoice.ExitDiablo),
    ];

    /** UiAddBackground, UiAddLogo, the font 42 list at (64, 192) with 43-pixel rows and the version line. */
    internal static List<NativeMenuElement> Elements(string version, bool hasWidescreen)
    {
        var elements = new List<NativeMenuElement>(NativeMenuCanvasLayout.Background(Background, hasWidescreen)) {
            NativeMenuCanvasLayout.AddLogo(),
            new NativeMenuList(Items.Select(item => new NativeMenuListItem(item.Text, (int)item.Choice)).ToArray(),
                Items.Count, 64, 192, 510, 43, ListFlags, 5),
            new NativeMenuArtText(version, new(17, NativeMenuCanvasLayout.Height - 36, 605, 21), VersionFlags),
        };
        return elements;
    }

    internal static NativeMainMenuChoice Choice(NativeMenuList list, int index) => (NativeMainMenuChoice)list.Items[index].Value;

    /** MainmenuEsc: Esc moves to the last item, and selects it when it is already focused. */
    internal static bool EscapeSelects(int selectedItem) => selectedItem == Items.Count - 1;
}

/** One hero's selhero stat block; null values draw "--". */
internal readonly record struct NativeHeroStats(int Level, int Strength, int Magic, int Dexterity, int Vitality);

/** The persistent part of the hero screens (selhero_Init): background, logo, title, portrait and stats. */
internal sealed class NativeHeroDialog
{
    internal NativeHeroDialog(IReadOnlyList<NativeMenuElement> elements, NativeMenuArtText title, NativeMenuImage portrait,
        IReadOnlyList<NativeMenuArtText> values)
        => (Elements, Title, Portrait, Values) = (elements, title, portrait, values);

    public IReadOnlyList<NativeMenuElement> Elements { get; }
    public NativeMenuArtText Title { get; }
    public NativeMenuImage Portrait { get; }
    /** Level, Strength, Magic, Dexterity and Vitality. */
    public IReadOnlyList<NativeMenuArtText> Values { get; }

    /** SelheroSetStats, or "--" for New Hero (SelheroListFocus). */
    public void SetStats(NativeHeroStats? stats)
    {
        var values = stats is { } s ? [s.Level, s.Strength, s.Magic, s.Dexterity, s.Vitality] : Array.Empty<int>();
        for (var i = 0; i < Values.Count; i++)
            Values[i].Text = stats is null ? "--" : values[i].ToString(System.Globalization.CultureInfo.InvariantCulture);
    }

    public void SetPortrait(string sheet, int frame)
    {
        Portrait.Sheet = sheet;
        Portrait.Frame = frame;
    }
}

/** The per-step items of a hero screen, with the elements the caller updates or drives. */
internal sealed record NativeHeroScreen(IReadOnlyList<NativeMenuElement> Elements, NativeMenuList? List,
    NativeMenuArtTextButton? Delete, NativeMenuEdit? Edit);

/** ui/menu/hero/hero_selection.cpp and the single-player difficulty step of multi/game_selection.cpp. */
internal static class NativeHeroSelection
{
    internal const string Background = "ui_art/selhero";
    internal const string GameBackground = "ui_art/selgame";
    internal const string Portraits = "ui_art/heros";
    internal const int NameLength = 15;
    internal const string InvalidName = "Invalid name. A name cannot contain spaces, reserved characters, or reserved words.\n";
    private const NativeUiFlags TitleFlags = NativeUiFlags.AlignCenter | NativeUiFlags.FontSize30 | NativeUiFlags.ColorUiSilver;
    private const NativeUiFlags ListFlags = NativeUiFlags.AlignCenter | NativeUiFlags.FontSize24 | NativeUiFlags.ColorUiGold;
    private const NativeUiFlags ButtonFlags = NativeUiFlags.AlignCenter | NativeUiFlags.FontSize30 | NativeUiFlags.ColorUiGold;
    private const NativeUiFlags CenteredButtonFlags = ButtonFlags | NativeUiFlags.VerticalCenter;
    private const NativeUiFlags DeleteBaseFlags = NativeUiFlags.AlignCenter | NativeUiFlags.FontSize30;
    private const NativeUiFlags StatLabelFlags = NativeUiFlags.FontSize12 | NativeUiFlags.ColorUiSilverDark | NativeUiFlags.AlignRight;
    private const NativeUiFlags StatValueFlags = NativeUiFlags.FontSize12 | NativeUiFlags.ColorUiSilverDark | NativeUiFlags.AlignCenter;
    private static readonly int[] ClassPortraits = [0, 1, 2, 2, 1, 0]; // classdat.tsv portrait

    // tables/playerdat attributes.tsv baseStr, baseMag, baseDex and baseVit.
    private static readonly NativeHeroStats[] ClassStats = [
        new(1, 30, 10, 20, 25), new(1, 20, 15, 30, 20), new(1, 15, 35, 15, 20),
        new(1, 25, 15, 25, 20), new(1, 20, 20, 25, 20), new(1, 40, 0, 20, 25),
    ];

    private static readonly string[][] Names = [
        ["Aidan", "Qarak", "Born", "Cathan", "Halbu", "Lenalas", "Maximus", "Vane", "Myrdgar", "Rothat"],
        ["Moreina", "Akara", "Kashya", "Flavie", "Divo", "Oriana", "Iantha", "Shikha", "Basanti", "Elexa"],
        ["Jazreth", "Drognan", "Armin", "Fauztin", "Jere", "Kazzulk", "Ranslor", "Sarnakyle", "Valthek", "Horazon"],
        ["Akyev", "Dvorak", "Kekegi", "Kharazim", "Mikulov", "Shenlong", "Vedenin", "Vhalit", "Vylnas", "Zhota"],
        ["Moreina", "Akara", "Kashya", "Flavie", "Divo", "Oriana", "Iantha", "Shikha", "Basanti", "Elexa"],
        ["Alaric", "Barloc", "Egtheow", "Guthlaf", "Heorogar", "Hrothgar", "Oslaf", "Qual-Kehk", "Ragnar", "Ulf"],
    ];

    /** gfnHeroStats: a new hero's level-1 attributes. */
    internal static NativeHeroStats DefaultStats(uint classId) => ClassStats[classId % (uint)ClassStats.Length];

    /** SelheroGenerateName with rand() % 10 supplied by the caller. */
    internal static string GenerateName(uint classId, int random) => Names[classId % 6][Math.Abs(random % 10)];

    /** LoadHeros' ArtHeroPortraitOrder: the class portrait, or the unknown hero (3, or 5 with six portraits). */
    internal static int PortraitFrame(uint? classId, int portraitFrames)
        => classId is { } id && id < ClassPortraits.Length ? ClassPortraits[id] : portraitFrames >= 6 ? 5 : 3;

    /** ArtHeroOverrides: ui_art/hero{index} replaces the sheet frame when the pack has it. */
    internal static string PortraitOverride(int classIndex) => $"ui_art/hero{classIndex}";

    internal static string ListTitle(bool multiplayer) => multiplayer ? "Multi Player Characters" : "Single Player Characters";

    /**
     * pfile_ui_set_hero_infos adds the heroes in save-slot order, 0 first. The roster keeps creation order, which is
     * that order except that native reuses a deleted hero's slot for the next new hero.
     */
    internal static IReadOnlyList<T> SlotOrder<T>(IReadOnlyList<T> newestFirst) => newestFirst.Reverse().ToArray();

    internal static string NewHeroTitle(bool multiplayer) => multiplayer ? "New Multi Player Hero" : "New Single Player Hero";

    internal static (string Title, string Text) DeleteQuestion(bool multiplayer, string name)
        => (multiplayer ? "Delete Multi Player Hero" : "Delete Single Player Hero",
            $"Are you sure you want to delete the character \"{name}\"?");

    /** SelheroNameSelect checks names only in multiplayer. Returns the native error text, or null. */
    internal static string? NameError(string name, bool multiplayer)
        => multiplayer && !NativeTextInputState.ValidPlayerName(name) ? InvalidName : null;

    /** selhero_Init: the selhero background, logo, title, portrait at (30, 211) and the stat labels and values. */
    internal static NativeHeroDialog Dialog(int portraitFrame)
    {
        var title = new NativeMenuArtText("", new(24, 161, 590, 35), TitleFlags, 3);
        var portrait = new NativeMenuImage(Portraits, new(30, 211, 180, 76), NativeUiFlags.None, frame: portraitFrame);
        var elements = new List<NativeMenuElement> {
            new NativeMenuImage(Background, new(0, 0, 0, 0), NativeUiFlags.AlignCenter),
            NativeMenuCanvasLayout.AddLogo(),
            title,
            portrait,
        };
        const int labelX = 39, valueX = 159, labelWidth = 110, valueWidth = 40, statHeight = 21;
        var values = new List<NativeMenuArtText>();
        void Stat(string label, int y)
        {
            elements.Add(new NativeMenuArtText(label, new(labelX, y, labelWidth, statHeight), StatLabelFlags));
            var value = new NativeMenuArtText("--", new(valueX, y, valueWidth, statHeight), StatValueFlags);
            values.Add(value);
            elements.Add(value);
        }
        Stat("Level:", 323);
        var statY = 358;
        foreach (var label in new[] { "Strength:", "Magic:", "Dexterity:", "Vitality:" }) {
            Stat(label, statY);
            statY += statHeight;
        }
        return new(elements, title, portrait, values);
    }

    private static NativeMenuArtText Heading(string text) => new(text, new(242, 211, 365, 33), TitleFlags, 3);

    /** selhero_List_Init: the heroes then New Hero, six rows of 26 pixels, a scrollbar and OK, Delete and Cancel. */
    internal static NativeHeroScreen List(IReadOnlyList<string> heroes, Action ok, Action delete, Action cancel)
    {
        var items = heroes.Select((name, i) => new NativeMenuListItem(name, i)).Append(new("New Hero", heroes.Count)).ToArray();
        var list = new NativeMenuList(items, 6, 265, 256, 320, 26, ListFlags);
        var deleteButton = new NativeMenuArtTextButton("Delete", delete, new(364, 429, 120, 35),
            DeleteBaseFlags | NativeUiFlags.ColorUiSilver | NativeUiFlags.ElementDisabled);
        return new([
            Heading("Select Hero"), list, new NativeMenuScrollbar(new(585, 244, 25, 178)),
            new NativeMenuArtTextButton("OK", ok, new(239, 429, 120, 35), ButtonFlags),
            deleteButton,
            new NativeMenuArtTextButton("Cancel", cancel, new(489, 429, 144, 35), ButtonFlags),
        ], list, deleteButton, null);
    }

    /** SelheroListFocus: Delete is gold for a saved hero and silver and disabled for New Hero. */
    internal static void SetDeleteEnabled(NativeMenuArtTextButton delete, bool enabled)
        => delete.Flags = DeleteBaseFlags | (enabled ? NativeUiFlags.ColorUiGold : NativeUiFlags.ColorUiSilver | NativeUiFlags.ElementDisabled);

    /** SelheroListSelect for New Hero: "Choose Class", the class list centred in its 176-pixel box, and OK and Cancel. */
    internal static NativeHeroScreen Classes(IReadOnlyList<(string Name, uint ClassId)> classes, Action ok, Action cancel)
    {
        var itemHeight = classes.Count > 4 ? 26 : 33;
        var rows = Math.Min(classes.Count, 6);
        var itemY = 246 + (176 - rows * itemHeight) / 2;
        var list = new NativeMenuList(classes.Select(c => new NativeMenuListItem(c.Name, (int)c.ClassId)).ToArray(), rows,
            264, itemY, 320, itemHeight, ListFlags);
        return new([
            Heading("Choose Class"), list, new NativeMenuScrollbar(new(585, 244, 25, 178)),
            new NativeMenuArtTextButton("OK", ok, new(279, 429, 140, 35), ButtonFlags),
            new NativeMenuArtTextButton("Cancel", cancel, new(429, 429, 144, 35), ButtonFlags),
        ], list, null, null);
    }

    /** SelheroClassSelectorSelect: "Enter Name" and a 15-byte edit at (265, 317). */
    internal static NativeHeroScreen Name(string name, Action ok, Action cancel)
    {
        var edit = new NativeMenuEdit("Enter Name", name, NameLength, false, new(265, 317, 320, 33),
            NativeUiFlags.FontSize24 | NativeUiFlags.ColorUiGold);
        return new([
            Heading("Enter Name"), edit,
            new NativeMenuArtTextButton("OK", ok, new(279, 429, 140, 35), ButtonFlags),
            new NativeMenuArtTextButton("Cancel", cancel, new(429, 429, 144, 35), ButtonFlags),
        ], null, null, edit);
    }

    /** "Save File Exists": Load Game (value 0) or New Game (value 1). */
    internal static NativeHeroScreen Load(Action ok, Action cancel)
    {
        var list = new NativeMenuList([new("Load Game", 0), new("New Game", 1)], 2, 265, 285, 320, 33, ListFlags);
        return new([
            Heading("Save File Exists"), list,
            new NativeMenuArtTextButton("OK", ok, new(279, 427, 140, 35), CenteredButtonFlags),
            new NativeMenuArtTextButton("Cancel", cancel, new(429, 427, 144, 35), CenteredButtonFlags),
        ], list, null, null);
    }
}

/** The selgame list screens: difficulty (selgame_GameSelection_Select) and the quest campaign step added in its style. */
internal static class NativeGameSetup
{
    internal const int DescriptionWidth = 205;
    internal const string CreateGameTitle = "Create Game";
    private const NativeUiFlags TitleFlags = NativeUiFlags.AlignCenter | NativeUiFlags.FontSize30 | NativeUiFlags.ColorUiSilver;
    private const NativeUiFlags ButtonFlags = NativeUiFlags.AlignCenter | NativeUiFlags.VerticalCenter | NativeUiFlags.FontSize30
        | NativeUiFlags.ColorUiGold;

    internal static readonly IReadOnlyList<(string Name, string Description)> Difficulties = [
        ("Normal", "Normal Difficulty\nThis is where a starting character should begin the quest to defeat Diablo."),
        ("Nightmare", "Nightmare Difficulty\nThe denizens of the Labyrinth have been bolstered and will prove to be a greater challenge. This is recommended for experienced characters only."),
        ("Hell", "Hell Difficulty\nThe most powerful of the underworld's creatures lurk at the gateway into Hell. Only the most experienced characters should venture in this realm."),
    ];

    /** Godevilution's quest campaign choice, presented like selgame's game speed step. On is value 1. */
    internal static readonly IReadOnlyList<(string Name, string Description, int Value)> Campaign = [
        ("On", "Quest Campaign On\nThe quests of the original game are offered in town, with their levels and rewards.", 1),
        ("Off", "Quest Campaign Off\nThe game is played without the quests of the original campaign.", 0),
    ];

    /** The label and description shown at the left; the caller word wraps the description at 205 pixels. */
    internal sealed record Screen(IReadOnlyList<NativeMenuElement> Elements, NativeMenuList List, NativeMenuArtText Label,
        NativeMenuArtText Description);

    /** selgame_GameSelection_Select(0): title, focused label and description, the heading, list and OK and CANCEL. */
    internal static Screen Build(string title, string heading, IReadOnlyList<(string Name, int Value)> items, Action ok,
        Action cancel)
    {
        var label = new NativeMenuArtText("", new(34, 211, 205, 33), TitleFlags, 3);
        var description = new NativeMenuArtText("", new(35, 256, DescriptionWidth, 192),
            NativeUiFlags.FontSize12 | NativeUiFlags.ColorUiSilverDark, 1, 16);
        var list = new NativeMenuList(items.Select(item => new NativeMenuListItem(item.Name, item.Value)).ToArray(), items.Count,
            300, 282, 295, 26, NativeUiFlags.AlignCenter | NativeUiFlags.FontSize24 | NativeUiFlags.ColorUiGold);
        var elements = new List<NativeMenuElement>(NativeMenuCanvasLayout.Background(NativeHeroSelection.GameBackground, false)) {
            NativeMenuCanvasLayout.AddLogo(),
            new NativeMenuArtText(title, new(24, 161, 590, 35), TitleFlags, 3),
            label,
            description,
            new NativeMenuArtText(heading, new(299, 211, 295, 35), TitleFlags, 3),
            list,
            new NativeMenuArtTextButton("OK", ok, new(299, 427, 140, 35), ButtonFlags),
            new NativeMenuArtTextButton("CANCEL", cancel, new(449, 427, 140, 35), ButtonFlags),
        };
        return new(elements, list, label, description);
    }

    internal static Screen Difficulty(Action ok, Action cancel)
        => Build(CreateGameTitle, "Select Difficulty", Difficulties.Select((d, i) => (d.Name, i)).ToArray(), ok, cancel);

    internal static Screen QuestCampaign(Action ok, Action cancel)
        => Build(CreateGameTitle, "Quest Campaign", Campaign.Select(c => (c.Name, c.Value)).ToArray(), ok, cancel);

    /** selgame_Diff_Focus and its campaign counterpart: the item name and its wrapped description. */
    internal static void Focus(Screen screen, string name, string description, Func<string, string> wrap)
    {
        screen.Label.Text = name;
        screen.Description.Text = wrap(description);
    }
}
