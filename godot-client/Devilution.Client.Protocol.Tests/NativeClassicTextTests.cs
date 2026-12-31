using Devilution.Client.PresentationAssets;
using Devilution.Protocol.V1;
using Xunit;

namespace Devilution.Client.Protocol.Tests;

/** The gold split prompt, quest log, help pages, automap caption and character values of the Classic interface. */
public sealed class NativeClassicTextTests
{
    [Fact]
    public void GoldSplitClampsToTheStackAndKeepsDigitsOnly()
    {
        var input = new NativeNumberInput(1234);
        input.Type("9a9");
        Assert.Equal("99", input.Text);
        input.Type("99");
        Assert.Equal("1234", input.Text);
        Assert.Equal(1234, input.Value);
        input.Backspace();
        Assert.Equal("123", input.Text);
        input.Home();
        input.Type("0");
        Assert.Equal("0123", input.Text);
        Assert.Equal(123, input.Value);
        input.Delete();
        Assert.Equal("0123".Remove(1, 1), input.Text);
        input.End();
        input.Left();
        input.Backspace();
        Assert.Equal("03", input.Text);
    }

    [Fact]
    public void GoldSplitStopsAtTwentyCharactersAndAnEmptyValueIsZero()
    {
        var input = new NativeNumberInput(int.MaxValue);
        Assert.Equal(0, input.Value);
        input.Type(new string('0', 25));
        Assert.Equal(20, input.Text.Length);
        Assert.Equal(0, input.Value);
    }

    [Fact]
    public void GoldSplitPromptUsesTheNativePluralAndSeparators()
    {
        Assert.Equal("You have 1 gold piece. How many do you want to remove?", NativeNumberInput.GoldSplitPrompt(1));
        Assert.Equal("You have 5,000 gold pieces. How many do you want to remove?", NativeNumberInput.GoldSplitPrompt(5000));
    }

    private static QuestSnapshot Quest(uint index, bool logged = true, bool completed = false, bool initial = false, int message = 0)
        => new() { QuestId = NativeQuestLog.FirstQuestId + index, Logged = logged, Completed = completed, Initial = initial, MessageId = message };

    [Fact]
    public void QuestLogListsActiveQuestsThenFinishedOnesInBookOrder()
    {
        var log = new NativeQuestLog();
        // Indices 6 (The Butcher, order 0), 13 (order 1), 0 (order 5), 2 (order 3); 1 is only initialised, 5 is not logged.
        log.Start([Quest(0), Quest(13), Quest(6), Quest(2, completed: true), Quest(1, initial: true), Quest(5, logged: false),
            Quest(12, logged: false, completed: true)]);

        Assert.Equal([3007u, 3014u, 3001u, 3013u, 3003u], log.Entries.Select(quest => quest.QuestId));
        Assert.Equal(3, log.FirstFinishedQuest);
        Assert.Equal(0, log.SelectedQuest);
        // Five rows share 300 pixels: spacing caps at 24, and the finished block is pushed down.
        Assert.Equal(24, log.LineSpacing);
        Assert.Equal(12, log.FinishedQuestOffset);
        Assert.Equal((300 - (5 * 24 + 12)) / 2, log.ListYOffset);
        Assert.Equal(26 + log.ListYOffset + 3 * 24 + 12, log.EntryY(3));
    }

    [Fact]
    public void QuestLogSelectionWrapsAmongActiveQuestsAndEntersTheSelectedOne()
    {
        var log = new NativeQuestLog();
        log.Start([Quest(6, message: 7), Quest(0, message: 9), Quest(2, completed: true)]);

        Assert.True(log.Up());
        Assert.Equal(1, log.SelectedQuest);
        Assert.True(log.Down());
        Assert.Equal(0, log.SelectedQuest);
        Assert.Equal(7, log.Enter()?.MessageId);
        var y = log.EntryY(1);
        Assert.Equal(1, log.MouseToEntry(100, y + 2));
        Assert.Equal(-1, log.MouseToEntry(100, log.EntryY(2) + 2));
        Assert.Equal(-1, log.MouseToEntry(10, y + 2));
    }

    [Fact]
    public void QuestLogWithOnlyFinishedQuestsHasNoSelection()
    {
        var log = new NativeQuestLog();
        log.Start([Quest(2, completed: true)]);
        Assert.Equal(-1, log.SelectedQuest);
        Assert.False(log.Down());
        Assert.Null(log.Enter());
        log.Start([]);
        Assert.Empty(log.Entries);
    }

    [Fact]
    public void HelpPagesThirteenLinesWithBlueHeadings()
    {
        var help = new NativeHelp(text => text);
        Assert.Equal(76, NativeHelp.HeaderHeight);
        Assert.Equal(179, NativeHelp.ContentsTextHeight);
        Assert.Equal(13, NativeHelp.NumVisibleLines);
        Assert.Equal(94, NativeHelp.ContentY);
        help.Display();
        Assert.Equal(("Keyboard Shortcuts:", true), help.Visible(0)!.Value);
        Assert.Equal(("F1:    Open Help Screen", false), help.Visible(1)!.Value);
        help.ScrollUp();
        Assert.Equal(0, help.SkipLines);
        for (var i = 0; i < 200; i++) help.ScrollDown();
        Assert.Equal(help.Lines.Count - NativeHelp.NumVisibleLines, help.SkipLines);
        var (trackEnd, thumb) = help.Slider();
        Assert.Equal(trackEnd - 12, thumb);
    }

    [Fact]
    public void HelpWrapsEveryParagraphIntoLines()
    {
        var help = new NativeHelp(text => text.Replace(". ", ".\n"));
        Assert.True(help.Lines.Count > NativeHelp.Text.Length);
        Assert.Contains(help.Lines, line => line.Length == 0);
    }

    [Fact]
    public void AutomapCaptionFollowsDrawAutomapText()
    {
        Assert.Equal(["Town", "Difficulty: Normal"], NativeAutomapText.Lines(false, null, 0, GameDifficulty.Normal));
        Assert.Equal(["Level: 7", "Difficulty: Hell"], NativeAutomapText.Lines(false, null, 7, GameDifficulty.Hell));
        Assert.Equal(["Skeleton King's Lair", "Difficulty: Nightmare"],
            NativeAutomapText.Lines(false, null, 0x80000000 + 2, GameDifficulty.Nightmare));
        Assert.Equal(["Game: crypt", "Password: secret", "Level: 3", "Difficulty: Normal"],
            NativeAutomapText.Lines(true, new("crypt", false, false, "secret"), 3, GameDifficulty.Normal));
        Assert.Equal(["Offline Game", "Level: 3", "Difficulty: Normal"],
            NativeAutomapText.Lines(true, new("crypt", true, false, null), 3, GameDifficulty.Normal));
        Assert.Equal(["Public Game", "Level: 3", "Difficulty: Normal"],
            NativeAutomapText.Lines(true, new("0.0.0.0", false, true, null), 3, GameDifficulty.Normal));
        Assert.Equal(["Level: 3", "Difficulty: Normal"], NativeAutomapText.Lines(true, null, 3, GameDifficulty.Normal));
        // A private game without a password still prints the label, as native appends an empty GamePassword.
        Assert.Equal(["Game: crypt", "Password: ", "Level: 3", "Difficulty: Normal"],
            NativeAutomapText.Lines(true, new("crypt", false, false, null), 3, GameDifficulty.Normal));
    }

    [Fact]
    public void CharacterValuesUseTheNativeColours()
    {
        var player = new PlayerSnapshot {
            CharacterName = "Aidan", CharacterClassId = 0, CharacterLevel = 10, Experience = 12345, StatPoints = 0,
            Attributes = new PlayerAttributesSnapshot {
                Strength = new AttributeSnapshot { Base = 250, Current = 260 },
                Magic = new AttributeSnapshot { Base = 10, Current = 8 },
                Dexterity = new AttributeSnapshot { Base = 20, Current = 20 },
                Vitality = new AttributeSnapshot { Base = 30, Current = 30 },
            },
            Life = 64 * 50, LifeMaximum = 64 * 60, BaseLifeMaximum = 64 * 50, Mana = 0, ManaMaximum = 0,
        };
        var values = NativeCharacterPanelText.Values(player, "Warrior", 20000);

        Assert.Equal(("Aidan", NativeUiFlags.ColorWhite), (values[0].Text, values[0].Color));
        Assert.Equal(new NativeUiRect(14, 17, 140, 18), values[0].Rect);
        Assert.Equal(("12,345", "20,000"), (values[3].Text, values[4].Text));
        Assert.Equal(NativeUiFlags.ColorWhitegold, values[5].Color);
        Assert.Equal(NativeUiFlags.ColorBlue, values[6].Color);
        Assert.Equal(NativeUiFlags.ColorRed, values[8].Color);
        var life = values.First(value => value.Rect.X == 93 && value.Rect.Y == 287);
        Assert.Equal(("60", NativeUiFlags.ColorBlue), (life.Text, life.Color));
        var currentLife = values.First(value => value.Rect.X == 140 && value.Rect.Y == 287);
        Assert.Equal(("50", NativeUiFlags.ColorRed), (currentLife.Text, currentLife.Color));
        Assert.Equal("None", NativeCharacterPanelText.Values(player, "Warrior", null)[4].Text);
        Assert.Equal(NativeUiFlags.ColorWhitegold, NativeCharacterPanelText.ResistColor(75));
        Assert.Equal(NativeUiFlags.ColorBlue, NativeCharacterPanelText.ResistColor(10));
        Assert.Equal(NativeUiFlags.ColorWhite, NativeCharacterPanelText.ResistColor(0));
        Assert.True(values.All(value => (value.Flags & NativeUiFlags.KerningFitSpacing) != 0));
    }

    [Fact]
    public void StatPointsStopAtTheClassMaximum()
    {
        var player = new PlayerSnapshot { CharacterClassId = 2, StatPoints = 7, Attributes = new PlayerAttributesSnapshot {
            Strength = new AttributeSnapshot { Base = 45 }, Magic = new AttributeSnapshot { Base = 247 },
            Dexterity = new AttributeSnapshot { Base = 85 }, Vitality = new AttributeSnapshot { Base = 20 },
        } };
        // CapStatPointsToAdd: a full attribute has no button, a nearly full one takes what fits, others take every point.
        Assert.Equal([0, 3, 0, 7], Enumerable.Range(0, 4).Select(i => NativeCharacterPanelText.SpendablePoints(player, i)));
        Assert.Equal(7, NativeCharacterPanelText.ShownPoints(player));
        player.Attributes.Vitality.Base = 80;
        Assert.Equal(3, NativeCharacterPanelText.ShownPoints(player)); // calculateStatDifference
        player.StatPoints = 0;
        Assert.Equal(0, NativeCharacterPanelText.SpendablePoints(player, 1));
    }

    [Fact]
    public void NoManaItemsShowZeroManaInRed()
    {
        var player = new PlayerSnapshot {
            CharacterClassId = 2, Mana = 64 * 30, ManaMaximum = 64 * 40, BaseManaMaximum = 64 * 40, Life = 64, LifeMaximum = 64,
            Equipment = { new EquippedItemSnapshot { Slot = 4, State = new ItemStateSnapshot { StatFlag = true, Flags = 1u << 27 } } },
        };
        Assert.True(NativeCharacterPanelText.NoMana(player));
        var values = NativeCharacterPanelText.Values(player, "Sorcerer", 100);
        var maximum = values.First(value => value.Rect.X == 93 && value.Rect.Y == 315);
        var current = values.First(value => value.Rect.X == 140 && value.Rect.Y == 315);
        Assert.Equal(("0", NativeUiFlags.ColorRed), (maximum.Text, maximum.Color));
        Assert.Equal(("0", NativeUiFlags.ColorRed), (current.Text, current.Color));

        // An unidentified magic item's flags do not count.
        player.Equipment[0].State.Magical = 1;
        Assert.False(NativeCharacterPanelText.NoMana(player));
        var plain = NativeCharacterPanelText.Values(player, "Sorcerer", 100).First(value => value.Rect.X == 93 && value.Rect.Y == 315);
        Assert.Equal(("40", NativeUiFlags.ColorWhite), (plain.Text, plain.Color));
    }
}
