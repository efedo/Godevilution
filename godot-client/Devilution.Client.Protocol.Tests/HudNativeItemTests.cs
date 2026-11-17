using Devilution.Client;
using Devilution.Client.Acceptance;
using Devilution.Client.PresentationAssets;
using Devilution.Protocol.V1;
using Godot;
using Xunit;

namespace Devilution.Client.Protocol.Tests;

[Collection(AllocationMeasurementCollection.Name)]
public sealed class HudNativeItemTests : IDisposable
{
    private const string ItemArtFlag = "GODEVILUTION_NATIVE_DEPTH_REQUIRE_ITEM_ART";
    private readonly string? originalItemArtFlag = Environment.GetEnvironmentVariable(ItemArtFlag);
    public HudNativeItemTests() => Environment.SetEnvironmentVariable(ItemArtFlag, null);

    [Theory]
    [InlineData(Input.MouseModeEnum.Visible)] [InlineData(Input.MouseModeEnum.Hidden)] [InlineData(Input.MouseModeEnum.Captured)]
    public void StartupWithoutASelectedItemKeepsTheHeldIconAndSystemPointerCorrect(Input.MouseModeEnum mode)
    {
        Input.MouseMode = mode;
        var hud = new HudPresentation(); hud.ApplyHeadlessNativeHeld(null);
        Assert.False(hud.NativeHeldVisible); Assert.Null(hud.NativeHeldTexture);
        Assert.Equal(mode, Input.MouseMode);
    }
    [Fact]
    public void RebindingAnEmptyHandClearsTheOldTextureAndRestoresThePointer()
    {
        Input.MouseMode = Input.MouseModeEnum.Visible;
        var hud = new HudPresentation(); var catalog = NativeItemArtTests.Parse(ItemArtFixture.PresentationData());
        hud.BindHeadlessNativeIcons(catalog, ItemArtFixture.Hash, 1);
        var player = new PlayerSnapshot { HeldItem = new ItemSnapshot { State = new() { NativeCursorGraphic = 4 } } };
        hud.ApplyHeadlessNativeHeld(player);
        Assert.True(hud.NativeHeldVisible); Assert.NotNull(hud.NativeHeldTexture);
        Assert.Equal(Input.MouseModeEnum.Hidden, Input.MouseMode);
        player.HeldItem = null;
        hud.BindHeadlessNativeIcons(catalog, ItemArtFixture.Hash, 2);
        hud.ApplyHeadlessNativeHeld(player);
        Assert.False(hud.NativeHeldVisible); Assert.Null(hud.NativeHeldTexture);
        Assert.Equal(Input.MouseModeEnum.Visible, Input.MouseMode);
    }
    [Fact]
    public void SameItemReferenceIsRevalidatedForANewBindingAndExitRestoresThePointer()
    {
        Input.MouseMode = Input.MouseModeEnum.Visible;
        var hud = new HudPresentation(); var catalog = NativeItemArtTests.Parse(ItemArtFixture.PresentationData());
        hud.BindHeadlessNativeIcons(catalog, ItemArtFixture.Hash, 1);
        var player = new PlayerSnapshot { HeldItem = new ItemSnapshot { State = new() { NativeCursorGraphic = 4 } } };
        hud.ApplyHeadlessNativeHeld(player); Assert.True(hud.NativeHeldVisible);
        hud.BindHeadlessNativeIcons(catalog, new string('b', 64), 1);
        hud.ApplyHeadlessNativeHeld(player); Assert.False(hud.NativeHeldVisible);
        hud.BindHeadlessNativeIcons(catalog, ItemArtFixture.Hash, 1);
        hud.ApplyHeadlessNativeHeld(player); Assert.True(hud.NativeHeldVisible);
        hud._ExitTree(); Assert.Equal(Input.MouseModeEnum.Visible, Input.MouseMode);
    }
    [Theory]
    [InlineData(9U, false)] [InlineData(9U, true)] [InlineData(10U, false)] [InlineData(10U, true)]
    [InlineData(11U, false)] [InlineData(11U, true)] [InlineData(12U, false)] [InlineData(12U, true)]
    [InlineData(13U, false)] [InlineData(13U, true)] [InlineData(14U, false)] [InlineData(14U, true)]
    [InlineData(15U, false)] [InlineData(15U, true)] [InlineData(16U, false)] [InlineData(16U, true)]
    public void AutomaticCavesAndHellItemEvidenceIncludesInventoryBeltAndHeldIconFailures(uint level, bool held)
    {
        var hud = MissingIcon(level, held);
        var evidence = new NativeSpriteJourneyEvidence("item");
        // This is the same combined observation as Main.ObserveNativeItemArtFrame: a valid floor drop cannot hide a HUD fallback.
        evidence.Observe([new NativeSpriteDrawObservation(1, 9, level, 4, true, true, null)], hud.NativeItemIconFailure);
        Assert.Contains("Native item icon fallback", Assert.Throws<InvalidOperationException>(() => evidence.Capture(requireAny: true)).Message);
    }

    [Theory]
    [InlineData(1U)] [InlineData(4U)] [InlineData(5U)] [InlineData(8U)]
    public void EarlierFloorsKeepOptionalHudIconEvidenceWithoutTheExplicitFlag(uint level)
    {
        foreach (var held in new[] { false, true }) Assert.Null(MissingIcon(level, held).NativeItemIconFailure);
    }

    [Theory]
    [InlineData(0U)] [InlineData(1U)] [InlineData(8U)]
    public void ExplicitItemArtStillRequiresHudIconsOnExistingFloors(uint level)
    {
        Environment.SetEnvironmentVariable(ItemArtFlag, "1");
        foreach (var held in new[] { false, true }) Assert.NotNull(MissingIcon(level, held).NativeItemIconFailure);
    }

    [Fact]
    public void EmptyCavesCellsAndHandsAreNotIconFallbacks()
    {
        var hud = new HudPresentation(); hud.BindHeadlessNativeIcons(null, ItemArtFixture.Hash, 9);
        hud.ApplyHeadlessNativeCell(null); hud.ApplyHeadlessNativeHeld(null);
        Assert.Null(hud.NativeItemIconFailure);
    }

    private static HudPresentation MissingIcon(uint level, bool held)
    {
        var hud = new HudPresentation(); hud.BindHeadlessNativeIcons(null, ItemArtFixture.Hash, level);
        var state = new ItemStateSnapshot { NativeCursorGraphic = 4 };
        if (held) hud.ApplyHeadlessNativeHeld(new PlayerSnapshot { HeldItem = new ItemSnapshot { State = state } });
        else hud.ApplyHeadlessNativeCell(state);
        return hud;
    }

    public void Dispose()
    {
        Input.MouseMode = Input.MouseModeEnum.Visible;
        Environment.SetEnvironmentVariable(ItemArtFlag, originalItemArtFlag);
    }
}
