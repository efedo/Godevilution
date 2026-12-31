using Devilution.Client.PresentationAssets;

namespace Devilution.Client;

/** The Classic hero lines the client decides (Player::Say, SaySpecific and the sfxdelay line). */
public partial class Main
{
    private readonly NativeDelayedSpeech delayedSpeech = new();

    private void SayHero(NativeHeroLine line)
    {
        if (!ClassicInterface || model.Snapshot is not { Players.Count: > 0 } snapshot) return;
        if (line.DelayTicks > 0) delayedSpeech.Schedule(line, snapshot.Tick);
        else PlayHeroLine(snapshot.Players[0].CharacterClassId, line);
    }

    /** Per frame: sfxdelay counts game ticks, then the line plays as Say does. */
    private void UpdateDelayedSpeech()
    {
        if (!ClassicInterface || model.Snapshot is not { Players.Count: > 0 } snapshot) delayedSpeech.Clear();
        else if (delayedSpeech.Take(snapshot.Tick) is { } speech)
            PlayHeroLine(snapshot.Players[0].CharacterClassId, new(speech));
    }

    private void PlayHeroLine(uint classId, NativeHeroLine line)
    {
        if (Audio is null || NativeHeroSpeechCatalog.Clip(classId, line, Random.Shared.Next()) is not { } clip
            || line.Specific && Audio.IsEffectPlaying(clip)) return;
        Audio.PlayEffect(clip);
    }
}
