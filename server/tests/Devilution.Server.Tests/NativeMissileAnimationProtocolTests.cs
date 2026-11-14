using System.Text.Json;
using System.Text.Json.Nodes;
using Devilution.Diablo;
using Devilution.Protocol;
using Devilution.Protocol.V1;
using Devilution.Server.Protocol;
using Devilution.Server.Snapshots;
using Devilution.Server.Stores;
using Google.Protobuf;
using Xunit;
using Behavior = Devilution.Diablo.AuthoritativeProjectileBehavior;

namespace Devilution.Server.Tests;

public sealed class NativeMissileAnimationProtocolTests
{
    public static IEnumerable<object[]> Families => new (Behavior Behavior, string? Id)[] {
        (Behavior.WeaponArrow, null), (Behavior.MonsterArrow, "Arrow"), (Behavior.ChargedBolt, null), (Behavior.MonsterChargedBolt, null),
        (Behavior.Firebolt, null), (Behavior.Fireball, null), (Behavior.HolyBolt, null), (Behavior.BloodStar, null), (Behavior.BoneSpirit, null),
        (Behavior.FireWallSegment, null), (Behavior.FlameWaveSegment, null), (Behavior.InfernoSegment, null), (Behavior.LightningSegment, null),
        (Behavior.NovaBall, null), (Behavior.ApocalypseBoom, null), (Behavior.Elemental, null), (Behavior.GuardianController, null),
        (Behavior.ResurrectionBeam, null), (Behavior.FlashBottom, null), (Behavior.FlashTop, null),
        (Behavior.Acid, "Acid"), (Behavior.AcidSplat, "AcidSplat"), (Behavior.AcidPuddle, "AcidPuddle"),
        (Behavior.MonsterMagic, "MagmaBall"), (Behavior.MonsterMagic, "MagmaBallExplosion"),
        (Behavior.MonsterMagic, "Lightning"),
    }.Select(p => new object[] { p.Behavior, p.Id! });

    [Theory]
    [MemberData(nameof(Families))]
    public void RealModuleCapturePublishesEveryMissileFamilyThroughHostValidationAndProtobuf(Behavior behavior, string? id)
    {
        var (simulation, player, p) = Fixture(behavior, id); p.NativePresentationInitialFrame = 3;
        var source = simulation.CapturePresentationSnapshot(player, 0); var before = simulation.RandomState;
        var native = Assert.Single(source.Projectiles).NativeAnimation; Assert.NotNull(native);
        var wire = Project(source); var a = Assert.Single(wire.Projectiles).NativeAnimation;
        Assert.Equal(((uint)native.Graphic, (uint)native.Direction, (uint)native.Frame, (uint)native.FrameTick, (uint)native.TicksPerFrame, (uint)native.FrameCount, native.Reverse, native.Loop),
            (a.Graphic, a.Direction, a.Frame, a.FrameTick, a.TicksPerFrame, a.FrameCount, a.Reverse, a.Loop));
        Assert.Equal((uint)native.LightRadius, a.LightRadius);
        Assert.Equal(native, Assert.Single(DiabloProtocolMapper.FromProtocolSnapshot(wire).Projectiles).NativeAnimation);
        Assert.Equal(before, simulation.RandomState);
        var legacy = wire.Clone(); legacy.Projectiles[0].NativeAnimation = null;
        Assert.Equal(SnapshotStateHasher.Compute(legacy), SnapshotStateHasher.Compute(wire));
        Assert.Equal(JsonSerializer.Serialize(source), JsonSerializer.Serialize(source with {
            Projectiles = [source.Projectiles[0] with { NativeAnimation = null, NativeDrawFlag = null }],
        }));
    }
    [Fact]
    public void RealAdvancePublishesTheNativeLightChangeAndExpiryWithoutAddingItToSaveBytesOrTheHash()
    {
        var (simulation, player, p) = Fixture(Behavior.InfernoSegment); p.RemainingTicks = 21;
        Assert.Equal(1U, Project(simulation.CapturePresentationSnapshot(player, 0)).Projectiles[0].NativeAnimation.LightRadius);
        simulation.AdvanceTick(1, [player]);
        var source = simulation.CapturePresentationSnapshot(player, 1); var wire = Project(source);
        Assert.Equal(4U, wire.Projectiles[0].NativeAnimation.LightRadius); // Native var2 reaches zero, sets frame 20 before the shared advance.
        var unlit = wire.Clone(); unlit.Projectiles[0].NativeAnimation.LightRadius = 0;
        Assert.Equal(SnapshotStateHasher.Compute(unlit), SnapshotStateHasher.Compute(wire));
        var codec = new AuthoritativeSaveCodec();
        Assert.Equal(codec.Serialize(source with { Projectiles = [source.Projectiles[0] with { NativeAnimation = null, NativeDrawFlag = null }] }), codec.Serialize(source));
        for (ulong tick = 2; tick <= 21; tick++) simulation.AdvanceTick(tick, [player]);
        Assert.Empty(Project(simulation.CapturePresentationSnapshot(player, 21)).Projectiles);
    }
    [Theory]
    [InlineData(false)] [InlineData(true)]
    public void ChangedCursorAdvancesTheNegotiatedBodyRevisionWhileGameplayHashStaysTheSame(bool lightOnly)
    {
        var (simulation, player, p) = Fixture(Behavior.Firebolt); var source = simulation.CapturePresentationSnapshot(player, 10);
        var wire = Project(source); var cache = new AuthoritativeSnapshotGeometryCache();
        var first = cache.Project(wire);
        var next = wire.Clone(); next.Tick++;
        if (lightOnly) next.Projectiles[0].NativeAnimation.LightRadius++; else next.Projectiles[0].NativeAnimation.Frame++;
        Assert.Equal(SnapshotStateHasher.Compute(wire), SnapshotStateHasher.Compute(next));
        var second = cache.Project(next);
        Assert.True(second.StateRevision > first.StateRevision); Assert.True(second.GeometryUnchanged); Assert.False(second.StateUnchanged);
        Assert.Equal(lightOnly ? 0U : 1U, second.Projectiles[0].NativeAnimation.Frame);
        Assert.Equal(lightOnly ? 9U : 8U, second.Projectiles[0].NativeAnimation.LightRadius);
    }
    [Theory]
    [InlineData("graphic")] [InlineData("direction")] [InlineData("frame")] [InlineData("tick")]
    [InlineData("rate")] [InlineData("count")] [InlineData("held")] [InlineData("light")]
    public void InvalidWireCursorsAreRejectedByThePublicationAndReverseMappingBoundaries(string defect)
    {
        var (simulation, player, _) = Fixture(Behavior.Firebolt); var wire = Project(simulation.CapturePresentationSnapshot(player, 1));
        var a = wire.Projectiles[0].NativeAnimation;
        switch (defect) {
        case "graphic": a.Graphic = 59; break;
        case "direction": a.Direction = 16; break;
        case "frame": a.Frame = a.FrameCount; break;
        case "tick": a.FrameTick = a.TicksPerFrame; break;
        case "rate": a.TicksPerFrame = 256; break;
        case "count": a.FrameCount = 0; break;
        case "held": a.TicksPerFrame = 0; a.FrameTick = 1; break;
        case "light": a.LightRadius = 16; break;
        }
        Assert.Throws<InvalidDataException>(() => AuthoritativeSnapshotValidator.Validate(wire));
        wire.StateSha256 = ""; Assert.Throws<InvalidDataException>(() => DiabloProtocolMapper.FromProtocolSnapshot(wire));
    }
    [Theory]
    [InlineData(Behavior.Lightning)] [InlineData(Behavior.InfernoController)] [InlineData(Behavior.FireWallController)]
    [InlineData(Behavior.Phasing)] [InlineData(Behavior.SnakeCharge)] [InlineData(Behavior.BatCharge)]
    public void NativeInvisibleControllersNeverAddASecondShapeAndLegacySaveBytesRemainUnchanged(Behavior behavior)
    {
        var (simulation, player, _) = Fixture(behavior); var source = simulation.CapturePresentationSnapshot(player, 1);
        var wire = Project(source); Assert.Equal(ProjectilePresentationKind.Hidden, wire.Projectiles[0].PresentationKind);
        var codec = new AuthoritativeSaveCodec(); var legacy = source with { Projectiles = source.Projectiles.Select(p => p with { NativeAnimation = null, NativeDrawFlag = null }).ToArray() };
        Assert.Equal(codec.Serialize(legacy), codec.Serialize(source));
        var decoded = codec.Deserialize(codec.Serialize(source)); Assert.Null(decoded.Projectiles[0].NativeAnimation);
    }
    [Fact]
    public void LiveMissilePresentationNeverWidensAnyCohortRecordOrItsIdentity()
    {
        var cohort = NativeMissileCohortFixture.Create(7);
        var p = new DiabloProjectileState(100, 1, 0, 3, 7, 56, 56, 57, 57, 1, AuthoritativeDamageType.Magic, 0, 10);
        var baseline = cohort with { Projectiles = [p] };
        var live = baseline with { Projectiles = [p with { NativeAnimation = new(3, 0, 2, 0, 1, 8, false, true, LightRadius: 4), NativeDrawFlag = true }] };
        var codec = new DiabloCohortCodec(); var bytes = codec.Serialize(baseline);
        Assert.Equal(bytes, codec.Serialize(live)); Assert.DoesNotContain("NativeAnimation", bytes); Assert.DoesNotContain("NativeDrawFlag", bytes);
        var restored = codec.Deserialize(bytes); Assert.Null(restored.Projectiles[0].NativeAnimation); Assert.Null(restored.Projectiles[0].NativeDrawFlag);
        var json = JsonNode.Parse(bytes)!.AsObject();
        json["Projectiles"]![0]!["NativeAnimation"] = new JsonObject();
        Assert.Throws<InvalidDataException>(() => codec.Deserialize(json.ToJsonString()));
    }
    internal static (DiabloSimulation Simulation, AuthoritativePlayerState Player, AuthoritativeProjectile Projectile) Fixture(Behavior behavior, string? id = null)
    {
        var simulation = DiabloSimulationFactory.Instance.Create(new(new StoreCatalog(), DiabloModule.Instance.Rules) {
            FallbackWidth = 112, FallbackHeight = 112,
            Spells = new AuthoritativeSpellCatalog([new(3, 1, 0, 0, 0, 0)]),
        });
        var player = DiabloPlayerTemplate.CreateDefault(0, 6400, 0, 5).CreatePlayer(); player.EntityId = 7; player.PositionX = 40; player.PositionY = 41;
        var p = new AuthoritativeProjectile(100, 7, 0, 3, 5, 40, 41, 48, 49, 1, AuthoritativeDamageType.Fire, 0, 100) {
            Behavior = behavior, NativeMissileId = id, OriginalDirection = 0,
        };
        simulation.WorldState.Projectiles.Add(p.EntityId, p); return (simulation, player, p);
    }
    private static Snapshot Project(DiabloSimulationSnapshot source)
    {
        var wire = DiabloProtocolMapper.ToProtocolSnapshot(source); AuthoritativeSnapshotValidator.Validate(wire);
        wire = Snapshot.Parser.ParseFrom(wire.ToByteArray()); AuthoritativeSnapshotValidator.Validate(wire); return wire;
    }
}
