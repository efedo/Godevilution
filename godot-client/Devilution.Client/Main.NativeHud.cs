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
        presentation.HeroSpeechRequested += SayHero;
        presentation.UseScrollRequested = UseScroll;
        presentation.SpellCursorPanelClick = ClickSpellCursorOverPanel;
        presentation.SpellCursorArmed = () => spellSourceArmed && cursorSpell is not null;
        presentation.SpellCursorReleased += () => spellSourceArmed = false;
        presentation.PanelSpellRequested += CastOverPanel;
        presentation.ToggleFriendlyRequested += RequestFriendlyModeToggle;
        presentation.ChatRequested += QueueChat;
        presentation.PingRequested = entity => client?.RequestPlayerEcho(entity) == true;
        presentation.IdentifyWithScrollRequested += (item, scroll) => QueueIdentify(item, ItemServiceSourceKind.ConsumableItem, scroll);
        presentation.NativeItemTargetFinished += () => spellSourceArmed = false;
    }

    internal bool IsWorldPointer(Vector2 point)
        => !OptionsOpen && !SessionMenuBlocksGameInput && worldFrame.GetGlobalRect().HasPoint(point) && hud?.BlocksNativeWorldPointer(point) != true;

    private void QueueIdentify(PlayerItemReference item, ItemServiceSourceKind source, PlayerItemReference? scroll)
        => QueueIfConnected(new Command { IdentifyItemRequested = NativeIdentifyScroll.Request(item, source, scroll) });

    // pcursmonst of the last resolved click: the picked monster itself, not whatever else stands on its tile.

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
        if (spellSourceArmed && cursorSpell is { } waiting)
            mode = NativeSpellCursor.Pointer(NativeSpell(waiting));
        else if (spellSourceArmed && spell is not null)
            mode = NativeCursorSelection.ForSpell(NativeSpellIds.ToNative(spell));
        var viewer = player is not null && client is { SessionToken.Length: > 0 } active
            ? (active.SessionToken, player.EntityId, ownedMenuHost?.AutomapPath) : ((string, uint, string?)?)null;
        if (viewer != nativeMapViewer) {
            nativeMapViewer = viewer;
            nativeMapFile = viewer is { } identity
                ? identity.Item3 ?? NativeAutomapSave.PathForViewer(resumeTokenPath, ProjectSettings.GlobalizePath("user://automap"), identity.Item1, identity.Item2)
                : null;
        }
        ObserveNativePause();
        UpdateDelayedSpeech();
        hud.MultiplayerSession = client?.ServerGameMode == GameMode.Multiplayer;
        hud.SetNativePause(nativePauseMode && player is { Life: > 0 });
        // Over the Classic game menu the game's own cursor stays (gmenu never changes pcurs).
        var menuPointer = ClassicInterface
            ? characterSetup?.Visible == true || OptionsOpen || sessionMenus?.Visible == true : menu;
        hud.UpdateNativeWorld(snapshot, world, modelGeneration, nativeMapFile, menu, busy, mode, menuPointer,
            menuDrawsPointer: sessionMenus?.NativeDrawsPointer == true);
    }
}
