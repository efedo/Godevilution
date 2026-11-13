namespace Devilution.Diablo;

/** Server-owned corpse tile left by a defeated non-minion monster. */
public sealed class AuthoritativeCorpse
{
    public AuthoritativeCorpse(uint entityId, uint levelId, int positionX, int positionY)
        : this(entityId, levelId, positionX, positionY, null) { }

    public AuthoritativeCorpse(
        uint entityId,
        uint levelId,
        int positionX,
        int positionY,
        DiabloCorpseNativeArt? nativeArt)
        : this(entityId, levelId, positionX, positionY, nativeArt, null) { }

    internal AuthoritativeCorpse(uint entityId, uint levelId, int positionX, int positionY,
        DiabloCorpseNativeArt? nativeArt, AuthoritativeNativeMonsterDeathPresentation? animation)
    {
        if (entityId == 0)
            throw new ArgumentOutOfRangeException(nameof(entityId));
        EntityId = entityId;
        LevelId = levelId;
        PositionX = positionX;
        PositionY = positionY;
        nativeArt?.Validate();
        NativeArt = nativeArt;
        DeathPresentation = animation;
    }

    public uint EntityId { get; }

    public uint LevelId { get; }

    public int PositionX { get; }

    public int PositionY { get; }

    public DiabloCorpseNativeArt? NativeArt { get; }

    // A fresh-host resume displays the final death frame instead of restarting this live interval.
    internal AuthoritativeNativeMonsterDeathPresentation? DeathPresentation { get; }
}
