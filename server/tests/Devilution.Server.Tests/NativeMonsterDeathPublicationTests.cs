using Devilution.Diablo;
using Devilution.Protocol;
using Devilution.Protocol.V1;
using Devilution.Server.Protocol;
using Devilution.Server.Snapshots;
using Devilution.Tests;
using Google.Protobuf;
using Xunit;

namespace Devilution.Server.Tests;

public sealed class NativeMonsterDeathPublicationTests
{
    [Theory]
    [InlineData(false)] [InlineData(true)]
    public async Task ActualNativeDeathPublishesItsNativeFrameOnEveryTickThroughTheRealHost(bool playerStep)
    {
        var fixture = new NativeMonsterAnimationFixture(1);
        fixture.Target.RestoreHitPointsQ6(1, 6400);
        ulong deathTick = 0;
        for (ulong tick = 1; tick <= 64 && deathTick == 0; tick++) {
            if (playerStep)
                _ = fixture.Simulation.AdvanceTickWithCommands(tick, [fixture.Player], _ => {
                    fixture.Simulation.Execute(fixture.Player, new DiabloAttackIntent(fixture.Target.EntityId), tick, [fixture.Player]);
                    return [];
                });
            else {
                _ = fixture.Simulation.AdvanceTick(tick, [fixture.Player]);
                fixture.Simulation.Execute(fixture.Player, new DiabloAttackIntent(fixture.Target.EntityId), tick, [fixture.Player]);
            }
            if (fixture.Target.HitPointsQ6 == 0) deathTick = tick;
        }
        Assert.NotEqual(0UL, deathTick);
        var retained = Assert.Single(fixture.Simulation.WorldState.Corpses.Values);
        Assert.NotNull(retained.DeathPresentation);
        Assert.Equal(deathTick, retained.DeathPresentation.StartedTick);
        Assert.Equal((16, 1), (retained.DeathPresentation.FrameCount, retained.DeathPresentation.TicksPerFrame));
        Assert.Empty(fixture.Simulation.WorldState.CombatTargets);
        var advanced = deathTick;
        void Advance(ulong tick) {
            while (advanced < tick) _ = fixture.Simulation.AdvanceTick(++advanced, [fixture.Player]);
        }
        Snapshot Build(ulong tick) => DiabloProtocolMapper.ToProtocolSnapshot(fixture.Capture(tick));
        await using var host = new NativeTrapHostPublicationTests.SnapshotHost(deathTick, Build, Advance);
        await host.ConnectAsync();
        var cache = new AuthoritativeSnapshotGeometryCache(levelScopedIdleReferences: true, levelScopedSnapshots: true);
        for (ulong step = 0; step <= 17; step++) {
            var wire = step == 0 ? host.Model.Snapshot! : await host.PollAsync(deathTick + step);
            Assert.Equal(deathTick + step, wire.Tick);
            Assert.Empty(wire.Monsters);
            var corpse = Assert.Single(wire.Corpses);
            Assert.Equal((0U, 1), (corpse.NativeMonsterType, corpse.Direction));
            var elapsed = step + (playerStep ? 1UL : 0UL);
            if (elapsed < 15) {
                Assert.NotNull(corpse.Animation);
                Assert.Equal(MonsterGraphic.Death, corpse.Animation.Graphic);
                Assert.Equal(((uint)elapsed, 0U, 16U, 1U),
                    (corpse.Animation.Frame, corpse.Animation.FrameTick, corpse.Animation.FrameCount, corpse.Animation.TicksPerFrame));
                var published = cache.Project(wire);
                Assert.False(published.StateUnchanged);
            } else Assert.Null(corpse.Animation); // The renderer uses native type/direction's last Death frame.
            var decoded = Snapshot.Parser.ParseFrom(wire.ToByteArray());
            AuthoritativeSnapshotValidator.Validate(decoded);
            Assert.Equal(corpse.Animation, Assert.Single(DiabloProtocolMapper.FromProtocolSnapshot(decoded).Corpses).Animation is { } neutral
                ? new MonsterAnimationSnapshot { Graphic = (MonsterGraphic)neutral.Graphic, Frame = (uint)neutral.Frame,
                    FrameTick = (uint)neutral.FrameTick, FrameCount = (uint)neutral.FrameCount, TicksPerFrame = (uint)neutral.TicksPerFrame, Reverse = neutral.Reverse } : null);
            decoded.Corpses[0].Animation = null;
            Assert.Equal(SnapshotStateHasher.Compute(wire), SnapshotStateHasher.Compute(decoded));
        }
        Assert.Null(host.Server.LastClientFailure);
        Assert.False(host.Server.Completion.IsCompleted);
    }

    [Theory]
    [InlineData(false)] [InlineData(true)]
    public void DeathFrameTimingIncludesNativeDelayAndTheSameTickAnimationPass(bool pending)
    {
        var cursor = new AuthoritativeNativeMonsterDeathPresentation(100, 3, 2, pending);
        for (ulong step = 0; step <= 5; step++) {
            var elapsed = step + (pending ? 1UL : 0UL);
            var actual = cursor.Capture(100 + step);
            if (elapsed >= 4) Assert.Null(actual);
            else Assert.Equal(new DiabloMonsterAnimationState(AuthoritativeMonsterGraphic.Death,
                (int)(elapsed / 2), (int)(elapsed % 2), 2, 3), actual);
        }
    }

    [Theory]
    [InlineData("graphic")] [InlineData("last")] [InlineData("identity")] [InlineData("rate")] [InlineData("tick")] [InlineData("reverse")]
    public void CorruptCorpseAnimationIsRefusedBeforePublicationAndRestore(string defect)
    {
        var fixture = new NativeMonsterAnimationFixture(1);
        var source = fixture.Capture() with { Monsters = [], Corpses = [new(123, 1, 40, 40) {
            NativeArt = new(0, null, 1), Animation = new(AuthoritativeMonsterGraphic.Death, 0, 0, 1, 16),
        }] };
        var wire = DiabloProtocolMapper.ToProtocolSnapshot(source);
        var corpse = wire.Corpses[0];
        switch (defect) {
        case "graphic": corpse.Animation.Graphic = MonsterGraphic.Attack; break;
        case "last": corpse.Animation.Frame = 15; break;
        case "identity": corpse.ClearNativeMonsterType(); corpse.ClearDirection(); break;
        case "rate": corpse.Animation.TicksPerFrame = 0; break;
        case "tick": corpse.Animation.FrameTick = 1; break;
        case "reverse": corpse.Animation.Reverse = true; break;
        }
        Assert.Throws<InvalidDataException>(() => AuthoritativeSnapshotValidator.Validate(wire));
        wire.StateSha256 = "";
        Assert.Throws<InvalidDataException>(() => DiabloProtocolMapper.FromProtocolSnapshot(wire));
    }

    [Theory]
    [InlineData(81, 0)] [InlineData(16, 1)] [InlineData(64, 2)]
    public async Task CosmeticSpecialActionsCrossLivePublicationAtNativeRateWithoutChangingTheGameplayHash(int type, int kind)
    {
        var fixture = new NativeMonsterAnimationFixture(type == 16 ? 1U : 5U, nativeType: type);
        var world = fixture.Simulation.WorldState;
        if (world.TryWakeNativeCatacombsGargoyle(fixture.Target))
            for (var step = 0; step < 128 && world.AdvanceNativeCatacombsGargoyle(fixture.Target); step++) { }
        var action = (NativeMonsterPresentationAction)kind;
        world.BeginNativeMonsterPresentation(fixture.Target, action, 100);
        var initial = fixture.Target.CaptureCohortState();
        var cursor = fixture.Target.NativePresentationCursor!;
        var phaseTicks = (ulong)((cursor.FrameCount - 1) * cursor.TicksPerFrame);
        ulong advanced = 100;
        void Advance(ulong tick) {
            while (advanced < tick) {
                world.AdvanceNativeMonsterPresentation(fixture.Target, ++advanced);
                if (action == NativeMonsterPresentationAction.Heal && advanced <= 102 + phaseTicks)
                    world.BeginNativeMonsterPresentation(fixture.Target, action, advanced);
            }
        }
        Snapshot Build(ulong tick) => DiabloProtocolMapper.ToProtocolSnapshot(fixture.Capture(tick));
        await using var host = new NativeTrapHostPublicationTests.SnapshotHost(100, Build, Advance);
        await host.ConnectAsync();
        for (ulong tick = 100; tick <= 104 + 2 * phaseTicks; tick++) {
            var wire = tick == 100 ? host.Model.Snapshot! : await host.PollAsync(tick);
            Assert.Equal(tick, wire.Tick); // SnapshotHost applies every TCP snapshot to the real client model.
            var decoded = Snapshot.Parser.ParseFrom(wire.ToByteArray());
            AuthoritativeSnapshotValidator.Validate(decoded);
            if (tick == 100) Assert.NotNull(decoded.Monsters[0].Animation);
            if (tick == 104 + 2 * phaseTicks) Assert.Null(decoded.Monsters[0].Animation);
            var plain = decoded.Clone(); plain.Monsters[0].Animation = null;
            Assert.Equal(SnapshotStateHasher.Compute(decoded), SnapshotStateHasher.Compute(plain));
            Assert.Equal(initial, fixture.Target.CaptureCohortState());
        }
        Assert.Null(host.Server.LastClientFailure);
        Assert.False(host.Server.Completion.IsCompleted);
    }
}
