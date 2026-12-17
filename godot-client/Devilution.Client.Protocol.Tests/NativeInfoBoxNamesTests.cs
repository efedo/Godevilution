using Devilution.Client.PresentationAssets;
using Xunit;

namespace Devilution.Client.Protocol.Tests;

/** The info-box name tables stay equal to the open DevilutionX text data they were copied from. */
public sealed class NativeInfoBoxNamesTests
{
    [Theory]
    [InlineData("monsters/monstdat.tsv", nameof(NativeInfoBoxNames.Monsters), 0)]
    [InlineData("monsters/unique_monstdat.tsv", nameof(NativeInfoBoxNames.UniqueMonsters), 0)]
    [InlineData("spells/spelldat.tsv", nameof(NativeInfoBoxNames.Spells), 1)]
    public void TablesMatchTheTextDataRowByRow(string file, string table, int nullEntries)
    {
        var names = Table(table);
        Assert.All(names.Take(nullEntries), name => Assert.Equal("", name));
        Assert.Equal(Column(file, "name"), names.Skip(nullEntries));
    }

    [Fact]
    public void TownerNamesFollowTheTalkerIdOrder()
    {
        // _talker_id in towners.hpp; towners.tsv repeats a type for every placement (three cows).
        string[] talkers = ["TOWN_SMITH", "TOWN_HEALER", "TOWN_DEADGUY", "TOWN_TAVERN", "TOWN_STORY", "TOWN_DRUNK", "TOWN_WITCH",
            "TOWN_BMAID", "TOWN_PEGBOY", "TOWN_COW", "TOWN_FARMER", "TOWN_GIRL", "TOWN_COWFARM"];
        var rows = Column("towners/towners.tsv", "type").Zip(Column("towners/towners.tsv", "name")).ToArray();
        Assert.Equal(talkers, rows.Select(row => row.First).Distinct());
        foreach (var (type, name) in rows)
            Assert.Equal(name, NativeInfoBoxNames.Towners[Array.IndexOf(talkers, type)]);
        Assert.Equal(talkers.Length, NativeInfoBoxNames.Towners.Length);
    }

    private static string[] Table(string name) => name switch {
        nameof(NativeInfoBoxNames.Monsters) => NativeInfoBoxNames.Monsters,
        nameof(NativeInfoBoxNames.UniqueMonsters) => NativeInfoBoxNames.UniqueMonsters,
        nameof(NativeInfoBoxNames.Spells) => NativeInfoBoxNames.Spells,
        _ => throw new ArgumentOutOfRangeException(nameof(name)),
    };

    private static string[] Column(string file, string column)
    {
        var directory = new DirectoryInfo(AppContext.BaseDirectory);
        while (directory is not null && !File.Exists(Path.Combine(directory.FullName, "assets", "txtdata", file))) directory = directory.Parent;
        Assert.NotNull(directory);
        var lines = File.ReadAllLines(Path.Combine(directory!.FullName, "assets", "txtdata", file)).Where(line => line.Length > 0).ToArray();
        var index = Array.IndexOf(lines[0].Split('\t'), column);
        Assert.True(index >= 0, column);
        return lines.Skip(1).Select(line => line.Split('\t')[index]).ToArray();
    }
}
