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

    private ulong? stoneShatterStart;
    internal (int X, int Y)? StoneShatterTile { private get; init; }

    // missiles.cpp ProcessStoneCurse: start the shatter on the first missile update after the kill.
    internal void StartStoneShatter(ulong tick)
    {
        if (StoneShatterTile.HasValue) stoneShatterStart ??= tick;
    }

    internal DiabloStoneShatterState? CaptureStoneShatter(ulong tick)
    {
        if (StoneShatterTile is not { } tile) return null;
        if (stoneShatterStart is not { } start || tick < start) return new(0, tile.X, tile.Y);
        var elapsed = tick - start;
        // ProcessMissiles advances to frame 2 on the first process; frame 12 becomes the corpse.
        return elapsed < 11 ? new((uint)elapsed + 1, tile.X, tile.Y) : null;
    }
}
