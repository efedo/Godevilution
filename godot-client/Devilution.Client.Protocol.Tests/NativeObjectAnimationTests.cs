using Devilution.Client.Acceptance;
using Devilution.Client.PresentationAssets;
using Devilution.Protocol.V1;
using Xunit;

namespace Devilution.Client.Protocol.Tests;

public sealed class NativeObjectAnimationTests
{
    [Theory]
    [InlineData(0)] [InlineData(3)] [InlineData(9)] [InlineData(26)] [InlineData(27)]
    [InlineData(44)] [InlineData(45)] [InlineData(46)] [InlineData(47)] [InlineData(65)] [InlineData(87)]
    public void AmbientLoopsUseNativeRatesWrapAndDoNotResetOnUnchangedAdmissions(uint type)
    {
        var spec = NativeObjectArtDefinitions.Vanilla.Single(value => value.Id == type);
        var definition = new NativeObjectDefinition(type, 0, spec.Delay, spec.Length, spec.Width, spec.Animated);
        var state = new ObjectSnapshot { EntityId = 1, NativeObjectId = type, LevelId = 1, AnimationFrame = 1 };
        var clock = new NativeObjectAnimationClock();
        Assert.Equal(1U, clock.Frame(definition, state, 100, 100));
        var delay = Math.Max(1, spec.Delay);
        for (var tick = 1; tick <= spec.Length * delay * 2; tick++)
            Assert.Equal(1U + (uint)(tick / delay % spec.Length), clock.Frame(definition, state, (ulong)(100 + tick), 100 + tick));
        Assert.Equal(1U, clock.Frame(definition, state, 0, 0)); // Fresh session / clock epoch.
        state.AnimationFrame = 2; Assert.Equal(2U, clock.Frame(definition, state, 5, 5));
        clock.Reset(); Assert.Equal(2U, clock.Frame(definition, state, 10, 10));
    }

    [Theory]
    [InlineData(4)] [InlineData(20)] [InlineData(21)] [InlineData(22)] [InlineData(25)] [InlineData(41)]
    [InlineData(52)] [InlineData(71)] [InlineData(72)] [InlineData(73)] [InlineData(86)] [InlineData(94)]
    public void LeverBookCrucifixAndQuestPosesStayOnTheAuthoritativeFrame(uint type)
    {
        var spec = NativeObjectArtDefinitions.Vanilla.Single(value => value.Id == type);
        var definition = new NativeObjectDefinition(type, 0, spec.Delay, spec.Length, spec.Width, spec.Animated);
        var state = new ObjectSnapshot { EntityId = 1, NativeObjectId = type, LevelId = 8, AnimationFrame = 1 };
        var clock = new NativeObjectAnimationClock();
        Assert.Equal(1U, clock.Frame(definition, state, 10, 10000));
        state.AnimationFrame = 2; state.Activated = true;
        Assert.Equal(2U, clock.Frame(definition, state, 20, 20000));
    }

    [Theory]
    [InlineData(1, 0)] [InlineData(7, 44)] [InlineData(8, 86)]
    public void AnyGenericObjectDrawLatchesFailureEvenAfterNativeSuccess(uint level, uint type)
    {
        var evidence = new NativeSpriteJourneyEvidence("object");
        evidence.ObserveObjectDraw(1, 9, type, level, true, false, null);
        Assert.Equal(1, Assert.Single(evidence.Capture(requireAny: true)).NativeDraws);
        evidence.ObserveObjectDraw(2, 9, type, level, false, true, "missing native object sheet");
        Assert.Contains($"L{level}", Assert.Throws<InvalidOperationException>(() => evidence.Capture()).Message);
        var legacy = new NativeSpriteJourneyEvidence("object");
        legacy.ObserveObjectDraw(1, 9, type, 17, false, true, "Later floor");
        Assert.Empty(legacy.Capture());
    }

    [Theory]
    [InlineData(0)] [InlineData(1)] [InlineData(4)] [InlineData(5)] [InlineData(7)] [InlineData(8)]
    public void CompatibilityWildcardDrawsAreAttributedToThePresentedLevelIncludingTown(uint presentedLevel)
    {
        var state = new ObjectSnapshot { EntityId = 70, NativeObjectId = 0, LevelId = 0 };
        var evidence = new NativeSpriteJourneyEvidence("object");
        evidence.ObserveObjectDraw(5, state.EntityId, state.NativeObjectId, state.LevelId, presentedLevel, true, false, null);
        Assert.Equal(presentedLevel, Assert.Single(evidence.Capture(true)).LevelId);
        evidence.ObserveObjectDraw(6, state.EntityId, state.NativeObjectId, state.LevelId, presentedLevel, false, true, "missing brazier sheet");
        Assert.Contains($"L{presentedLevel}", Assert.Throws<InvalidOperationException>(evidence.ThrowIfFailed).Message);
    }

    [Fact]
    public void PublishedCountersOverrideFirstDrawTimeAndPreserveNativeZeroDelay()
    {
        var definition = new NativeObjectDefinition(9, 0, 2, 4, 96, true);
        var state = new ObjectSnapshot { EntityId = 1, NativeObjectId = 9, LevelId = 1, AnimationFrame = 3,
            NativeAnimation = new() { Frame = 3, Counter = 1, Delay = 2, Length = 4 } };
        var early = new NativeObjectAnimationClock(); var late = new NativeObjectAnimationClock();
        Assert.Equal(3U, early.Frame(definition, state, 100, 100));
        Assert.Equal(4U, early.Frame(definition, state, 100, 101));
        Assert.Equal(4U, late.Frame(definition, state, 100, 101));
        state.NativeAnimation = new() { Frame = 4, Counter = 0, Delay = 2, Length = 4 };
        Assert.Equal(4U, early.Frame(definition, state, 101, 102.99));
        Assert.Equal(1U, early.Frame(definition, state, 101, 103));
        state.NativeAnimation = new() { Frame = 3, Delay = 0, Length = 4 };
        Assert.Equal(4U, late.Frame(definition, state, 200, 201));
        Assert.Equal(1U, late.Frame(definition, state, 200, 202));
        for (var i = 0; i < 1000; i++) late.Frame(definition, state, 200, 201);
        var bytes = GC.GetAllocatedBytesForCurrentThread();
        for (var i = 0; i < 1000; i++) late.Frame(definition, state, 200, 201);
        Assert.InRange(GC.GetAllocatedBytesForCurrentThread() - bytes, 0, 128);
    }

    [Fact]
    public void NativePartialFrameAdvancesOnTheNextTickAndLateClientsAgree()
    {
        // Native SetupObject: one-based frame 3, delay 2, _oAnimCnt 1.
        Assert.Equal(3U, NativeObjectAnimationClock.AdvanceFrame(3, 1, 2, 4, 100, 100));
        Assert.Equal(3U, NativeObjectAnimationClock.AdvanceFrame(3, 1, 2, 4, 100, 100.99));
        Assert.Equal(4U, NativeObjectAnimationClock.AdvanceFrame(3, 1, 2, 4, 100, 101));
        Assert.Equal(1U, NativeObjectAnimationClock.AdvanceFrame(3, 1, 2, 4, 100, 103));
        Assert.Equal(3U, NativeObjectAnimationClock.AdvanceFrame(3, 1, 2, 4, 100, 99));
        Assert.Equal(3U, NativeObjectAnimationClock.AdvanceFrame(3, 1, 2, 4, 100, double.NaN));
        Assert.Equal(3U, NativeObjectAnimationClock.AdvanceFrame(3, 1, 2, 4, 100, double.PositiveInfinity));
        for (var elapsed = 0; elapsed < 80; elapsed++) {
            var frame = 1 + (uint)((2 + (1 + elapsed) / 2) % 4); var count = (uint)((1 + elapsed) % 2);
            Assert.Equal(NativeObjectAnimationClock.AdvanceFrame(3, 1, 2, 4, 100, 100 + elapsed + 0.75),
                NativeObjectAnimationClock.AdvanceFrame(frame, count, 2, 4, (ulong)(100 + elapsed), 100 + elapsed + 0.75));
        }
    }

    [Fact]
    public void WarmAmbientFrameSelectionAndContinuousEvidenceDoNotAllocate()
    {
        var clock = new NativeObjectAnimationClock(); var definition = new NativeObjectDefinition(44, 0, 1, 9, 96, true);
        var state = new ObjectSnapshot { EntityId = 7, NativeObjectId = 44, LevelId = 7, AnimationFrame = 1 };
        var evidence = new NativeSpriteJourneyEvidence("object");
        void Frame() { _ = clock.Frame(definition, state, 100, 101); evidence.ObserveObjectDraw(100, 7, 44, 7, true, false, null); }
        for (var i = 0; i < 1000; i++) Frame();
        var before = GC.GetAllocatedBytesForCurrentThread();
        for (var i = 0; i < 1000; i++) Frame();
        Assert.InRange(GC.GetAllocatedBytesForCurrentThread() - before, 0, 128);
    }
}
