using Devilution.Client.PresentationAssets;
using Devilution.Client.Protocol;
using Devilution.Protocol.V1;
using Godot;

namespace Devilution.Client;

/**
 * Chat commands on the running game, and native InspectPlayer: while another player is inspected the character sheet,
 * inventory, spellbook and belt show that player and take no input.
 */
public partial class HudPresentation
{
    private readonly NativeInspectedPlayer inspected = new();
    private readonly Dictionary<uint, string> pingedPlayers = [];
    /** CloseCharPanel is silent after an inspection that a party portrait started. */
    private bool inspectingFromPartyPanel;
    private IReadOnlyList<AuthoritativeSpellSource> inspectedSpellSources = [];

    /** Sends one echo to another player; false when the host or that player cannot answer. */
    internal Func<uint, bool>? PingRequested { get; set; }

    private bool InspectingPlayer => inspected.Player is not null;
    private PlayerSnapshot? SheetPlayer => inspected.Player ?? currentPlayer;

    private void ObserveInspectedPlayer(Snapshot? snapshot)
    {
        var before = inspected.Player;
        inspected.Observe(snapshot);
        if (!ReferenceEquals(before, inspected.Player)) RefreshInspectedPlayer();
    }

    private void RefreshInspectedPlayer()
    {
        inspectedSpellSources = inspected.Player is { } player
            ? AuthoritativeSpellSourceSelector.GetSources(new Snapshot { Players = { player } }) : [];
        layoutDirty = true;
        hudChanges.Invalidate();
        nativePanel?.QueueRedraw();
        nativeCharacterSheet?.QueueRedraw();
        nativeInventorySheet?.QueueRedraw();
    }

    private NativeChatCommandContext ChatCommandContext() => new(MultiplayerSession,
        NativeInspectedPlayer.Roster(nativeWorldSnapshot), nativeWorldSnapshot?.LevelSeedInfo, InspectPlayer, () => {
            inspected.Stop();
            RefreshInspectedPlayer();
        }, PingPlayer);

    /** The end of TextCmdInspect: opens the character sheet, and the inventory unless the spellbook is open. */
    private string InspectPlayer(uint entityId, string name)
        // The host sends no equipment for a player who was never on this hero's level.
        => TryInspect(entityId) ? $"Inspecting player: {name}" : $"{name} is on another level.";

    private bool TryInspect(uint entityId)
    {
        var local = currentPlayer?.EntityId ?? 0;
        if (!inspected.CanInspect(entityId, local)) return false;
        ClearSelectedItem();
        if (nativeCharacterSheet is { } sheet && !sheet.IsVisibleInTree()) ToggleNativeLeftSheet(sheet);
        if (nativeSpellbook?.IsVisibleInTree() != true && nativeInventorySheet is { } inventory && !inventory.IsVisibleInTree())
            ShowNativeRightSheet(inventory);
        // Last, because opening the sheet passes through a hidden state that would end the inspection.
        inspected.Inspect(entityId, local);
        RefreshInspectedPlayer();
        return true;
    }

    /** CloseCharPanel also ends the inspection. */
    private void StopInspectingWithCharacterSheet()
    {
        if (nativeCharacterSheet?.Visible == true && nativeLeftPanel?.Visible == true || !inspected.Stop()) return;
        RefreshInspectedPlayer();
        if (!inspectingFromPartyPanel) ShowChatCommandMessage("Stopped inspecting players.");
        inspectingFromPartyPanel = false;
    }

    private string? PingPlayer(uint entityId, string name)
    {
        // Native never echoes itself, so its own latency stays zero.
        if (entityId == currentPlayer?.EntityId) return NativeChatCommands.Latency(name, 0);
        if (PingRequested?.Invoke(entityId) != true) return LatencyUnavailable(name);
        pingedPlayers[entityId] = name;
        return null;
    }

    /** The answer to a ping, or null milliseconds when none came. */
    internal void ShowPlayerLatency(uint entityId, long? milliseconds)
    {
        if (pingedPlayers.Remove(entityId, out var name))
            ShowChatCommandMessage(milliseconds is { } latency ? NativeChatCommands.Latency(name, latency) : LatencyUnavailable(name));
    }

    private static string LatencyUnavailable(string name) => $"Latency statistics for {name} are not available.";

    private void ShowChatCommandMessage(string text)
    {
        if (ClassicInterface) ShowDiabloMessage(text);
        else AddEventMessage(text, NativeUiFlags.ColorWhite, Time.GetTicksMsec());
    }

    /** OperateShrine's messages in the last unseen events; the Debug interface shows the dialogue itself. */
    private void ShowClassicShrineCues(Snapshot? snapshot, PlayerSnapshot? player, IReadOnlyList<GameEvent> events, ulong unseen)
    {
        if (!ClassicInterface || player is null) return;
        foreach (var message in events.Skip(events.Count - (int)Math.Min((ulong)events.Count, unseen)))
            if (message.EventCase == GameEvent.EventOneofCase.Dialogue && NativeShrineCues.IsCue(message.Dialogue, snapshot)
                && NativeShrineCues.Message(message.Dialogue, player.EntityId) is { } text)
                ShowDiabloMessage(text);
    }
}
