namespace Devilution.Diablo;

/** Live-only native missile cursor. No checkpoint, gameplay hash or RNG state includes these fields. */
public sealed record DiabloProjectileAnimationState(int Graphic, int Direction, int Frame, int FrameTick,
    int TicksPerFrame, int FrameCount, bool Reverse, bool Loop, int LightRadius = 0, int LightOffsetX = 0, int LightOffsetY = 0, int? SpriteOffsetX = null, int? SpriteOffsetY = null);
