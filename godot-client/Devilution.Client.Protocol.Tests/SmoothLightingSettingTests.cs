using Devilution.Client.Protocol;
using Xunit;

namespace Devilution.Client.Protocol.Tests;

public sealed class SmoothLightingSettingTests
{
    private sealed class Store : IClientSettingsStore
    {
        internal readonly Dictionary<(string, string), int> Values = [];
        public bool TryGetInt(string section, string key, out int value) => Values.TryGetValue((section, key), out value);
        public void SetInt(string section, string key, int value) => Values[(section, key)] = value;
    }

    [Fact]
    public void OldSettingsAndInvalidValuesKeepTheNativeDefault()
    {
        var store = new Store(); Assert.False(SmoothLightingSetting.Default); Assert.False(SmoothLightingSetting.Load(store));
        foreach (var invalid in new[] { -1, 0, 2, int.MaxValue }) {
            store.SetInt("graphics", "smooth_lighting", invalid); Assert.False(SmoothLightingSetting.Load(store));
        }
    }

    [Theory]
    [InlineData(false)] [InlineData(true)]
    public void RoundTripsWithoutChangingBrightnessOrOtherOptions(bool enabled)
    {
        var store = new Store(); NativeBrightnessSetting.Save(store, 45); store.SetInt("input", "walk", 3);
        SmoothLightingSetting.Save(store, enabled);
        Assert.Equal(enabled ? 1 : 0, store.Values[("graphics", "smooth_lighting")]);
        Assert.Equal(enabled, SmoothLightingSetting.Load(store)); Assert.Equal(45, NativeBrightnessSetting.Load(store));
        Assert.Equal(3, store.Values[("input", "walk")]);
    }
}
