using Devilution.Protocol.V1;

namespace Devilution.Protocol;

public static class AuthoritativeNativeDiabloVictoryState
{
    public const ulong DeathUpdates = 140; // monsters.cpp MonsterDeath

    public static void Validate(Snapshot snapshot)
    {
        var end = snapshot.NativeDiabloEndingTick;
        if (end != 0 && (!snapshot.VictoryTriggered || end > snapshot.Tick && end - snapshot.Tick > DeathUpdates))
            throw new InvalidDataException("The native Diablo ending has an invalid victory boundary.");
    }
}
