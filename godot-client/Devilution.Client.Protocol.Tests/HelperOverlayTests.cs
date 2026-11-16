using Devilution.Client.Protocol;
using Devilution.Client.PresentationAssets;
using Xunit;

namespace Devilution.Client.Protocol.Tests;

public sealed class HelperOverlayTests
{
    private sealed class Store : IClientSettingsStore {
        public readonly Dictionary<(string, string), int> Values = [];
        public bool TryGetInt(string section, string key, out int value) => Values.TryGetValue((section, key), out value);
        public void SetInt(string section, string key, int value) => Values[(section, key)] = value;
    }
    [Fact]
    public void DefaultIsOffOldSettingsStayOffAndOneTogglePersistsWithoutChangingOtherSettings()
    {
        var s = new Store(); s.SetInt("input", "walk", 4);
        Assert.False(HelperOverlaySetting.Default); Assert.False(HelperOverlaySetting.Load(s));
        HelperOverlaySetting.Save(s, true); Assert.True(HelperOverlaySetting.Load(s));
        HelperOverlaySetting.Save(s, false); Assert.False(HelperOverlaySetting.Load(s));
        s.SetInt(HelperOverlaySetting.Section, HelperOverlaySetting.Key, 8); Assert.False(HelperOverlaySetting.Load(s));
        Assert.Equal(4, s.Values[("input", "walk")]);
    }
    public static IEnumerable<object[]> Kinds() => Enum.GetValues<HelperOverlayKind>().Select(k => new object[] { k });
    [Theory] [MemberData(nameof(Kinds))]
    public void EveryHelperIsHiddenOnNativeScenesByDefaultAndGridCuesRemainUnchanged(HelperOverlayKind kind)
    {
        Assert.False(HelperOverlayPolicy.ShouldDraw(true, HelperOverlaySetting.Default, kind));
        Assert.True(HelperOverlayPolicy.ShouldDraw(true, true, kind));
        Assert.True(HelperOverlayPolicy.ShouldDraw(false, false, kind));
        Assert.True(HelperOverlayPolicy.ShouldDraw(false, true, kind));
        var evidence = new NativeWorldDrawEvidence(); evidence.RecordHelper(true, 7, kind, 123);
        Assert.Contains(kind.ToString(), Assert.Throws<InvalidOperationException>(evidence.ThrowIfFailed).Message);
    }
    public static IEnumerable<object[]> DrawKinds() => Enum.GetValues<NativeWorldDrawKind>().Select(k => new object[] { k });
    [Theory] [MemberData(nameof(DrawKinds))]
    public void AnyTransientPlaceholderFailsTownAndEveryDungeonJourney(NativeWorldDrawKind kind)
    {
        foreach (uint level in Enumerable.Range(0, 17)) {
            var e = new NativeWorldDrawEvidence(); e.Record(true, level, kind, true, 8, 10);
            Assert.Equal(0, e.Capture().PlaceholderDraws);
            e.Record(true, level, kind, false, 8, 11); e.Record(true, level, kind, true, 8, 12);
            Assert.Contains(kind.ToString(), Assert.Throws<InvalidOperationException>(e.ThrowIfFailed).Message);
        }
        var grid = new NativeWorldDrawEvidence(); grid.Record(false, 1, kind, false, 8, 10); grid.Record(true, 17, kind, false, 8, 10);
        Assert.Equal(0, grid.Capture().PlaceholderDraws);
    }
    [Fact]
    public void ContinuousNativeDrawAndOverlayPolicyChecksDoNotAllocate()
    {
        var e = new NativeWorldDrawEvidence();
        for (var i = 0; i < 1000; i++) e.Record(true, 1, NativeWorldDrawKind.Monster, true, 7, 10);
        var start = GC.GetAllocatedBytesForCurrentThread();
        for (var i = 0; i < 10000; i++) { e.Record(true, 1, NativeWorldDrawKind.Monster, true, 7, 10); _ = HelperOverlayPolicy.ShouldDraw(true, false, HelperOverlayKind.CurrentAction); }
        Assert.InRange(GC.GetAllocatedBytesForCurrentThread() - start, 0, 128);
    }
}
