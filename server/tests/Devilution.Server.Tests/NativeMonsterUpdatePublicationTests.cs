using System.Reflection;
using Devilution.Diablo;
using Devilution.Engine;
using Devilution.Protocol.V1;
using Devilution.Server.Protocol;
using Devilution.Tests;
using Xunit;

namespace Devilution.Server.Tests;

public sealed class NativeMonsterUpdatePublicationTests
{
    [Theory]
    [InlineData(false)] [InlineData(true)]
    public async Task ThornsDeathPublishesFrameOneAfterTheVictimsOwnMonsterUpdate(bool commandCallback)
    {
        var fixture = new NativeMonsterAnimationFixture(1, combatStats: true);
        fixture.Target.RestoreHitPointsQ6(1, 1);
        fixture.Player.Equipment.Add(new(4, 42, AuthoritativeItemState.Empty with {
            StatFlag = true, Flags = AuthoritativeEquipmentIncomingDamageRules.ThornsFlag,
        }));
        ulong deathTick = 0;
        for (ulong tick = 1; tick <= 256 && deathTick == 0; tick++) {
            if (commandCallback) _ = fixture.Simulation.AdvanceTickWithCommands(tick, [fixture.Player], _ => []);
            else _ = fixture.Simulation.AdvanceTick(tick, [fixture.Player]);
            if (fixture.Target.HitPointsQ6 == 0) deathTick = tick;
        }
        Assert.NotEqual(0UL, deathTick);
        var advanced = deathTick;
        void Advance(ulong tick) {
            while (advanced < tick) _ = fixture.Simulation.AdvanceTick(++advanced, [fixture.Player]);
        }
        Snapshot Build(ulong tick) => DiabloProtocolMapper.ToProtocolSnapshot(fixture.Capture(tick));
        await using var host = new NativeTrapHostPublicationTests.SnapshotHost(deathTick, Build, Advance);
        await host.ConnectAsync();
        var corpse = Assert.Single(host.Model.Snapshot!.Corpses);
        Assert.Equal(MonsterGraphic.Death, corpse.Animation.Graphic);
        Assert.Equal(1U, corpse.Animation.Frame);
        Assert.Equal(2U, Assert.Single((await host.PollAsync(deathTick + 1)).Corpses).Animation.Frame);
        Assert.Null(host.Server.LastClientFailure);
    }

    [Theory]
    [InlineData("rally", 4, 1, 1, 0, 1, false)]
    [InlineData("eat", 16, 1, 1, 0, 1, false)]
    [InlineData("heal", 81, 5, 13, 1, 2, true)]
    public async Task TheRealAiStartPublishesItsSameTickAnimationPass(string action, int type, uint depth,
        uint frame, uint frameTick, uint rate, bool reverse)
    {
        var fixture = new NativeMonsterAnimationFixture(depth, nativeType: type);
        var world = fixture.Simulation.WorldState;
        if (world.TryWakeNativeCatacombsGargoyle(fixture.Target))
            for (var step = 0; step < 128 && world.AdvanceNativeCatacombsGargoyle(fixture.Target); step++) { }
        var random = new DeterministicLegacyRandom(1234);
        string method;
        object[] args;
        if (action == "rally") {
            fixture.Target.RestoreFallenAnimation(10, 2);
            uint seed = 0;
            while (!new DeterministicLegacyRandom(++seed).FlipCoin(4)) Assert.True(seed < 1000);
            random.Restore(seed);
            method = "TryStartFallenRally"; args = [fixture.Target, 10UL];
        } else if (action == "eat") {
            fixture.Target.RestoreHitPointsQ6(30 * 64, 100 * 64);
            world.Corpses.Add(77, new(77, depth, 40, 40));
            method = "TryAdvanceScavengerAi"; args = [fixture.Target, 10UL, new[] { fixture.Player }];
        } else {
            fixture.Target.RestoreHitPointsQ6(100 * 64, 1000 * 64);
            method = "TryAdvanceGargoyleHealing";
            args = [fixture.Target, fixture.Player, 10UL, new[] { fixture.Player }, new List<DiabloDirectedGameplayEvent>(), 20];
        }
        var processor = new DiabloCombatCommandProcessor(world, fixture.Simulation.Spells, new AuthoritativeCombatRules(10, 1, 100), random);
        Assert.True((bool)typeof(DiabloCombatCommandProcessor).GetMethod(method, BindingFlags.Instance | BindingFlags.NonPublic)!.Invoke(processor, args)!);
        Snapshot Build(ulong tick) => DiabloProtocolMapper.ToProtocolSnapshot(fixture.Capture(tick));
        await using var host = new NativeTrapHostPublicationTests.SnapshotHost(10, Build, _ => { });
        await host.ConnectAsync();
        var animation = Assert.Single(host.Model.Snapshot!.Monsters).Animation;
        Assert.NotNull(animation);
        Assert.Equal(MonsterGraphic.Special, animation.Graphic);
        Assert.Equal((frame, frameTick, rate, reverse), (animation.Frame, animation.FrameTick, animation.TicksPerFrame, animation.Reverse));
        Assert.Null(host.Server.LastClientFailure);
    }
}
