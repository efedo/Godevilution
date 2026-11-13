using Devilution.Diablo;
using Devilution.Protocol;
using Devilution.Protocol.V1;
using Devilution.Server.Protocol;
using Devilution.Server.Snapshots;
using Devilution.Tests;
using Google.Protobuf;
using Xunit;

namespace Devilution.Server.Tests;

public sealed class NativeMonsterPlaybackPublicationTests
{
    [Fact]
    public async Task DormantGargoyleHoldsItsSpecialFrameUntilTheNativeWakeStartsPlaying()
    {
        var fixture = new NativeMonsterAnimationFixture(nativeType: 81);
        var world = fixture.Simulation.WorldState;
        Snapshot Build(ulong tick) => DiabloProtocolMapper.ToProtocolSnapshot(fixture.Capture(tick));
        await using var host = new NativeTrapHostPublicationTests.SnapshotHost(0, Build, _ => { });
        await host.ConnectAsync();
        for (ulong tick = 0; tick <= 2; tick++) {
            var wire = tick == 0 ? host.Model.Snapshot! : await host.PollAsync(tick);
            var animation = Assert.Single(wire.Monsters).Animation;
            Assert.Equal((MonsterGraphic.Special, 0U, 0U, 0U, 14U, false), Pose(animation));
            Assert.True(world.AdvanceNativeCatacombsGargoyle(fixture.Target));
        }
        Assert.True(world.TryWakeNativeCatacombsGargoyle(fixture.Target));
        for (var step = 0; step <= 26; step++) {
            var wire = await host.PollAsync((ulong)(3 + step));
            Assert.Equal((MonsterGraphic.Special, (uint)(step / 2), (uint)(step % 2), 2U, 14U, false),
                Pose(Assert.Single(wire.Monsters).Animation));
            _ = world.AdvanceNativeCatacombsGargoyle(fixture.Target);
        }
        Assert.Null(Assert.Single((await host.PollAsync(30)).Monsters).Animation);
    }

    [Theory]
    [InlineData(29, AuthoritativeNativeFade.In, false)]
    [InlineData(29, AuthoritativeNativeFade.Out, true)]
    [InlineData(105, AuthoritativeNativeFade.In, true)]
    [InlineData(105, AuthoritativeNativeFade.Out, false)]
    public async Task FadePlaybackMatchesTheBackwardsArgumentAtEachNativeCallSite(int type, AuthoritativeNativeFade fade, bool reverse)
    {
        // monsters.cpp SneakAi reverses FadeOut; CounselorAi reverses FadeIn.
        var fixture = new NativeMonsterAnimationFixture(nativeType: type);
        var target = fixture.Target;
        DiabloCombatCommandProcessor.BeginNativeFade(target, fade);
        var frames = target.NativeInitialization!.NativeSpecialAttackFrameCount;
        ulong advanced = 100;
        void Advance(ulong tick) {
            while (advanced < tick) {
                if (target.NativeMeleeCursor is not null) _ = DiabloCombatCommandProcessor.AdvanceNativeMelee(target);
                advanced++;
            }
        }
        Snapshot Build(ulong tick) => DiabloProtocolMapper.ToProtocolSnapshot(fixture.Capture(tick));
        await using var host = new NativeTrapHostPublicationTests.SnapshotHost(100, Build, Advance);
        await host.ConnectAsync();
        for (ulong tick = 100; tick <= 100 + (ulong)frames; tick++) {
            var wire = tick == 100 ? host.Model.Snapshot! : await host.PollAsync(tick);
            var animation = Assert.Single(wire.Monsters).Animation;
            if (target.NativeMeleeCursor is not { } cursor) {
                Assert.Null(animation);
                continue;
            }
            Assert.NotNull(animation);
            Assert.Equal(reverse, animation.Reverse);
            Assert.Equal((uint)(reverse ? frames - 1 - cursor.FrameIndex : cursor.FrameIndex), animation.Frame);
            Assert.Equal((uint)cursor.TickCounter, animation.FrameTick);
            AssertRoundTripAndHash(wire);
        }
    }

    [Fact]
    public async Task GargoyleHealReversesThenHoldsZeroAndUnfoldsForwardThroughLivePublication()
    {
        // monsters.cpp StartHeal/MonsterHeal and ProcessMonsters' LOCK_ANIMATION / ALLOW_SPECIAL guards.
        var fixture = new NativeMonsterAnimationFixture(nativeType: 81);
        var world = fixture.Simulation.WorldState;
        Assert.True(world.TryWakeNativeCatacombsGargoyle(fixture.Target));
        for (var step = 0; step < 128 && world.AdvanceNativeCatacombsGargoyle(fixture.Target); step++) { }
        fixture.Target.GargoyleSpecialActive = true;
        var initial = fixture.Target.CaptureCohortState();
        world.BeginNativeMonsterPresentation(fixture.Target, NativeMonsterPresentationAction.Heal, 100);
        ulong advanced = 100;
        void Advance(ulong tick) {
            while (advanced < tick) {
                world.AdvanceNativeMonsterPresentation(fixture.Target, ++advanced);
                if (advanced <= 128) world.BeginNativeMonsterPresentation(fixture.Target, NativeMonsterPresentationAction.Heal, advanced);
                else fixture.Target.GargoyleSpecialActive = false;
            }
        }
        Snapshot Build(ulong tick) => DiabloProtocolMapper.ToProtocolSnapshot(fixture.Capture(tick));
        await using var host = new NativeTrapHostPublicationTests.SnapshotHost(100, Build, Advance);
        await host.ConnectAsync();
        for (ulong tick = 100; tick <= 156; tick++) {
            var wire = tick == 100 ? host.Model.Snapshot! : await host.PollAsync(tick);
            var animation = Assert.Single(wire.Monsters).Animation;
            if (tick <= 125)
                Assert.Equal((MonsterGraphic.Special, (uint)(13 - (tick - 99) / 2), (uint)((tick - 99) % 2), 2U, 14U, true), Pose(animation));
            else if (tick <= 128)
                Assert.Equal((MonsterGraphic.Special, 0U, 0U, 0U, 14U, false), Pose(animation));
            else if (tick <= 154)
                Assert.Equal((MonsterGraphic.Special, (uint)((tick - 128) / 2), (uint)((tick - 128) % 2), 2U, 14U, false), Pose(animation));
            else Assert.Null(animation);
            Assert.Equal(initial with { GargoyleSpecialActive = tick <= 128 }, fixture.Target.CaptureCohortState());
            AssertRoundTripAndHash(wire);
        }
        Assert.Null(host.Server.LastClientFailure);
    }

    [Theory]
    [InlineData(false)] [InlineData(true)]
    public void PlaybackFlagsChangeTheSnapshotReferenceWithoutChangingCanonicalGameplay(bool held)
    {
        var fixture = new NativeMonsterAnimationFixture();
        DiabloCombatCommandProcessor.BeginNativeMelee(fixture.Target);
        var first = DiabloProtocolMapper.ToProtocolSnapshot(fixture.Capture());
        var changed = first.Clone();
        if (held) { changed.Monsters[0].Animation.TicksPerFrame = 0; changed.Monsters[0].Animation.FrameTick = 0; }
        else changed.Monsters[0].Animation.Reverse = true;
        AuthoritativeSnapshotValidator.Validate(changed);
        AssertRoundTripAndHash(changed);
        Assert.Equal(SnapshotStateHasher.Compute(first), SnapshotStateHasher.Compute(changed));
        var cache = new AuthoritativeSnapshotGeometryCache(levelScopedIdleReferences: true, levelScopedSnapshots: true);
        var initial = cache.Project(first);
        Assert.True(cache.Project(first).StateUnchanged);
        var updated = cache.Project(changed);
        Assert.False(updated.StateUnchanged);
        Assert.True(updated.StateRevision > initial.StateRevision);
    }

    [Theory]
    [InlineData(0, 0, true)] [InlineData(0, 1, false)] [InlineData(0, -1, false)]
    [InlineData(2, 1, true)] [InlineData(2, 2, false)] [InlineData(-1, 0, false)] [InlineData(128, 0, false)]
    public void HeldFramesHaveZeroElapsedTicksAndNormalFramesKeepTheirNativeBounds(int rate, int tick, bool valid)
    {
        var animation = new DiabloMonsterAnimationState(AuthoritativeMonsterGraphic.Special, 0, tick, rate, 14);
        if (valid) animation.Validate();
        else Assert.Throws<InvalidDataException>(animation.Validate);
        if (rate < 0 || tick < 0) return;
        var fixture = new NativeMonsterAnimationFixture(nativeType: 81);
        var wire = DiabloProtocolMapper.ToProtocolSnapshot(fixture.Capture());
        wire.Monsters[0].Animation.TicksPerFrame = (uint)rate;
        wire.Monsters[0].Animation.FrameTick = (uint)tick;
        if (valid) AuthoritativeSnapshotValidator.Validate(wire);
        else Assert.Throws<InvalidDataException>(() => AuthoritativeSnapshotValidator.Validate(wire));
    }

    private static void AssertRoundTripAndHash(Snapshot wire)
    {
        var decoded = Snapshot.Parser.ParseFrom(wire.ToByteArray());
        AuthoritativeSnapshotValidator.Validate(decoded);
        var projected = DiabloProtocolMapper.ToProtocolSnapshot(DiabloProtocolMapper.FromProtocolSnapshot(decoded));
        Assert.Equal(wire.Monsters[0].Animation, projected.Monsters[0].Animation);
        var plain = wire.Clone(); plain.Monsters[0].Animation = null;
        Assert.Equal(SnapshotStateHasher.Compute(wire), SnapshotStateHasher.Compute(plain));
    }

    private static (MonsterGraphic, uint, uint, uint, uint, bool) Pose(MonsterAnimationSnapshot animation)
    {
        Assert.NotNull(animation);
        return (animation.Graphic, animation.Frame, animation.FrameTick, animation.TicksPerFrame, animation.FrameCount, animation.Reverse);
    }
}
