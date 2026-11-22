using System.ComponentModel;
using System.Diagnostics;
using System.Globalization;
using System.Text.Json;
using Devilution.Protocol;
using Devilution.Protocol.V1;

namespace Devilution.Client.Protocol;

/** Only the normal launcher supplies this recipe. User text never becomes executable arguments. */
public sealed record LocalMenuHostRecipe(string Executable, string WorkingDirectory, string Arguments, string StorageDirectory,
    bool SupportsHigherDifficulties, bool SupportsMultiplayer)
{
    public const string EnvironmentVariable = "GODEVILUTION_MENU_HOST_RECIPE";
    public const bool NativeQuestCampaignDefaultEnabled = true;
    public bool SupportsNativeCampaign { get; init; }

    public string NewGameCampaignArguments(LocalGameStart start, GameMode mode)
        => NewGameCampaignArguments(start, mode, NativeQuestCampaignDefaultEnabled);

    public string NewGameCampaignArguments(LocalGameStart start, GameMode mode, bool enableNativeCampaign)
        => !enableNativeCampaign || !SupportsNativeCampaign || start != LocalGameStart.New ? ""
            : mode == GameMode.Multiplayer ? " --native-quests multiplayer" : " --native-quests pooled";

    /** Existing local multiplayer archives carry their original content identity. */
    public bool DefaultNativeCampaignFor(LocalMenuHero hero, string? ordinaryContentHash)
        => NativeQuestCampaignDefaultEnabled && SupportsNativeCampaign
            && (hero.Mode != GameMode.Multiplayer || ordinaryContentHash is not { Length: > 0 }
                || !string.Equals(LocalMultiplayerHeroCheckpoint.Read(ArchivePath(hero))?.ContentHash,
                    ordinaryContentHash, StringComparison.OrdinalIgnoreCase));

    public bool Allows(GameDifficulty difficulty, GameMode mode, uint heroLevel = 1)
        => SessionMenuFlow.AllowsDifficulty(difficulty, mode, heroLevel,
            hostSupportsDifficulty: (mode != GameMode.Multiplayer || SupportsMultiplayer)
                && (difficulty == GameDifficulty.Normal || SupportsHigherDifficulties));

    public string MultiplayerRealm => LocalMultiplayerHeroCheckpoint.RealmFor(StorageDirectory);

    public uint GetHeroLevel(LocalMenuHero hero) => GetHeroLevel(hero, requireSettledArchive: false);

    internal uint GetHeroLevel(LocalMenuHero hero, bool requireSettledArchive)
    {
        if (hero.Mode != GameMode.Multiplayer) return 1;
        var path = ArchivePath(hero);
        var local = requireSettledArchive ? LocalMultiplayerHeroCheckpoint.ReadSettled(path)
            : LocalMultiplayerHeroCheckpoint.Read(path);
        return Math.Max(local?.CharacterLevel ?? 1, new LocalHeroRoster(StorageDirectory).HandoffCharacterLevel(hero));
    }

    public bool HasInterruptedSave(LocalMenuHero hero)
        => hero.Mode == GameMode.Multiplayer && LocalMultiplayerHeroCheckpoint.GetPendingCohorts(ArchivePath(hero)).Count > 0;

    public void KeepInterruptedSave(LocalMenuHero hero)
        => LocalMultiplayerHeroCheckpoint.KeepPendingCopies(ArchivePath(hero));

    private string ArchivePath(LocalMenuHero hero) => LocalMultiplayerHeroCheckpoint.PathForSession(
        LocalMultiplayerHeroCheckpoint.DirectoryFor(StorageDirectory), ArchiveSessionId(hero));

    internal string ArchiveSessionId(LocalMenuHero hero)
        => LocalMultiplayerHeroCheckpoint.Hash(hero.TokenForLocalMultiplayer(MultiplayerRealm));
}

public sealed record LocalListedGame(string Name, int Port, GameDifficulty Difficulty, bool Private,
    string ContentHash, string RulesetHash, int ProcessId, long StartedAt)
{
    public string? HeroRealm { get; init; }
}

public sealed class LocalMenuHost : IAsyncDisposable
{
    private readonly Process process;
    private readonly string liveDirectory;
    private readonly string liveParent;
    private string? advertisement;
    private bool disposed;
    private bool multiplayer;

    private LocalMenuHost(Process process, string liveDirectory, string liveParent)
        => (this.process, this.liveDirectory, this.liveParent) = (process, liveDirectory, liveParent);

    public ClientConnectionOptions Connection { get; private set; } = null!;
    public string AutomapPath => Path.Combine(liveDirectory, "automap.bin");

    public static Task<LocalMenuHost> StartAsync(LocalMenuHostRecipe recipe, ClientConnectionOptions defaults,
        LocalMenuHero hero, string? savePath, LocalGameStart start, GameDifficulty difficulty, string gameName,
        string password, string discoveryDirectory, CancellationToken cancellationToken)
        => StartAsync(recipe, defaults, hero, savePath, start, difficulty, gameName, password, discoveryDirectory,
            recipe.DefaultNativeCampaignFor(hero, defaults.ContentManifestHash), cancellationToken);

    public static async Task<LocalMenuHost> StartAsync(LocalMenuHostRecipe recipe, ClientConnectionOptions defaults,
        LocalMenuHero hero, string? savePath, LocalGameStart start, GameDifficulty difficulty, string gameName,
        string password, string discoveryDirectory, bool enableNativeCampaign, CancellationToken cancellationToken)
    {
        var solo = hero.Mode == GameMode.SinglePlayer;
        if (solo != (savePath is not null) || !solo && start == LocalGameStart.Load
            || !solo && (!recipe.SupportsMultiplayer || !IsGameName(gameName))
            || !IsPassword(password) || solo && password.Length != 0)
            throw new InvalidDataException("The game settings are not supported.");

        if (recipe.HasInterruptedSave(hero))
            await RecoverArchiveAsync(recipe, hero, cancellationToken).ConfigureAwait(false);

        if (!recipe.Allows(difficulty, hero.Mode, recipe.GetHeroLevel(hero, requireSettledArchive: true)))
            throw new InvalidDataException("The game settings are not supported.");

        var liveParent = Path.GetFullPath(recipe.StorageDirectory);
        var live = Path.Combine(liveParent, "live-" + Guid.NewGuid().ToString("N"));
        Directory.CreateDirectory(live);
        var saveRoot = Path.Combine(live, "save");
        var arguments = recipe.Arguments + $" --port 0 --save-root \"{saveRoot}\""
            + $" --game-mode {(solo ? "single-player" : "multiplayer")} --difficulty {difficulty.ToString().ToLowerInvariant()}"
            + recipe.NewGameCampaignArguments(start, hero.Mode, enableNativeCampaign);
        var process = new Process {
            StartInfo = new ProcessStartInfo(recipe.Executable, arguments) {
                WorkingDirectory = recipe.WorkingDirectory, UseShellExecute = false, CreateNoWindow = true,
                RedirectStandardInput = true, RedirectStandardOutput = true, RedirectStandardError = true,
            },
            EnableRaisingEvents = true,
        };
        process.StartInfo.Environment["GODEVILUTION_MENU_CHILD"] = "1";
        process.StartInfo.Environment["GODEVILUTION_MENU_PASSWORD"] = password;
        process.StartInfo.Environment["GODEVILUTION_MENU_LOAD"] = start == LocalGameStart.Load ? "1" : "0";
        var realm = solo ? null : recipe.MultiplayerRealm;
        var token = realm is null ? hero.PrivateToken.ToString("N") : hero.TokenForLocalMultiplayer(realm);
        if (solo) {
            process.StartInfo.Environment["GODEVILUTION_MENU_SAVE"] = savePath!;
            process.StartInfo.Environment["GODEVILUTION_MENU_OWNER"] = token;
            process.StartInfo.Environment.Remove("GODEVILUTION_MENU_MULTIPLAYER_HEROES");
        } else {
            process.StartInfo.Environment.Remove("GODEVILUTION_MENU_SAVE");
            process.StartInfo.Environment.Remove("GODEVILUTION_MENU_OWNER");
            process.StartInfo.Environment["GODEVILUTION_MENU_MULTIPLAYER_HEROES"] = LocalMultiplayerHeroCheckpoint.DirectoryFor(liveParent);
        }
        var host = new LocalMenuHost(process, live, liveParent) { multiplayer = !solo };
        var ready = new HostStartup();
        process.OutputDataReceived += (_, line) => ready.Observe(line.Data);
        process.ErrorDataReceived += (_, line) => { if (!string.IsNullOrWhiteSpace(line.Data)) ready.Detail = line.Data; };
        process.Exited += (_, _) => ready.Ready.TrySetException(new IOException(
            ready.Detail ?? "The authoritative game host exited during startup."));

        try {
            cancellationToken.ThrowIfCancellationRequested();
            if (!process.Start()) throw new IOException("Could not start the authoritative game host.");
            process.BeginOutputReadLine();
            process.BeginErrorReadLine();
            var identity = await ready.Ready.Task.WaitAsync(
                TimeSpan.FromSeconds(start == LocalGameStart.Load ? 180 : 45), cancellationToken).ConfigureAwait(false);
            host.Connection = defaults with {
                Host = "127.0.0.1", Port = identity.Port,
                ResumeToken = token,
                ContentManifestHash = identity.Content, RulesetIdentityHash = identity.Ruleset,
                ExpectedGameMode = hero.Mode, GamePassword = password,
                MultiplayerRoster = realm is null ? null
                    : new MultiplayerRosterAdmission(new LocalHeroRoster(recipe.StorageDirectory), hero, "local:" + realm),
                RequestedCharacterClassId = hero.ClassId, RequestedCharacterName = hero.Name,
            };
            if (realm is not null) host.Advertise(discoveryDirectory, gameName, difficulty, password.Length != 0, realm);
            return host;
        } catch {
            await host.DisposeAsync().ConfigureAwait(false);
            throw;
        }
    }

    private static async Task RecoverArchiveAsync(LocalMenuHostRecipe recipe, LocalMenuHero hero, CancellationToken token)
    {
        token.ThrowIfCancellationRequested();
        var start = new ProcessStartInfo(recipe.Executable) {
            WorkingDirectory = recipe.WorkingDirectory, UseShellExecute = false, CreateNoWindow = true,
            RedirectStandardError = true, RedirectStandardOutput = true,
        };
        start.ArgumentList.Add(LocalMultiplayerHeroCheckpoint.RecoveryCommand);
        start.ArgumentList.Add(Path.GetFullPath(recipe.StorageDirectory));
        start.ArgumentList.Add(recipe.ArchiveSessionId(hero));
        using var process = Process.Start(start) ?? throw new IOException("Could not start multiplayer save recovery.");
        var errors = process.StandardError.ReadToEndAsync();
        var output = process.StandardOutput.ReadToEndAsync();
        try {
            await process.WaitForExitAsync(token).WaitAsync(TimeSpan.FromSeconds(45), token).ConfigureAwait(false);
            await output.ConfigureAwait(false);
            var detail = (await errors.ConfigureAwait(false)).Trim();
            if (process.ExitCode != 0)
                throw new IOException(detail + " Choose Use Last Saved Hero if the original game is unavailable.");
        } finally {
            if (!process.HasExited) {
                try { process.Kill(entireProcessTree: true); }
                catch (InvalidOperationException) when (process.HasExited) { }
                await process.WaitForExitAsync().WaitAsync(TimeSpan.FromSeconds(5)).ConfigureAwait(false);
            }
        }
    }

    private void Advertise(string directory, string name, GameDifficulty difficulty, bool isPrivate, string realm)
    {
        Directory.CreateDirectory(directory);
        advertisement = Path.Combine(directory, Guid.NewGuid().ToString("N") + ".json");
        var game = new LocalListedGame(name, Connection.Port, difficulty, isPrivate,
            Connection.ContentManifestHash, Connection.RulesetIdentityHash,
            process.Id, process.StartTime.ToUniversalTime().Ticks) { HeroRealm = realm };
        using var file = new FileStream(advertisement, FileMode.CreateNew, FileAccess.Write, FileShare.Read);
        JsonSerializer.Serialize(file, game);
    }

    public static IReadOnlyList<LocalListedGame> Browse(string directory, string contentHash)
    {
        if (!Directory.Exists(directory)) return [];
        var games = new List<LocalListedGame>();
        foreach (var path in Directory.EnumerateFiles(directory, "*.json").Take(128)) {
            if (!Guid.TryParseExact(Path.GetFileNameWithoutExtension(path), "N", out _)) continue;
            try {
                using var file = new FileStream(path, FileMode.Open, FileAccess.Read, FileShare.Read | FileShare.Delete);
                if (file.Length > 4096) continue;
                var game = JsonSerializer.Deserialize<LocalListedGame>(file);
                if (game is null || game.ContentHash != contentHash || game.Port is < 1 or > 65535
                    || !IsGameName(game.Name) || !IsHash(game.RulesetHash)
                    || game.HeroRealm is not null && !LocalMultiplayerHeroCheckpoint.IsDigest(game.HeroRealm)) continue;
                using var instance = Process.GetProcessById(game.ProcessId);
                if (!instance.HasExited && instance.StartTime.ToUniversalTime().Ticks == game.StartedAt)
                    games.Add(game);
            } catch (Exception error) when (error is IOException or JsonException or ArgumentException
                or InvalidOperationException or Win32Exception or UnauthorizedAccessException) {
                // Entries may be disappearing while their owner shuts down.
            }
        }
        return games.OrderBy(game => game.Name, StringComparer.OrdinalIgnoreCase).ToArray();
    }

    public static ClientConnectionOptions JoinOptions(ClientConnectionOptions defaults, LocalMenuHero hero,
        string address, int port, string password, LocalListedGame? localGame, LocalHeroRoster roster)
    {
        var loopback = address == "127.0.0.1" || address.Equals("localhost", StringComparison.OrdinalIgnoreCase);
        var match = loopback && localGame?.Port == port ? localGame : null;
        return defaults with {
            Host = address, Port = port,
            ResumeToken = match?.HeroRealm is { } realm
                ? hero.TokenForLocalMultiplayer(realm) : hero.TokenForMultiplayerHost(address, port),
            GamePassword = password,
            MultiplayerRoster = new MultiplayerRosterAdmission(roster, hero, match?.HeroRealm is { } localRealm
                ? "local:" + localRealm : FormattableString.Invariant($"tcp:{address.Trim().ToUpperInvariant()}:{port}")),
            RulesetIdentityHash = match?.RulesetHash ?? defaults.RulesetIdentityHash,
            RequestedCharacterName = hero.Name, RequestedCharacterClassId = hero.ClassId,
            ExpectedGameMode = GameMode.Multiplayer,
        };
    }

    public static bool IsGameName(string? name)
        => name is { Length: > 0 and <= 31 } && !string.IsNullOrWhiteSpace(name)
            && name.All(character => character is >= ' ' and <= '~');

    public static bool IsPassword(string? value)
        => value is { Length: <= 15 } && value.All(character => character is >= ' ' and <= '~');

    private static bool IsHash(string? value) => value is { Length: 64 } && value.All(Uri.IsHexDigit);

    public async ValueTask DisposeAsync()
    {
        if (disposed) return;
        disposed = true;
        var mayRemoveWorld = !multiplayer || Connection is null;
        try {
            // The operator loop also shuts down on EOF if the owning client exits unexpectedly.
            if (!process.HasExited) {
                process.StandardInput.Close();
                try { await process.WaitForExitAsync().WaitAsync(TimeSpan.FromSeconds(multiplayer ? 25 : 12)).ConfigureAwait(false); }
                catch (TimeoutException) {
                    if (!process.HasExited) process.Kill(entireProcessTree: true);
                    await process.WaitForExitAsync().WaitAsync(TimeSpan.FromSeconds(5)).ConfigureAwait(false);
                }
            }
            if (multiplayer && Connection is not null && process.ExitCode != 0)
                throw new IOException($"Could not finish saving multiplayer heroes. The live checkpoint is retained at '{liveDirectory}'.");
            mayRemoveWorld = true;
        } catch (InvalidOperationException) when (Connection is null) {
            // Startup may have failed before the process acquired a handle.
        } finally {
            process.Dispose();
            if (advertisement is not null) File.Delete(advertisement);
            var path = Path.GetFullPath(liveDirectory);
            if (mayRemoveWorld && Path.GetDirectoryName(path) == liveParent
                && Path.GetFileName(path).StartsWith("live-", StringComparison.Ordinal)
                && Guid.TryParseExact(Path.GetFileName(path)[5..], "N", out _) && Directory.Exists(path))
                Directory.Delete(path, recursive: true);
        }
    }

    private sealed class HostStartup
    {
        private const string PortPrefix = "Godevilution authoritative server listening on ";
        private const string ContentPrefix = "Content manifest: ";
        private const string RulesetPrefix = "Ruleset identity: ";
        private int port;
        private string? content, ruleset;
        public string? Detail { get; set; }
        public TaskCompletionSource<(int Port, string Content, string Ruleset)> Ready { get; } =
            new(TaskCreationOptions.RunContinuationsAsynchronously);

        public void Observe(string? line)
        {
            if (line is null) return;
            if (line.StartsWith(PortPrefix, StringComparison.Ordinal))
                int.TryParse(line.AsSpan(line.LastIndexOf(':') + 1), NumberStyles.None, CultureInfo.InvariantCulture, out port);
            else if (line.StartsWith(ContentPrefix, StringComparison.Ordinal)) content = line[ContentPrefix.Length..];
            else if (line.StartsWith(RulesetPrefix, StringComparison.Ordinal)) ruleset = line[RulesetPrefix.Length..];
            if (port is > 0 and <= 65535 && IsHash(content) && IsHash(ruleset))
                Ready.TrySetResult((port, content!, ruleset!));
        }
    }
}
