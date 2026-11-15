using Devilution.Tests;
using Xunit;

namespace Devilution.Diablo.Tests;

public sealed class NativeObjectCollisionDataTests
{
    [Fact]
    public void EveryNativeSolidFlagMatchesTheOpenObjdatTable()
    {
        var rows = File.ReadAllLines(Path.Combine(NativeShrineTestFixture.RepositoryRoot(), "assets/txtdata/objects/objdat.tsv")).Skip(1).ToArray();
        Assert.Equal(109, rows.Length);
        for (var type = 0; type < rows.Length; type++) {
            var row = rows[type].Split('\t');
            Assert.Equal(row[7].Split(',').Contains("Solid"), NativeObjectCollision.IsNativeSolid((uint)type));
        }
    }

    [Theory]
    [InlineData(5)] [InlineData(6)] [InlineData(7)] [InlineData(48)] [InlineData(68)] [InlineData(69)] [InlineData(70)]
    [InlineData(61)] [InlineData(77)] [InlineData(92)]
    public void DataSolidityIsIndependentOfSelectionActivationAndPlacement(uint type)
    {
        var value = new AuthoritativeWorldObject(1, type, 1, 10, 10, nativeObjectId: type);
        Assert.True(value.Solid); value.Activated = true; Assert.True(value.Solid);
        Assert.True(value.WithPlacement(2, 2, 20, 20).Solid);
        Assert.False(NativeObjectCollision.Contains(type, int.MinValue, 0, int.MaxValue, 0));
    }

    [Theory]
    [InlineData(57)] [InlineData(58)]
    public void BrokenNativeBarrelResidueAndDestroyedAuthoredBarrelsStopBeingSolid(uint type)
    {
        var value = new AuthoritativeWorldObject(1, type, 1, 10, 10, nativeObjectId: type, breakable: true);
        Assert.True(value.Solid); value.Activated = true; Assert.False(value.Solid);
        value.Activated = false; value.Destroyed = true; Assert.False(value.Solid);
    }
}
