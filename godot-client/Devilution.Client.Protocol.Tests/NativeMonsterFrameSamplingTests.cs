using Devilution.Client.Acceptance;
using Devilution.Client.PresentationAssets;
using Devilution.Protocol.V1;
using Google.Protobuf;
using Xunit;

namespace Devilution.Client.Protocol.Tests;

public sealed class NativeMonsterFrameSamplingTests
{
    private static readonly NativeMonsterDrawObservation[] Draws = [
        new(100, 2, 1, 0, null, MonsterGraphic.Stand, 0, 1, false, true, false, "sprites/0.png", true, null),
    ];

    [Fact]
    public async Task MainSamplesAdmittedMonsterAndCorpseStateWithoutPerFrameSnapshotClonesOrMutations()
    {
        await using var main = new Main();
        var snapshot = new Snapshot { Tick = 100, Players = {
            new PlayerSnapshot { EntityId = 1, LevelId = 1, Life = 6400, LifeMaximum = 6400 },
        } };
        for (uint id = 2; id < 130; id++) snapshot.Monsters.Add(new MonsterSnapshot {
            EntityId = id, LevelId = 1, Alive = true, NativeMonsterType = 0, HitPoints = 1, MaxHitPoints = 1,
            HitPointsQ6 = 64, MaxHitPointsQ6 = 64,
        });
        main.AdmissionModel.Apply(new(Snapshot: snapshot));
        var evidence = new NativeMonsterJourneyEvidence(); evidence.Observe(1, 2, 100, Draws);
        var admitted = main.AdmissionModel.Snapshot!; var baseline = admitted.ToByteArray();
        for (var i = 0; i < 32; i++) main.ObserveNativeMonsterArtFrame(evidence);
        const int frames = 1024;
        var allocated = GC.GetAllocatedBytesForCurrentThread();
        for (var i = 0; i < frames; i++) main.ObserveNativeMonsterArtFrame(evidence);
        var perFrame = (GC.GetAllocatedBytesForCurrentThread() - allocated) / frames;
        // Index borrowed collections; no snapshot copy or iterator allocation. The smallest object is 24 bytes, so a lower
        // average is one stray allocation on this thread (seen at 3 and 7 under full-suite load), not a cost per frame.
        Assert.InRange(perFrame, 0, 23);
        TestContext.Current.TestOutputHelper!.WriteLine($"Main monster/corpse sampler: {perFrame} bytes/frame.");
        Assert.Same(admitted, main.AdmissionModel.Snapshot); Assert.Equal(baseline, admitted.ToByteArray());
        var killed = snapshot.Clone(); killed.Tick++; killed.Monsters.RemoveAt(0);
        killed.Corpses.Add(new CorpseSnapshot { EntityId = 2, LevelId = 1, NativeMonsterType = 0 });
        main.AdmissionModel.Apply(new(Snapshot: killed));
        main.ObserveNativeMonsterArtFrame(evidence);
        Assert.False(evidence.HasRequiredCorpseDraw(1, 2));
        Assert.Contains("monster 2", Assert.Throws<InvalidOperationException>(() => evidence.Capture(1, 1)).Message);
        evidence.Observe(1, 2, 100, [Draws[0] with { Corpse = true, Graphic = MonsterGraphic.Death }]);
        Assert.True(evidence.HasRequiredCorpseDraw(1, 2));
        Assert.Equal(1, Assert.Single(evidence.Capture(1, 1)).Kills);
    }
}
