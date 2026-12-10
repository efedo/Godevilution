using Devilution.Diablo;
using Devilution.Tests;
using Xunit;

namespace Devilution.Diablo.Tests;

public sealed class AuthoritativeDialogueMessageCatalogTests
{
    internal static void TsvLoaderDecodesNativeLineBreakEscapesAndOrdersByIdentity()
    {
        var catalog = AuthoritativeDialogueMessageCatalog.LoadTsv(
            "dialogue_messages.tsv",
            "message_id\tmessage_symbol\ttext\n"
            + "23\tTEXT_BANNER12\tSecond line\n"
            + "21\tTEXT_BANNER10\tFirst\\nSecond\n");

        Assert.Equal([21, 23], catalog.Definitions.Select(message => message.MessageId));
        Assert.True(catalog.TryGet(21, out var message));
        Assert.Equal("First\nSecond", message.Text);
    }

    internal static void ValidationRejectsDuplicateIdentitiesAndUnknownRoutes()
    {
        Assert.Throws<InvalidDataException>(() => new AuthoritativeDialogueMessageCatalog([
            new(21, "TEXT_ONE", "One"),
            new(21, "TEXT_TWO", "Two"),
        ]));

        var catalog = new AuthoritativeDialogueMessageCatalog([
            new(21, "TEXT_ONE", "One"),
        ]);
        Assert.Throws<InvalidDataException>(() => catalog.ValidateMessageIds([21, 99]));
    }

    [Fact]
    public void NativeQuestDialogueReplacesMisnumberedAuthoredRowsWithTextdatLines()
    {
        var path = Path.Combine(CavesMetadataTestFixture.RepositoryRoot(), "server", "content", "base", "dialogue_messages.tsv");
        var authored = AuthoritativeDialogueMessageCatalog.LoadTsv("dialogue_messages.tsv", File.ReadAllText(path));
        Assert.True(authored.TryGet(22, out var authoredBanner));
        Assert.Equal("TEXT_BANNER11", authoredBanner.Symbol);

        var catalog = DiabloNativeAudioCatalog.IncludeNativeQuestDialogue(authored);
        // textdat.h _speech_id: the campaign emits these numbers (Snotspill 20/22, story book 256, Pepin 41).
        foreach (var (id, symbol) in new[] { (20, "TEXT_BANNER10"), (22, "TEXT_BANNER12"), (256, "TEXT_BOOK32"),
                     (41, "TEXT_POISON5"), (236, "TEXT_BLOODY"), (148, "TEXT_ZHAR1") }) {
            Assert.True(catalog.TryGet(id, out var line), $"{id}");
            Assert.Equal(symbol, line.Symbol);
        }
        Assert.True(catalog.TryGet(39, out var poison));
        Assert.StartsWith("I'm glad I caught up to you in time!", poison.Text, StringComparison.Ordinal);
        Assert.False(catalog.TryGet(0, out _));
        // Outside a campaign the authored numbering is untouched.
        Assert.True(authored.TryGet(256, out var authoredBook));
        Assert.Equal("TEXT_BLOODWAR", authoredBook.Symbol);
    }
}
