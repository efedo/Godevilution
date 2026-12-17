using Devilution.Client.PresentationAssets;
using Xunit;

namespace Devilution.Client.Protocol.Tests;

/** Classic front-end screens against legacy-native/ui/menu (mainmenu.cpp, hero_selection.cpp, game_selection.cpp). */
public sealed class NativeFrontEndTests
{
    private static (int X, int Y, int W, int H) R(NativeUiRect rect) => (rect.X, rect.Y, rect.Width, rect.Height);

    private static (string Text, int X, int Y, int W, int H, uint Flags)[] Buttons(IEnumerable<NativeMenuElement> elements)
        => elements.OfType<NativeMenuArtTextButton>().Select(b => (b.Text, b.Rect.X, b.Rect.Y, b.Rect.Width, b.Rect.Height, (uint)b.Flags))
            .ToArray();

    [Fact]
    public void MainMenuHasTheOriginalItemsPlusSettingsInAFortyTwoPointGoldList()
    {
        var elements = NativeMainMenu.Elements("Godevilution", hasWidescreen: true);

        Assert.Equal(["ui_art/mainmenuw", "ui_art/mainmenu", "ui_art/smlogo"], elements.OfType<NativeMenuImage>().Select(i => i.Sheet));
        var list = elements.OfType<NativeMenuList>().Single();
        Assert.Equal(["Single Player", "Multi Player", "Settings", "Replay Intro", "Show Credits", "Exit Diablo"],
            list.Items.Select(item => item.Text));
        Assert.Equal((64, 192, 510, 43 * 6), R(list.Rect));
        Assert.Equal(6, list.ViewportSize);
        Assert.Equal(5, list.Spacing);
        Assert.Equal(NativeUiFlags.FontSize42 | NativeUiFlags.ColorUiGold | NativeUiFlags.AlignCenter, list.Flags);
        var version = elements.OfType<NativeMenuArtText>().Single();
        Assert.Equal("Godevilution", version.Text);
        Assert.Equal((17, 444, 605, 21), R(version.Rect));
        Assert.Equal(NativeUiFlags.FontSize12 | NativeUiFlags.ColorUiSilverDark, version.Flags);
        Assert.Equal(NativeMainMenuChoice.ReplayIntro, NativeMainMenu.Choice(list, 3));
    }

    [Fact]
    public void MainMenuEscapeMovesToExitThenSelectsIt()
    {
        var elements = NativeMainMenu.Elements("", hasWidescreen: false);
        var list = elements.OfType<NativeMenuList>().Single();
        var chosen = new List<NativeMainMenuChoice>();
        NativeMenuNavigation? navigation = null;
        navigation = new NativeMenuNavigation(elements, null, index => chosen.Add(NativeMainMenu.Choice(list, index)), () => {
            if (NativeMainMenu.EscapeSelects(navigation!.SelectedItem)) chosen.Add(NativeMainMenuChoice.ExitDiablo);
            else navigation.SetSelectedItem(NativeMainMenu.Items.Count - 1);
        }, itemsWraps: true);

        navigation.HandleAction(NativeMenuAction.Back);
        Assert.Empty(chosen);
        Assert.Equal(5, navigation.SelectedItem);
        navigation.HandleAction(NativeMenuAction.Back);
        Assert.Equal([NativeMainMenuChoice.ExitDiablo], chosen);

        // The list wraps: Down from Exit returns to Single Player.
        navigation.HandleAction(NativeMenuAction.Down);
        navigation.HandleAction(NativeMenuAction.Select);
        Assert.Equal(NativeMainMenuChoice.SinglePlayer, chosen[^1]);
    }

    [Fact]
    public void HeroDialogPlacesTitlePortraitAndStatBlock()
    {
        var dialog = NativeHeroSelection.Dialog(3);

        Assert.Equal((24, 161, 590, 35), R(dialog.Title.Rect));
        Assert.Equal(3, dialog.Title.Spacing);
        Assert.Equal((30, 211, 180, 76), R(dialog.Portrait.Rect));
        Assert.Equal(("ui_art/heros", 3), (dialog.Portrait.Sheet, dialog.Portrait.Frame));
        Assert.Equal("ui_art/selhero", ((NativeMenuImage)dialog.Elements[0]).Sheet);
        var labels = dialog.Elements.OfType<NativeMenuArtText>().Where(text => text.Text.EndsWith(':')).ToArray();
        Assert.Equal(["Level:", "Strength:", "Magic:", "Dexterity:", "Vitality:"], labels.Select(label => label.Text));
        Assert.Equal([323, 358, 379, 400, 421], labels.Select(label => label.Rect.Y));
        Assert.All(labels, label => Assert.Equal((39, 110, 21), (label.Rect.X, label.Rect.Width, label.Rect.Height)));
        Assert.All(dialog.Values, value => Assert.Equal((159, 40), (value.Rect.X, value.Rect.Width)));
        Assert.Equal(NativeUiFlags.FontSize12 | NativeUiFlags.ColorUiSilverDark | NativeUiFlags.AlignRight, labels[0].Flags);
        Assert.Equal(NativeUiFlags.FontSize12 | NativeUiFlags.ColorUiSilverDark | NativeUiFlags.AlignCenter, dialog.Values[0].Flags);

        Assert.All(dialog.Values, value => Assert.Equal("--", value.Text));
        dialog.SetStats(NativeHeroSelection.DefaultStats(2));
        Assert.Equal(["1", "15", "35", "15", "20"], dialog.Values.Select(value => value.Text));
        dialog.SetStats(null);
        Assert.All(dialog.Values, value => Assert.Equal("--", value.Text));
    }

    [Fact]
    public void HeroListShowsHeroesThenNewHeroInSixRows()
    {
        var screen = NativeHeroSelection.List(["Aidan", "Born", "Vane", "Halbu", "Rothat", "Maximus", "Qarak"], () => { }, () => { }, () => { });

        var list = screen.List!;
        Assert.Equal(["Aidan", "Born", "Vane", "Halbu", "Rothat", "Maximus", "Qarak", "New Hero"], list.Items.Select(i => i.Text));
        Assert.Equal(7, list.Items[^1].Value);
        Assert.Equal((265, 256, 320, 26 * 6), R(list.Rect));
        Assert.Equal(NativeUiFlags.AlignCenter | NativeUiFlags.FontSize24 | NativeUiFlags.ColorUiGold, list.Flags);
        Assert.Equal((585, 244, 25, 178), R(screen.Elements.OfType<NativeMenuScrollbar>().Single().Rect));
        var heading = screen.Elements.OfType<NativeMenuArtText>().Single();
        Assert.Equal(("Select Hero", 242, 211, 365, 33), (heading.Text, heading.Rect.X, heading.Rect.Y, heading.Rect.Width, heading.Rect.Height));
        const NativeUiFlags gold = NativeUiFlags.AlignCenter | NativeUiFlags.FontSize30 | NativeUiFlags.ColorUiGold;
        const NativeUiFlags disabled = NativeUiFlags.AlignCenter | NativeUiFlags.FontSize30 | NativeUiFlags.ColorUiSilver
            | NativeUiFlags.ElementDisabled;
        Assert.Equal([
            ("OK", 239, 429, 120, 35, (uint)gold), ("Delete", 364, 429, 120, 35, (uint)disabled), ("Cancel", 489, 429, 144, 35, (uint)gold),
        ], Buttons(screen.Elements));

        NativeHeroSelection.SetDeleteEnabled(screen.Delete!, true);
        Assert.Equal(gold, screen.Delete!.Flags);
        Assert.False(screen.Delete.IsNotInteractive);
        NativeHeroSelection.SetDeleteEnabled(screen.Delete, false);
        Assert.True(screen.Delete.IsNotInteractive);
    }

    [Fact]
    public void HeroListScrollsAndOnlyDeletesSavedHeroes()
    {
        string[] heroes = ["A", "B", "C", "D", "E", "F", "G", "H"];
        var deleted = new List<int>();
        NativeMenuNavigation? navigation = null;
        var screen = NativeHeroSelection.List(heroes, () => navigation!.Select(), () => navigation!.YesNo(), () => { });
        var focused = new List<int>();
        navigation = new NativeMenuNavigation(screen.Elements, index => {
            focused.Add(index);
            NativeHeroSelection.SetDeleteEnabled(screen.Delete!, index < heroes.Length);
        }, null, null, yesNo: () => {
            if (navigation!.SelectedItem >= heroes.Length) return false;
            deleted.Add(navigation.SelectedItem);
            return true;
        }, selectedItem: 7);

        Assert.Equal(2, navigation.ListOffset); // the selected hero is scrolled into the six visible rows
        Assert.False(screen.Elements.OfType<NativeMenuScrollbar>().Single().IsHidden);
        navigation.HandleAction(NativeMenuAction.Delete);
        Assert.Equal([7], deleted);
        navigation.HandleAction(NativeMenuAction.Down);
        Assert.Equal(8, navigation.SelectedItem);
        Assert.True(screen.Delete!.IsNotInteractive);
        navigation.HandleAction(NativeMenuAction.Delete);
        Assert.Equal([7], deleted);
        navigation.HandleAction(NativeMenuAction.Down); // no wrap
        Assert.Equal(8, navigation.SelectedItem);
        Assert.Equal([7, 8], focused);
    }

    [Theory]
    [InlineData(3, 33, 3, 284)]
    [InlineData(4, 33, 4, 268)]
    [InlineData(5, 26, 5, 269)]
    [InlineData(6, 26, 6, 256)]
    public void ClassListIsCentredInItsBox(int count, int itemHeight, int rows, int y)
    {
        var classes = Enumerable.Range(0, count).Select(i => ($"Class {i}", (uint)i)).ToArray();
        var screen = NativeHeroSelection.Classes(classes, () => { }, () => { });

        var list = screen.List!;
        Assert.Equal((264, y, 320, itemHeight * rows), R(list.Rect));
        Assert.Equal(itemHeight, list.ItemHeight);
        Assert.Equal(["Choose Class"], screen.Elements.OfType<NativeMenuArtText>().Select(text => text.Text));
        Assert.Equal([("OK", 279, 429), ("Cancel", 429, 429)], Buttons(screen.Elements).Select(b => (b.Text, b.X, b.Y)));
        Assert.Equal([140, 144], Buttons(screen.Elements).Select(b => b.W));
    }

    [Fact]
    public void NameEntryRefusesAnEmptyNameAndKeepsFifteenBytes()
    {
        var selected = 0;
        var screen = NativeHeroSelection.Name("", () => { }, () => { });
        var navigation = new NativeMenuNavigation(screen.Elements, null, _ => selected++, () => { });
        var edit = screen.Edit!;

        Assert.Equal((265, 317, 320, 33), R(edit.Rect));
        Assert.Equal(15, edit.MaxLength);
        Assert.False(edit.AllowEmpty);
        Assert.Equal(NativeUiFlags.FontSize24 | NativeUiFlags.ColorUiGold, edit.Flags);
        Assert.Same(edit.State, navigation.TextInput);

        navigation.HandleAction(NativeMenuAction.Select);
        Assert.Equal(0, selected);
        navigation.TextInput!.Type("Diablo");
        navigation.HandleAction(NativeMenuAction.Select);
        Assert.Equal(1, selected);
        Assert.Equal("Diablo", edit.Applied);
        Assert.Null(navigation.TextInput);
    }

    [Theory]
    [InlineData("Aidan", false, true)]
    [InlineData("two words", false, true)] // single player names are not checked
    [InlineData("two words", true, false)]
    [InlineData("Aidan", true, true)]
    [InlineData("", true, false)]
    public void NameValidationIsMultiplayerOnly(string name, bool multiplayer, bool valid)
    {
        var error = NativeHeroSelection.NameError(name, multiplayer);

        Assert.Equal(valid, error is null);
        if (!valid) Assert.Equal(NativeHeroSelection.InvalidName, error);
    }

    [Fact]
    public void SaveFileExistsOffersLoadThenNewGame()
    {
        var screen = NativeHeroSelection.Load(() => { }, () => { });

        Assert.Equal(["Save File Exists"], screen.Elements.OfType<NativeMenuArtText>().Select(text => text.Text));
        Assert.Equal([("Load Game", 0), ("New Game", 1)], screen.List!.Items.Select(item => (item.Text, item.Value)));
        Assert.Equal((265, 285, 320, 66), R(screen.List.Rect));
        const NativeUiFlags flags = NativeUiFlags.AlignCenter | NativeUiFlags.VerticalCenter | NativeUiFlags.FontSize30
            | NativeUiFlags.ColorUiGold;
        Assert.Equal([("OK", 279, 427, 140, 35, (uint)flags), ("Cancel", 429, 427, 144, 35, (uint)flags)], Buttons(screen.Elements));
    }

    [Fact]
    public void DifficultyStepFollowsSelgame()
    {
        var screen = NativeGameSetup.Difficulty(() => { }, () => { });

        Assert.Equal(["ui_art/selgame", "ui_art/smlogo"], screen.Elements.OfType<NativeMenuImage>().Select(image => image.Sheet));
        var texts = screen.Elements.OfType<NativeMenuArtText>().ToArray();
        Assert.Equal([("Create Game", 24, 161, 590, 35), ("", 34, 211, 205, 33), ("", 35, 256, 205, 192), ("Select Difficulty", 299, 211, 295, 35)],
            texts.Select(t => (t.Text, t.Rect.X, t.Rect.Y, t.Rect.Width, t.Rect.Height)));
        Assert.Equal(16, screen.Description.LineHeight);
        Assert.Equal(["Normal", "Nightmare", "Hell"], screen.List.Items.Select(item => item.Text));
        Assert.Equal((300, 282, 295, 78), R(screen.List.Rect));
        Assert.Equal([("OK", 299, 427), ("CANCEL", 449, 427)], Buttons(screen.Elements).Select(b => (b.Text, b.X, b.Y)));

        NativeGameSetup.Focus(screen, "Hell", NativeGameSetup.Difficulties[2].Description, text => text.ToUpperInvariant());
        Assert.Equal("Hell", screen.Label.Text);
        Assert.StartsWith("HELL DIFFICULTY\nTHE MOST POWERFUL", screen.Description.Text);
    }

    [Fact]
    public void QuestCampaignStepUsesTheSameLayoutWithOnFirst()
    {
        var screen = NativeGameSetup.QuestCampaign(() => { }, () => { });

        Assert.Equal([("On", 1), ("Off", 0)], screen.List.Items.Select(item => (item.Text, item.Value)));
        Assert.Contains(screen.Elements.OfType<NativeMenuArtText>(), text => text.Text == "Quest Campaign" && text.Rect.X == 299);
        Assert.Equal((300, 282, 295, 52), R(screen.List.Rect));
    }

    [Fact]
    public void ClassDataMatchesTheNativeTables()
    {
        Assert.Equal(new NativeHeroStats(1, 30, 10, 20, 25), NativeHeroSelection.DefaultStats(0));
        Assert.Equal(new NativeHeroStats(1, 20, 15, 30, 20), NativeHeroSelection.DefaultStats(1));
        Assert.Equal(new NativeHeroStats(1, 40, 0, 20, 25), NativeHeroSelection.DefaultStats(5));
        Assert.Equal("Aidan", NativeHeroSelection.GenerateName(0, 0));
        Assert.Equal("Horazon", NativeHeroSelection.GenerateName(2, 19));
        Assert.Equal("Elexa", NativeHeroSelection.GenerateName(4, 9));
        Assert.Equal([0, 1, 2, 2, 1, 0], Enumerable.Range(0, 6).Select(c => NativeHeroSelection.PortraitFrame((uint)c, 4)));
        Assert.Equal(3, NativeHeroSelection.PortraitFrame(null, 4));
        Assert.Equal(5, NativeHeroSelection.PortraitFrame(null, 6));
        Assert.Equal("ui_art/hero6", NativeHeroSelection.PortraitOverride(6));
        Assert.Equal(("Delete Single Player Hero", "Are you sure you want to delete the character \"Vane\"?"),
            NativeHeroSelection.DeleteQuestion(false, "Vane"));
        Assert.Equal("Single Player Characters", NativeHeroSelection.ListTitle(false));
        Assert.Equal("New Single Player Hero", NativeHeroSelection.NewHeroTitle(false));
    }

    [Fact]
    public void HiddenOrClosedCanvasRoutesNoInput()
    {
        var selected = 0;
        var elements = NativeMainMenu.Elements("", hasWidescreen: false);
        var layers = new NativeMenuLayers();
        layers.Push(elements, new NativeMenuNavigation(elements, null, _ => selected++, null), "ui_art/mainmenu.pcx");

        Assert.NotNull(layers.InputTarget(visibleInTree: true));
        // The session layer hid: its CanvasLayer leaves the canvas's own Visible set, so the tree check decides.
        Assert.Null(layers.InputTarget(visibleInTree: false));
        layers.Clear(); // SessionMenuPresentation closes the canvas whenever it hides
        Assert.Null(layers.InputTarget(visibleInTree: true));
        Assert.Equal(0, selected);
    }

    [Fact]
    public void ArtTextButtonsDriveTheNavigation()
    {
        var events = new List<string>();
        NativeMenuNavigation? navigation = null;
        var screen = NativeHeroSelection.Load(() => navigation!.Select(), () => navigation!.Escape());
        navigation = new NativeMenuNavigation(screen.Elements, null, index => events.Add($"select {index}"), () => events.Add("escape"),
            itemsWraps: true);

        navigation.HandleAction(NativeMenuAction.Up); // wraps to New Game
        Assert.True(navigation.MouseUp(300, 440, 0)); // OK
        Assert.True(navigation.MouseUp(450, 440, 0)); // Cancel
        Assert.Equal(["select 1", "escape"], events);
    }
}
