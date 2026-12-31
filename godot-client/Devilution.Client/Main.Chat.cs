using Devilution.Client.Protocol;
using Devilution.Protocol.V1;
using Godot;

namespace Devilution.Client;

/** Multiplayer chat wiring: the talk panel's keys come first, messages queue on the connection. */
public partial class Main
{
    /**
     * Ahead of every other handler, including the interface switch: the open talk panel owns every key press, as
     * keymapper.cpp KeymapperPress ignores every action while ChatFlag (F-keys included); Esc and Enter close it.
     */
    private bool HandleTalkInput(InputEvent input)
        => input is InputEventKey key && hud?.HandleTalkKey(key, DisplayServer.ClipboardGet, DisplayServer.ClipboardSet) == true;

    /**
     * While the talk panel is open no held key, Shift, Run, stick or pad button acts, and a held mouse walk or attack
     * stops repeating (a new click still acts once, as native processes clicks while ChatFlag). On close, anything
     * still held from typing waits for a release (GodotClientBindings.Resume).
     */
    private void ObserveTalkPanel(bool open)
    {
        if (open == talkSuspendsHeldInput) return;
        talkSuspendsHeldInput = open;
        if (!open) {
            clientBindings.Resume();
            return;
        }
        clientBindings.Suspend();
        heldMouseWalk = false;
        heldCellAttack = false;
        heldEntityAttack.Release();
    }

    /** Once per frame: availability, then received messages. */
    private void UpdateChat()
    {
        if (hud is null) return;
        ObserveTalkPanel(hud.TalkOpen);
        var active = sessionTransition ? null : client;
        hud.PlacesServerHeldItem = active?.SupportsCursorPickup == true;
        hud.MonsterKillCountsKnown = active?.SupportsMonsterKillCounts == true;
        hud.ChatAvailable = active is { SupportsChat: true, ServerGameMode: GameMode.Multiplayer };
        while (active is not null && active.TryReceiveChat(out var message))
            hud.ReceiveChat(message, model.Snapshot);
        while (active is not null && active.TryReceivePlayerLatency(out var player, out var latency))
            hud.ShowPlayerLatency(player, latency);
        hud.UpdateChat();
    }

    private void QueueChat(ChatSend send) => client?.QueueChat(send);

    /** DiabloHotkeyMsg: a quick message to every player, only where chat is available. */
    private void SendQuickMessage(int slot)
    {
        if (hud?.ChatAvailable == true)
            QueueChat(new ChatSend { Text = PresentationAssets.NativeChatPanel.QuickMessages[slot], Broadcast = true });
    }

    /** GameInfo (V): "{PROJECT_NAME} {PROJECT_VERSION}". */
    private void ShowGameInfo()
    {
        var version = ProjectSettings.GetSetting("application/config/version", "").AsString();
        if (version.Length == 0) version = typeof(Main).Assembly.GetName().Version?.ToString(3) ?? "";
        hud?.ShowGameInfo($"Godevilution {version}".TrimEnd());
    }
}
