namespace Devilution.Diablo;

public sealed partial class DiabloWorldCommandProcessor
{
    private uint? soundRandomReplayVersion;
    internal uint? SoundRandomReplayVersion {
        get => soundRandomReplayVersion;
        set {
            soundRandomReplayVersion = value;
            var recorded = gameVariant == DiabloGameVariant.Hellfire
                || value is < DiabloSimulation.NativeSeededRollReplayVersion;
            items = items?.WithRecordedSeededRolls(recorded);
            monsterSpawnPlanner = monsterSpawnPlanner?.WithRecordedSeededRolls(recorded);
        }
    }

    private bool UsesCurrentNativeSoundRules => SoundRandomReplayVersion is not < 2;
    /** Native players.cpp PlayDungMsgs. A pending line belongs to the entered level. */
    private void ScheduleNativeLevelNarration(AuthoritativePlayerState player)
    {
        if (!useNativePlayerActionTiming || world.NativeAudio is not { } audio)
            return;

        var speech = player.LevelId switch {
            1 => "TheSanctityOfThisPlaceHasBeenFouled",
            5 => "TheSmellOfDeathSurroundsMe",
            9 => "ItsHotDownHere",
            13 => "IMustBeGettingClose",
            _ => null,
        };
        if (speech is not null)
            audio.ScheduleLocal(DiabloNativeAudioCatalog.Hero(player.CharacterClassId, speech), player, 40);
        else if (player.LevelId == 16 && world.CombatTargets.Values.Any(target =>
            target.LevelId == player.LevelId && target.IsDiablo && target.HitPointsQ6 > 0))
            audio.ScheduleLocal("DiabloGreeting", player, 40);
    }
}
