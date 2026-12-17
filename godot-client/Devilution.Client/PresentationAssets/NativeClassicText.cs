using Devilution.Client.Protocol;
using Devilution.Protocol.V1;

namespace Devilution.Client.PresentationAssets;

/** What DrawAutomapText knows about a multiplayer session; null fields are not known to the client. */
internal sealed record NativeAutomapSession(string? GameName, bool Loopback, bool PublicGame, string? Password);

/** DrawAutomapText from ui/automap.cpp: the caption lines at (8, 8), 15 pixels apart. */
internal static class NativeAutomapText
{
    internal const int X = 8, Y = 8, LineStep = 15;
    // set_level_names.tsv, by _setlevels.
    private static readonly string[] SetLevelNames =
        ["", "Skeleton King's Lair", "Chamber of Bone", "Maze", "Poisoned Water Supply", "Archbishop Lazarus' Lair",
         "Church Arena", "Hell Arena", "Circle of Life Arena"];

    internal static IReadOnlyList<string> Lines(bool multiplayer, NativeAutomapSession? session, uint levelId,
        GameDifficulty difficulty, bool showFps = false)
    {
        var lines = new List<string>();
        if (showFps) lines.Add("");
        if (multiplayer && session is not null) {
            if (session.GameName is { } name && name != "0.0.0.0" && !session.Loopback) lines.Add("Game: " + name);
            if (session.Loopback) lines.Add("Offline Game");
            else if (session.PublicGame) lines.Add("Public Game");
            else lines.Add("Password: " + session.Password);
        }
        var set = NativeLoadRoute.SetLevelId(levelId);
        lines.Add(set > 0 && set < SetLevelNames.Length ? SetLevelNames[set] : levelId == 0 ? "Town" : $"Level: {levelId}");
        lines.Add("Difficulty: " + difficulty switch {
            GameDifficulty.Nightmare => "Nightmare",
            GameDifficulty.Hell => "Hell",
            _ => "Normal",
        });
        return lines;
    }
}

/**
 * The quest log of game/quests/quests.cpp: StartQuestlog's order and spacing, QuestLogMouseToEntry, QuestlogUp,
 * QuestlogDown and QuestlogEnter. Entries are panel-relative.
 */
internal sealed class NativeQuestLog
{
    internal static readonly NativeUiRect InnerPanel = new(32, 26, 280, 300);
    internal const int LineHeight = 12, MaxSpacing = LineHeight * 2, FirstQuestId = 3001;
    // questdat.tsv questBookOrder by quest index (Diablo quests only).
    private static readonly int[] BookOrder = [5, 10, 3, 9, 21, 23, 0, 4, 8, 6, 11, 20, 2, 1, 7, 22];

    private readonly List<QuestSnapshot> entries = [];
    internal IReadOnlyList<QuestSnapshot> Entries => entries;
    internal int FirstFinishedQuest { get; private set; }
    internal int ListYOffset { get; private set; }
    internal int LineSpacing { get; private set; }
    internal int FinishedQuestOffset { get; private set; }
    internal int SelectedQuest { get; set; } = -1;

    private static int Order(QuestSnapshot quest)
    {
        var index = (int)quest.QuestId - FirstQuestId;
        return index >= 0 && index < BookOrder.Length ? BookOrder[index] : int.MaxValue;
    }

    /** QUEST_ACTIVE: neither QUEST_INIT, QUEST_DONE nor QUEST_NOTAVAIL. */
    internal static bool IsActive(QuestSnapshot quest) => !quest.Initial && !quest.Completed && !quest.Unavailable;

    internal void Start(IEnumerable<QuestSnapshot> quests)
    {
        var all = quests.ToList();
        entries.Clear();
        entries.AddRange(all.Where(quest => IsActive(quest) && quest.Logged).OrderBy(Order));
        FirstFinishedQuest = entries.Count;
        entries.AddRange(all.Where(quest => quest.Completed && !quest.Unavailable).OrderBy(Order));
        var count = entries.Count;
        var twoBlocks = FirstFinishedQuest != 0 && FirstFinishedQuest < count;
        ListYOffset = 0;
        FinishedQuestOffset = !twoBlocks ? 0 : LineHeight / 2;
        var overallMinHeight = count * LineHeight + FinishedQuestOffset;
        var space = InnerPanel.Height;
        if (count > 0) {
            var additionalSpace = space - overallMinHeight;
            var addLineSpacing = Math.Min(MaxSpacing - LineHeight, additionalSpace / count);
            LineSpacing = LineHeight + addLineSpacing;
            if (twoBlocks) {
                var additionalSepSpace = Math.Min(LineHeight, additionalSpace - addLineSpacing * count);
                FinishedQuestOffset = Math.Max(4, additionalSepSpace);
            }
            ListYOffset += (space - (count * LineSpacing + FinishedQuestOffset)) / 2;
        }
        SelectedQuest = FirstFinishedQuest == 0 ? -1 : 0;
    }

    /** The y of entry i, relative to the panel. */
    internal int EntryY(int i) => InnerPanel.Y + ListYOffset + i * LineSpacing + (i >= FirstFinishedQuest ? FinishedQuestOffset : 0);

    internal int MouseToEntry(int x, int y)
    {
        if (!InnerPanel.Contains(x, y) || entries.Count == 0) return -1;
        var relative = y - InnerPanel.Y;
        for (var i = 0; i < FirstFinishedQuest; i++)
            if (relative >= ListYOffset + i * LineSpacing && relative < ListYOffset + i * LineSpacing + LineHeight) return i;
        return -1;
    }

    /** QuestlogUp: true when it plays the move sound. */
    internal bool Up()
    {
        if (FirstFinishedQuest == 0) {
            SelectedQuest = -1;
            return false;
        }
        SelectedQuest--;
        if (SelectedQuest < 0) SelectedQuest = FirstFinishedQuest - 1;
        return true;
    }

    internal bool Down()
    {
        if (FirstFinishedQuest == 0) {
            SelectedQuest = -1;
            return false;
        }
        SelectedQuest++;
        if (SelectedQuest == FirstFinishedQuest) SelectedQuest = 0;
        return true;
    }

    /** QuestlogEnter: the selected active quest whose message the text box opens, if any. */
    internal QuestSnapshot? Enter()
        => entries.Count != 0 && SelectedQuest >= 0 && SelectedQuest < FirstFinishedQuest ? entries[SelectedQuest] : null;
}

/** NumberInputState over a TextInputState: digits only, at most 20 characters, clamped to [0, max]. */
internal sealed class NativeNumberInput(int max, int maxLength = 20)
{
    internal string Text { get; private set; } = "";
    internal int Cursor { get; private set; }
    internal int Max => max;

    /** value(): the parsed number, or 0 when the text does not parse as an int. */
    internal int Value => int.TryParse(Text, out var value) ? value : 0;

    internal void Type(string input)
    {
        var digits = new string(input.Where(c => c is >= '0' and <= '9').ToArray());
        if (digits.Length == 0) return;
        digits = digits[..Math.Min(digits.Length, maxLength - Text.Length)];
        if (digits.Length == 0) return;
        Text = Text.Insert(Cursor, digits);
        Cursor += digits.Length;
        EnforceRange();
    }

    private void EnforceRange()
    {
        if (Text.Length == 0 || !int.TryParse(Text, out var parsed)) return;
        if (parsed > max) Assign(max.ToString());
        else if (parsed < 0) Assign("0");
    }

    private void Assign(string text)
    {
        Text = text;
        Cursor = text.Length;
    }

    internal void Backspace()
    {
        if (Cursor == 0) return;
        Text = Text.Remove(Cursor - 1, 1);
        Cursor--;
    }

    internal void Delete()
    {
        if (Cursor < Text.Length) Text = Text.Remove(Cursor, 1);
    }

    internal void Left() => Cursor = Math.Max(0, Cursor - 1);
    internal void Right() => Cursor = Math.Min(Text.Length, Cursor + 1);
    internal void Home() => Cursor = 0;
    internal void End() => Cursor = Text.Length;

    /** DrawGoldSplit's prompt, before WordWrapString(200). */
    internal static string GoldSplitPrompt(int max)
        => $"You have {NativeInfoBox.FormatInteger(max)} gold {(max == 1 ? "piece" : "pieces")}. How many do you want to remove?";
}
