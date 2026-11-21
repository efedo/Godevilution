using Devilution.Data;
using Devilution.Diablo;
using Devilution.Protocol.V1;
using Devilution.Server.Replay;
using Xunit;

namespace Devilution.Server.Tests;

public sealed class ReplayAuthoredContentTests
{
    [Fact]
    public void FormatOneMaterializesTheRecordedUniqueBeforeCheckingItsOffer()
    {
        var root = new DirectoryInfo(AppContext.BaseDirectory);
        while (root is not null && !File.Exists(Path.Combine(root.FullName, "server/content/base/unique_items.tsv")))
            root = root.Parent;
        Assert.NotNull(root);
        var shipped = ContentPackLoader.LoadDirectory("devilution.base", "0.1.0",
            Path.Combine(root.FullName, "server/content/base"));
        var tables = shipped.Tables.Select(table => table.SourcePath switch {
            "unique_items.tsv" => Replace(table, row => row["unique_id"] == "1001" && row["power"] == "TOHIT",
                new Dictionary<string, string> { ["value1"] = "1", ["value2"] = "100" }),
            "stores.tsv" => Replace(table, row => row["store_id"] == "1" && row["store_slot"] == "0",
                new Dictionary<string, string> { ["unique_item_id"] = "1001" }),
            "monsters.tsv" => Replace(table, row => row["entity_id"] == "9", new Dictionary<string, string> {
                ["drop_item_id"] = "", ["drop_item_symbol"] = "", ["drop_unique_item_id"] = "1001",
            }),
            _ => table,
        }).ToArray();
        var pack = new ContentPack(shipped.Id, shipped.Version, tables, [], [], assets: shipped.Assets);
        var content = ComposedContent.Compose(new ContentManifest("authored-replay", "1", [pack]));
        var fixture = new ReplayFixture(1, "stores/recorded-variable-unique", "0.1.0", 20, 42,
            new("A", 100, 0, 640, 0), [], []);
        var current = ReplayFixtureExecutor.ActivateAuthoredContent(fixture with { FormatVersion = 2 }, content);
        var legacyItems = current.Simulation.Items!.WithRecordedSeededRolls(true);
        var expectedStock = legacyItems.GenerateUnique(1001, 42, 1);
        var expectedDrop = legacyItems.GenerateUnique(1001, 6001, 1);
        Assert.NotEqual(expectedStock.PlusToHit, current.Simulation.Items.GenerateUnique(1001, 42, 1).PlusToHit);
        Assert.NotEqual(expectedDrop.PlusToHit, current.Simulation.WorldState.CombatTargets[9].Drop!.State.PlusToHit);

        var legacy = ReplayFixtureExecutor.ActivateAuthoredContent(fixture, content);
        Assert.Equal(expectedDrop, legacy.Simulation.WorldState.CombatTargets[9].Drop!.State);
        var offerId = new StoreItem(0, 42, 75) { State = expectedStock }.OfferId;
        var result = ReplayFixtureExecutor.Execute(fixture with {
            Commands = [
                new(1, 1, 1, "OpenStore", 1, 0),
                new(2, 2, 2, "BuyItem", 1, 0) { OfferId = offerId },
            ],
        }, content, new DiabloPlayerTemplate(100, 0, 640, 0, 0, PlayerAttributesState.Zero,
            [], Enumerable.Repeat(-1, 40).ToArray(), [], 62, 64, 640, 1, 0, 0));

        Assert.All(result.Results, receipt => Assert.Equal(CommandStatus.Accepted, receipt.Status));
        Assert.Equal(expectedStock.PlusToHit, Assert.Single(result.FinalSnapshot.Players[0].Inventory,
            item => item.ItemSeed == 42).State.PlusToHit);
    }

    private static TsvTable Replace(TsvTable table, Func<TsvRow, bool> match, IReadOnlyDictionary<string, string> edits)
    {
        var columns = table.Columns.Union(edits.Keys, StringComparer.Ordinal).ToArray();
        return TsvTable.Parse(table.SourcePath, string.Join('\t', columns) + "\n" + string.Join('\n',
            table.Rows.Select(row => string.Join('\t', columns.Select(column =>
                match(row) && edits.TryGetValue(column, out var edited) ? edited
                : row.TryGet(column, out var existing) ? existing : "")))) + "\n");
    }
}
