namespace Devilution.Client;

public partial class HudPresentation
{
    internal void HideLegacyVictoryBanner() => victory.Hide();
    internal void HideLegacyRestartPrompt() => restartTown.Hide();
}
