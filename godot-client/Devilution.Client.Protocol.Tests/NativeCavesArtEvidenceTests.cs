using Devilution.Client.Acceptance;
using Xunit;

namespace Devilution.Client.Protocol.Tests;

public sealed class NativeCavesArtEvidenceTests
{
    [Fact]
    public void EveryCavesFloorRequiresItsOwnFamilyAndRefusesEveryOnScreenObjectFallback()
    {
        uint[] cases = [9, 10, 11, 12];
        Assert.All(cases, level => {
            Assert.True(NativeCavesArtEvidence.MatchesScene(level, "caves"));
            Assert.False(NativeCavesArtEvidence.MatchesScene(level, "catacombs"));
            foreach (uint type in new uint[] { 0, 5, 57, 74, 75, 76, 96 }) {
                Assert.Throws<InvalidOperationException>(() => NativeCavesArtEvidence.RequireObject(level, 10, type, false, true, true));
                Assert.Throws<InvalidOperationException>(() => NativeCavesArtEvidence.RequireObject(level, 10, type, false, false, true));
                NativeCavesArtEvidence.RequireObject(level, 10, type, true, false, true);
                NativeCavesArtEvidence.RequireObject(level, 10, type, false, true, false);
            }
        });
    }

    [Fact]
    public void MandatoryCavesArtEvidenceDoesNotRequireEarlierOptionalDraws()
    {
        (uint firstFight, bool explicitAllFamilies, uint expected)[] cases = [
            (5U, false, 9U),
            (5U, true, 5U),
            (10U, false, 10U),
            (1U, true, 1U),
        ];
        Assert.All(cases, row => {
            var (firstFight, explicitAllFamilies, expected) = row;
            Assert.Equal(expected, NativeCavesArtEvidence.FirstMonsterEvidenceDepth(firstFight, explicitAllFamilies));
        });
    }

    [Fact]
    public void OnlyDeclaredCavesDepthsUseTheSharedNativePlayerDungeonClips()
    {
        var hash = new string('a', 64);
        var bindings = Enumerable.Range(9, 4).Select(level => new Devilution.Tools.NativePlayerArt.NativePlayerArtLevelBinding(hash, (uint)level, "caves")).ToArray();
        Assert.All(Devilution.Tools.NativePlayerArt.NativePlayerArtCompiler.ValidateLevelBindings([hash], bindings), value => Assert.Equal("cathedral", value.Location));
        Assert.Throws<InvalidDataException>(() => Devilution.Tools.NativePlayerArt.NativePlayerArtCompiler.ValidateLevelBindings([hash],
            [new(hash, 13, "caves")]));
    }

    [Fact]
    public void EarlierJourneyObjectPolicyIsUnchanged()
    {
        NativeCavesArtEvidence.RequireObject(8, 1, 0, false, true, true);
        Assert.True(NativeCavesArtEvidence.MatchesScene(8, "catacombs"));
    }
}
