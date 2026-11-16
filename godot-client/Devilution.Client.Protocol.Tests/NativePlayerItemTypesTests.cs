using Devilution.Protocol.V1;
using Xunit;

namespace Devilution.Client.Protocol.Tests;

public sealed class NativePlayerItemTypesTests
{
    [Theory]
    [InlineData(1, 1)] [InlineData(2, 5)] [InlineData(3, 4)]
    [InlineData(53, 7)] [InlineData(59, 6)] [InlineData(63, 8)]
    [InlineData(69, 9)] [InlineData(75, 5)] [InlineData(127, 1)]
    [InlineData(134, 2)] [InlineData(145, 3)] [InlineData(152, 10)]
    public void UsesTheOpenNativeItemRowInsteadOfAuthoredType(int index, int expected)
    {
        var item = new ItemStateSnapshot { ItemIndex = index, ItemType = 99 };
        var before = item.Clone();
        Assert.Equal(expected, NativePlayerItemTypes.Resolve(item));
        Assert.Equal(before, item);
    }

    [Theory]
    [InlineData(-1)] [InlineData(0)] [InlineData(1000)]
    public void UnknownAndNonEquipmentRowsKeepLegacySnapshotTypes(int index)
        => Assert.Equal(5, NativePlayerItemTypes.Resolve(new() { ItemIndex = index, ItemType = 5 }));
}
