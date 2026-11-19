using Devilution.Client.PresentationAssets;
using Devilution.Client.Protocol;
using Devilution.Protocol.V1;

namespace Devilution.Client;

public partial class Main
{
    private void WireNativeHudCommands(HudPresentation presentation)
    {
        presentation.SplitGoldRequested += (item, amount) => QueueIfConnected(new Command {
            SplitGoldRequested = new SplitGoldRequested { Item = item, Amount = amount },
        });
        presentation.ToggleFriendlyRequested += RequestFriendlyModeToggle;
        presentation.NativeItemTargetFinished += () => spellSourceArmed = false;
    }

    private void RequestFriendlyModeToggle()
    {
        if (model.Snapshot?.Players.FirstOrDefault() is not { } player) return;
        QueueIfConnected(new Command {
            SetFriendlyModeRequested = new SetFriendlyModeRequested { FriendlyMode = player.HostileMode },
        });
    }

    private void UpdateNativeHudFrame(AuthoritativeSpellSource? spell)
    {
        if (hud?.HasNativeHud != true) return;
        var snapshot = model.Snapshot;
        var menu = characterSetup?.Visible == true;
        var player = snapshot?.Players.FirstOrDefault();
        var busy = !menu && (client?.IsConnected != true || player?.CombatMode == PlayerCombatMode.NewLevel);
        var mode = NativePointerMode.Hand;
        if (spellSourceArmed && spell is not null)
            mode = NativeCursorSelection.ForSpell(spell.SpellId);
        hud.UpdateNativeWorld(snapshot, world, modelGeneration, menu, busy, mode);
    }
}
