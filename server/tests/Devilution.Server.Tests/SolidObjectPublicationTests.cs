using Devilution.Client.Protocol;
using Devilution.Diablo;
using Devilution.Protocol.V1;
using Devilution.Server.Protocol;
using Devilution.Server.Stores;
using Devilution.Tests;
using Google.Protobuf;
using Xunit;

namespace Devilution.Server.Tests;

public sealed class SolidObjectPublicationTests
{
    public static IEnumerable<object[]> Cases =>
        from native in new[] { false, true }
        from depth in new[] { 1, 2, 3, 4, 5, 8 }
        from type in new[] { 5, 48 }
        from opened in new[] { false, true }
        select new object[] { native, depth, type, opened };

    [Theory]
    [MemberData(nameof(Cases))]
    public void ModuleGeometryWireAndLocalPredictionAgreeOnEverySolidFootprint(bool native, int depth, int type, bool opened)
    {
        DiabloSimulation simulation; AuthoritativeWorldObject value;
        if (native) {
            var fixture = new NativeShrineTestFixture(depth, 0, nativeObjectType: type, nativeMovement: true);
            simulation = fixture.Simulation; value = fixture.Shrine;
        } else {
            var world = new AuthoritativeWorld(); world.AddLevel(new((uint)depth, 112, 112));
            value = new(2, (uint)type, (uint)depth, 50, 50, nativeObjectId: (uint)type,
                hideWhenActivated: false, effectKind: AuthoritativeObjectEffectKind.Heal, effectAmount: 1);
            simulation = DiabloSimulationFactory.Instance.Create(new(new StoreCatalog(), DiabloModule.Instance.Rules) { World = world, Objects = [value] });
        }
        var player = Player(depth);
        if (opened) Assert.True(simulation.Execute(player, new DiabloOperateObjectIntent(value.EntityId), 0, [player]).Succeeded);
        foreach (var dy in type == 48 ? new[] { 0, -1 } : new[] { 0 }) {
            player.PositionY = 50 + dy;
            var wire = DiabloProtocolMapper.ToProtocolSnapshot(simulation.CapturePresentationSnapshot(player, 1), spells: simulation.Spells,
                levelGeometry: simulation.WorldState.CapturePresentationLevelGeometry());
            AuthoritativeSnapshotValidator.Validate(wire);
            wire = Snapshot.Parser.ParseFrom(wire.ToByteArray());
            var geometry = wire.LevelGeometry.Single(level => level.LevelId == (uint)depth);
            Assert.Contains((50 + dy) * geometry.Width + 50, geometry.StaticObjectBlockedCells);
            Assert.Empty(simulation.WorldState.LevelGeometry.Single(level => level.LevelId == (uint)depth).StaticObjectBlockedCells);
            var projection = wire.Objects.Single(obj => obj.EntityId == value.EntityId);
            Assert.Equal((50, 50), (projection.PositionX, projection.PositionY));
            foreach (var click in new[] { false, true }) {
                var model = new AuthoritativeClientModel(); model.Apply(new(Snapshot: wire));
                if (click) model.TrackPredictedMoveTo(1, 50, 50 + dy);
                else model.TrackPredictedMove(1, 1, 0);
                Assert.Null(model.LocalMovementTarget);
                Assert.NotEqual(new ClientPosition(50, 50 + dy), model.PredictedPlayerPosition);
            }
        }
    }

    [Fact]
    public void BrokenAuthoredBarrelDropsOnlyItsOwnFootprintAndInvalidatesPresentationGeometry()
    {
        var world = new AuthoritativeWorld(); world.AddLevel(new(1, 112, 112));
        var barrel = new AuthoritativeWorldObject(2, 57, 1, 50, 50, nativeObjectId: 57, breakable: true);
        var chest = new AuthoritativeWorldObject(3, 5, 1, 51, 50, nativeObjectId: 5);
        var simulation = DiabloSimulationFactory.Instance.Create(new(new StoreCatalog(), DiabloModule.Instance.Rules) { World = world, Objects = [barrel, chest] });
        var player = Player(1);
        var before = simulation.WorldState.CapturePresentationLevelGeometry().Single();
        Assert.Contains(50 * 112 + 50, before.StaticObjectBlockedCells);
        Assert.True(simulation.Execute(player, new DiabloAttackAtIntent(50, 50), 1, [player]).Succeeded);
        Assert.True(barrel.Destroyed);
        var after = simulation.WorldState.CapturePresentationLevelGeometry().Single();
        Assert.DoesNotContain(50 * 112 + 50, after.StaticObjectBlockedCells);
        Assert.Contains(50 * 112 + 51, after.StaticObjectBlockedCells);
        Assert.NotSame(before, after);
        Assert.Same(after, simulation.WorldState.CapturePresentationLevelGeometry().Single());
    }

    [Theory]
    [InlineData(5, false)] [InlineData(5, true)] [InlineData(48, false)] [InlineData(48, true)]
    public void OldAuthoredSaveBytesAndCanonicalHashSurviveProjectionAndFreshRestore(uint type, bool opened)
    {
        DiabloSimulation Fresh() {
            var world = new AuthoritativeWorld(); world.AddLevel(new(1, 112, 112));
            return DiabloSimulationFactory.Instance.Create(new(new StoreCatalog(), DiabloModule.Instance.Rules) {
                World = world, Objects = [new AuthoritativeWorldObject(2, type, 1, 50, 50, nativeObjectId: type,
                    hideWhenActivated: false, effectKind: AuthoritativeObjectEffectKind.Heal, effectAmount: 1)],
            });
        }
        var simulation = Fresh(); var player = Player(1);
        if (opened) Assert.True(simulation.Execute(player, new DiabloOperateObjectIntent(2), 0, [player]).Succeeded);
        // Pre-fix authored saves could stop inside an opened object; preserve load and allow walking out.
        if (opened) player.PositionX = 50;
        var codec = new AuthoritativeSaveCodec();
        var saved = simulation.CaptureSnapshot(player, 1); var bytes = codec.Serialize(saved);
        var canonical = DiabloProtocolMapper.ToProtocolSnapshot(saved, levelGeometry: simulation.WorldState.LevelGeometry);
        var presented = DiabloProtocolMapper.ToProtocolSnapshot(simulation.CapturePresentationSnapshot(player, 1),
            levelGeometry: simulation.WorldState.CapturePresentationLevelGeometry());
        Assert.Equal(canonical.StateSha256, presented.StateSha256);
        Assert.Equal(bytes, codec.Serialize(simulation.CaptureSnapshot(player, 1)));
        Assert.DoesNotContain("\"Solid\"", System.Text.Json.JsonSerializer.Serialize(simulation.WorldState.Objects[2]));
        var fresh = Fresh(); var restored = Player(1); fresh.RestoreSnapshot(restored, codec.Deserialize(bytes));
        Assert.Equal(bytes, codec.Serialize(fresh.CaptureSnapshot(restored, 1)));
        Assert.True(fresh.WorldState.IsOccupied(1, 50, 50, [restored], restored.EntityId));
        if (type == 48) Assert.True(fresh.WorldState.IsOccupied(1, 50, 49, [restored], restored.EntityId));
        if (opened) {
            Assert.True(fresh.Execute(restored, new DiabloMoveIntent(-1, 0), 2, [restored]).Succeeded);
            Assert.Equal((49, 50), (restored.PositionX, restored.PositionY));
        }
    }

    private static AuthoritativePlayerState Player(int depth)
    {
        var player = DiabloPlayerTemplate.CreateDefault(0, 6400, 0, 0).CreatePlayer();
        player.EntityId = 1; player.LevelId = (uint)depth; player.PositionX = 49; player.PositionY = 50;
        return player;
    }
}
