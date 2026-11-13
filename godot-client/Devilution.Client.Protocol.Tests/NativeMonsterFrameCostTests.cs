using System.Diagnostics;
using Devilution.Client.Acceptance;
using Devilution.Client.PresentationAssets;
using Devilution.Protocol.V1;
using Xunit;

namespace Devilution.Client.Protocol.Tests;

/** Managed frame work only: no Godot backend, cold PNG decode or GPU upload is substituted into the timings. */
[Collection(AllocationMeasurementCollection.Name)]
public sealed class NativeMonsterFrameCostTests
{
    [Theory]
    [InlineData(false)] [InlineData(true)]
    public async Task ThirtyVisibleMonstersHaveBoundedWarmProjectionAndEvidenceCost(bool diagnostics)
    {
        var catalog = NativeMonsterPresentationTests.Catalog(); var presentation = new NativeMonsterPresentation();
        var hash = NativeMonsterArtFixture.Hash;
        var snapshot = new Snapshot { Tick = 100, Players = { new PlayerSnapshot { EntityId = 1, LevelId = 1, Life = 6400, LifeMaximum = 6400 } } };
        for (uint i = 0; i < 30; i++) {
            var monster = new MonsterSnapshot { EntityId = i + 2, LevelId = 1, Alive = true, NativeMonsterType = 0,
                HitPoints = 1, MaxHitPoints = 1, HitPointsQ6 = 64, MaxHitPointsQ6 = 64,
                Direction = (int)(i % 8), Moving = i % 6 == 1, FuturePositionX = i % 6 == 1 ? 1 : 0,
                MovementStartedTick = i % 6 == 1 ? 100U : 0U, MovementEffectTick = i % 6 == 1 ? 116U : 0U };
            if (i % 6 >= 2) monster.Animation = new() { Graphic = i % 6 == 2 ? MonsterGraphic.Attack : i % 6 == 3 ? MonsterGraphic.GotHit : MonsterGraphic.Special,
                FrameCount = 4, TicksPerFrame = i % 6 == 5 ? 0U : 2U, Frame = 2, Reverse = i % 6 == 4 };
            snapshot.Monsters.Add(monster);
        }
        var draws = new List<NativeMonsterDrawObservation>(32); long checksum = 0;
        Action<int> project = frame => {
            draws.Clear();
            var tick = 100 + frame % 16 * .25;
            for (var index = 0; index < snapshot.Monsters.Count; index++) {
                var monster = snapshot.Monsters[index];
                if (!presentation.TryResolve(catalog, monster, hash, 1, 100, tick,
                        out var selection, out var diagnostic)) throw new InvalidOperationException(diagnostic);
                var destination = NativeMonsterPresentation.Place(400, 300, selection);
                checksum += (long)destination.Width + selection.Frame;
                if (diagnostics) draws.Add(new(100, monster.EntityId, 1, 0, null, selection.Graphic, selection.Direction,
                    selection.Frame, false, true, false, "sprites/0.png", true, null));
            }
        };
        HotPathAllocation.Warm(project, 256);
        const int frames = 4096;
        using var process = Process.GetCurrentProcess();
        var cpu = process.TotalProcessorTime;
        var projection = HotPathAllocation.Measure(project, frames);
        var projectionCpu = process.TotalProcessorTime - cpu;
        // Generous wall bound catches pathological scans; exact CPU numbers are printed, not used as a flaky assertion.
        Assert.True(projection.Elapsed.TotalSeconds < 5); Assert.True(checksum > 0);
        TestContext.Current.TestOutputHelper!.WriteLine($"30-monster projection/placement diagnostics={diagnostics}: "
            + $"wall={projection.Elapsed.TotalMilliseconds / frames:F5} ms/frame; cpu={projectionCpu.TotalMilliseconds / frames:F5} ms/frame; "
            + $"allocated={projection.Bytes / frames} B/frame.");
        Assert.Equal(0, projection.Bytes);
        if (diagnostics) {
            var body = snapshot.Clone();
            // A floor can retain more monsters than the 30 currently drawn.
            for (uint id = 32; id < 130; id++) body.Monsters.Add(new MonsterSnapshot {
                EntityId = id, LevelId = 1, Alive = true, NativeMonsterType = 0,
                HitPoints = 1, MaxHitPoints = 1, HitPointsQ6 = 64, MaxHitPointsQ6 = 64,
            });
            await using var main = new Main(); main.AdmissionModel.Apply(new(Snapshot: body));
            main.SetNativeMonsterDrawsForTest(draws);
            var evidence = new NativeMonsterJourneyEvidence();
            Action<int> sample = _ => main.ObserveNativeMonsterArtFrame(evidence);
            HotPathAllocation.Warm(sample, 256);
            cpu = process.TotalProcessorTime;
            var sampling = HotPathAllocation.Measure(sample, frames);
            var samplingCpu = process.TotalProcessorTime - cpu;
            TestContext.Current.TestOutputHelper.WriteLine($"30-monster sampler: wall={sampling.Elapsed.TotalMilliseconds / frames:F5} ms/frame; "
                + $"cpu={samplingCpu.TotalMilliseconds / frames:F5} ms/frame; allocated={sampling.Bytes / frames} B/frame.");
            Assert.Equal(0, sampling.Bytes);
            Assert.Equal(30, Assert.Single(evidence.Capture(1, 1)).Entities);
        }
    }
}
