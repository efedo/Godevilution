using Devilution.Engine;
using Xunit;

namespace Devilution.Engine.Tests;

public sealed class DeterministicLegacyRandomTests
{
    [Fact]
    public void PreservesTheNativeLcgAndHighBitGenerationPath()
    {
        var random = new DeterministicLegacyRandom(0x12345678);

        Assert.Equal(0x955E76D9U, random.NextUInt32());
        Assert.Equal(0x560EB8EEU, random.NextUInt32());

        random = new DeterministicLegacyRandom(0x12345678);
        Assert.Equal(0, random.GenerateRnd(1));
        Assert.Equal(0x955E76D9U, random.State);

        random = new DeterministicLegacyRandom(0);
        Assert.Equal(1, random.GenerateRnd(40000));
    }

    [Fact]
    public void SupportsStateRestoreDiscardAndValidatedRanges()
    {
        var random = new DeterministicLegacyRandom(7);
        var first = random.NextUInt32();
        random.Discard(2);
        var afterDiscard = random.State;
        random.Restore(first);
        random.Discard(2);

        Assert.Equal(afterDiscard, random.State);
        Assert.InRange(random.RandomIntBetween(2, 5), 2, 5);
        Assert.InRange(random.RandomIntBetween(2, 5, halfOpen: true), 2, 4);
        Assert.Throws<ArgumentOutOfRangeException>(() => random.Discard(-1));
        Assert.Throws<ArgumentOutOfRangeException>(() => random.RandomIntBetween(5, 2));
        Assert.Throws<ArgumentOutOfRangeException>(() => random.RandomIntBetween(2, 2, halfOpen: true));
    }

    [Theory]
    [InlineData(false, 6)] [InlineData(true, 7)]
    public void InclusiveAndHalfOpenRangesClampTheNativeNegativeRemainder(bool halfOpen, int maximum)
    {
        var random = new DeterministicLegacyRandom(1457187811);
        Assert.Equal(2, random.RandomIntBetween(2, maximum, halfOpen));
        Assert.Equal(0x80000000U, random.State);
        random.Restore(1457187811);
        Assert.Equal(-3, random.GenerateRnd(5)); // Keep the native signed GenerateRnd boundary itself.
    }

    [Theory]
    [InlineData(3, -2)] [InlineData(10, -8)] [InlineData(65, -8)] [InlineData(201, -5)]
    public void RawGenerateRndRetainsTheSignedRemainderIndependentlyOfRangeClamping(int limit, int expected)
    {
        var random = new DeterministicLegacyRandom(1457187811);
        Assert.Equal(expected, random.GenerateRnd(limit));
        Assert.Equal(0x80000000U, random.State);
        random.Restore(1457187811);
        Assert.Equal(0, random.RandomIntLessThan(limit));
        Assert.Equal(0x80000000U, random.State);
    }

    [Fact]
    public void ExposesCompatibilityShapedRollsWithoutChangingTheLcgSequence()
    {
        var random = new DeterministicLegacyRandom(0xCAFEBABE);
        var expected = new DeterministicLegacyRandom(0xCAFEBABE);

        Assert.Equal(
            unchecked((uint)expected.AdvanceRndSeed()),
            random.AdvanceSeed());
        Assert.Equal(
            expected.RandomIntLessThan(37),
            random.Next(37));
        Assert.Equal(expected.State, random.State);
        Assert.Equal(0, random.Next(0));
        Assert.Equal(0, random.Next(-1));
    }
}
