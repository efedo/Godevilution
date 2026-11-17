using System.Text.Json;
using Devilution.Domain;
using Xunit;

namespace Devilution.Diablo.Tests;

public sealed class NativeDungeonFamilyChainTests
{
    [Theory]
    [InlineData(1, NativeDungeonFamily.Cathedral, true)] [InlineData(4, NativeDungeonFamily.Cathedral, true)]
    [InlineData(5, NativeDungeonFamily.Catacombs, true)] [InlineData(8, NativeDungeonFamily.Catacombs, true)]
    [InlineData(9, NativeDungeonFamily.Caves, true)] [InlineData(12, NativeDungeonFamily.Caves, true)]
    [InlineData(13, NativeDungeonFamily.Hell, false)] [InlineData(16, NativeDungeonFamily.Hell, false)]
    public void AvailableDescriptorsFollowTheInstalledFamilyChain(int depth, NativeDungeonFamily family, bool available)
    {
        var descriptor = NativeDungeonFamilies.At(depth)!;
        Assert.Equal((int)family + 1, descriptor.LevelType);
        Assert.Equal(family, descriptor.Family); Assert.Equal(available, NativeDungeonFamilies.IsAvailable(depth));
        Assert.True(NativeDungeonFamilies.SupportsPopulation(depth));
        Assert.Equal(descriptor, AuthoritativeNativeDungeonFamilyContext.For((AuthoritativeNativeDungeonFamily)family, depth).Descriptor);
        Assert.Equal(16, NativeDungeonFamilies.MaximumPopulationDepth);
        Assert.Equal(12, NativeDungeonFamilies.MaximumAvailableDepth);
    }

    [Fact]
    public void UnavailableRoutingDoesNotPermitInventedDescriptors()
    {
        var caves = new AuthoritativeNativeDungeonFamilyPipeline(NativeDungeonFamilies.Caves, _ => throw new Exception());
        Assert.True(caves.Descriptor.Available); // Caves routing is installed in 2.7e; Hell remains unavailable.
        var hell = new AuthoritativeNativeDungeonFamilyPipeline(NativeDungeonFamilies.Hell, _ => throw new Exception());
        Assert.False(hell.Descriptor.Available);
        Assert.Throws<InvalidDataException>(() => new AuthoritativeNativeDungeonFamilyPipeline(NativeDungeonFamilies.Hell with { Available = true }, _ => throw new Exception()));
        Assert.Throws<InvalidDataException>(() => new AuthoritativeNativeDungeonFamilyPipeline(NativeDungeonFamilies.Caves with { Available = false }, _ => throw new Exception()));
        Assert.Throws<InvalidDataException>(() => AuthoritativeNativeDungeonFamilyContext.Catacombs(9));
        Assert.False(NativeDungeonFamilies.IsAvailable(0)); Assert.Null(NativeDungeonFamilies.At(uint.MaxValue));
    }

    [Fact]
    public void StairIdsOrderPositionsAndSymbolsKeepTheirOriginalBytes()
    {
        var routes = Enumerable.Range(5, 4).ToDictionary(depth => (uint)depth, depth => Points(depth));
        var warps = AuthoritativeNativeDungeonStairs.Create(NativeDungeonFamilies.Catacombs, routes, Points(4));
        Assert.Equal(8, warps.Count);
        for (var depth = 5; depth <= 8; depth++) {
            var down = warps[(depth - 5) * 2]; var up = warps[(depth - 5) * 2 + 1];
            Assert.Equal((uint)(1000 + depth), down.WarpId); Assert.Equal((uint)(1098 + depth), up.WarpId);
            Assert.Equal((uint)(depth - 1), down.SourceLevelId); Assert.Equal((uint)depth, down.TargetLevelId);
            Assert.Equal(Points(depth - 1).DownTrigger.X, down.TriggerX); Assert.Equal(Points(depth).MainEntry.Y, down.TargetY);
            var prefix = depth == 5 ? "cathedral_depth_4" : $"catacombs_depth_{depth - 1}";
            Assert.Equal($"{prefix}_to_catacombs_depth_{depth}", down.StableSymbol);
            Assert.Equal($"catacombs_depth_{depth}_to_{prefix}", up.StableSymbol);
        }
        Assert.Throws<InvalidDataException>(() => AuthoritativeNativeDungeonStairs.Create(NativeDungeonFamilies.Caves, routes, Points(8)));
    }

    [Theory]
    [InlineData(false)] [InlineData(true)]
    public void NeutralFloorEntryMembersKeepTheLegacyJsonNamesAndOrder(bool populated)
    {
        var entry = new DiabloNativeFloorEntry(6, new(4480, 640, 10, 10, new(30, 31), true, true), [2, 7], new('A', 64)) {
            CurrentLifeQ6 = populated ? 4000 : null, DungeonEntry = populated ? AuthoritativeCatacombsEntry.TownWarpDown : null,
        };
        var legacy = new { entry.LevelId, entry.Hero, entry.InitialUniqueItemFlags, entry.GenerationFingerprint,
            CatacombsLifeQ6 = entry.CurrentLifeQ6, CatacombsEntry = entry.DungeonEntry };
        var bytes = JsonSerializer.SerializeToUtf8Bytes(legacy);
        Assert.Equal(bytes, JsonSerializer.SerializeToUtf8Bytes(entry));
        Assert.Equal(bytes, JsonSerializer.SerializeToUtf8Bytes(JsonSerializer.Deserialize<DiabloNativeFloorEntry>(bytes)));
    }

    [Fact]
    public void RenamedMonsterPhaseKeepsItsSavedNumericStateAndFieldOrder()
    {
        var phase = new AuthoritativeNativeMonsterPhase(3, 100, 5, 74, new('A', 64), 14, 2, 3, 1, AuthoritativeNativeMonsterPhaseState.Playing);
        var legacy = new { phase.NativeSlot, phase.EntityId, phase.LevelId, phase.NativeTypeId, phase.MetadataFingerprint,
            phase.FrameCount, phase.TicksPerFrame, phase.FrameIndex, phase.TickCounter, State = 1 };
        Assert.Equal(JsonSerializer.SerializeToUtf8Bytes(legacy), JsonSerializer.SerializeToUtf8Bytes(phase));
    }

    [Theory]
    [InlineData(0)] [InlineData(5)] [InlineData(8)]
    public void NeutralMonsterDepthUsesTheOriginalSavedProperty(int depth)
    {
        var native = new AuthoritativeNativeMonsterInitialization(new('A', 64), new() { Slot = 0 }, 0, 3, 2, 4,
            new(0, 22, 255, 100, 1, 5, ""), false) { DungeonDepth = depth };
        var bytes = JsonSerializer.SerializeToUtf8Bytes(native);
        using var document = JsonDocument.Parse(bytes);
        Assert.False(document.RootElement.TryGetProperty("DungeonDepth", out _));
        Assert.Equal(depth != 0, document.RootElement.TryGetProperty("CatacombsDepth", out var saved));
        if (depth != 0) Assert.Equal(depth, saved.GetInt32());
        var restored = JsonSerializer.Deserialize<AuthoritativeNativeMonsterInitialization>(bytes)!;
        Assert.Equal(depth, restored.DungeonDepth); Assert.Equal(depth, restored.CatacombsDepth);
        Assert.Equal(bytes, JsonSerializer.SerializeToUtf8Bytes(restored));
    }

    [Theory]
    [InlineData(4)] [InlineData(9)]
    public void TheOldActorAdapterStillRejectsForeignDepthsWithItsOriginalException(int depth)
        => Assert.Throws<ArgumentOutOfRangeException>(() => AuthoritativeCathedralMonsterRuntimeAdapter.AdaptCatacombsWithBindings(
            depth, null!, null!, "", null!, null!));

    [Fact]
    public void TheSharedActorAdapterRefusesAFirstFamilyContext()
        => Assert.Throws<InvalidDataException>(() => AuthoritativeCathedralMonsterRuntimeAdapter.AdaptDungeonWithBindings(
            AuthoritativeNativeDungeonFamilyContext.Cathedral(1), null!, null!, "", null!, null!));

    private static AuthoritativeCathedralLevel1RoutePoints Points(int depth) => new(new(depth, 20), new(depth, 30), new(depth, 40), new(depth, 50));
}
