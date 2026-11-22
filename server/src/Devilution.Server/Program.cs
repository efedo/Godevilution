using Devilution.Server.Commands;
using Devilution.Data;
using Devilution.Engine;
using Devilution.Server.Gameplay;
using Devilution.Server.Host;
using Devilution.Server.Protocol;
using Devilution.Server.Simulation;
using Devilution.Server.Stores;
using System.Diagnostics;
using System.Runtime.InteropServices;
using System.Text.Json;

namespace Devilution.Server;

internal static class Program
{
    private delegate IReadOnlyList<IGameplayModule> ModuleCandidateLoader(
        out LoadedGameplayModulePackage[] loadedPackages);

    public static async Task<int> Main(string[] args)
    {
        try {
            if (args is [Devilution.Protocol.LocalMultiplayerHeroCheckpoint.RecoveryCommand, var profile, var hero]) {
                LocalMenuHostSettings.RecoverMultiplayerHero(profile, hero);
                return 0;
            }
            if (!ServerHostOptions.TryParse(args, out var options, out var error)) {
                if (!string.IsNullOrEmpty(error))
                    Console.Error.WriteLine(error);
                Console.WriteLine(ServerHostOptions.Usage);
                return string.IsNullOrEmpty(error) ? 0 : 2;
            }
            if (options.CompareClientCommandLog is not null)
                return CompareCommandLogs(options);
            return options.ReplayCommandLog is null
                ? await RunAsync(options, args)
                : await ReplayCommandLogAsync(options);
        } catch (Exception exception) {
            Console.Error.WriteLine($"Server startup failed: {exception.Message}");
            return 1;
        }
    }

    private static int CompareCommandLogs(ServerHostOptions options)
    {
        var comparison = AuthoritativeCommandLogReplay.Compare(options.CompareClientCommandLog!, options.CompareServerCommandLogs);
        foreach (var mismatch in comparison.Mismatches)
            Console.Error.WriteLine(mismatch);
        Console.WriteLine(comparison.Summary);
        return comparison.Matches ? 0 : 1;
    }

    /** Rebuilds the logged host from its recorded arguments, on a throwaway save root. */
    private static async Task<int> ReplayCommandLogAsync(ServerHostOptions replay)
    {
        var directory = Path.GetFullPath(replay.ReplayCommandLog!);
        var header = AuthoritativeCommandLogReplay.ReadHeader(directory);
        if (!ServerHostOptions.TryParse(header.ServerArguments, out var recorded, out var error))
            throw new InvalidDataException($"The command log's server arguments are invalid: {error}");
        Environment.CurrentDirectory = header.WorkingDirectory;
        var root = Path.Combine(directory, $"replay-root-{Guid.NewGuid():N}");
        try {
            return await RunAsync(recorded with {
                SaveRoot = root,
                RandomSeed = header.RandomSeed,
                CommandLog = false,
                CommandTimingTrace = false,
                PerformanceOutput = null,
                ReplayCommandLog = directory,
                ReplayFromGeneration = replay.ReplayFromGeneration,
                ReplayToGeneration = replay.ReplayToGeneration,
            }, []);
        } finally {
            if (Directory.Exists(root))
                Directory.Delete(root, recursive: true);
        }
    }

    private static HostCommandLog CreateCommandLog(ServerHostOptions options, IReadOnlyList<string> args, uint randomSeed)
    {
        var parent = options.CommandLogDirectory
            ?? Path.GetFullPath(options.SaveRoot).TrimEnd(Path.DirectorySeparatorChar) + "-command-logs";
        var run = Path.Combine(parent, $"{DateTime.UtcNow:yyyyMMdd-HHmmss}-{Environment.ProcessId}");
        return new HostCommandLog(run, args, randomSeed, failure =>
            Console.Error.WriteLine($"Command log stopped: {failure.GetType().Name}: {failure.Message}"));
    }

    /** Compiles first-floor-entry code off the authority lock; a failure only leaves it cold. */
    private static void StartFloorEntryWarmup(IAuthoritativeFloorEntryWarmup target)
    {
        new Thread(() => {
            try {
                var started = Stopwatch.GetTimestamp();
                target.WarmFloorEntries();
                Console.WriteLine($"Floor entry warm-up: {Stopwatch.GetElapsedTime(started).TotalMilliseconds:F0} ms");
            } catch (Exception failure) {
                Console.Error.WriteLine($"Floor entry warm-up failed: {failure.GetType().Name}: {failure.Message}");
            }
        }) { IsBackground = true, Name = "Floor entry warm-up", Priority = ThreadPriority.BelowNormal }.Start();
    }

    private static async Task<int> RunAsync(ServerHostOptions options, IReadOnlyList<string> args)
    {
        var startup = Stopwatch.StartNew();
        Console.WriteLine("Server startup: validating persistence.");
        var menuHost = LocalMenuHostSettings.Read(options);
        // Lease precedes every seed/save-root write, including startup failures.
        using var cohortStore = options.UseCohortPersistence
            ? new AuthoritativeCohortStore(options.SaveRoot) : null;
        var menuSave = menuHost?.Restore(cohortStore!);
        if (menuHost is { Load: true } && menuSave is not null)
            options = options with { Difficulty = menuSave.Difficulty };
        AuthoritativeCohortDocument? existingCohort = null;
        if (cohortStore is not null) {
            // Inspect the existing canonical and original seed before creating
            // any first-publication metadata. Missing-seed/corrupt-root
            // refusals must remain mutation-free.
            existingCohort = cohortStore.Load();
            if (existingCohort is not null
                && !File.Exists(Path.Combine(cohortStore.RootDirectory, AuthoritativeWorldSeedStore.FileName)))
                throw new InvalidDataException("The cohort root is missing its original world seed. Preserve the complete root; no seed is regenerated.");
            AuthoritativeTcpServer.ValidateCohortRootForStartup(cohortStore);
        }
        // Reserve a new output before binding. Never overwrite an existing artifact.
        using var performanceOutput = options.PerformanceOutput is null ? null
            : new FileStream(Path.GetFullPath(options.PerformanceOutput), FileMode.CreateNew, FileAccess.Write, FileShare.Read);
        var performance = performanceOutput is null ? null : new HostPerformanceRecorder();
        var commandTiming = options.CommandTimingTrace
            ? new HostCommandTimingRecorder()
            : null;
        var commandTimingSink = options.CommandTimingTrace
            ? new HostCommandTimingTraceSink(Console.WriteLine)
            : null;
        Task? commandTimingPublisher = null;
        var contentRoot = Path.GetFullPath(options.ContentRoot);
        ContentManifest LoadContentManifest()
        {
            var contentPacks = new List<ContentPack> {
                LoadBaseContentPack(options, contentRoot),
            };
            foreach (var overlayRoot in options.ContentOverlayRoots)
                contentPacks.Add(ContentPackLoader.LoadManifestDirectory(overlayRoot));
            return new ContentManifest(
                options.ContentId,
                options.ContentVersion,
                contentPacks);
        }

        var ordinaryContent = LoadContentManifest();
        ContentManifest? questContent = null;
        var savedContentHash = existingCohort?.Identity.ContentManifestHash
            ?? menuSave?.Document.Identity.ContentManifestHash;
        if (options.CathedralQuestContentRoot is { } questRoot
            && (options.QuestMode is not null || savedContentHash is not null && savedContentHash != ordinaryContent.Sha256)) {
            var questPack = ContentPackLoader.LoadManifestDirectory(questRoot);
            if (questPack.Id != "devilution.native.cathedral.quests"
                || questPack.Tables.Any(table => table.SourcePath != "cathedral_quests/speech.tsv"))
                throw new InvalidDataException("The Cathedral quest content must be the private setup pack.");
            questContent = new ContentManifest(ordinaryContent.Id, ordinaryContent.Version, [.. ordinaryContent.Packs, questPack]);
            if (savedContentHash is not null && savedContentHash != questContent.Sha256
                && questPack.Assets.Any(asset => asset.SourcePath == NativeCampaignContent.AnvilAsset)) {
                var retained = new ContentManifest(ordinaryContent.Id, ordinaryContent.Version,
                    [.. ordinaryContent.Packs, NativeCampaignContent.WithoutCavesQuests(questPack)]);
                if (retained.Sha256 == savedContentHash)
                    questContent = retained;
            }
        }
        var contentManifest = questContent is not null
            && (savedContentHash is null && options.QuestMode is not null || savedContentHash == questContent.Sha256)
            ? questContent : ordinaryContent;
        var saveStore = options.UseCohortPersistence ? null : new AuthoritativeSaveStore(options.SaveRoot);
        var worldSeedStore = cohortStore is null
            ? new AuthoritativeWorldSeedStore(options.SaveRoot)
            : cohortStore.CreateWorldSeedStore();
        var clock = new RealtimeAuthoritativeClock(options.TickRateHz, timeProvider: null, startPaused: menuHost?.Owner is not null);
        var adapterPackageLoader = new AuthoritativeGameHostAdapterPackageLoader();
        var adapterPackages = options.GameHostAdapterPackageRoots
            .Select(adapterPackageLoader.LoadDirectory)
            .ToArray();
        var duplicateAdapterPackageIds = adapterPackages
            .GroupBy(package => package.PackageId, StringComparer.Ordinal)
            .Where(group => group.Count() > 1)
            .Select(group => group.Key)
            .ToArray();
        if (duplicateAdapterPackageIds.Length != 0)
            throw new InvalidDataException(
                $"Game-host adapter package IDs must be unique: {string.Join(", ", duplicateAdapterPackageIds)}.");
        var adapterFactories = BuiltInAuthoritativeGameHostAdapters.CreateFactories(options.GameAdapterId)
            .Concat(adapterPackages.Select(package => package.Factory))
            .ToArray();
        var gameAdapters = new AuthoritativeGameHostAdapterCatalog(
            adapterFactories,
            options.GameAdapterId);
        var builtInModules = gameAdapters.CreateBuiltInModules();
        var modulePackageLoader = new GameplayModulePackageLoader(
            builtInModules.Select(module => module.GetType().Assembly));
        IReadOnlyList<IGameplayModule> LoadModuleCandidates(
            out LoadedGameplayModulePackage[] loadedPackages)
        {
            loadedPackages = options.GameplayModulePackageRoots
                .Select(modulePackageLoader.LoadDirectory)
                .ToArray();
            var duplicatePackageIds = loadedPackages
                .GroupBy(package => package.PackageId, StringComparer.Ordinal)
                .Where(group => group.Count() > 1)
                .Select(group => group.Key)
                .ToArray();
            if (duplicatePackageIds.Length != 0) {
                throw new InvalidDataException(
                    $"Gameplay module package IDs must be unique: {string.Join(", ", duplicatePackageIds)}.");
            }

            var candidates = gameAdapters.CreateBuiltInModules().ToList();
            foreach (var package in loadedPackages)
                candidates.AddRange(package.Modules);
            return candidates;
        }

        var moduleCandidates = LoadModuleCandidates(out var modulePackages);
        var randomSeed = worldSeedStore.LoadOrCreate(options.RandomSeed);
        using var commandLog = options.CommandLog ? CreateCommandLog(options, args, randomSeed) : null;
        var playerStart = new AuthoritativePlayerStartConfiguration(
            options.StartingGold,
            options.StartingLife,
            options.StartingMana) {
            StatPoints = options.StartingStatPoints,
            TestParticipantDefinition = options.TestParticipantPath is { } testParticipant ? File.ReadAllText(testParticipant) : null,
            StartingLevelId = options.StartingLevelId,
            RandomSeed = randomSeed,
            QuestMode = options.QuestMode,
            GameMode = options.GameMode,
            Difficulty = options.Difficulty,
            ProceduralMonsterLimit = options.ProceduralMonsterLimit,
            ProceduralMonsterLevelId = options.ProceduralMonsterLevelId,
        };
        Console.WriteLine($"Server startup: activating content ({startup.Elapsed.TotalMilliseconds:F0} ms).");
        var rulesetRuntime = new GameplayRulesetRuntime<IAuthoritativeGameHostAdapter>(
            contentManifest,
            moduleCandidates,
            clock,
            (content, registry) => gameAdapters.Activate(
                registry,
                content,
                playerStart));
        var activeRuleset = rulesetRuntime.Active;
        var modulePlan = activeRuleset.ModulePlan;
        var ruleset = activeRuleset.Identity;
        AuthoritativeMenuHero? menuHero = null;
        if (menuHost is { Load: false } && menuSave is { Document: var savedHero }) {
            // These two manifests differ only by private Cathedral quest inputs.
            // New Game may reuse a hero between the two. Checkpoint Load still requires the exact manifest.
            var heroContent = savedHero.Identity.ContentManifestHash == ordinaryContent.Sha256 ? ordinaryContent
                : savedHero.Identity.ContentManifestHash == questContent?.Sha256 ? questContent : null;
            if (heroContent is null || savedHero.Identity.RulesetIdentityHash
                != (heroContent == contentManifest ? ruleset.CombinedSha256 : new GameplayRulesetIdentity(heroContent, ruleset.Modules).CombinedSha256))
                throw new InvalidDataException("The saved hero requires the original content and gameplay ruleset.");
            menuHero = new(savedHero.Participants.Single().SessionId, savedHero.Identity.ModuleId, savedHero.SerializedModuleState);
        }
        var gameAdapter = new LeasedAuthoritativeGameHostAdapter(rulesetRuntime);
        var commandServer = new AuthoritativeCommandServer(gameAdapter, CommandAdmissionPolicy.ForLiveHost(
            options.TickRateHz, () => clock.SpeedMultiplier)) {
            CompletedCommandWindow = options.UseCohortPersistence && options.UseClockGatedCommandScheduling
                ? ServerHostOptions.CohortCompletedCommandWindow : null,
            CommandLog = commandLog,
        };
        if (options.ReplayCommandLog is { } replayDirectory) {
            var replay = AuthoritativeCommandLogReplay.Run(replayDirectory, options.ReplayFromGeneration,
                options.ReplayToGeneration, gameAdapter, gameAdapter, commandServer);
            Console.WriteLine($"Replay of checkpoints {replay.FromGeneration} to {replay.ToGeneration}: {replay.Message}");
            return replay.Matches ? 0 : 1;
        }
        var handshake = new ProtocolHandshake(ProtocolServerIdentity.FromRuleset(
            options.BuildId,
            options.ProtocolSchemaVersion,
            options.TickRateHz,
            ruleset,
            options.GameMode));

        await using var server = new AuthoritativeTcpServer(
            commandServer,
            handshake,
            clock,
            gameAdapter,
            options.Port,
            options.BindAddress,
            saveStore) {
            PerformanceRecorder = performance,
            CommandTimingRecorder = commandTiming,
            CommandTimingDrainObserver = commandTimingSink is null
                ? null
                : commandTimingSink.Enqueue,
            UseClockGatedCommandScheduling = options.UseClockGatedCommandScheduling,
            DefaultGameSpeedMultiplier = options.GameSpeedMultiplier,
            CohortStore = cohortStore,
            MenuSavePath = menuHost?.Slot,
            MenuOwnerToken = menuHost?.Owner,
            MenuDifficulty = options.Difficulty,
            MenuHero = menuHero,
            MultiplayerMenuHeroesDirectory = menuHost?.MultiplayerHeroesDirectory,
            MultiplayerHeroSigningKey = options.LoadMultiplayerHeroSigningKey(),
            GamePassword = menuHost?.Password,
            CommandLog = commandLog,
            // Immediate scheduling keeps its per-mutation checkpoints.
            CohortCheckpointInterval = options.UseClockGatedCommandScheduling
                ? TimeSpan.FromSeconds(options.CohortCheckpointIntervalSeconds) : null,
            ClientFailureObserver = exception => Console.Error.WriteLine(
                $"Authoritative session failed: {exception.GetType().Name}: {exception.Message}"),
            ConnectionClosedObserver = close => {
                var output = close.Reason == "host-failure" ? Console.Error : Console.Out;
                output.WriteLine($"Authoritative connection {close.ConnectionOrdinal} closed at tick {close.Tick}: {close.Reason}; {close.Detail}");
            },
            CheckpointFailureObserver = exception => Console.Error.WriteLine(
                $"Cohort checkpoint write failed; retrying next interval: {exception.GetType().Name}: {exception.Message}"),
        };
        Console.WriteLine($"Server startup: restoring cohort and binding listener ({startup.Elapsed.TotalMilliseconds:F0} ms).");
        server.Start();
        Console.WriteLine($"Server startup: ready ({startup.Elapsed.TotalMilliseconds:F0} ms).");
        if (options.SkipFloorEntryWarmup)
            Console.WriteLine("Floor entry warm-up skipped by host option.");
        else
            StartFloorEntryWarmup(gameAdapter);
        commandTimingPublisher = commandTimingSink?.RunAsync();
        Console.WriteLine($"Godevilution authoritative server listening on {options.BindAddress}:{server.Port}");
        Console.WriteLine($"Content packs: {string.Join(", ", contentManifest.Packs.Select(pack => $"{pack.Id}@{pack.Version}"))}");
        if (modulePackages.Length != 0) {
            Console.WriteLine($"Module packages: {string.Join(", ", modulePackages.Select(package => $"{package.PackageId}@{package.PackageVersion}"))}");
        }
        if (adapterPackages.Length != 0) {
            Console.WriteLine(
                $"Game-host adapter packages: {string.Join(", ", adapterPackages.Select(package => $"{package.PackageId}@{package.PackageVersion}:{package.Factory.Id}"))}");
        }
        foreach (var diagnostic in modulePlan.Diagnostics)
            Console.WriteLine($"Module {diagnostic.ModuleId}: {diagnostic.Message}");
        Console.WriteLine($"Content manifest: {contentManifest.Sha256}");
        Console.WriteLine($"Ruleset identity: {ruleset.CombinedSha256}");
        Console.WriteLine($"Protocol schema: {options.ProtocolSchemaVersion}");
        Console.WriteLine($"Server/world RNG seed: {randomSeed}");
        Console.WriteLine($"Game mode: {options.GameMode}");
        Console.WriteLine($"Command scheduling: {(options.UseClockGatedCommandScheduling ? "clock-gated" : "immediate")}");
        Console.WriteLine($"Persistence: {(options.UseCohortPersistence ? "complete cohort" : "legacy per-session")}");
        if (options.UseCohortPersistence && options.UseClockGatedCommandScheduling)
            Console.WriteLine($"Cohort checkpoint interval: {options.CohortCheckpointIntervalSeconds} s");
        if (options.ProceduralMonsterLimit is int proceduralMonsterLimit)
            Console.WriteLine(
                $"Procedural monsters: max {proceduralMonsterLimit}"
                + (options.ProceduralMonsterLevelId is uint levelId
                    ? $" on level {levelId}"
                    : " on the default starting level"));
        Console.WriteLine("Operator commands: status, reload, help, quit; profile-start (requires --performance-output).");

        using var cancellation = new CancellationTokenSource();
        Console.CancelKeyPress += (_, eventArgs) => {
            eventArgs.Cancel = true;
            cancellation.Cancel();
        };
        var operatorLoop = RunOperatorLoopAsync(
            server,
            LoadContentManifest,
            LoadModuleCandidates,
            cancellation.Cancel,
            cancellation.Token,
            stopOnInputEnd: menuHost is not null);
        Exception? hostFailure = null;
        try {
            var stopped = Task.Delay(Timeout.InfiniteTimeSpan, cancellation.Token);
            await Task.WhenAny(stopped, server.Completion);
            if (server.Completion.IsCompleted)
                await server.Completion;
        } catch (OperationCanceledException) when (cancellation.IsCancellationRequested) {
        } catch (Exception exception) {
            hostFailure = exception;
            // Report the primary fence before operator cleanup can wait on stdin.
            // Keep diagnostics bounded and retain no exception messages/payloads.
            try {
                Exception? cause = exception;
                for (var depth = 0; cause is not null && depth < 8; depth++, cause = cause.InnerException) {
                    var native = cause is System.ComponentModel.Win32Exception win32
                        ? $"; win32={win32.NativeErrorCode}" : string.Empty;
                    Console.Error.WriteLine($"Authoritative host failure: {cause.GetType().FullName}; hresult=0x{cause.HResult:X8}{native}");
                }
            } catch { }
        } finally {
            cancellation.Cancel();
            try {
                await operatorLoop;
            } catch (OperationCanceledException) when (cancellation.IsCancellationRequested) {
            } catch (Exception exception) {
                hostFailure ??= exception;
            }
            if (commandTimingSink is not null && commandTimingPublisher is not null) {
                try {
                    await server.DisposeAsync();
                } catch (Exception exception) {
                    hostFailure ??= exception;
                }
                commandTimingSink.Complete();
                try {
                    await commandTimingPublisher.WaitAsync(TimeSpan.FromSeconds(2));
                } catch (TimeoutException) {
                    // A blocked diagnostic console must not hold host cleanup.
                } catch (Exception exception) {
                    hostFailure ??= exception;
                }
            }
        }
        if (hostFailure is not null)
            System.Runtime.ExceptionServices.ExceptionDispatchInfo.Capture(hostFailure).Throw();
        if (performanceOutput is not null && performance is not null) {
            var report = performance.Begin() != 0 ? performance.Stop() : null;
            using var process = Process.GetCurrentProcess();
            process.Refresh();
            await JsonSerializer.SerializeAsync(performanceOutput, new {
                SchemaVersion = 1,
                Status = report is null ? "NotStarted" : "Completed",
                Report = report,
                options.TickRateHz,
                GameMode = options.GameMode.ToString(),
                ActiveParticipants = server.ActiveSessionIds.Count,
                ContentHash = server.ActiveContentManifestHash,
                RulesetHash = server.ActiveRulesetIdentityHash,
                StartupRulesetHash = ruleset.CombinedSha256,
                Runtime = RuntimeInformation.FrameworkDescription,
                OperatingSystem = RuntimeInformation.OSDescription,
                Architecture = RuntimeInformation.ProcessArchitecture.ToString(),
                LogicalProcessors = Environment.ProcessorCount,
                WorkingSetBytes = process.WorkingSet64,
                PeakWorkingSetBytes = process.PeakWorkingSet64,
                PrivateMemoryBytes = process.PrivateMemorySize64,
            }, new JsonSerializerOptions { WriteIndented = true });
        }
        return 0;
    }

    private static async Task RunOperatorLoopAsync(
        AuthoritativeTcpServer server,
        Func<ContentManifest> loadContentManifest,
        ModuleCandidateLoader loadModuleCandidates,
        Action requestShutdown,
        CancellationToken cancellationToken,
        bool stopOnInputEnd = false)
    {
        while (!cancellationToken.IsCancellationRequested) {
            string? line;
            try {
                line = await Console.In.ReadLineAsync(cancellationToken);
            } catch (OperationCanceledException) when (cancellationToken.IsCancellationRequested) {
                return;
            }
            if (line is null) {
                if (stopOnInputEnd) requestShutdown();
                return;
            }

            switch (ServerOperatorCommand.Parse(line)) {
            case ServerOperatorCommandKind.Empty:
                continue;
            case ServerOperatorCommandKind.Help:
                Console.WriteLine("Commands: status, reload, help, quit; profile-start (requires --performance-output).");
                break;
            case ServerOperatorCommandKind.ProfileStart:
                Console.WriteLine(server.PerformanceRecorder?.Start() == true
                    ? "Performance recording started."
                    : "Performance recording unavailable or already started.");
                break;
            case ServerOperatorCommandKind.Status:
                Console.WriteLine($"Active sessions: {server.ActiveSessionIds.Count}");
                Console.WriteLine($"Listening: {server.Port}");
                Console.WriteLine($"Ruleset identity: {server.ActiveRulesetIdentityHash}");
                Console.WriteLine($"Retired rulesets awaiting disposal: {server.RetiredRulesetCount}");
                break;
            case ServerOperatorCommandKind.Reload:
                await ReloadRulesetAsync(
                    server,
                    loadContentManifest,
                    loadModuleCandidates);
                break;
            case ServerOperatorCommandKind.Quit:
                requestShutdown();
                return;
            default:
                Console.WriteLine("Unknown command. Use 'help'.");
                break;
            }
        }
    }

    private static Task ReloadRulesetAsync(
        AuthoritativeTcpServer server,
        Func<ContentManifest> loadContentManifest,
        ModuleCandidateLoader loadModuleCandidates)
    {
        try {
            var candidateManifest = loadContentManifest();
            var candidateModules = loadModuleCandidates(out var modulePackages);
            var result = server.TryReloadRuleset(candidateManifest, candidateModules);
            if (!result.Succeeded) {
                Console.WriteLine("Reload rejected:");
                foreach (var diagnostic in result.Diagnostics)
                    Console.WriteLine($"  {diagnostic}");
                return Task.CompletedTask;
            }

            Console.WriteLine($"Reloaded ruleset: {result.Active.Identity.CombinedSha256}");
            Console.WriteLine($"Content manifest: {candidateManifest.Sha256}");
            if (modulePackages.Length != 0)
                Console.WriteLine($"Module packages: {string.Join(", ", modulePackages.Select(package => $"{package.PackageId}@{package.PackageVersion}"))}");
        } catch (Exception exception) {
            Console.WriteLine($"Reload failed: {exception.Message}");
        }
        return Task.CompletedTask;
    }

    private static ContentPack LoadBaseContentPack(
        ServerHostOptions options,
        string contentRoot)
    {
        return File.Exists(Path.Combine(contentRoot, ContentPackLoader.ManifestFileName))
            ? ContentPackLoader.LoadManifestDirectory(contentRoot)
            : ContentPackLoader.LoadDirectory(
                options.ContentId,
                options.ContentVersion,
                contentRoot);
    }

}
