using Devilution.Diablo;
using Devilution.Protocol.V1;
using Devilution.Server.Commands;
using Devilution.Server.Stores;
using Devilution.Tests;
using Xunit;

namespace Devilution.Server.Tests;

/** The real use-item protocol distinguishes a delayed post-death command from a bad item. */
public sealed class CavesHealingCommandTests
{
    private static readonly Lazy<AuthoritativeItemCatalog> Items = new(() => NativeShrineTestFixture.CreateProductionItemContent(true).Items);

    [Theory]
    [InlineData(2180U, 1U, false, 3648)]
    [InlineData(2180U, 1U, true, 3648)]
    [InlineData(2180U, 1153135800U, false, 3648)]
    [InlineData(2180U, 1153135800U, true, 3648)]
    [InlineData(2181U, 3992531776U, true, 1024)]
    [InlineData(2180U, 1U, false, 0)]
    [InlineData(2180U, 1153135800U, true, 0)]
    public void RecordedPotionsAreAcceptedWhileAliveAndRefusedAfterLethalDamage(
        uint itemId, uint seed, bool belt, int life)
    {
        var potion = Items.Value.Generate(itemId, seed);
        var prefix = Enumerable.Range(0, 3).Select(index => new OwnedStoreItem(0, 0, (uint)(100 + index), 50, 0,
            Items.Value.Generate(2183, (uint)(100 + index)))).ToArray();
        var executor = new StoreSimulationExecutor(new StoreCatalog(), startingGold: 0,
            startingLife: life, startingLifeMaximum: 14464, startingLevelId: 10,
            startingItems: Items.Value, startingInventory: belt ? prefix : [.. prefix, new(0, 0, seed, 50, 0, potion)],
            startingBelt: belt ? [new(7, seed, potion)] : []);
        var server = new AuthoritativeCommandServer(executor);
        var command = new Command {
            ClientSequence = 1, RequestedTick = 20176,
            UseConsumableRequested = new() { Item = new() {
                Location = belt ? PlayerItemLocation.Belt : PlayerItemLocation.Inventory,
                Slot = belt ? 7U : 3U, StableItemId = itemId,
            } },
        };

        var receipt = server.Process("warrior", command, 20176);
        var after = executor.GetPlayerState("warrior");

        Assert.Equal(life > 0 ? CommandStatus.Accepted : CommandStatus.Rejected, receipt.Status);
        Assert.Equal(life > 0 ? CommandRejectReason.Unspecified : CommandRejectReason.NotAllowed, receipt.RejectReason);
        Assert.Equal(20176UL, receipt.AppliedTick);
        if (life > 0) {
            Assert.InRange(after.Life, life + 1, after.LifeMaximum);
            Assert.DoesNotContain(after.Inventory, item => item.ItemSeed == seed);
            Assert.DoesNotContain(after.Belt, item => item.ItemSeed == seed);
        } else {
            Assert.Equal(0, after.Life);
            Assert.Equal(1, after.Inventory.Count(item => item.ItemSeed == seed) + after.Belt.Count(item => item.ItemSeed == seed));
        }
        Assert.Equal(prefix, after.Inventory.Take(3));
    }
}
