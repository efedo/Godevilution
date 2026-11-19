using Devilution.Client.Protocol;
using Devilution.Client.Diagnostics;
using Devilution.Client.PresentationAssets;
using Devilution.Protocol.CommandLog;
using Devilution.Protocol.V1;
using Godot;
using System.Runtime.InteropServices;
using Environment = System.Environment;

namespace Devilution.Client;

public partial class Main : Node2D
{
    private AuthoritativeClientModel model = new();
    private readonly CancellationTokenSource lifetime = new();
    private readonly AuthoritativeRouteTravel routeTravel = new();
    private readonly AuthoritativeInteractionTravel interactionTravel = new();
    private readonly Control worldFrame = new() {
        Name = "WorldArea", ClipContents = true, MouseFilter = Control.MouseFilterEnum.Ignore,
    };
    private AuthoritativeClient? client;
    private CommandLogAppender? commandLog;
    private WorldPresentation? world;
    private HudPresentation? hud;
    private readonly ScreenBrightness screenBrightness = new();
    private PresentationFeedback? feedback;
    private CharacterSetupPresentation? characterSetup;
    private ClientConnectionOptions? connectionOptions;
    private Task? connectionTask;
    private Task? pollTask;
    private Task? reconnectTask;
    private PendingConnectionError? pendingConnectionError;
    private string? selectedSpellSourceKey;
    // A spell picked in the Hero panel or with Q/E arms left click to cast it until Escape.
    private bool spellSourceArmed;
    private string? resumeTokenPath;
    private bool persistLocalSession;
    private string? localSessionWarning;
    private double bookmarkRetrySeconds;
    private ulong snapshotRevision;
    private ClientFrameEvidenceRecorder? frameEvidence;

    // Read-only copies for the scene acceptance harness; never a gameplay owner.
    internal Snapshot? ObservedSnapshot => model.Snapshot?.Clone();
    internal CommandResult? ObservedCommandResult => model.LastCommandResult?.Clone();
    internal bool ObservedCommandWasApplied => model.LastCommandWasApplied;
    internal ulong ObservedCommandIntentSequence => model.LastCommandIntentSequence;
    internal long ObservedModelGeneration => modelGeneration;
    internal int ObservedRecentEventCount => model.RecentEvents.Count;
    internal ulong ObservedRecentEventSequenceStart => model.RecentEventsStartSequence;
    internal ulong ObservedRecentEventSequenceEnd => model.RecentEventsEndSequence;
    internal ulong ObservedEventBatchCount => observedEventBatchCount;
    internal string? ObservedRecentEventKind
        => model.RecentEvents.Count == 0 ? null : model.RecentEvents[^1].EventCase.ToString();
    // Installed only for a bounded acceptance observation; normal scenes retain nothing.
    internal Action<CommandAck>? AcceptanceAcknowledgementObserver { get; set; }
    internal Action<Snapshot>? AcceptanceSnapshotObserver { get; set; }
    internal AuthoritativeServerIdentity? ObservedIdentity => client?.ServerIdentity;
    internal AuthoritativeClientTimingCaptureReport? ObservedCommandTimingReport
        => client?.CommandTimingRecorder?.CaptureReport();
    internal bool ObservedClockGatedScheduling => client?.IsClockGatedCommandScheduling == true;
    internal bool TransportConnected => client?.IsConnected == true;
    internal int ObservedPendingCommandCount => client?.PendingCommandCount ?? 0;
    // The tick the next clock-gated command would be scheduled for, for acceptance diagnostics.
    internal ulong? ObservedSuggestedCommandTick
        => client is null || model.Snapshot is not { } current ? null : client.SuggestedCommandTick(current.Tick);
    internal double? ObservedRoundTripMilliseconds => client?.RoundTripMilliseconds;
    internal Vector2? ObservedPlayerScreenPosition => world?.ScreenPositionForEntity(model.PlayerEntityId);
    internal ulong ObservedSnapshotRevision => snapshotRevision;
    internal ulong ObservedLastQueuedSequence { get; private set; }
    internal ulong ObservedLastQueuedIntentSequence { get; private set; }
    internal Command.IntentOneofCase ObservedLastQueuedIntent { get; private set; }
    internal uint ObservedLastQueuedObjectEntityId { get; private set; }
    internal bool ObservedSpellSourceArmed => spellSourceArmed;
    internal int ObservedWorldBrightness => screenBrightness.Brightness;
    internal PlayerItemReference? ObservedSelectedItemReference => hud?.SelectedItemReference?.Clone();
    internal Vector2 ObservedTileScreenPosition(int x, int y) => world!.ScreenPositionForTile(x, y);
    internal Vector2? ObservedEntityScreenPosition(uint entityId) => world?.ScreenPositionForEntity(entityId);
    internal CathedralDoorDrawObservation? ObservedCathedralDoorDrawing(uint entityId)
        => world?.ObserveCathedralDoorDrawing(entityId);
    internal PresentationPackObservation? ObservedPresentationPack => world?.ObservePresentationPack();
    internal ulong ObservedPresentationEpochResetCount => world?.PresentationEpochResetCount ?? 0;
    internal PresentationPackObservation? ObservedFeedbackPresentationPack => feedback?.ObservePresentationPack();
    internal PresentationTextureBindingObservation? ObservedPlayerTextureBinding => world?.ObserveTextureBinding("player");
    internal PresentationPlayerTextureBindingObservation? ObservedPlayerActorTextureBinding
        => world?.ObservePlayerTextureBinding(model.PlayerEntityId);
    internal IReadOnlyList<PresentationPlayerTextureBindingObservation> ObservedPlayerActorTextureBindingHistory
        => world?.ObservePlayerTextureBindingHistory(model.PlayerEntityId)
            ?? Array.Empty<PresentationPlayerTextureBindingObservation>();

    internal NativePlayerPackObservation? ObservedNativePlayerPack => world?.ObserveNativePlayerPack();
    internal NativeMonsterPackObservation? ObservedNativeMonsterPack => world?.ObserveNativeMonsterPack();
    internal IReadOnlyList<NativeMonsterDrawObservation> ObservedNativeMonsterDrawing
        => world?.ObserveNativeMonsterDrawing() ?? Array.Empty<NativeMonsterDrawObservation>();
    internal NativeObjectPackObservation? ObservedNativeObjectPack => world?.ObserveNativeObjectPack();
    internal IReadOnlyList<NativeObjectDrawObservation> ObservedNativeObjectDrawing
        => world?.ObserveNativeObjectDrawing() ?? Array.Empty<NativeObjectDrawObservation>();
    internal NativeTownerPackObservation? ObservedNativeTownerPack => world?.ObserveNativeTownerPack();
    internal IReadOnlyList<NativeTownerDrawObservation> ObservedNativeTownerDrawing
        => world?.ObserveNativeTownerDrawing() ?? Array.Empty<NativeTownerDrawObservation>();
    internal NativeScenePackObservation? ObservedNativeScenePack => world?.ObserveNativeScenePack();
    internal NativeSceneDrawingObservation? ObservedNativeSceneDrawing => world?.ObserveNativeSceneDrawing();
    internal bool ObservedNativeScenePointerRoundTrip
    {
        get {
            var player = ObservedSnapshot?.Players.FirstOrDefault();
            return world is not null && player is not null
                && world.ScreenToTile(world.ScreenPositionForTile(player.PositionX, player.PositionY))
                    == new Vector2I(player.PositionX, player.PositionY);
        }
    }
    internal NativePlayerDrawObservation? ObservedNativePlayerDrawing
        => world?.ObserveNativePlayerDrawing(model.PlayerEntityId);
    /** The latest native draw of any listed player, such as a multiplayer peer. */
    internal NativePlayerDrawObservation? ObservedNativePlayerDrawingFor(uint entityId)
        => world?.ObserveNativePlayerDrawing(entityId);
    internal IReadOnlyList<NativePlayerDrawObservation> ObservedNativePlayerDrawingHistory
        => world?.ObserveNativePlayerDrawingHistory(model.PlayerEntityId)
            ?? Array.Empty<NativePlayerDrawObservation>();

    internal string? ClientFrameEvidencePath => frameEvidence?.EvidenceFilePath;

    /** Starts an explicitly requested bounded capture; participant count is caller-supplied. */
    internal bool StartPerformanceRecording(int participantCount, double warmupSeconds, bool environmentWarmup = false)
    {
        if (frameEvidence is not null
            || participantCount is < 1 or > 64
            || !double.IsFinite(warmupSeconds)
            || warmupSeconds < 0)
            return false;
        if (!ClientFrameEvidenceRecorder.IsRequested)
            return false;

        var imageDirectory = Environment.GetEnvironmentVariable(
            "GODEVILUTION_CLIENT_ASSEMBLY_IMAGE_DIRECTORY");
        if (string.IsNullOrWhiteSpace(imageDirectory)
            || !Path.IsPathFullyQualified(imageDirectory)
            || !Directory.Exists(imageDirectory))
            return false;

        var snapshot = model.Snapshot;
        var serverIdentity = client?.ServerIdentity;
        // Normal captures include the menu. Authority evidence remains incomplete until a real admission.
        if (!(environmentWarmup && normalFrameCaptureRequested)
            && (snapshot is null || serverIdentity is null || snapshot.ParticipantCount != participantCount))
            return false;

        var options = connectionOptions ?? ClientConnectionOptions.FromEnvironment();
        var viewport = GetViewport().GetVisibleRect().Size;
        var displayServer = DisplayServer.GetName();
        var vsyncMode = DisplayServer.WindowGetVsyncMode(0).ToString();
        var metadata = new ClientFrameEvidenceMetadata(
            options.ClientBuildId,
            options.ProtocolSchemaVersion,
            options.ContentManifestHash,
            options.RulesetIdentityHash,
            RenderingServer.GetCurrentRenderingMethod(),
            RenderingServer.GetVideoAdapterName(),
            FormattableString.Invariant($"{viewport.X:0}x{viewport.Y:0}"),
            !string.Equals(vsyncMode, "Disabled", StringComparison.Ordinal),
            Engine.GetMaxFps(),
            string.Equals(displayServer, "headless", StringComparison.OrdinalIgnoreCase)
                || OS.HasFeature("headless"),
            GetGodotEngineVersion(),
            participantCount,
            RenderingServer.GetCurrentRenderingDriverName(),
            displayServer,
            OS.GetName(),
            OS.GetVersion(),
            GetOperatingSystemFeatures(),
            vsyncMode,
            RuntimeInformation.FrameworkDescription,
            RuntimeInformation.OSDescription,
            RuntimeInformation.ProcessArchitecture.ToString(),
            GetBuildConfiguration(),
            FormatWindowPosition(DisplayServer.WindowGetPosition(0)),
            DisplayServer.WindowGetMode(0).ToString(),
            DisplayServer.WindowCanDraw(0),
            DisplayServer.WindowIsFocused(0),
            ClientRuntimeAssemblyProvenance.CaptureStagedImages([
                new ClientRuntimeAssemblyImageInput("client", typeof(Main).Assembly,
                    Path.Combine(imageDirectory, "Devilution.Client.dll")),
                new ClientRuntimeAssemblyImageInput("client-protocol", typeof(AuthoritativeClient).Assembly,
                    Path.Combine(imageDirectory, "Devilution.Client.Protocol.dll")),
            ]));
        frameEvidence = ClientFrameEvidenceRecorder.TryStartFromEnvironment(
            metadata,
            environmentWarmup ? null : warmupSeconds);
        if (frameEvidence is { } recorder) {
            if (serverIdentity is not null) recorder.ObserveServerIdentity(serverIdentity);
            if (snapshot is not null) recorder.ObserveParticipantCount(snapshot.ParticipantCount);
        }
        return frameEvidence is not null;
    }

    /** Stops the capture with an explicit workload result; application exit is never successful. */
    internal bool StopPerformanceRecording(bool workloadPassed)
        => frameEvidence?.Stop(
            workloadPassed ? "workload-complete" : "workload-failed",
            workloadPassed) == true;

    private static string? GetGodotEngineVersion()
    {
        var versionInfo = Engine.GetVersionInfo();
        return versionInfo.ContainsKey("string")
            ? versionInfo["string"].AsString()
            : null;
    }

    private static string GetOperatingSystemFeatures()
    {
        var candidates = new[] {
            "headless", "server", "editor", "movie", "web", "mobile", "desktop",
            "pc", "linux", "windows", "macos", "x11", "wayland",
        };
        return string.Join(",", candidates.Where(OS.HasFeature));
    }

    private static string GetBuildConfiguration()
    {
#if DEBUG
        return "Debug";
#else
        return "Release";
#endif
    }

    private static string FormatWindowPosition(Vector2I position)
        => FormattableString.Invariant($"{position.X},{position.Y}");

    public override void _Ready()
    {
        nativeArtLease = LeaseNativeArt();
        GetWindow().MinSize = new Vector2I(960, 600);
        var playerSlot = Environment.GetEnvironmentVariable("GODEVILUTION_LOCAL_PLAYER");
        if (int.TryParse(playerSlot, out var playerNumber)
            && playerNumber is >= 1 and <= 4)
            GetWindow().Title = $"Godevilution - Player {playerNumber}";
        if (int.TryParse(Environment.GetEnvironmentVariable("GODEVILUTION_QUIT_AFTER_SECONDS"), out var quitSeconds)
            && quitSeconds is > 0 and <= 3600)
            GetTree().CreateTimer(quitSeconds).Timeout += () => GetTree().Quit();
        world = new WorldPresentation();
        AddChild(worldFrame);
        worldFrame.AddChild(world);
        hud = new HudPresentation();
        AddChild(hud);
        WireNativeHudCommands(hud);
        AddChild(screenBrightness);
        LoadClientOptions();
        InstallNativeAudio();
        InstallOptionsPanel(hud);
        hud.InterfaceCue += PlayInterfaceCue;
        feedback = new PresentationFeedback();
        AddChild(feedback);
        characterSetup = new CharacterSetupPresentation { Name = "CharacterSetup" };
        AddChild(characterSetup);
        characterSetup.Submitted += (classId, name, host, port, resumeToken) => {
            if (connectionOptions is not null)
                StartConnection(connectionOptions with {
                    Host = host,
                    Port = port,
                    ResumeToken = resumeToken,
                    RequestedCharacterClassId = string.IsNullOrEmpty(resumeToken) ? classId : null,
                    RequestedCharacterName = string.IsNullOrEmpty(resumeToken) ? name : null,
                });
        };
        InstallSessionMenus();
        hud.ReturnToSessionMenuRequested += OnHudSessionMenu;
        hud.OpenStoreRequested += storeId => QueueIfConnected(new Command { OpenStoreRequested = new OpenStoreRequested { StoreId = storeId } });
        hud.CloseStoreRequested += () => QueueIfConnected(new Command { CloseStoreRequested = new CloseStoreRequested() });
        hud.RestartTownRequested += () => ConfirmTownRestart();
        hud.OpenStashRequested += () => QueueIfConnected(new Command { OpenStashRequested = new OpenStashRequested() });
        hud.CloseStashRequested += () => QueueIfConnected(new Command { CloseStashRequested = new CloseStashRequested() });
        hud.DepositStashGoldRequested += amount => QueueIfConnected(new Command {
            DepositStashGoldRequested = new DepositStashGoldRequested { Amount = amount },
        });
        hud.WithdrawStashGoldRequested += amount => QueueIfConnected(new Command {
            WithdrawStashGoldRequested = new WithdrawStashGoldRequested { Amount = amount },
        });
        hud.PurchaseRequested += (storeId, storeSlot) => QueueIfConnected(new Command { PurchaseRequested = new PurchaseRequested { StoreId = storeId, StoreSlot = storeSlot } });
        hud.SellItemRequested += item => QueueIfConnected(new Command {
            SellItemRequested = new SellItemRequested {
                InventoryIndex = item.Location == PlayerItemLocation.Inventory ? item.Slot : 0,
                Item = item,
            },
        });
        hud.RepairItemRequested += item => QueueIfConnected(new Command {
            RepairItemRequested = new RepairItemRequested {
                InventoryIndex = item.Location == PlayerItemLocation.Inventory ? item.Slot : 0,
                Item = item,
                Source = ResolveItemServiceSource(PlayerAbilityKind.Repair),
            },
        });
        hud.RechargeItemRequested += item => QueueIfConnected(new Command {
            RechargeItemRequested = new RechargeItemRequested {
                InventoryIndex = item.Location == PlayerItemLocation.Inventory ? item.Slot : 0,
                Item = item,
                Source = ResolveItemServiceSource(PlayerAbilityKind.Recharge),
            },
        });
        hud.IdentifyItemRequested += item => {
            var source = ResolveItemServiceSource(PlayerAbilityKind.Identify);
            var scroll = source == ItemServiceSourceKind.ConsumableItem ? ResolveIdentifyScrollReference() : null;
            QueueIdentify(item, source, scroll);
        };
        hud.ReadBookRequested += item => QueueIfConnected(new Command {
            ReadBookRequested = new ReadBookRequested {
                Item = item,
            },
        });
        hud.UseConsumableRequested += item => QueueIfConnected(new Command {
            UseConsumableRequested = new UseConsumableRequested {
                Item = item,
            },
        });
        hud.ApplyOilRequested += (item, target) => QueueIfConnected(new Command {
            UseConsumableRequested = new UseConsumableRequested {
                Item = item,
                TargetItem = target,
            },
        });
        hud.DisarmTrapRequested += entityId => QueueIfConnected(new Command {
            DisarmTrapRequested = new DisarmTrapRequested { ObjectEntityId = entityId },
        });
        hud.MoveInventoryItemRequested += (inventoryIndex, targetCell) => QueueIfConnected(new Command {
            MoveInventoryItemRequested = new MoveInventoryItemRequested {
                InventoryIndex = inventoryIndex,
                TargetCell = targetCell,
                Item = ResolveInventoryItemReference(inventoryIndex),
            },
        });
        hud.MoveItemRequested += (item, destination) => QueueIfConnected(new Command {
            MoveItemRequested = new MoveItemRequested {
                Item = item,
                Destination = destination,
            },
        });
        hud.AllocateAttributeRequested += attribute => QueueIfConnected(new Command {
            AllocateAttributeRequested = new AllocateAttributeRequested {
                Attribute = attribute,
                Amount = 1,
            },
        });
        hud.OperateObjectRequested += entityId => QueueIfConnected(new Command { OperateObjectRequested = new OperateObjectRequested { ObjectEntityId = entityId } });
        hud.AdvanceQuestRequested += questId => QueueIfConnected(new Command { AdvanceQuestRequested = new AdvanceQuestRequested { QuestId = questId } });
        hud.QuestTownerInteractionRequested += (questId, townerId) => QueueIfConnected(new Command {
            TurnInQuestRequested = new TurnInQuestRequested {
                QuestId = questId,
                TownerId = townerId,
            },
        });
        hud.RefillManaRequested += () => QueueIfConnected(new Command { RefillManaRequested = new RefillManaRequested() });
        hud.DropHeldItemRequested += DropHeldItemAtPlayer;
        // Session return replaces the model; resolve it when the button is used.
        hud.ClearEventsRequested += () => model.ClearRecentEvents();
        hud.SpellSourceSelected += SelectSpellSource;
        hud.TravelRequested += SelectTravelRoute;
        hud.CancelTravelRequested += () => CancelTravel();
        hud.DestinationRequested += destination => {
            CancelTravel("Travel cancelled by a new destination.");
            var interaction = destination.CreateInteraction();
            if (AuthoritativeWorldDestinationSelector.IsPresent(model.Snapshot, destination.X, destination.Y, interaction))
                QueueInteractionAfterMove(new Vector2I(destination.X, destination.Y), interaction);
        };
        connectionOptions = ClientConnectionOptions.FromEnvironment();
        resumeTokenPath = Environment.GetEnvironmentVariable("DEVILUTION_RESUME_TOKEN_PATH");
        if (connectionOptions.ResumeToken.Length > 0
            || (connectionOptions.RequestedCharacterClassId.HasValue
                && !string.IsNullOrWhiteSpace(connectionOptions.RequestedCharacterName))) {
            StartConnection(connectionOptions);
        } else {
            var defaults = connectionOptions;
            string? bookmarkError = null;
            if (!string.IsNullOrWhiteSpace(resumeTokenPath)) {
                try {
                    defaults = defaults with {
                        ResumeToken = LocalSessionBookmark.Read(resumeTokenPath) ?? string.Empty,
                    };
                } catch (Exception exception) when (exception is IOException or InvalidDataException or UnauthorizedAccessException) {
                    bookmarkError = $"Could not read local resume bookmark: {exception.Message}";
                }
            }
            ShowSessionEntry(defaults, bookmarkError);
            hud.SetStatus("Choose a character to connect to the authoritative server.");
        }
    }

    private void StartConnection(ClientConnectionOptions options)
    {
        if (client is not null || sessionTransition)
            return;
        characterSetup?.HideSetup();
        menuFlow.CloseGameMenu();
        sessionMenus?.Hide();
        if (hud is not null)
            hud.Visible = true;
        sessionStatusOverride = null;
        if (menuConfirmedTokenOptions is null
            || !string.Equals(menuConfirmedTokenOptions.Host, options.Host, StringComparison.Ordinal)
            || menuConfirmedTokenOptions.Port != options.Port
            || !string.Equals(menuConfirmedSessionToken, options.ResumeToken, StringComparison.Ordinal)) {
            menuConfirmedSessionToken = null;
            menuConfirmedTokenOptions = null;
        }
        connectionLifetime?.Dispose();
        connectionLifetime = CancellationTokenSource.CreateLinkedTokenSource(lifetime.Token);
        var generation = ++sessionGeneration;
        // An edited remote endpoint must not replace the local host's bookmark.
        persistLocalSession = activeMenuHero is null && connectionOptions is not null
            && SessionLifecyclePolicy.ShouldPersistLocalBookmark(
                connectionOptions, options, resumeTokenPath);
        var newClient = new AuthoritativeClient(options with { UseSnapshotReferences = true, UseLevelScopedIdleReferences = true, UseLevelScopedSnapshots = true }) {
            AllocationMetrics = ClientFrameEvidenceRecorder.IsRequested ? new ClientTransportAllocationMetrics() : null,
            CommandTimingRecorder = Environment.GetEnvironmentVariable("GODEVILUTION_COMMAND_TIMING_TRACE") == "1"
                ? new AuthoritativeClientCommandTimingRecorder()
                : null,
            CommandLog = commandLog ??= CreateCommandLog(),
        };
        ApplyDesiredGameSpeed(newClient);
        client = newClient;
        activeConnectionOptions = options;
        connectionTask = ConnectAsync(newClient, generation, connectionLifetime.Token);
        hud?.SetStatus("Connecting to authoritative server...");
    }

    /** One log per client process in Debug builds; a failure only leaves the run unlogged. */
    private static CommandLogAppender? CreateCommandLog()
    {
#if DEBUG
        try {
            var directory = Environment.GetEnvironmentVariable("GODEVILUTION_CLIENT_COMMAND_LOG_DIRECTORY")
                ?? ProjectSettings.GlobalizePath("user://command-logs");
            Directory.CreateDirectory(directory);
            var path = Path.Combine(directory, $"client-{DateTime.UtcNow:yyyyMMdd-HHmmss}-{Environment.ProcessId}.cmdlog");
            return new CommandLogAppender(path, failure => GD.PushWarning($"Command log stopped: {failure.Message}"));
        } catch (Exception failure) when (failure is IOException or UnauthorizedAccessException) {
            GD.PushWarning($"Command log unavailable: {failure.Message}");
        }
#endif
        return null;
    }

    public override void _Process(double delta)
    {
        var processStarted = FrameCostTimestamp();
        BeginFrameCostFrame();
        if (processStarted == 0) processStarted = FrameCostTimestamp();
        var evidenceFrameTimestamp = frameEvidence is null
            ? 0
            : ClientFrameEvidenceRecorder.GetTimestamp();
        var evidenceSceneStartTimestamp = evidenceFrameTimestamp;
        try {
            ProcessFrame(delta);
            ApplyNativeWorldAudio();
            UpdateOptions(delta);
        } finally {
            var evidenceSceneEndTimestamp = frameEvidence is null
                ? 0
                : ClientFrameEvidenceRecorder.GetTimestamp();
            if (frameEvidence is { } evidence && evidenceFrameTimestamp != 0) {
                if (client?.ServerIdentity is { } identity)
                    evidence.ObserveServerIdentity(identity);
                if (model.Snapshot is { } snapshot)
                    evidence.ObserveParticipantCount(snapshot.ParticipantCount);
                RecordFrameCosts(evidence, evidenceSceneEndTimestamp);
                evidence.RecordFrame(
                    evidenceFrameTimestamp,
                    evidenceSceneStartTimestamp,
                    evidenceSceneEndTimestamp);
                // Include capture/recording overhead in the full callback measurement too.
                evidence.RecordProcessCost(evidenceSceneEndTimestamp, FrameCostElapsed(processStarted));
            }
        }
    }

    private static void ReportConnectionRecoveryFailure(Exception failure)
        => GD.PushWarning($"Authoritative connection recovery: {failure}");

    private void ProcessFrame(double delta)
    {
        if (localSessionWarning is not null && client?.IsConnected == true) {
            bookmarkRetrySeconds += delta;
            if (bookmarkRetrySeconds >= 5) {
                bookmarkRetrySeconds = 0;
                if (client is { } activeClient)
                    PersistLocalBookmark(activeClient, sessionGeneration);
            }
        }
        if (client is not null && !sessionTransition) {
            var activeClient = client;
            var activeGeneration = sessionGeneration;
            if (Interlocked.Exchange(ref pendingConnectionError, null) is { } connectionError
                && ReferenceEquals(activeClient, connectionError.Client)
                && SessionLifecyclePolicy.IsCurrentGeneration(activeGeneration, connectionError.Generation)) {
                if (ReturnAfterMenuConnectFailure(connectionError.Detail)) return;
                model.Apply(new AuthoritativeClientMessage(Error: new ProtocolError {
                    Code = ProtocolErrorCode.NotAuthenticated,
                    Detail = connectionError.Detail,
                }));
            }

            var admittedBatch = ApplyAuthoritativeBatch(activeClient, activeClient.DrainMessages());
            if (CompleteFailedAdmissionRecovery()) {
                UpdateNativeAudioScene();
                return;
            }
            if (!admittedBatch) {
                if (activeClient.RequiresCompleteSnapshotAdmission) StartReconnect(force: true);
                UpdateNativeAudioScene();
                return;
            }

            if (activeClient.PendingCommandCount == 0
                && string.Equals(
                    sessionStatusOverride,
                    SessionLifecyclePolicy.PendingCommandsReturnMessage,
                    StringComparison.Ordinal))
                sessionStatusOverride = null;

            if (pollTask is { IsCompleted: true }) {
                var pollFailed = pollTask.IsFaulted;
                if (pollTask.Exception is { } failure) ReportConnectionRecoveryFailure(failure.GetBaseException());
                pollTask = null;
                if (pollFailed)
                    StartReconnect(force: true);
            }

            if (NeedsTransportReconnect(activeClient, connectionTask, reconnectTask)) {
                GD.PushWarning($"Authoritative transport closed at snapshot tick {model.Snapshot?.Tick}: "
                    + (model.LastError ?? "The peer closed the stream without an error.") + " Reconnecting.");
                StartReconnect(force: false);
            } else if (activeClient.RequiresCompleteSnapshotAdmission && (reconnectTask?.IsCompleted ?? true))
                StartReconnect(force: false);
        }

        UpdateNativeAudioScene();
        RestoreGameMenuPauseAfterReconnect();
        ReportGameSpeed();
        if (!SessionMenuBlocksGameInput) {
            DriveHeldEntityAttack();
            TrySubmitPendingWorldInteraction();
            UpdateHeldWalk(delta);
            if (routeTravel.Next(model.Snapshot, model.LastCommandResult,
                    client?.IsConnected == true, client?.PendingCommandCount ?? 0) is { } routeStep) {
                var sequence = Queue(routeStep, automaticInput: true);
                routeTravel.Submitted(sequence, model.Snapshot!.Players.First());
            }
        }
        // Collect held/click input before dispatch and before this frame's visual prediction.
        if (client is { IsConnected: true } dispatchClient && pollTask is null
            && (reconnectTask is null || reconnectTask.IsCompleted))
            pollTask = dispatchClient.PollAsync(connectionLifetime?.Token ?? lifetime.Token);

        var layoutStarted = FrameCostTimestamp();
        var layoutAllocationStart = FrameCostAllocation();
        hud?.UpdateLayout();
        hudMilliseconds += FrameCostElapsed(layoutStarted);
        hudAllocated += FrameCostAllocationSince(layoutAllocationStart);
        if (hud is not null) {
            if (worldFrame.Position != hud.PlayArea.Position) worldFrame.Position = hud.PlayArea.Position;
            if (worldFrame.Size != hud.PlayArea.Size) worldFrame.Size = hud.PlayArea.Size;
        }
        var worldStarted = FrameCostTimestamp();
        var worldAllocationStart = FrameCostAllocation();
        world?.SetNativePlayerContentIdentity(AdmittedNativeContentManifestHash);
        world?.ApplyAccepted(
            model.Snapshot,
            acceptedSnapshotContentRevision: model.AcceptedSnapshotContentRevision,
            acceptedSnapshotRevision: model.AcceptedSnapshotRevision,
            delta: client?.SessionPaused == true ? 0 : delta,
            predicted: model.LocalMovementTarget,
            serverTickRateHz: client?.ServerTickRateHz ?? AuthoritativePresentationClock.DefaultTickRateHz,
            transportConnected: client?.IsConnected == true);
        worldMilliseconds += FrameCostElapsed(worldStarted);
        worldAllocated += FrameCostAllocationSince(worldAllocationStart);
        var hudStarted = FrameCostTimestamp();
        var hudAllocationStart = FrameCostAllocation();
        hud?.SetTravelStatus(routeTravel.Active || interactionTravel.Active,
            interactionTravel.Active
                ? $"Approaching ({interactionTravel.Target.X}, {interactionTravel.Target.Y}) — server-controlled"
                : routeTravel.Status);
        var spellSources = frameSpellSources.GetSources(model.Snapshot);
        var selectedSpell = AuthoritativeSpellSourceSelector.Select(
            spellSources,
            selectedSpellSourceKey);
        selectedSpellSourceKey = selectedSpell?.Key;
        hud?.SetSpellSources(spellSources, selectedSpellSourceKey);
        hud?.Apply(model, client, connectionTask, world?.ActiveNativeDungeonPalette);
        hud?.SetSessionWarning(localSessionWarning);
        UpdateNativeHudFrame(selectedSpell);
        if (sessionStatusOverride is not null)
            hud?.SetStatus(sessionStatusOverride);
        hudMilliseconds += FrameCostElapsed(hudStarted);
        hudAllocated += FrameCostAllocationSince(hudAllocationStart);
    }

    private bool RequestTownRestart()
    {
        if (client?.IsConnected != true
            || !AuthoritativeDeathRecoveryRules.CanRequestTownRestart(model.Snapshot?.Players.FirstOrDefault()))
            return false;
        routeTravel.Cancel();
        interactionTravel.Cancel();
        Queue(new Command { RestartTownRequested = new RestartTownRequested() });
        return true;
    }

    public override void _UnhandledInput(InputEvent @event)
    {
        var inputStarted = FrameCostTimestamp();
        var inputAllocation = FrameCostAllocation();
        try { HandleUnhandledInput(@event); } finally {
            inputMilliseconds += FrameCostElapsed(inputStarted);
            inputAllocated += FrameCostAllocationSince(inputAllocation);
        }
    }

    private void HandleUnhandledInput(InputEvent @event)
    {
        if (OptionsOpen) {
            if (@event is InputEventKey { Keycode: Key.Escape, Pressed: true, Echo: false }) {
                optionsPanel!.Hide();
                PlayInterfaceCue(NativeInterfaceCue.Back);
            }
            GetViewport().SetInputAsHandled();
            return;
        }
        if (SessionMenuBlocksGameInput || sessionMenus?.Visible == true) {
            if (@event is InputEventKey { Keycode: Key.Escape, Pressed: true, Echo: false }
                && sessionMenus is { Visible: true, Confirming: false })
                BackFromSessionMenu();
            GetViewport().SetInputAsHandled();
            return;
        }
        if (@event is InputEventKey toggle && toggle.Pressed && !toggle.Echo) {
            if (toggle.Keycode == Key.F3) {
                hud?.ToggleDiagnostics();
                GetViewport().SetInputAsHandled();
                return;
            }
            if (toggle.Keycode == Key.F4) {
                hud?.ToggleHighContrast();
                GetViewport().SetInputAsHandled();
                return;
            }
            if (toggle.Keycode == Key.G) {
                AdjustBrightness(toggle.ShiftPressed ? -1 : 1);
                GetViewport().SetInputAsHandled();
                return;
            }
            if (IsGameSpeedKey(toggle.Keycode, out var speedDirection)) {
                if (hud?.TryZoomNativeAutomapKey(toggle, speedDirection) != true) AdjustGameSpeed(speedDirection);
                GetViewport().SetInputAsHandled();
                return;
            }
        }

        if (@event is InputEventKey key && key.Pressed && !key.Echo && client?.IsConnected == true) {
            if (key.Keycode == Key.Escape && (routeTravel.Active || interactionTravel.Active)) {
                CancelTravel();
                GetViewport().SetInputAsHandled();
                return;
            }
            if (key.Keycode == Key.Escape && ConfirmTownRestart()) {
                GetViewport().SetInputAsHandled();
                return;
            }
            if (key.Keycode == Key.Escape && spellSourceArmed) {
                spellSourceArmed = false;
                hud?.SetStatus("Left click walks again; right click casts the readied spell.");
                GetViewport().SetInputAsHandled();
                return;
            }
            if (hud?.HandleNativeHudKey(key) == true) {
                GetViewport().SetInputAsHandled();
                return;
            }
            if (key.Keycode == Key.Escape && sessionMenus is not null) {
                OpenGameMenu();
                GetViewport().SetInputAsHandled();
                return;
            }
            // Arrows step one grid axis; WASD walk screen-relative and keep walking while held.
            var direction = key.Keycode switch {
                Key.Up => Vector2I.Up,
                Key.Down => Vector2I.Down,
                Key.Left => Vector2I.Left,
                Key.Right => Vector2I.Right,
                Key.W or Key.A or Key.S or Key.D => HeldScreenWalkDirection(key.Keycode),
                _ => Vector2I.Zero,
            };
            if (direction != Vector2I.Zero) {
                if (key.Keycode is Key.W or Key.A or Key.S or Key.D && client?.SupportsTargetCellPathing == true
                    && model.Snapshot?.Players.FirstOrDefault() is { } walker) {
                    var reserved = AuthoritativePlayerPositionProjection.Resolve(walker);
                    var target = new Vector2I(reserved.X + direction.X, reserved.Y + direction.Y);
                    lastHeldWalkTarget = target;
                    heldWalkCadence.Submitted(reserved);
                    QueueMoveTo(target);
                } else {
                    Queue(new Command { MoveRequested = new MoveRequested { DirectionX = direction.X, DirectionY = direction.Y } }, direction);
                }
            }

            if (key.Keycode == Key.O)
                Queue(new Command { OpenStoreRequested = new OpenStoreRequested { StoreId = 1 } });
            if (key.Keycode == Key.P)
                Queue(new Command { PurchaseRequested = new PurchaseRequested { StoreId = 1, StoreSlot = 0 } });
            if (key.Keycode == Key.M)
                Queue(AuthoritativeWitchStore.OpenCommand());
            if (key.Keycode == Key.R)
                QueueIfConnected(new Command { RefillManaRequested = new RefillManaRequested() });
            if (key.Keycode == Key.X)
                DropHeldItemAtPlayer();
            if (key.Keycode == Key.F)
                RequestFriendlyModeToggle();
            if (key.Keycode is Key.Q or Key.E)
                CycleSpellSource(key.Keycode == Key.E ? 1 : -1);
        }

        if (@event is InputEventMouseButton mouse && mouse.Pressed && client?.IsConnected == true) {
            if (!IsWorldPointer(mouse.Position))
                return;
            // Native qtext consumes a world click before it can move or cast.
            if ((mouse.ButtonIndex is MouseButton.Left or MouseButton.Right)
                && hud?.TryDismissNativeDialogue() == true) {
                GetViewport().SetInputAsHandled();
                return;
            }
            if (hud?.HandleNativeMapWheel(mouse) == true) {
                GetViewport().SetInputAsHandled();
                return;
            }
            if ((mouse.ButtonIndex is MouseButton.Left or MouseButton.Right) && hud?.NativeIdentifyAiming == true) {
                hud.ClearItemSelection();
                GetViewport().SetInputAsHandled();
                return;
            }
            CancelTravel("Travel cancelled by manual input.");
            var target = world?.ScreenToTile(mouse.Position) ?? Vector2I.Zero;
            world?.SetTargetPreview(target);

            if (mouse.ButtonIndex == MouseButton.Right) {
                heldEntityAttack.Reset();
                if (world?.CombatTargetEntityIdAt(target) is { } targetEntityId) {
                    var activeClient = client!;
                    var viewport = GetViewport();
                    var capturedByGui = IsHeldEntityAttackGuiCaptured(viewport);
                    var attackPlayer = model.Snapshot?.Players.FirstOrDefault();
                    var canRepeat = activeClient.SupportsQueuedRangedAttacks
                        && activeClient.PendingCommandCount == 0
                        && !capturedByGui
                        && attackPlayer is { Life: > 0, ActiveStoreId: 0, StashOpen: false };
                    var beforeClick = model.Snapshot is { } currentSnapshot
                        ? ObserveHeldEntityAttackState(activeClient, currentSnapshot) with { RightButtonHeld = true }
                        : default;
                    var sequence = Queue(new Command {
                        AttackRequested = new AttackRequested {
                            TargetEntityId = targetEntityId,
                        },
                    });
                    if (canRepeat && beforeClick.PlayerEntityId != 0) {
                        EnsureHeldEntityAttackFocusMonitor();
                        heldEntityAttack.Begin(
                            beforeClick.SessionGeneration,
                            beforeClick.ConnectionAttemptEpoch,
                            sequence,
                            targetEntityId,
                            beforeClick);
                    }
                } else if (CreateCastRequest(target) is { } readiedCast) {
                    // Native right click casts the readied spell where no monster stands.
                    Queue(new Command { CastRequested = readiedCast });
                } else {
                    hud?.SetStatus("No authoritative combat target at that tile.");
                }
                GetViewport().SetInputAsHandled();
                return;
            }

            if (mouse.ButtonIndex != MouseButton.Left)
                return;

            if (mouse.CtrlPressed) {
                QueueMoveTo(target);
                BeginHeldMouseWalk(target);
                GetViewport().SetInputAsHandled();
                return;
            }
            var player = model.Snapshot?.Players.FirstOrDefault();
            if (player?.HeldItem is not null) {
                Queue(new Command {
                    DropHeldItemRequested = new DropHeldItemRequested {
                        TargetX = target.X,
                        TargetY = target.Y,
                    },
                });
                GetViewport().SetInputAsHandled();
                return;
            }
            if (hud?.NativeOwnedItemTargeting == true) {
                GetViewport().SetInputAsHandled();
                return;
            }
            if (player is not null
                && hud?.SelectedItemReference is { } selectedItem
                && AuthoritativeItemDropRules.IsCarriedItem(player, selectedItem)) {
                Queue(new Command {
                    DropItemRequested = new DropItemRequested {
                        Item = selectedItem.Clone(),
                        TargetX = target.X,
                        TargetY = target.Y,
                    },
                });
                hud.ClearItemSelection();
                GetViewport().SetInputAsHandled();
                return;
            }
            var selectedSpellSource = AuthoritativeSpellSourceSelector.Select(
                AuthoritativeSpellSourceSelector.GetSources(model.Snapshot),
                selectedSpellSourceKey);
            if (spellSourceArmed && selectedSpellSource?.TargetingKind == SpellTargetingKind.WorldEntity
                && AuthoritativeTargetSelector.SelectWorldEntityTarget(
                    model.Snapshot,
                    player?.EntityId ?? 0,
                    target.X,
                    target.Y) is { } worldTargetEntityId) {
                Queue(new Command {
                    CastRequested = CreateCastRequest(
                        target,
                        selectedSpellSource,
                        worldTargetEntityId),
                });
                GetViewport().SetInputAsHandled();
                return;
            }
            var click = NativeHudInput.WorldClick(!spellSourceArmed ? hud?.NativeGroundItemAt(mouse.Position) : null,
                () => ResolveNativeWorldClickTile(mouse.Position, target),
                tile => world?.WorldItemEntityIdAt(new Vector2I(tile.X, tile.Y)));
            target = new Vector2I(click.Tile.X, click.Tile.Y);
            world?.SetTargetPreview(target);
            if (click.Pickup is { } itemEntityId) {
                QueueInteractionAfterMove(target, new Command {
                    PickupWorldItemRequested = new PickupWorldItemRequested {
                        ItemEntityId = itemEntityId,
                    },
                });
                GetViewport().SetInputAsHandled();
                return;
            }
            if (world?.PortalEntityIdAt(target) is { } portalEntityId) {
                var portal = model.Snapshot?.Portals.FirstOrDefault(
                    candidate => candidate.PortalId == portalEntityId);
                if (portal is null) {
                    GetViewport().SetInputAsHandled();
                    return;
                }
                QueueInteractionAfterMove(target, new Command {
                    UsePortalRequested = new UsePortalRequested {
                        PortalId = portalEntityId,
                    },
                });
                GetViewport().SetInputAsHandled();
                return;
            }
            if (world?.ObjectEntityIdAt(target) is { } objectEntityId) {
                var worldObject = model.Snapshot?.Objects.FirstOrDefault(
                    @object => @object.EntityId == objectEntityId);
                var playerAbility = model.Snapshot?.Players.FirstOrDefault()?.AbilityKind;
                if (worldObject?.TrapArmed == true && playerAbility != PlayerAbilityKind.TrapDisarm) {
                    hud?.SetStatus("This trap requires the Trap Disarm ability.");
                } else if (worldObject?.TrapArmed == true) {
                    QueueInteractionAfterMove(target, new Command {
                        DisarmTrapRequested = new DisarmTrapRequested {
                            ObjectEntityId = objectEntityId,
                        },
                    });
                } else {
                    QueueInteractionAfterMove(target, new Command {
                        OperateObjectRequested = new OperateObjectRequested {
                            ObjectEntityId = objectEntityId,
                        },
                    });
                }
                GetViewport().SetInputAsHandled();
                return;
            }
            if (AuthoritativeMonsterDialogueSelector.Select(
                    model.Snapshot,
                    player?.EntityId ?? 0,
                    target.X,
                    target.Y) is { } monsterDialogue) {
                QueueInteractionAfterMove(target, new Command {
                    TalkToQuestRequested = new TalkToQuestRequested {
                        QuestId = monsterDialogue.QuestId,
                        TargetEntityId = monsterDialogue.MonsterEntityId,
                    },
                });
                GetViewport().SetInputAsHandled();
                return;
            }
            if (model.QuestTownerInteractionAt(target.X, target.Y) is { } interaction) {
                QueueInteractionAfterMove(target, new Command {
                    TurnInQuestRequested = new TurnInQuestRequested {
                        QuestId = interaction.QuestId,
                        TownerId = checked((uint)interaction.TownerId),
                    },
                });
                GetViewport().SetInputAsHandled();
                return;
            }
            if (model.TownerGreetingAt(target.X, target.Y) is { } greeting) {
                QueueInteractionAfterMove(target, new Command {
                    TalkToTownerRequested = new TalkToTownerRequested {
                        TownerId = checked((uint)greeting.TownerId),
                    },
                });
                GetViewport().SetInputAsHandled();
                return;
            }
            if (model.WarpTriggerAt(target.X, target.Y) is { } warp) {
                if (!warp.Available) {
                    hud?.SetStatus("That route is not currently available.");
                } else {
                    Queue(new Command {
                        MoveRequested = new MoveRequested {
                            TargetCell = true,
                            TargetX = target.X,
                            TargetY = target.Y,
                        },
                    });
                }
                GetViewport().SetInputAsHandled();
                return;
            }
            var cast = spellSourceArmed ? CreateCastRequest(target) : null;
            if (cast is not null) {
                Queue(new Command { CastRequested = cast });
            } else if (world?.CombatTargetEntityIdAt(target) is { } meleeTargetEntityId) {
                // Native left click on a monster attacks it.
                heldEntityAttack.Reset();
                Queue(new Command { AttackRequested = new AttackRequested { TargetEntityId = meleeTargetEntityId } });
            } else {
                QueueMoveTo(target);
                BeginHeldMouseWalk(target);
            }
        }
    }

    private void DropHeldItemAtPlayer()
    {
        var player = model.Snapshot?.Players.FirstOrDefault();
        if (player?.HeldItem is null)
            return;
        var origin = model.PredictedPlayerPosition
            ?? new ClientPosition(player.PositionX, player.PositionY);
        QueueIfConnected(new Command {
            DropHeldItemRequested = new DropHeldItemRequested {
                TargetX = origin.X,
                TargetY = origin.Y,
            },
        });
    }

    private ulong QueueMoveTo(Vector2I target)
    {
        return Queue(new Command {
            MoveRequested = new MoveRequested {
                TargetCell = true,
                TargetX = target.X,
                TargetY = target.Y,
            },
        });
    }

    private void QueueInteractionAfterMove(Vector2I target, Command interaction)
    {
        SelectInteractionTravel(target.X, target.Y, interaction);
        TrySubmitPendingWorldInteraction();
    }

    private void TrySubmitPendingWorldInteraction()
    {
        if (interactionTravel.Interaction is not { } interaction)
            return;
        var target = new Vector2I(interactionTravel.Target.X, interactionTravel.Target.Y);
        var player = model.Snapshot?.Players.FirstOrDefault();
        var command = interactionTravel.Next(model.Snapshot, model.LastCommandResult,
            client?.IsConnected == true, client?.PendingCommandCount ?? 0,
            IsPendingTargetPresent(target, interaction),
            player is not null && IsInteractionInRange(player, interaction, target));
        if (command is not null) {
            var sequence = Queue(command, automaticInput: true);
            if (interactionTravel.Active)
                interactionTravel.Submitted(sequence, player!);
        }
    }

    private bool IsPendingTargetPresent(Vector2I target, Command command)
    {
        return command.IntentCase switch {
            Command.IntentOneofCase.PickupWorldItemRequested =>
                world?.WorldItemEntityIdAt(target)
                    == command.PickupWorldItemRequested.ItemEntityId,
            Command.IntentOneofCase.UsePortalRequested =>
                AuthoritativeWorldDestinationSelector.IsPresent(model.Snapshot, target.X, target.Y, command),
            Command.IntentOneofCase.OperateObjectRequested =>
                world?.ObjectEntityIdAt(target)
                    == command.OperateObjectRequested.ObjectEntityId,
            Command.IntentOneofCase.DisarmTrapRequested =>
                world?.ObjectEntityIdAt(target)
                    == command.DisarmTrapRequested.ObjectEntityId,
            Command.IntentOneofCase.TurnInQuestRequested =>
                model.QuestTownerInteractionAt(target.X, target.Y) is { } interaction
                && interaction.QuestId == command.TurnInQuestRequested.QuestId
                && interaction.TownerId == command.TurnInQuestRequested.TownerId,
            Command.IntentOneofCase.TalkToQuestRequested =>
                AuthoritativeMonsterDialogueSelector.Select(
                    model.Snapshot,
                    model.PlayerEntityId,
                    target.X,
                    target.Y) is { } dialogue
                && dialogue.QuestId == command.TalkToQuestRequested.QuestId
                && dialogue.MonsterEntityId == command.TalkToQuestRequested.TargetEntityId,
            Command.IntentOneofCase.TalkToTownerRequested =>
                AuthoritativeWorldDestinationSelector.IsPresent(model.Snapshot, target.X, target.Y, command),
            _ => false,
        };
    }

    private bool IsInteractionInRange(
        PlayerSnapshot player,
        Command interaction,
        Vector2I target)
    {
        if (interaction.IntentCase == Command.IntentOneofCase.UsePortalRequested) {
            var portal = model.Snapshot?.Portals.FirstOrDefault(
                candidate => candidate.PortalId == interaction.UsePortalRequested.PortalId);
            return portal is not null
                && AuthoritativeInteractionRange.IsAtPortalEndpoint(player, portal);
        }
        return AuthoritativeInteractionRange.IsAdjacent(player, target.X, target.Y);
    }

    private ItemServiceSourceKind ResolveItemServiceSource(PlayerAbilityKind abilityKind)
    {
        var player = model.Snapshot?.Players.FirstOrDefault();
        return player?.ActiveStoreId == 0 && player.AbilityKind == abilityKind
            ? ItemServiceSourceKind.ClassAbility
            : abilityKind == PlayerAbilityKind.Identify && ResolveIdentifyScrollReference() is not null
                ? ItemServiceSourceKind.ConsumableItem
            : ItemServiceSourceKind.Unspecified;
    }

    private PlayerItemReference? ResolveIdentifyScrollReference()
    {
        var player = model.Snapshot?.Players.FirstOrDefault();
        if (player is null)
            return null;
        for (var index = 0; index < player.Inventory.Count; index++) {
            if (player.Inventory[index].State?.ItemActionKind == ItemActionKind.Identify)
                return new PlayerItemReference {
                    Location = PlayerItemLocation.Inventory,
                    Slot = checked((uint)index),
                    StableItemId = player.Inventory[index].State?.StableItemId ?? 0,
                };
        }
        for (var index = 0; index < player.Belt.Count; index++) {
            if (player.Belt[index].State?.ItemActionKind == ItemActionKind.Identify)
                return new PlayerItemReference {
                    Location = PlayerItemLocation.Belt,
                    Slot = player.Belt[index].Slot,
                    StableItemId = player.Belt[index].State?.StableItemId ?? 0,
                };
        }
        return null;
    }

    private PlayerItemReference ResolveInventoryItemReference(uint inventoryIndex)
    {
        var player = model.Snapshot?.Players.FirstOrDefault();
        if (player is null || inventoryIndex >= player.Inventory.Count)
            return new PlayerItemReference();
        return new PlayerItemReference {
            Location = PlayerItemLocation.Inventory,
            Slot = inventoryIndex,
            StableItemId = player.Inventory[(int)inventoryIndex].State?.StableItemId ?? 0,
        };
    }

    private CastRequested? CreateCastRequest(Vector2I target)
    {
        var source = AuthoritativeSpellSourceSelector.Select(
            AuthoritativeSpellSourceSelector.GetSources(model.Snapshot),
            selectedSpellSourceKey);
        if (source is null)
            return null;
        var player = model.Snapshot!.Players.First();
        return CreateCastRequest(
            target,
            source,
            ResolveVisibleCastTargetEntityId(target, player, source.TargetingKind));
    }

    private static CastRequested CreateCastRequest(
        Vector2I target,
        AuthoritativeSpellSource source,
        uint targetEntityId)
    {
        return new CastRequested {
            SpellId = source.SpellId,
            TargetEntityId = targetEntityId,
            TargetX = target.X,
            TargetY = target.Y,
            Source = source.Kind,
            SourceItem = source.SourceItem,
        };
    }

    private void CycleSpellSource(int direction)
    {
        var source = AuthoritativeSpellSourceSelector.Cycle(
            AuthoritativeSpellSourceSelector.GetSources(model.Snapshot),
            selectedSpellSourceKey,
            direction);
        selectedSpellSourceKey = source?.Key;
        spellSourceArmed = source is not null;
        if (source is not null) {
            hud?.ClearItemSelection();
            hud?.SetStatus($"Selected {source.DisplayName} (left click casts; Q/E cycles; Escape walks)");
        }
    }

    private void SelectSpellSource(string sourceKey)
    {
        var source = AuthoritativeSpellSourceSelector.Select(
            AuthoritativeSpellSourceSelector.GetSources(model.Snapshot),
            sourceKey);
        selectedSpellSourceKey = source?.Key;
        spellSourceArmed = source is not null;
        if (source is not null) {
            hud?.ClearItemSelection();
            hud?.SetStatus($"Selected {source.DisplayName} (left click casts; Escape walks)");
        }
    }

    private uint ResolveVisibleCastTargetEntityId(
        Vector2I target,
        PlayerSnapshot localPlayer,
        SpellTargetingKind targetingKind)
    {
        if (targetingKind == SpellTargetingKind.CombatEntity) {
            return AuthoritativeTargetSelector.SelectCombatTarget(
                model.Snapshot,
                localPlayer.EntityId,
                target.X,
                target.Y)
                ?? 0;
        }
        if (targetingKind is SpellTargetingKind.Player
            or SpellTargetingKind.Unspecified) {
            return AuthoritativeTargetSelector.SelectRemotePlayerTarget(
                model.Snapshot,
                localPlayer.EntityId,
                target.X,
                target.Y,
                includeDead: true)
                ?? 0;
        }
        return 0;
    }

    public override async void _ExitTree()
    {
        if (persistentOptions) FlushOptions(exiting: true);
        if (sessionMenus is not null) GetWindow().CloseRequested -= ConfirmQuitGame;
        UnbindNativeAudio();
        nativeArtLease?.Dispose();
        var menuPublicationsAtExit = Interlocked.Read(ref sessionMenuPublicationCount);
        var postExitPublicationAttemptsAtExit = Interlocked.Read(ref postExitMenuPublicationCount);
        // ReturnToSessionMenuAsync owns the captured client/tasks while this
        // transition is active; join it instead of racing a second disposal.
        var sceneReturnTask = sessionTransition ? returnCleanupTask : null;
        var sceneExitClient = sessionTransition ? null : cleanupClient ?? client;
        var sceneExitConnectionTask = sessionTransition ? null : connectionTask;
        var sceneExitPollTask = sessionTransition ? null : pollTask;
        var sceneExitReconnectTask = sessionTransition ? null : reconnectTask;
        var failureCount = 0;
        var returnCleanupJoined = sceneReturnTask is null;
        var cleanupCompleted = false;
        if (!sessionTransition) {
            client = null;
            cleanupClient = null;
            connectionTask = null;
            pollTask = null;
            reconnectTask = null;
        }
        connectionLifetime?.Cancel();
        lifetime.Cancel();
        try {
            try {
                frameEvidence?.Stop("application-exit", succeeded: false);
            } catch (Exception exception) when (exception is IOException or UnauthorizedAccessException) {
                GD.PushWarning($"Could not write client frame evidence: {exception.Message}");
            }
            if (sceneReturnTask is not null) {
                var returnFailure = await AwaitFailure(sceneReturnTask, allowCancellation: false);
                var cleanupOutcome = returnCleanupOutcome;
                var cleanupFailure = returnFailure ?? cleanupOutcome?.Failure;
                var cleanupOutcomeSucceeded = SessionLifecyclePolicy.CanCompleteSceneExit(
                    cleanupOutcome,
                    returnFailure);
                if (!cleanupOutcomeSucceeded) {
                    failureCount++;
                    GD.PushWarning(SessionLifecyclePolicy.CleanupFailureMessage(
                        cleanupFailure ?? new InvalidOperationException(
                            "The return cleanup did not publish a successful disposal outcome.")));
                }
                returnCleanupJoined = sceneReturnTask.IsCompleted;
                cleanupCompleted = returnCleanupJoined && cleanupOutcomeSucceeded;
                return;
            }
            if (!sessionTransition) {
                var cleanupFailures = new List<Exception>();
                AddCleanupFailure(cleanupFailures, await AwaitFailure(
                    sceneExitConnectionTask,
                    allowCancellation: true));
                AddCleanupFailure(cleanupFailures, await AwaitFailure(
                    sceneExitPollTask,
                    allowCancellation: true));
                AddCleanupFailure(cleanupFailures, await AwaitFailure(
                    sceneExitReconnectTask,
                    allowCancellation: true));
                Task? disposeTask = null;
                try {
                    if (sceneExitClient is not null)
                        disposeTask = sceneExitClient.DisposeAsync().AsTask();
                } catch (Exception exception) {
                    cleanupFailures.Add(exception);
                }
                AddCleanupFailure(cleanupFailures, await AwaitFailure(
                    disposeTask,
                    allowCancellation: false));
                commandLog?.Dispose();
                connectionLifetime?.Dispose();
                failureCount = cleanupFailures.Count;
                if (cleanupFailures.Count > 0)
                    GD.PushWarning(SessionLifecyclePolicy.CleanupFailureMessage(cleanupFailures[0]));
            }
            cleanupCompleted = failureCount == 0;
        } finally {
            try { await CloseOwnedMenuHostAsync(); }
            catch (Exception error) when (IsMenuError(error)) {
                cleanupCompleted = false;
                failureCount++;
                GD.PushWarning($"Could not stop the owned menu host. {error.Message}");
            }
            lifetime.Dispose();
            var postExitPublicationAttemptCount = Math.Max(0,
                Interlocked.Read(ref postExitMenuPublicationCount) - postExitPublicationAttemptsAtExit);
            var noPostExitMenuPublication =
                Interlocked.Read(ref sessionMenuPublicationCount) == menuPublicationsAtExit;
            exitCleanupCompletion.TrySetResult(new MainExitCleanupObservation(
                cleanupCompleted,
                returnCleanupJoined,
                failureCount,
                postExitPublicationAttemptCount,
                noPostExitMenuPublication));
        }
    }

    private async Task ConnectAsync(
        AuthoritativeClient connectionClient,
        long generation,
        CancellationToken cancellationToken)
    {
        try {
            await connectionClient.ConnectAsync(cancellationToken);
            if (IsCurrentSession(connectionClient, generation))
                PersistLocalBookmark(connectionClient, generation);
        } catch (OperationCanceledException) when (cancellationToken.IsCancellationRequested) {
        } catch (Exception exception) {
            SetSessionError(connectionClient, generation, exception.Message);
        }
    }

    private void PersistLocalBookmark(AuthoritativeClient activeClient, long generation)
    {
        if (!persistLocalSession || !IsCurrentSession(activeClient, generation))
            return;
        try {
            var previousWarning = localSessionWarning;
            LocalSessionBookmark.Write(resumeTokenPath!, activeClient.SessionToken);
            localSessionWarning = null;
            if (previousWarning is not null
                && string.Equals(
                    sessionStatusOverride,
                    $"{previousWarning} Return is disabled until the bookmark is saved.",
                    StringComparison.Ordinal))
                sessionStatusOverride = null;
        } catch (Exception exception) when (exception is IOException or InvalidDataException or UnauthorizedAccessException) {
            localSessionWarning = $"Resume bookmark could not be saved. Keep this session open and fix access to {resumeTokenPath}. Retrying every 5 seconds. {exception.Message}";
        }
    }

    private ulong Queue(Command command, Vector2I? predictedDirection = null, bool automaticInput = false)
    {
        if (!automaticInput) {
            if (command.IntentCase != Command.IntentOneofCase.UseConsumableRequested)
                heldEntityAttack.Release();
            CancelTravel("Travel cancelled by another action.");
        }
        if (command.PurchaseRequested is { HasOfferId: false } purchase && model.Snapshot?.ActiveStore is { } store
            && store.StoreId == purchase.StoreId) {
            foreach (var offer in store.Items)
                if (offer.StoreSlot == purchase.StoreSlot && offer.HasOfferId) { purchase.OfferId = offer.OfferId; break; }
        }
        var sequence = !automaticInput && command.IntentCase == Command.IntentOneofCase.MoveRequested
            ? client!.QueueRealtimeMovement(command, model.CurrentTick)
            : client!.QueueRealtime(command, model.CurrentTick);
        if (sequence == 0) return 0;
        RegisterNativeAudio(sequence, command);
        ObservedLastQueuedSequence = sequence;
        ObservedLastQueuedIntentSequence = sequence;
        ObservedLastQueuedIntent = command.IntentCase;
        ObservedLastQueuedObjectEntityId = command.OperateObjectRequested?.ObjectEntityId ?? 0;
        if (command.MoveRequested is { } move) {
            var predictionStarted = FrameCostTimestamp();
            var predictionAllocation = FrameCostAllocation();
            try {
                if (move.TargetCell) model.TrackPredictedMoveTo(sequence, move.TargetX, move.TargetY, client!.SupportsTargetCellPathing);
                else model.TrackPredictedMove(sequence, move.DirectionX, move.DirectionY);
            } finally {
                predictionMilliseconds += FrameCostElapsed(predictionStarted);
                predictionAllocated += FrameCostAllocationSince(predictionAllocation);
            }
        }
        return sequence;
    }

    private void QueueIfConnected(Command command)
    {
        if (client?.IsConnected == true && !SessionMenuBlocksGameInput)
            Queue(command);
    }
}
