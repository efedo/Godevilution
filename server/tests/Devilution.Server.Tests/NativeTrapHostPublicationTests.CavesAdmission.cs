using System.Text.Json;
using Devilution.Client.Protocol;
using Devilution.Diablo;
using Devilution.Server.Protocol;
using Xunit;

namespace Devilution.Server.Tests;

public sealed partial class NativeTrapHostPublicationTests
{
    [Theory] [InlineData(74, 0)] [InlineData(75, 0)] [InlineData(74, 1)] [InlineData(75, 1)] [InlineData(74, 7)] [InlineData(75, 7)]
    public void CavesDoorWallMissilesReachBothSnapshotAdmissionLayers(int nativeDoor, int missileType)
    {
        var missile = new BoundaryMissile(new(missileType, false, 56, 56, 60, 60, false, 2588, TriggerType: 42), 8, 0);
        var objects = missile.Objects.Select(o => o with { LevelId = 9, NativeObjectId = o.NativeObjectId == 42 ? (uint)nativeDoor : o.NativeObjectId }).ToArray();
        var state = NativeMissileCohortFixture.Create(8);
        var projectiles = missile.World.Projectiles.Values.Select(p => JsonSerializer.Deserialize<DiabloProjectileState>(JsonSerializer.Serialize(p))! with { LevelId = 9 }).ToArray();
        var wire = DiabloProtocolMapper.ToProtocolSnapshot(new DiabloSimulationSnapshot(0, state.Participants[0].Player,
            [], [], objects, [], projectiles, null));
        AuthoritativeSnapshotValidator.Validate(wire);
        new AuthoritativeClientModel().Apply(new AuthoritativeClientMessage(Snapshot: wire));
        // Ordinary arrows retain the existing owner-agnostic weapon-projectile wire shape.
        if (missileType == 0) return;
        var wrong = wire.Clone();
        wrong.Objects.Single(o => o.NativeObjectId == nativeDoor).NativeObjectId = 96;
        Assert.Throws<InvalidDataException>(() => AuthoritativeSnapshotValidator.Validate(wrong));
        Assert.Throws<InvalidDataException>(() => new AuthoritativeClientModel().Apply(new AuthoritativeClientMessage(Snapshot: wrong)));
    }
}
