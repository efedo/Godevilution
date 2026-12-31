using System.Net;
using System.Net.Sockets;
using Devilution.Client.PresentationAssets;
using Devilution.Client.Protocol;
using Devilution.Protocol.V1;
using Devilution.Server.Protocol;
using Godot;
using Xunit;

namespace Devilution.Client.Protocol.Tests;

/** The talk panel (control_chat.cpp), chat lines, chat log and the client's chat negotiation. */
public sealed class ChatTests
{
    private static (bool Consumed, string? Sent) Press(NativeChatPanel panel, Key key, char unicode = '\0')
        => panel.Press(key, unicode, ctrl: false, alt: false, shift: false, echo: false);

    private static string? TypeAndSend(NativeChatPanel panel, string text)
    {
        panel.Start();
        foreach (var c in text) Press(panel, Key.A, c);
        return Press(panel, Key.Enter).Sent;
    }

    [Fact]
    public void AClosedPanelLeavesEveryKeyToTheGame()
    {
        var panel = new NativeChatPanel();
        Assert.False(Press(panel, Key.Enter).Consumed);
        Assert.False(Press(panel, Key.Quoteleft, '`').Consumed);
    }

    [Theory]
    [InlineData((int)Key.Quoteleft, '`')]
    [InlineData((int)Key.T, 't')]
    [InlineData((int)Key.Key1, '1')]
    [InlineData((int)Key.Key8, '8')]
    [InlineData((int)Key.Space, ' ')]
    [InlineData((int)Key.F1, '\0')]
    [InlineData((int)Key.Tab, '\0')]
    public void WhileTypingEveryKeyIsConsumedAndGameKeysAreTyped(int keycode, char unicode)
    {
        var panel = new NativeChatPanel();
        panel.Start();
        var (consumed, sent) = Press(panel, (Key)keycode, unicode);
        Assert.True(consumed);
        Assert.Null(sent);
        Assert.True(panel.Open);
        Assert.Equal(unicode >= ' ' ? unicode.ToString() : "", panel.Input.Value);
    }

    [Fact]
    public void EnterSendsAndClosesEscapeDiscards()
    {
        var panel = new NativeChatPanel();
        Assert.Equal("hi", TypeAndSend(panel, "hi"));
        Assert.False(panel.Open);
        panel.Start();
        Press(panel, Key.A, 'x');
        Assert.True(Press(panel, Key.Escape).Consumed);
        Assert.False(panel.Open);
        // Empty input closes without sending.
        panel.Start();
        Assert.Equal((true, null), Press(panel, Key.Enter));
        Assert.False(panel.Open);
    }

    [Fact]
    public void HeldEnterOrEscapeRepeatsNothing()
    {
        var panel = new NativeChatPanel();
        panel.Start();
        Assert.Equal((true, (string?)null), panel.Press(Key.Enter, 0, false, false, false, echo: true));
        Assert.Equal((true, (string?)null), panel.Press(Key.Escape, 0, false, false, false, echo: true));
        Assert.True(panel.Open);
    }

    [Fact]
    public void InputIsLimitedToSeventyNineUtf8Bytes()
    {
        var panel = new NativeChatPanel();
        panel.Start();
        for (var i = 0; i < 100; i++) Press(panel, Key.A, 'a');
        Assert.Equal(79, panel.Input.Value.Length);
        Press(panel, Key.Backspace);
        Assert.Equal(78, panel.Input.Value.Length);
    }

    [Fact]
    public void HistoryRecallsNewestFirstAndMovesARepeatToTheNewestPlace()
    {
        var panel = new NativeChatPanel();
        TypeAndSend(panel, "one");
        TypeAndSend(panel, "two");
        TypeAndSend(panel, "three");
        panel.Start();
        Press(panel, Key.Up);
        Assert.Equal("three", panel.Input.Value);
        Press(panel, Key.Up);
        Assert.Equal("two", panel.Input.Value);
        Press(panel, Key.Down);
        Assert.Equal("three", panel.Input.Value);
        // Down from the newest wraps past the empty slots to the oldest.
        Press(panel, Key.Down);
        Assert.Equal("one", panel.Input.Value);
        Press(panel, Key.Escape);

        // Resending "one" swaps it with the newest entry.
        TypeAndSend(panel, "one");
        Assert.Equal(["three", "two", "one"], panel.History.Take(3));
        panel.Start();
        Press(panel, Key.Up);
        Assert.Equal("one", panel.Input.Value);
    }

    [Fact]
    public void HistoryKeepsEightEntries()
    {
        var panel = new NativeChatPanel();
        for (var i = 0; i < 10; i++) TypeAndSend(panel, $"m{i}");
        Assert.Equal(["m8", "m9", "m2", "m3", "m4", "m5", "m6", "m7"], panel.History);
    }

    [Fact]
    public void AllSelectedPlayersBroadcastAndMutedSlotsAreLeftOut()
    {
        var panel = new NativeChatPanel();
        // The local player is id 0; ids 1-3 sit on the three buttons.
        var others = new Dictionary<int, uint> { [1] = 7, [2] = 9, [3] = 11 };
        var all = panel.Send("hi", others);
        Assert.True(all.Broadcast);
        Assert.Empty(all.RecipientEntityIds);

        panel.Start();
        // Mute the second slot: press and release over it (y 69 + 18).
        Assert.True(panel.MouseDown(180, 90));
        Assert.True(panel.ButtonDown(1));
        Assert.True(panel.MouseUp(180, 90));
        Assert.False(panel.ButtonDown(1));
        Assert.False(panel.Whisper(1));
        var some = panel.Send("hi", others);
        Assert.False(some.Broadcast);
        Assert.Equal([7U, 11U], some.RecipientEntityIds);

        // Outside the buttons nothing toggles.
        Assert.False(panel.MouseDown(300, 90));
        panel.MouseUp(300, 90);
        Assert.False(panel.Whisper(1));
        panel.ResetWhispers();
        Assert.True(panel.Whisper(1));
    }

    [Fact]
    public void SendTogglesStayWithTheirPlayerId()
    {
        // The local player is id 1, so the buttons show ids 0, 2 and 3.
        var panel = new NativeChatPanel { LocalPlayerId = 1 };
        Assert.Equal([0, 2, 3], Enumerable.Range(0, 3).Select(panel.SlotPlayer));
        panel.Start();
        // Mute the third button (id 3).
        panel.MouseDown(180, 69 + 2 * 18 + 2);
        panel.MouseUp(180, 69 + 2 * 18 + 2);
        Assert.False(panel.WhisperPlayer(3));
        Assert.True(panel.WhisperPlayer(2));
        // Player id 2 leaves: id 3 keeps its muted toggle and is still left out.
        var send = panel.Send("hi", new Dictionary<int, uint> { [0] = 5, [3] = 8 });
        Assert.False(send.Broadcast);
        Assert.Equal([5U], send.RecipientEntityIds);
        Assert.False(panel.Whisper(2));
    }

    [Fact]
    public void PlayerIdsFollowEntityIdsWithGaps()
    {
        // (id - 1) mod 4 over all players in entity order; a collision takes the first free id; a fifth gets none.
        Assert.Equal(new Dictionary<uint, int> { [1] = 0, [3] = 2, [6] = 1 }, NativePlayerIds.Assign([6u, 1u, 3u]));
        Assert.Equal(new Dictionary<uint, int> { [1] = 0, [2] = 1, [6] = 2 }, NativePlayerIds.Assign([1u, 2u, 6u]));
        Assert.Equal(new Dictionary<uint, int> { [1] = 0, [2] = 1, [3] = 2, [4] = 3 }, NativePlayerIds.Assign([1u, 2u, 3u, 4u, 5u]));
    }

    [Theory]
    [InlineData(1u)]
    [InlineData(2u)]
    [InlineData(5u)]
    public void EveryClientGivesEachPlayerTheSameId(uint local)
    {
        // Entities 1, 2 and 5 (5 prefers id 0, taken by 1, so it takes 2); entity 2 is hostile. Each client lists
        // itself first, as the snapshot does.
        uint[] all = [1, 2, 5];
        var view = all.Where(entity => entity != local).Prepend(local).ToArray();
        var expected = new Dictionary<uint, int> { [1] = 0, [2] = 1, [5] = 2 };
        var ids = NativePlayerIds.Assign(view);
        Assert.Equal(expected, ids);
        // The automap colour, the talk buttons and the party portraits all read those ids.
        Assert.Equal(new byte[] { 153, 145, 137 }, all.Select(entity => NativeAutomapPainter.PlayerIdColor(ids[entity])));
        var panel = new NativeChatPanel { LocalPlayerId = ids[local] };
        Assert.Equal(Enumerable.Range(0, 4).Where(id => id != ids[local]), Enumerable.Range(0, 3).Select(panel.SlotPlayer));
        // The hostile player (2) gets no portrait but keeps its id, so the others' ids do not move.
        var members = all.Where(entity => entity != local && entity != 2)
            .Select(entity => new NativePartyMember(entity, $"P{entity}", 0, true, 64, 64, 0, 0, false, false)).ToArray();
        var portraits = NativePartyPanel.Layout(ids, members, 352, automap: false, _ => 40);
        Assert.Equal(members.Select(member => expected[member.EntityId]), portraits.Select(portrait => portrait.DisplayId));
    }

    private static NativeChatCommandContext CommandContext(bool multiplayer = true, LevelSeedInfo? seeds = null, List<string>? calls = null)
        => new(multiplayer, [(1, "Aidan"), (2, "Ann"), (3, "Annabel")], seeds,
            (id, name) => { calls?.Add($"inspect {id}"); return $"Inspecting player: {name}"; },
            () => calls?.Add("stop"), (id, name) => { calls?.Add($"ping {id}"); return id == 1 ? NativeChatCommands.Latency(name, 0) : null; });

    [Theory]
    [InlineData("/help", "Available Commands: /help /arena /arenapot /inspect /seedinfo /ping")]
    [InlineData("/help /arena", "Description: Enter a PvP Arena.\nParameters: <arena-number>")]
    [InlineData("/help /seedinfo", "Description: Show seed infos for current level.\nParameters: No additional parameter needed.")]
    [InlineData("/help /nope", "Command /nope is unknown.")]
    [InlineData("/arena 1", NativeChatCommands.ServerBackedRefusal)]
    [InlineData("/arenapot", NativeChatCommands.ServerBackedRefusal)]
    [InlineData("/seedinfo", NativeChatCommands.ServerBackedRefusal)] // A host without seed facts.
    [InlineData("/helpme", "Command \"/helpme\" is unknown.")]
    public void SlashCommandsAreHandledLocallyAndNeverSent(string text, string expected)
    {
        Assert.True(NativeChatCommands.Check(text, CommandContext(), out var message));
        Assert.Equal(expected, message);
    }

    [Theory]
    [InlineData("hello")]
    [InlineData("")]
    public void OtherTextIsSent(string text) => Assert.False(NativeChatCommands.Check(text, CommandContext(), out _));

    [Theory]
    [InlineData("/inspect ANN", "Inspecting player: Ann", "inspect 2")]
    [InlineData("/inspect bel", "Inspecting player: Annabel", "inspect 3")]
    [InlineData("/inspect", "Stopped inspecting players.", "stop")]
    [InlineData("/inspect Farnham", "No players found with such a name", null)]
    [InlineData("/ping aidan", "Latency statistics for Aidan:\nEcho latency: 0 ms", "ping 1")]
    [InlineData("/ping ann", null, "ping 2")]
    [InlineData("/ping Farnham", "No players found with such a name", null)]
    public void InspectAndPingFindAPlayerByNameThenByPart(string text, string? expected, string? call)
    {
        var calls = new List<string>();
        Assert.True(NativeChatCommands.Check(text, CommandContext(calls: calls), out var message));
        Assert.Equal(expected, message);
        Assert.Equal(call is null ? [] : [call], calls);
    }

    [Fact]
    public void InspectNeedsAMultiplayerGame()
    {
        var calls = new List<string>();
        Assert.True(NativeChatCommands.Check("/inspect Ann", CommandContext(multiplayer: false, calls: calls), out var message));
        Assert.Equal("Inspecting only supported in multiplayer.", message);
        Assert.Empty(calls);
    }

    [Fact]
    public void SeedInfoPrintsTheNativeLines()
    {
        var seeds = new LevelSeedInfo { Level = 3, DungeonSeed = 4000000000, StorybookSeed = 16, QuestFlags = 395520 };
        Assert.True(NativeChatCommands.Check("/seedinfo", CommandContext(seeds: seeds), out var message));
        Assert.Equal("Seedinfo for dungeon level 3\nseed: 4000000000\n\nDRTL MP\nMP quests: 395520\nStorybook: 16", message);
        (seeds.SetLevel, seeds.FullQuests) = (true, true);
        Assert.True(NativeChatCommands.Check("/seedinfo", CommandContext(seeds: seeds), out message));
        Assert.StartsWith("Seedinfo for set level 3\n", message);
        Assert.Contains("\nFull quests: ", message);
    }

    [Fact]
    public void HeldKeysDoNothingWhileTypingAndWaitForAReleaseAfterwards()
    {
        Godot.Input.HeldKeys = [];
        Godot.Input.HeldButtons = [];
        Godot.Input.Axes = [];
        try {
            var input = new GodotClientBindings();
            input.Apply(ClientBindings.Default);
            Godot.Input.HeldKeys.Add(Godot.Key.W);
            Godot.Input.HeldKeys.Add(Godot.Key.Shift);
            Assert.True(input.Held(ClientAction.WalkUp));
            Assert.True(input.HeldKey(Godot.Key.Shift));
            input.Suspend();
            Assert.False(input.Held(ClientAction.WalkUp));
            Assert.Equal((0, 0), input.Walk());
            Assert.False(input.HeldKey(Godot.Key.Shift));
            Godot.Input.HeldKeys.Add(Godot.Key.T);
            Assert.False(input.Held(ClientAction.Run));
            // Closing the panel with W, Shift and T still down: none acts until released and pressed again.
            input.Resume();
            Assert.False(input.Held(ClientAction.WalkUp));
            Assert.Equal((0, 0), input.Walk());
            Assert.False(input.HeldKey(Godot.Key.Shift));
            Assert.False(input.Held(ClientAction.Run));
            Godot.Input.HeldKeys.Clear();
            Assert.False(input.Held(ClientAction.WalkUp));
            Assert.False(input.HeldKey(Godot.Key.Shift));
            Assert.False(input.Held(ClientAction.Run));
            Godot.Input.HeldKeys.UnionWith([Godot.Key.W, Godot.Key.Shift, Godot.Key.T]);
            Assert.True(input.Held(ClientAction.WalkUp));
            Assert.True(input.HeldKey(Godot.Key.Shift));
            Assert.True(input.Held(ClientAction.Run));
        } finally {
            Godot.Input.HeldKeys = null;
            Godot.Input.HeldButtons = null;
            Godot.Input.Axes = null;
        }
    }

    [Fact]
    public void AStickHeldThroughTypingWaitsUntilCentred()
    {
        Godot.Input.HeldKeys = [];
        Godot.Input.HeldButtons = [];
        Godot.Input.Axes = [];
        try {
            var input = new GodotClientBindings();
            input.Apply(ClientBindings.Default);
            // A pad event selects the device.
            input.Press(new Godot.InputEventJoypadButton { Device = 0, ButtonIndex = Godot.JoyButton.DpadUp, Pressed = true });
            Godot.Input.Axes[(0, Godot.JoyAxis.LeftY)] = -1;
            Assert.NotEqual((0, 0), input.Walk());
            input.Suspend();
            Assert.Equal((0, 0), input.Walk());
            input.Resume();
            Assert.Equal((0, 0), input.Walk());
            Godot.Input.Axes[(0, Godot.JoyAxis.LeftY)] = 0;
            Assert.Equal((0, 0), input.Walk());
            Godot.Input.Axes[(0, Godot.JoyAxis.LeftY)] = -1;
            Assert.NotEqual((0, 0), input.Walk());
        } finally {
            Godot.Input.HeldKeys = null;
            Godot.Input.HeldButtons = null;
            Godot.Input.Axes = null;
        }
    }

    [Fact]
    public void MuteButtonsIgnoreAClosedPanel()
    {
        var panel = new NativeChatPanel();
        Assert.False(panel.MouseDown(180, 72));
        Assert.False(panel.MouseUp(180, 72));
        Assert.True(panel.Whisper(0));
    }

    [Fact]
    public void PlayerMessagesShowTheNewestEightForTenSeconds()
    {
        var messages = new NativePlayerMessages();
        messages.Player("Aidan", 12, "hello", 1000);
        Assert.Equal("Aidan (lvl 12): hello", messages.Messages[0].Text);
        Assert.Equal("Aidan (lvl 12): ".Length, messages.Messages[0].PrefixLength);
        for (var i = 0; i < 9; i++) messages.Event($"e{i}", NativeUiFlags.ColorWhite, 2000 + (ulong)i);
        Assert.Equal(NativePlayerMessages.Capacity, messages.Messages.Count);
        Assert.Equal("e8", messages.Messages[0].Text);

        Assert.Equal(8, messages.Visible(2008, talkOpen: false).Count());
        Assert.Empty(messages.Visible(2000 + NativePlayerMessages.Lifetime + 8, talkOpen: false));
        // The talk panel shows every stored message.
        Assert.Equal(8, messages.Visible(100_000, talkOpen: true).Count());
        // A pause does not use up display time.
        messages.Delay(5000);
        Assert.Equal(8, messages.Visible(2000 + NativePlayerMessages.Lifetime + 8, talkOpen: false).Count());
    }

    [Theory]
    [InlineData(false, false, false, 10, 540)]
    [InlineData(false, true, false, 330, 300)]
    [InlineData(false, false, true, 10, 300)]
    [InlineData(true, true, true, 10, 540)]
    public void PlayerMessageAreaNarrowsBesideOpenPanels(bool talkOpen, bool left, bool right, int x, int width)
        => Assert.Equal((x, width), NativePlayerMessages.Area(640, talkOpen, left, right));

    [Fact]
    public void PlayerMessagesHideWhenBothPanelsAreOpen()
        => Assert.Null(NativePlayerMessages.Area(640, talkOpen: false, leftPanelOpen: true, rightPanelOpen: true));

    [Fact]
    public void ChatLogStampsMessagesNewestFirstAndHoldsItsScroll()
    {
        var log = new NativeChatLog(text => text);
        var time = new DateTime(2026, 1, 2, 3, 4, 5);
        log.Add("hello", ("Aidan", 3, true), NativeUiFlags.ColorWhite, time);
        log.Add("Godevilution 1.0", null, NativeUiFlags.ColorWhite, time);
        Assert.Equal(2, log.MessageCounter);
        Assert.Equal("Chat History (Messages: 2)", NativeChatLog.Title(2));
        var newest = log.Visible(0)!;
        Assert.Equal("[#2] 03:04:05", newest[0].Text);
        Assert.Equal(NativeUiFlags.ColorRed, newest[0].Color);
        Assert.Equal("Godevilution 1.0", newest[^1].Text);
        var player = log.Visible(1)!;
        Assert.Equal(["[#1] 03:04:05", " - ", "Aidan (lvl 3): ", "hello"], player.Select(segment => segment.Text));
        Assert.Equal(NativeUiFlags.ColorWhitegold, player[2].Color);
        Assert.Null(log.Visible(2));

        for (var i = 0; i < 30; i++) log.Add($"m{i}", ("Remote", 1, false), NativeUiFlags.ColorWhite, time);
        Assert.Equal(NativeUiFlags.ColorBlue, log.Visible(0)![2].Color);
        log.Toggle();
        Assert.True(log.Open);
        log.ScrollDown();
        Assert.Equal(1, log.SkipLines);
        // A new message keeps the view still and marks it unread.
        log.Add("late", null, NativeUiFlags.ColorWhite, time);
        Assert.Equal(2, log.SkipLines);
        Assert.True(log.Unread);
        log.ScrollTop();
        log.ObserveDrawn();
        Assert.False(log.Unread);
        log.ScrollBottom();
        Assert.Equal(log.LineCount - NativeHelp.NumVisibleLines, log.SkipLines);
        log.Toggle();
        Assert.False(log.Open);
    }

    [Fact]
    public void WrappedPlayerLinesKeepTheFirstLineOnTop()
    {
        var log = new NativeChatLog(text => text.Replace("|", "\n"));
        log.Add("first|second", ("A", 1, true), NativeUiFlags.ColorWhite, new DateTime(2026, 1, 1));
        Assert.Equal("first", log.Visible(0)![^1].Text);
        Assert.Equal("second", Assert.Single(log.Visible(1)!).Text);
    }

    [Theory]
    [InlineData(true)]
    [InlineData(false)]
    public async Task ClientNegotiatesChatAndQueuesMessagesOnPoll(bool hostSupportsChat)
    {
        using var timeout = CancellationTokenSource.CreateLinkedTokenSource(TestContext.Current.CancellationToken);
        timeout.CancelAfter(TimeSpan.FromSeconds(8));
        using var listener = new TcpListener(IPAddress.Loopback, 0);
        listener.Start();
        var serverTask = Task.Run(async () => {
            using var connection = await listener.AcceptTcpClientAsync(timeout.Token);
            await using var stream = connection.GetStream();
            var hello = await EnvelopeCodec.ReadAsync(stream, timeout.Token);
            Assert.True(hello!.ClientHello.SupportsChat);
            await EnvelopeCodec.WriteAsync(stream, new Envelope { ServerHello = new ServerHello {
                ProtocolSchemaVersion = "0.1.0", ContentManifestHash = "content-hash", SessionToken = "chat-session",
                TickRateHz = 20, GameMode = GameMode.Multiplayer, SupportsChat = hostSupportsChat,
            } }, timeout.Token);
            await EnvelopeCodec.WriteAsync(stream, new Envelope { Snapshot = new Snapshot { Tick = 1 } }, timeout.Token);
            if (!hostSupportsChat) return;
            var send = await EnvelopeCodec.ReadAsync(stream, timeout.Token);
            Assert.Equal("hello", send!.ChatSend.Text);
            Assert.True(send.ChatSend.Broadcast);
            await EnvelopeCodec.WriteAsync(stream, new Envelope {
                ChatMessage = new ChatMessage { SenderEntityId = 5, Text = "hello" },
            }, timeout.Token);
        }, timeout.Token);

        await using var client = new AuthoritativeClient(new ClientConnectionOptions("127.0.0.1",
            ((IPEndPoint)listener.LocalEndpoint).Port, "chat-test", "0.1.0", "content-hash") {
            SnapshotPollInterval = TimeSpan.FromMinutes(1),
        });
        await client.ConnectAsync(timeout.Token);
        Assert.Equal(hostSupportsChat, client.SupportsChat);
        // Text the host would refuse is never queued.
        Assert.False(client.QueueChat(new ChatSend { Text = "bad\u0007", Broadcast = true }));
        Assert.Equal(hostSupportsChat, client.QueueChat(new ChatSend { Text = "hello", Broadcast = true }));
        await client.PollAsync(timeout.Token);
        await serverTask.WaitAsync(timeout.Token);
        if (!hostSupportsChat) return;
        ChatMessage? received = null;
        for (var attempt = 0; attempt < 200 && !client.TryReceiveChat(out received!); attempt++)
            await Task.Delay(10, timeout.Token);
        Assert.Equal(5U, received?.SenderEntityId);
        // Chat never reaches the snapshot and event stream.
        Assert.DoesNotContain(client.DrainMessages(), message => message.Error is not null);
    }

    [Theory]
    [InlineData(true)]
    [InlineData(false)]
    public async Task ClientAnswersEchoesAndMeasuresItsOwn(bool hostSupportsEcho)
    {
        using var timeout = CancellationTokenSource.CreateLinkedTokenSource(TestContext.Current.CancellationToken);
        timeout.CancelAfter(TimeSpan.FromSeconds(8));
        using var listener = new TcpListener(IPAddress.Loopback, 0);
        listener.Start();
        var serverTask = Task.Run(async () => {
            using var connection = await listener.AcceptTcpClientAsync(timeout.Token);
            await using var stream = connection.GetStream();
            var hello = await EnvelopeCodec.ReadAsync(stream, timeout.Token);
            Assert.True(hello!.ClientHello.SupportsPlayerEcho);
            await EnvelopeCodec.WriteAsync(stream, new Envelope { ServerHello = new ServerHello {
                ProtocolSchemaVersion = "0.1.0", ContentManifestHash = "content-hash", SessionToken = "echo-session",
                TickRateHz = 20, GameMode = GameMode.Multiplayer, SupportsChat = true, SupportsPlayerEcho = hostSupportsEcho,
            } }, timeout.Token);
            await EnvelopeCodec.WriteAsync(stream, new Envelope { Snapshot = new Snapshot { Tick = 1 } }, timeout.Token);
            if (!hostSupportsEcho) return;
            var request = (await EnvelopeCodec.ReadAsync(stream, timeout.Token))!.PlayerEcho;
            Assert.Equal((5U, false), (request.PlayerEntityId, request.Reply));
            // A stale answer is ignored, another player's request is answered on the next poll.
            await EnvelopeCodec.WriteAsync(stream, new Envelope { PlayerEcho = new PlayerEcho {
                RequestId = request.RequestId + 1, PlayerEntityId = 5, Reply = true } }, timeout.Token);
            await EnvelopeCodec.WriteAsync(stream, new Envelope { PlayerEcho = new PlayerEcho { RequestId = 77, PlayerEntityId = 6 } }, timeout.Token);
            Assert.Equal(new PlayerEcho { RequestId = 77, PlayerEntityId = 6, Reply = true },
                (await EnvelopeCodec.ReadAsync(stream, timeout.Token))!.PlayerEcho);
            await EnvelopeCodec.WriteAsync(stream, new Envelope { PlayerEcho = new PlayerEcho {
                RequestId = request.RequestId, PlayerEntityId = 5, Reply = true } }, timeout.Token);
        }, timeout.Token);

        await using var client = new AuthoritativeClient(new ClientConnectionOptions("127.0.0.1",
            ((IPEndPoint)listener.LocalEndpoint).Port, "echo-test", "0.1.0", "content-hash") {
            SnapshotPollInterval = TimeSpan.FromMinutes(1),
        });
        await client.ConnectAsync(timeout.Token);
        Assert.Equal(hostSupportsEcho, client.RequestPlayerEcho(5));
        Assert.False(client.RequestPlayerEcho(0));
        uint player = 0;
        long? latency = null;
        for (var attempt = 0; hostSupportsEcho && attempt < 200 && !client.TryReceivePlayerLatency(out player, out latency); attempt++) {
            await client.PollAsync(timeout.Token);
            await Task.Delay(10, timeout.Token);
        }
        await serverTask.WaitAsync(timeout.Token);
        if (!hostSupportsEcho) return;
        Assert.Equal(5U, player);
        Assert.InRange(latency!.Value, 0, AuthoritativeClient.PlayerEchoTimeoutMilliseconds);
        Assert.False(client.TryReceivePlayerLatency(out _, out _));
    }
}
