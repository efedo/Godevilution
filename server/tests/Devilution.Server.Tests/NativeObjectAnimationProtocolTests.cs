using System.Text.Json.Nodes;
using Devilution.Diablo;
using Devilution.Client.Protocol;
using Devilution.Protocol;
using Devilution.Protocol.V1;
using Devilution.Server.Protocol;
using Devilution.Server.Snapshots;
using Devilution.Tests;
using Google.Protobuf;
using Devilution.Server.Stores;
using Xunit;

namespace Devilution.Server.Tests;

public sealed class NativeObjectAnimationProtocolTests
{
    [Fact]
    public void LiveObjectCursorNeverWidensTheCohortSchemaOrChangesSavedBytes()
    {
        var source = NativeMissileCohortFixture.Create(7);
        var value = new DiabloObjectState(100, 1, 7, 56, 56, false, 0, AuthoritativeObjectEffectKind.None, 0) {
            NativeObjectId = 9, AnimationFrame = 3,
        };
        var baseline = source with { Objects = [value] };
        var live = baseline with { Objects = [value with { NativeAnimation = new(3, 0, 2, 4) }] };
        var codec = new DiabloCohortCodec(); var bytes = codec.Serialize(baseline);
        Assert.Equal(bytes, codec.Serialize(live)); Assert.DoesNotContain("NativeAnimation", bytes);
        var restored = codec.Deserialize(bytes); Assert.Null(restored.Objects[0].NativeAnimation);
        Assert.Equal(value, restored.Objects[0]);
        var json = JsonNode.Parse(bytes)!.AsObject();
        json["Objects"]![0]!["NativeAnimation"] = new JsonObject();
        Assert.Throws<InvalidDataException>(() => codec.Deserialize(json.ToJsonString()));
    }
    [Theory]
    [InlineData(1)] [InlineData(4)] [InlineData(5)] [InlineData(8)]
    public void RealOwnersPublishTheNativeCounterThroughHostProtobufClientAndFreshCheckpointRestore(int depth)
    {
        var fixture = new NativeShrineTestFixture(depth, 0, nativeObjectType: 9, nativeCandleAnimationCount: 1);
        var player = NativeShrineHostPublicationTests.Player(fixture, depth);
        var source = fixture.Simulation.CapturePresentationSnapshot(player, 17);
        var saved = fixture.Simulation.CaptureSnapshot(player, 17); var random = fixture.Random.State;
        var wire = Project(source, fixture); var value = wire.Objects.Single(o => o.EntityId == fixture.Shrine.EntityId);
        Assert.Equal(new ObjectAnimationSnapshot { Frame = 2, Counter = 0, Delay = 2, Length = 4 }, value.NativeAnimation);
        Assert.All(wire.Objects.Where(o => o.EntityId != value.EntityId), o => Assert.Null(o.NativeAnimation));
        var model = new AuthoritativeClientModel(); model.Apply(new AuthoritativeClientMessage(Snapshot: wire));
        Assert.Equal(value.NativeAnimation, model.Snapshot!.Objects.Single(o => o.EntityId == value.EntityId).NativeAnimation);
        var decoded = DiabloProtocolMapper.FromProtocolSnapshot(wire);
        Assert.Equal(source.Objects, decoded.Objects);
        var noCursor = wire.Clone(); foreach (var row in noCursor.Objects) row.NativeAnimation = null;
        Assert.Equal(SnapshotStateHasher.Compute(noCursor), SnapshotStateHasher.Compute(wire));
        var references = new AuthoritativeSnapshotGeometryCache();
        var first = references.Project(wire);
        var next = Project(fixture.Simulation.CapturePresentationSnapshot(player, 18), fixture);
        var projected = references.Project(next);
        Assert.False(projected.StateUnchanged); Assert.True(projected.StateRevision > first.StateRevision);
        Assert.Equal(1U, projected.Objects.Single(o => o.EntityId == value.EntityId).NativeAnimation.Counter);
        var codec = new DiabloCohortCodec();
        var checkpoint = NativeShrineHostPublicationTests.Checkpoint(fixture, player, saved, depth);
        var bytes = codec.Serialize(checkpoint);
        Assert.Equal(bytes, codec.Serialize(checkpoint with { Objects = source.Objects }));
        Assert.DoesNotContain("NativeAnimation", bytes);
        var restored = codec.Deserialize(bytes);
        var fresh = new NativeShrineTestFixture(depth, 0, nativeObjectType: 9, nativeCandleAnimationCount: 1);
        var resumed = NativeShrineHostPublicationTests.Player(fresh, depth);
        fresh.Simulation.RestoreSnapshot(resumed, saved with { Player = restored.Participants[0].Player, Objects = restored.Objects });
        var cold = Project(fresh.Simulation.CapturePresentationSnapshot(resumed, 17), fresh);
        Assert.Equal(value.NativeAnimation, cold.Objects.Single(o => o.EntityId == value.EntityId).NativeAnimation);
        Assert.Equal(random, fixture.Random.State);
    }

    [Theory]
    [InlineData("frame-zero")] [InlineData("frame-large")] [InlineData("counter")] [InlineData("zero-delay-counter")]
    [InlineData("delay")] [InlineData("length-zero")] [InlineData("length-large")]
    public void HostMapperAndClientRejectInvalidPublishedCursors(string mutation)
    {
        var fixture = new NativeShrineTestFixture(1, 0, nativeObjectType: 9, nativeCandleAnimationCount: 1);
        var player = NativeShrineHostPublicationTests.Player(fixture, 1);
        var wire = Project(fixture.Simulation.CapturePresentationSnapshot(player, 0), fixture);
        var a = wire.Objects.Single(o => o.EntityId == fixture.Shrine.EntityId).NativeAnimation;
        switch (mutation) {
        case "frame-zero": a.Frame = 0; break;
        case "frame-large": a.Frame = a.Length + 1; break;
        case "counter": a.Counter = a.Delay; break;
        case "zero-delay-counter": a.Delay = 0; a.Counter = 1; break;
        case "delay": a.Delay = 1001; break;
        case "length-zero": a.Length = 0; break;
        case "length-large": a.Length = 65; break;
        }
        Assert.Throws<InvalidDataException>(() => AuthoritativeSnapshotValidator.Validate(wire));
        Assert.Throws<InvalidDataException>(() => DiabloProtocolMapper.FromProtocolSnapshot(wire));
        Assert.Throws<InvalidDataException>(() => new AuthoritativeClientModel().Apply(new AuthoritativeClientMessage(Snapshot: wire)));
    }

    [Fact]
    public void LegacySaveBytesAndCanonicalHashRemainIdenticalEvenWhenSerializingALiveCursor()
    {
        var (simulation, player, _) = NativeMissileAnimationProtocolTests.Fixture(Devilution.Diablo.AuthoritativeProjectileBehavior.Firebolt);
        var value = new DiabloObjectState(1000, 1, 5, 56, 56, false, 0, AuthoritativeObjectEffectKind.None, 0) { NativeObjectId = 9, AnimationFrame = 3 };
        var baseline = simulation.CaptureSnapshot(player, 7) with { Objects = [value] };
        var live = baseline with { Objects = [value with { NativeAnimation = new(4, 1, 2, 4) }] };
        var codec = new AuthoritativeSaveCodec();
        Assert.Equal(codec.Serialize(baseline), codec.Serialize(live));
        var restored = codec.Deserialize(codec.Serialize(live)); Assert.Null(restored.Objects[0].NativeAnimation);
        var a = DiabloProtocolMapper.ToProtocolSnapshot(baseline); var b = DiabloProtocolMapper.ToProtocolSnapshot(live);
        Assert.NotEqual(a.Objects[0].NativeAnimation, b.Objects[0].NativeAnimation);
        Assert.Equal(SnapshotStateHasher.Compute(a), SnapshotStateHasher.Compute(b));
        Assert.Equal(value.GetHashCode(), live.Objects[0].GetHashCode()); Assert.Equal(value, live.Objects[0]);
    }

    [Theory]
    [InlineData(1)] [InlineData(4)]
    public void AnOpenedSarcophagusPublishesItsLiveCounterAndStopsAtTheLastFrame(int depth)
    {
        var fixture = new NativeShrineTestFixture(depth, 3, sarcophagusTrapMissile: 0);
        var player = NativeShrineHostPublicationTests.Player(fixture, depth);
        Assert.Null(Project(fixture.Simulation.CapturePresentationSnapshot(player, 0), fixture).Objects.Single(o => o.EntityId == fixture.Shrine.EntityId).NativeAnimation);
        Assert.True(fixture.Simulation.Execute(player, new DiabloOperateObjectIntent(fixture.Shrine.EntityId), 0, [player]).Succeeded);
        for (ulong tick = 0; tick <= 24; tick++) {
            if (tick > 0) fixture.World.AdvanceNativeSarcophagusAnimations((uint)depth);
            var saved = fixture.Simulation.CaptureSnapshot(player, tick);
            var source = fixture.Simulation.CapturePresentationSnapshot(player, tick);
            var wire = Project(source, fixture);
            var cursor = wire.Objects.Single(o => o.EntityId == fixture.Shrine.EntityId).NativeAnimation;
            var live = fixture.World.CaptureNativeSarcophagi()!.Single();
            if (live.AnimationFlag == 0) Assert.Null(cursor);
            else Assert.Equal(new ObjectAnimationSnapshot { Frame = live.AnimationFrame, Counter = (uint)live.AnimationCount,
                Delay = 3, Length = live.InitialAnimationLength }, cursor);
            new AuthoritativeClientModel().Apply(new AuthoritativeClientMessage(Snapshot: wire));
            Assert.Equal(JsonNode.Parse(System.Text.Json.JsonSerializer.Serialize(saved.Objects))!.ToJsonString(),
                JsonNode.Parse(System.Text.Json.JsonSerializer.Serialize(source.Objects))!.ToJsonString());
        }
    }

    [Theory]
    [InlineData(1, 0, 1)] [InlineData(5, 0, 1)] [InlineData(5, 79, 2)] [InlineData(5, 60, 1)]
    public void OperatedShrinesPublishTheNativeAnimationDelay(int depth, int nativeType, uint delay)
    {
        var fixture = new NativeShrineTestFixture(depth, 0, nativeObjectType: nativeType);
        var player = NativeShrineHostPublicationTests.Player(fixture, depth);
        Assert.True(fixture.Simulation.Execute(player, new DiabloOperateObjectIntent(fixture.Shrine.EntityId), 100, [player]).Succeeded);
        var wire = Project(fixture.Simulation.CapturePresentationSnapshot(player, 100), fixture);
        var cursor = wire.Objects.Single(o => o.EntityId == fixture.Shrine.EntityId).NativeAnimation;
        var initial = nativeType == 60 ? 12U : 1U;
        Assert.NotNull(cursor); Assert.Equal(delay, cursor.Delay); Assert.Equal(initial, cursor.Frame);
        var next = Project(fixture.Simulation.CapturePresentationSnapshot(player, 102), fixture);
        Assert.Equal(initial + 2U / delay, next.Objects.Single(o => o.EntityId == fixture.Shrine.EntityId).NativeAnimation.Frame);
        new AuthoritativeClientModel().Apply(new AuthoritativeClientMessage(Snapshot: next));
    }

    [Theory]
    [InlineData(57)] [InlineData(58)]
    public void BrokenBarrelsPublishTheirRetainedLiveAnimation(int type)
    {
        var fixture = new NativeShrineTestFixture(1, 0, nativeObjectType: type);
        var hero = NativeShrineHostPublicationTests.Player(fixture, 1);
        Assert.True(fixture.Simulation.Execute(hero, new DiabloAttackIntent(fixture.Shrine.EntityId), 0, [hero]).Succeeded);
        Assert.True(fixture.Shrine.Activated);
        for (ulong tick = 0; tick < 12; tick++) {
            if (tick > 0) fixture.World.AdvanceNativeBarrelAnimations(1);
            var state = fixture.World.CaptureNativeBarrels()!.Single();
            var wire = Project(fixture.Simulation.CapturePresentationSnapshot(hero, tick), fixture);
            Assert.Equal(new ObjectAnimationSnapshot { Frame = state.AnimationFrame, Counter = (uint)state.AnimationCount,
                Delay = (uint)state.AnimationDelay, Length = state.InitialAnimationLength },
                wire.Objects.Single(o => o.EntityId == fixture.Shrine.EntityId).NativeAnimation);
            new AuthoritativeClientModel().Apply(new AuthoritativeClientMessage(Snapshot: wire));
        }
    }

    [Theory]
    [InlineData(1)] [InlineData(5)]
    public void ShrinesHoldAtTheFinalFrameAndPresentationStateDoesNotEnterSavedBytes(int depth)
    {
        var fixture = new NativeShrineTestFixture(depth, 0);
        var player = NativeShrineHostPublicationTests.Player(fixture, depth);
        Assert.True(fixture.Simulation.Execute(player, new DiabloOperateObjectIntent(fixture.Shrine.EntityId), 100, [player]).Succeeded);
        var saved = fixture.Simulation.CaptureSnapshot(player, 103);
        var source = fixture.Simulation.CapturePresentationSnapshot(player, 103);
        var checkpoint = NativeShrineHostPublicationTests.Checkpoint(fixture, player, saved, depth);
        var codec = new DiabloCohortCodec();
        Assert.Equal(codec.Serialize(checkpoint), codec.Serialize(checkpoint with { Objects = source.Objects }));
        var held = Project(fixture.Simulation.CapturePresentationSnapshot(player, 111), fixture).Objects.Single(o => o.EntityId == fixture.Shrine.EntityId).NativeAnimation;
        Assert.Equal(new ObjectAnimationSnapshot { Frame = 11, Counter = 1, Delay = 1000, Length = 11 }, held);
        fixture.Simulation.RestoreSnapshot(player, saved);
        Assert.Null(fixture.World.CaptureNativeObjectAnimation(fixture.Shrine, 103));
    }

    private static Snapshot Project(DiabloSimulationSnapshot source, NativeShrineTestFixture fixture)
    {
        var wire = DiabloProtocolMapper.ToProtocolSnapshot(source, spells: fixture.Spells);
        AuthoritativeSnapshotValidator.Validate(wire);
        wire = Snapshot.Parser.ParseFrom(wire.ToByteArray()); AuthoritativeSnapshotValidator.Validate(wire); return wire;
    }

}
