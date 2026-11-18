using System.Text.Json;
using Devilution.Diablo;
using Xunit;
using static Devilution.Diablo.Tests.AuthoritativeCathedralThemeItemNativeOracleTests;

namespace Devilution.Diablo.Tests;

public sealed class NativeWitchStockNativeOracleTests
{
    [Fact]
    public void SpawnWitchMatchesNativeSeedsStockPricesAndFinalStream()
    {
        var root = Environment.GetEnvironmentVariable("GODEVILUTION_WITCH_STOCK_ORACLE_DIRECTORY");
        if (string.IsNullOrWhiteSpace(root)) Assert.Skip("Run tools/run-native-oracle-parity.sh for Witch stock.");
        var path = Path.Combine(root, "native-witch-stock.json");
        Assert.InRange(new FileInfo(path).Length, 1, 32 * 1024 * 1024);
        using var document = JsonDocument.Parse(File.ReadAllBytes(path));
        var corpus = document.RootElement;
        Assert.Equal("godevilution-native-witch-stock", S(corpus, "format"));
        Assert.Equal(1, N(corpus, "version"));
        var catalog = ReadCatalog(corpus.GetProperty("catalog"));
        var count = 0;
        foreach (var row in corpus.GetProperty("cases").EnumerateArray()) {
            var mode = B(row, "multiplayer") ? DiabloGameMode.Multiplayer : DiabloGameMode.SinglePlayer;
            var level = AuthoritativeCathedralThemeItemGenerator.WitchStoreLevel(N(row, "characterLevel"), [(uint)N(row, "depth")], mode);
            Assert.Equal(N(row, "level"), level);
            var actual = AuthoritativeCathedralThemeItemGenerator.SpawnWitch(U(row, "seed"), level, catalog, mode,
                new(MaximumLifeBase: 6400, MaximumManaBase: 3200));
            Assert.Equal(U(row, "randomState"), actual.FinalRandomState);
            var expected = row.GetProperty("items").EnumerateArray().Select(ReadItem).ToArray();
            Assert.Equal(expected.Take(3), actual.Items.Take(3));
            // std::sort's equal-ID order is unspecified. Compare full items within the same key.
            static string Key(AuthoritativeCathedralInitialItemState item) => $"{item.ItemIndex:D4}:{item.Seed:D10}:{item.IdentifiedValue:D10}";
            Assert.Equal(expected.Skip(3).OrderBy(Key), actual.Items.Skip(3).OrderBy(Key));
            Assert.All(actual.Items.Skip(3), item => Assert.InRange(item.IdentifiedValue, 0, 140000));
            count++;
        }
        Assert.Equal(360, count);
        Assert.Equal(count, N(corpus, "caseCount"));
    }
}
