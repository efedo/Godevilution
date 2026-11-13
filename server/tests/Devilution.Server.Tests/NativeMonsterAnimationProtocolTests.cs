using Devilution.Diablo;
using Devilution.Protocol;
using Devilution.Protocol.V1;
using Devilution.Server.Protocol;
using Devilution.Server.Snapshots;
using Devilution.Server.Stores;
using Devilution.Tests;
using Google.Protobuf;
using Xunit;

namespace Devilution.Server.Tests;

public sealed class NativeMonsterAnimationProtocolTests
{
    public static IEnumerable<object[]> FloorsAndModes => from depth in Enumerable.Range(1, 8)
        from mode in new[] { DiabloGameMode.SinglePlayer, DiabloGameMode.Multiplayer }
        select new object[] { (uint)depth, mode };

    [Theory]
    [MemberData(nameof(FloorsAndModes))]
    public void EveryNativeFloorPublishesTheNativeRowInsteadOfTheContentId(uint level, DiabloGameMode mode)
    {
        var fixture = new NativeMonsterAnimationFixture(level, mode: mode);
        var snapshot = Project(fixture.Capture());
        var monster = Assert.Single(snapshot.Monsters);
        Assert.True(monster.HasNativeMonsterType);
        Assert.Equal(level >= 5 ? 52U : 0U, monster.NativeMonsterType);
        Assert.NotEqual(monster.MonsterId, monster.NativeMonsterType);
        Assert.False(monster.HasNativeUniqueType);
        Assert.Null(monster.Animation);
    }

    [Fact]
    public void UniqueRowZeroIsPresentAndSurvivesWireAdmission()
    {
        var fixture = new NativeMonsterAnimationFixture(4, unique: true);
        var monster = Assert.Single(Project(fixture.Capture()).Monsters);
        Assert.Equal(34U, monster.NativeMonsterType); // unique_monstdat row 0: Gharbad / Goat Mace.
        Assert.True(monster.HasNativeUniqueType);
        Assert.Equal(0U, monster.NativeUniqueType);
    }

    [Theory]
    [InlineData("melee", MonsterGraphic.Attack)]
    [InlineData("ranged", MonsterGraphic.Attack)]
    [InlineData("hit", MonsterGraphic.GotHit)]
    [InlineData("special", MonsterGraphic.Special)]
    [InlineData("special-ranged", MonsterGraphic.Special)]
    [InlineData("fade-in", MonsterGraphic.Special)]
    [InlineData("fade-out", MonsterGraphic.Special)]
    public void EveryNativeActionTickCrossesMappingValidationAndProtobuf(string mode, MonsterGraphic graphic)
    {
        var fixture = new NativeMonsterAnimationFixture(nativeType: mode.StartsWith("fade") ? 29 : 52);
        var target = fixture.Target;
        switch (mode) {
        case "hit": DiabloCombatCommandProcessor.BeginNativeHitRecovery(target); break;
        case "ranged": DiabloCombatCommandProcessor.BeginNativeRangedAttack(target, "Firebolt", 1, false); break;
        case "special-ranged": DiabloCombatCommandProcessor.BeginNativeRangedAttack(target, "Firebolt", 1, true); break;
        case "fade-in": DiabloCombatCommandProcessor.BeginNativeFade(target, AuthoritativeNativeFade.In); break;
        case "fade-out": DiabloCombatCommandProcessor.BeginNativeFade(target, AuthoritativeNativeFade.Out); break;
        default: DiabloCombatCommandProcessor.BeginNativeMelee(target, mode == "special"); break;
        }
        for (ulong tick = 0; target.NativeMeleeCursor is not null; tick++) {
            var source = fixture.Capture(tick);
            var snapshot = Project(source);
            var monster = Assert.Single(snapshot.Monsters);
            Assert.Equal(graphic, monster.Animation.Graphic);
            var native = Assert.Single(source.Monsters).Animation!;
            Assert.Equal(((uint)native.Frame, (uint)native.FrameTick), (monster.Animation.Frame, monster.Animation.FrameTick));
            Assert.Equal(native, Assert.Single(DiabloProtocolMapper.FromProtocolSnapshot(snapshot).Monsters).Animation);
            var legacy = snapshot.Clone();
            legacy.Monsters[0].ClearNativeMonsterType(); legacy.Monsters[0].ClearNativeUniqueType(); legacy.Monsters[0].Animation = null;
            Assert.Equal(SnapshotStateHasher.Compute(legacy), SnapshotStateHasher.Compute(snapshot));
            _ = DiabloCombatCommandProcessor.AdvanceNativeMelee(target);
            Assert.True(tick < 128);
        }
    }

    [Theory]
    [InlineData(42, MonsterGraphic.Attack)]
    [InlineData(46, MonsterGraphic.Special)]
    [InlineData(60, MonsterGraphic.Special)]
    public void TheSeparateCatacombsRangedOwnerAlsoPublishesEveryNativeFrame(int type, MonsterGraphic graphic)
    {
        var fixture = new NativeMonsterAnimationFixture(nativeType: type);
        var world = fixture.Simulation.WorldState;
        world.StartNativeCatacombsRangedAction(fixture.Target, fixture.Missile!, fixture.Player, 2588);
        var frames = graphic == MonsterGraphic.Special ? fixture.Target.NativeInitialization!.NativeSpecialAttackFrameCount
            : fixture.Target.NativeInitialization!.NativeAttackFrameCount;
        for (var frame = 0; frame < frames; frame++) {
            var wire = Project(fixture.Capture((ulong)frame));
            var animation = Assert.Single(wire.Monsters).Animation;
            Assert.NotNull(animation);
            Assert.Equal(graphic, animation.Graphic);
            Assert.Equal(((uint)frame, 0U), (animation.Frame, animation.FrameTick));
            _ = world.AdvanceNativeCatacombsRangedAction(fixture.Target, fixture.Missile!, fixture.Player.PositionX, fixture.Player.PositionY);
        }
        Assert.Null(Assert.Single(Project(fixture.Capture((ulong)frames)).Monsters).Animation);
    }

    [Fact]
    public void PresentationOnlyAnimationChangesInvalidateTheLevelScopedSnapshotBodyReference()
    {
        var fixture = new NativeMonsterAnimationFixture();
        DiabloCombatCommandProcessor.BeginNativeMelee(fixture.Target);
        var first = Project(fixture.Capture());
        var cache = new AuthoritativeSnapshotGeometryCache(levelScopedIdleReferences: true, levelScopedSnapshots: true);
        var published = cache.Project(first);
        Assert.True(cache.Project(first).StateUnchanged);
        var advanced = first.Clone();
        advanced.Monsters[0].Animation.Frame++;
        Assert.Equal(SnapshotStateHasher.Compute(first), SnapshotStateHasher.Compute(advanced));
        var changed = cache.Project(advanced);
        Assert.False(changed.StateUnchanged);
        Assert.True(changed.StateRevision > published.StateRevision);
        Assert.Equal(1U, Assert.Single(changed.Monsters).Animation.Frame);
    }

    [Theory]
    [InlineData("type")] [InlineData("unique")] [InlineData("uninitialized")] [InlineData("graphic")]
    [InlineData("frame")] [InlineData("tick")] [InlineData("rate")] [InlineData("count")]
    public void CorruptPresentationIsRejectedBeforeHostPublication(string defect)
    {
        var fixture = new NativeMonsterAnimationFixture();
        DiabloCombatCommandProcessor.BeginNativeMelee(fixture.Target);
        var snapshot = Project(fixture.Capture());
        var monster = snapshot.Monsters[0];
        switch (defect) {
        case "type": monster.NativeMonsterType = 138; break;
        case "unique": monster.NativeUniqueType = 0; break;
        case "uninitialized": monster.ClearNativeInitializationPresent(); break;
        case "graphic": monster.Animation.Graphic = MonsterGraphic.Unspecified; break;
        case "frame": monster.Animation.Frame = monster.Animation.FrameCount; break;
        case "tick": monster.Animation.FrameTick = monster.Animation.TicksPerFrame; break;
        case "rate": monster.Animation.TicksPerFrame = 128; break;
        case "count": monster.Animation.FrameCount = 128; break;
        }
        Assert.Throws<InvalidDataException>(() => AuthoritativeSnapshotValidator.Validate(snapshot));
        snapshot.StateSha256 = "";
        Assert.Throws<InvalidDataException>(() => DiabloProtocolMapper.FromProtocolSnapshot(snapshot));
    }

    private static Snapshot Project(DiabloSimulationSnapshot source)
    {
        var snapshot = DiabloProtocolMapper.ToProtocolSnapshot(source);
        AuthoritativeSnapshotValidator.Validate(snapshot);
        var decoded = Snapshot.Parser.ParseFrom(snapshot.ToByteArray());
        AuthoritativeSnapshotValidator.Validate(decoded);
        return decoded;
    }
}
