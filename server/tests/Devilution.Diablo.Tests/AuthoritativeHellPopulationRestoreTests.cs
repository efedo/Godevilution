using System.Text.Json;
using Devilution.Domain;
using Devilution.Tests;
using Xunit;

namespace Devilution.Diablo.Tests;

public sealed class AuthoritativeHellPopulationRestoreTests
{
    [Fact] [Trait("Category", "Slow")]
    public void HellCauldronEffectsUseNativeLevelTypeFourForGoldAndMissileLevels()
    {
        var fixture = new HellPopulationTestFixture(13);
        var cauldron = fixture.World.Objects.Values.First(o => o.NativeObjectId == 80);
        Assert.True(fixture.Rules.ApplyNativeShrineEffect(fixture.Player, cauldron, 17, 2588, [fixture.Player]).Succeeded);
        var expected = new Devilution.Engine.DeterministicLegacyRandom(2588);
        Assert.NotEmpty(fixture.Player.Inventory);
        foreach (var gold in fixture.Player.Inventory) {
            Assert.Equal((uint)(20 + expected.GenerateRnd(40)), gold.Price);
            Assert.Equal((int)gold.Price, gold.State.IdentifiedValue);
        }
        Assert.True(fixture.Rules.ApplyNativeShrineEffect(fixture.Player, cauldron, 10, 2588, [fixture.Player]).Succeeded);
        var nova = Assert.Single(fixture.World.Projectiles.Values);
        Assert.Equal(AuthoritativeProjectileBehavior.NovaController, nova.Behavior);
        Assert.Equal(8, nova.EffectiveSpellLevel);
    }

    [Theory] [InlineData(13)] [InlineData(14)] [InlineData(15)] [InlineData(16)] [Trait("Category", "Slow")]
    public void HellMonsterLootUsesTheNativeFamilyDepthAndRawMonsterLevel(int depth)
    {
        var fixture = new HellPopulationTestFixture(depth);
        var drops = new List<AuthoritativeCathedralMonsterLootResult>();
        foreach (var target in fixture.World.CombatTargets.Values.GroupBy(t => (t.NativeInitialization!.Binding.NativeTypeId, t.IsUnique)).Select(g => g.First())) {
            var transaction = fixture.World.PrepareCathedralDeathLoot(target, fixture.Player, [fixture.Player]);
            Assert.NotNull(transaction);
            drops.Add(transaction.Loot);
            Assert.Equal(fixture.Build.Items.MonsterCatalog.Get(target.NativeInitialization!.Binding.NativeTypeId).Level, transaction.Loot.RawDataLevel);
            if (transaction.Loot.Item is { } item) Assert.Equal(transaction.Loot.RawDataLevel, item.CreateInfo & 63);
        }
        Assert.NotEmpty(drops);
    }

    [Theory] [InlineData(13)] [InlineData(14)] [InlineData(15)] [InlineData(16)] [Trait("Category", "Slow")]
    public void SharedFamilyOwnerRestoresEveryHellFloorAndItsNativePools(int depth)
    {
        var source = new HellPopulationTestFixture(depth);
        source.Build.Owner.ValidateWorld(source.World);
        var corrupt = AuthoritativeCathedralDoors.CopyLevel(source.Build.Owner.CreateBackingLevel(), special: Enumerable.Repeat((ushort)1, 112 * 112));
        Assert.Throws<InvalidDataException>(() => source.Build.Owner.ValidateBackingLevel(corrupt));
        Assert.Equal(AuthoritativeNativePopulationFamily.Hell, source.Build.Owner.Family);
        Assert.Equal(source.Build.Owner.InitialState.Transparency.Select(v => (ushort)unchecked((byte)v)),
            source.Build.Owner.CreateBackingLevel().NativeTransparency);
        Assert.False(NativeDungeonFamilies.Hell.Available);
        Assert.Equal(12, NativeDungeonFamilies.MaximumAvailableDepth);
        Assert.NotEmpty(source.World.CombatTargets);
        Assert.DoesNotContain(source.World.Objects.Values, o => o.NativeObjectId is 53 or 54 or 74 or 75);
        var capturedObjects = source.World.Objects.Values.Select(DiabloSimulation.CaptureObject).ToArray();
        var pool = JsonSerializer.Deserialize<DiabloCathedralItemCheckpoint>(JsonSerializer.SerializeToUtf8Bytes(source.World.CaptureCathedralItems()))!;
        var fresh = new HellPopulationTestFixture(depth, savedItems: pool);
        Assert.Equal(capturedObjects, fresh.World.Objects.Values.Select(DiabloSimulation.CaptureObject));
        Assert.Equal(JsonSerializer.SerializeToUtf8Bytes(pool), JsonSerializer.SerializeToUtf8Bytes(fresh.World.CaptureCathedralItems()));
        fresh.Build.Owner.ValidateWorld(fresh.World);
        Console.WriteLine($"Hell L{depth}: {source.World.CombatTargets.Count} monsters, {source.World.Objects.Count} objects; AI="
            + string.Join(",", source.World.CombatTargets.Values.GroupBy(m => m.NativeAi).OrderBy(g => g.Key).Select(g => $"{g.Key}:{g.Count()}")));
    }
}
