using Devilution.Protocol.V1;

namespace Devilution.Client.Protocol;

public sealed record NativeTownSpeech(int MessageId, string Symbol, string Text, bool Scroll);
public sealed record NativeTownTopic(string Caption, NativeTownSpeech Speech, bool Gossip);

/** Presentation from the same public tables as towners.cpp, stores.cpp and minitext.cpp. */
public static class NativeTownDialogue
{
    private static readonly Lazy<TalkData> Data = new(Load);
    private sealed record Speaker(string Type, string[] Gossip);
    private sealed record TalkData(NativeTownSpeech[] Lines, Dictionary<string, NativeTownSpeech> BySymbol,
        Speaker[] Speakers, Dictionary<string, string[]> QuestDialogue, string[] QuestTitles);

    public static NativeTownSpeech? Speech(int message)
        => (uint)message < Data.Value.Lines.Length ? Data.Value.Lines[message] : null;

    // towners.cpp::InitTownerInfo draws separately for each resident with gossip. GossipEnter plays that saved line.
    public static IReadOnlyList<uint> RollGossipChoices(Func<int, int> next)
    {
        var speakers = Data.Value.Speakers;
        var choices = new uint[speakers.Length];
        for (var i = 0; i < speakers.Length; i++)
            if (speakers[i].Gossip.Length > 0)
                choices[i] = (uint)next(speakers[i].Gossip.Length);
        return choices;
    }

    public static IReadOnlyList<NativeTownTopic> Topics(int towner, IEnumerable<QuestSnapshot> quests, uint gossipSeed)
    {
        var data = Data.Value;
        if ((uint)towner >= data.Speakers.Length || data.Speakers[towner] is not { Gossip.Length: > 0 } speaker)
            return [];
        var topics = new List<NativeTownTopic> {
            new("Gossip", data.BySymbol[speaker.Gossip[gossipSeed % (uint)speaker.Gossip.Length]], true),
        };

        if (!data.QuestDialogue.TryGetValue(speaker.Type, out var lines)) return topics;
        // stores.cpp::StartTalk includes only active, logged quests with a line for this resident.
        foreach (var quest in quests.OrderBy(NativeOrdinal)) {
            var id = NativeOrdinal(quest);
            if (!quest.Logged || quest.Initial || quest.Completed || quest.Unavailable
                || id >= lines.Length || id >= data.QuestTitles.Length)
                continue;
            var symbol = lines[id];
            if (id == 1 && towner is 1 or 6) {
                // TalkToWitch/TalkToHealer transfer the mushroom topic when the mushroom is given
                // and clear it after Pepin receives the brain.
                symbol = towner == 6 ? quest.Variable1 >= 5 ? "TEXT_NONE" : "TEXT_MUSH9"
                    : quest.Variable1 is >= 5 and < 7 ? "TEXT_MUSH3" : "TEXT_NONE";
            }
            if (data.BySymbol.TryGetValue(symbol, out var speech))
                topics.Add(new(data.QuestTitles[id], speech, false));
        }
        return topics;
    }

    private static uint NativeOrdinal(QuestSnapshot quest)
        => quest.HasNativeQuestId ? quest.NativeQuestId : unchecked(quest.QuestId - 3001);

    private static TalkData Load()
    {
        var speech = Rows("Speech", out var speechColumns);
        var symbol = Array.IndexOf(speechColumns, "txtstrid");
        var text = Array.IndexOf(speechColumns, "txtstr");
        var scroll = Array.IndexOf(speechColumns, "scrlltxt");
        var lines = speech.Select((row, index) => new NativeTownSpeech(index, row[symbol],
            row[text].Replace("\\n", "\n", StringComparison.Ordinal), row[scroll] == "true")).ToArray();
        var town = Rows("Towners", out var townColumns);
        var gossip = Array.IndexOf(townColumns, "gossipTexts");
        var kind = Array.IndexOf(townColumns, "type");
        var quests = Rows("Quests", out var questColumns);
        var title = Array.IndexOf(questColumns, "qlstr");
        return new(lines, lines.ToDictionary(line => line.Symbol, StringComparer.Ordinal),
            town.Take(9).Select(row => new Speaker(row[kind], row[gossip].Split(',', StringSplitOptions.RemoveEmptyEntries))).ToArray(),
            Rows("QuestDialog", out _).ToDictionary(row => row[0], row => row[1..], StringComparer.Ordinal),
            quests.Select(row => row[title]).ToArray());
    }

    private static string[][] Rows(string name, out string[] columns)
    {
        var assembly = typeof(NativeTownDialogue).Assembly;
        using var reader = new StreamReader(assembly.GetManifestResourceStream("NativeTalk." + name)
            ?? throw new InvalidDataException($"Missing native talk metadata {name}."));
        columns = reader.ReadLine()!.Split('\t');
        var result = new List<string[]>();
        while (reader.ReadLine() is { } row)
            if (row.Length != 0) result.Add(row.Split('\t'));
        return result.ToArray();
    }
}
