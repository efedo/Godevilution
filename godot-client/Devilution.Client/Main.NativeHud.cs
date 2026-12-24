using Devilution.Client.PresentationAssets;
using Devilution.Client.Protocol;
using Devilution.Protocol.V1;
using Godot;

namespace Devilution.Client;

public partial class Main
{
    private (string Token, uint Entity, string? LocalMap)? nativeMapViewer;
    private string? nativeMapFile;

    private void WireNativeHudCommands(HudPresentation presentation)
    {
        presentation.NativeSpeakTopicSelected += symbol => Audio.PlayDialogue(symbol);
        presentation.NativeSpeechDuration = symbol =>
            Audio.Catalog is { } catalog && catalog.TryGetDialogue(symbol, out var clip) ? catalog.DurationSeconds(clip) : null;
        presentation.SplitGoldRequested += (item, amount) => QueueIfConnected(new Command {
            SplitGoldRequested = new SplitGoldRequested { Item = item, Amount = amount },
        });
        presentation.ToggleFriendlyRequested += RequestFriendlyModeToggle;
        presentation.ChatRequested += QueueChat;
        presentation.IdentifyWithScrollRequested += (item, scroll) => QueueIdentify(item, ItemServiceSourceKind.ConsumableItem, scroll);
        presentation.NativeItemTargetFinished += () => spellSourceArmed = false;
    }

    internal bool IsWorldPointer(Vector2 point)
        => !OptionsOpen && !SessionMenuBlocksGameInput && worldFrame.GetGlobalRect().HasPoint(point) && hud?.BlocksNativeWorldPointer(point) != true;

    private void QueueIdentify(PlayerItemReference item, ItemServiceSourceKind source, PlayerItemReference? scroll)
        => QueueIfConnected(new Command { IdentifyItemRequested = NativeIdentifyScroll.Request(item, source, scroll) });

    private MapPoint ResolveNativeWorldClickTile(Vector2 pointer, Vector2I target)
    {
        if (!spellSourceArmed && world?.NativeTownerTileAt(pointer) is { } resident
            && (model.QuestTownerInteractionAt(resident.X, resident.Y) is not null
                || model.TownerGreetingAt(resident.X, resident.Y) is not null))
            return new(resident.X, resident.Y);
        // Native cursPosition: the tile of the monster, player, object or item the cursor selected.
        if (!spellSourceArmed && world?.TryNativeCursorPick(pointer, monsters: true, out var pick) == true && pick is { } selected)
            return new(selected.X, selected.Y);
        // DisplayTriggerInfo's cursPosition: a click on stairs or an entrance walks to the trigger. Scripted runs
        // keep the exact tile they aim at.
        if (!spellSourceArmed && HumanPlay && hud?.ClassicTriggerTile is { } trigger) return trigger;
        return new(target.X, target.Y);
    }

    partial void ObserveHumanPlay(ref bool human) => human = HumanPlay;

    /** False under the acceptance harness (bots and journeys), which hosts Main below a SessionAcceptance node. */
    private bool HumanPlay
    {
        get {
            for (var node = GetParent(); node is not null; node = node.GetParent())
                if (node is Acceptance.SessionAcceptance) return false;
            return true;
        }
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
        var menu = characterSetup?.Visible == true || OptionsOpen || SessionMenuBlocksGameInput || sessionMenus?.Visible == true;
        var player = snapshot?.Players.FirstOrDefault();
        var busy = !menu && (client?.IsConnected != true || player?.CombatMode == PlayerCombatMode.NewLevel);
        var mode = NativePointerMode.Hand;
        if (spellSourceArmed && spell is not null)
            mode = NativeCursorSelection.ForSpell(spell.SpellId);
        var viewer = player is not null && client is { SessionToken.Length: > 0 } active
            ? (active.SessionToken, player.EntityId, ownedMenuHost?.AutomapPath) : ((string, uint, string?)?)null;
        if (viewer != nativeMapViewer) {
            nativeMapViewer = viewer;
            nativeMapFile = viewer is { } identity
                ? identity.Item3 ?? NativeAutomapSave.PathForViewer(resumeTokenPath, ProjectSettings.GlobalizePath("user://automap"), identity.Item1, identity.Item2)
                : null;
        }
        ObserveNativePause();
        hud.MultiplayerSession = client?.ServerGameMode == GameMode.Multiplayer;
        hud.SetNativePause(nativePauseMode && player is { Life: > 0 });
        hud.UpdateNativeWorld(snapshot, world, modelGeneration, nativeMapFile, menu, busy, mode);
    }
}
