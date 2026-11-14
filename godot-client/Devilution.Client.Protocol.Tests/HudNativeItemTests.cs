using Devilution.Client;
using Devilution.Protocol.V1;
using Godot;
using Xunit;

namespace Devilution.Client.Protocol.Tests;

public sealed class HudNativeItemTests : IDisposable
{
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
    public void Dispose() => Input.MouseMode = Input.MouseModeEnum.Visible;
}
