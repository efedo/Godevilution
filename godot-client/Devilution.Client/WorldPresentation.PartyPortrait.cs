using Devilution.Client.PresentationAssets;
using Devilution.Protocol.V1;
using Godot;

namespace Devilution.Client;

public partial class WorldPresentation
{
    /**
     * Player::getPortraitSprite through the native player pack: the stand frame facing south ("st" in town, "as" in
     * a dungeon), or the last death frame when dead and unarmed. False without the pack or its clip.
     */
    internal bool TryNativePlayerPortrait(PlayerSnapshot player, out Texture2D texture, out Rect2 region)
    {
        texture = null!;
        region = default;
        var portrait = NativePlayerPresentation.PortraitState(player);
        if (!assets.TryGetNativePlayerTextureFrame(portrait, 0, out var binding) || binding.Frame is not { } frame
            || frame.Region is not { } source || binding.Selection?.ClipKey is not { } key
            || !binding.Catalog.TryGetClip(key, out var clip))
            return false;
        var x = source.X;
        if (key.Graphic == NativePlayerGraphic.Death) x = (clip.EffectiveAnimationFrames - 1) * clip.FrameWidth;
        else x = 0;
        texture = frame.Texture;
        region = new Rect2(x, source.Y, source.Width, source.Height);
        return true;
    }
}
