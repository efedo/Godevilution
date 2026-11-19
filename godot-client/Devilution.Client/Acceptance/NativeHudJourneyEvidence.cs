namespace Devilution.Client.Acceptance;

internal sealed record NativeHudJourneyEvidence(bool CharacterOpened, bool CharacterClosed, bool MapOpened, bool MapClosed, int MapDraws)
{
    internal static NativeHudJourneyEvidence Capture(bool nativeHud, bool characterOpened, bool characterClosed,
        bool mapOpened, bool mapClosed, int mapDraws)
    {
        if (!nativeHud || !characterOpened || !characterClosed || !mapOpened || !mapClosed || mapDraws <= 0)
            throw new InvalidOperationException("The depth journey must exercise native character and automap controls and render native map tiles.");
        return new(characterOpened, characterClosed, mapOpened, mapClosed, mapDraws);
    }
}
