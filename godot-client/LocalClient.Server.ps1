function Get-LocalServerExecutable([string]$RepositoryRoot, [string]$Configuration) {
    Join-Path $RepositoryRoot "server/src/Devilution.Server/bin/$Configuration/net10.0/Devilution.Server.exe"
}

function Build-LocalAuthoritativeServer([string]$RepositoryRoot, [string]$Configuration) {
    $serverProject = Join-Path $RepositoryRoot 'server/src/Devilution.Server/Devilution.Server.csproj'
    & dotnet build $serverProject -c $Configuration --nologo -m:1 -nodeReuse:false -p:UseSharedCompilation=false
    if ($LASTEXITCODE -ne 0) { throw 'Could not build the authoritative server.' }
}

function Get-NativeTownServerContentArguments($Profile) {
    $arguments = '--content-root "{0}" --content-id {1} --content-version {2} --game-adapter {3}' -f
        $Profile.ContentRoot, $Profile.Metadata.classProfile.contentId, $Profile.Metadata.classProfile.contentVersion,
        $Profile.Metadata.adapterId
    foreach ($overlay in @($Profile.PopulationRoot, $Profile.RuntimeRoot, $Profile.TownRoot,
            $Profile.CatacombsRoot, $Profile.CavesRoot, $Profile.HellRoot)) {
        if ($overlay) { $arguments += ' --content-overlay "{0}"' -f $overlay }
    }
    if ($Profile.CathedralQuestRoot) {
        $arguments += ' --cathedral-quest-content "{0}"' -f $Profile.CathedralQuestRoot
    }
    return $arguments
}

function Stop-OwnedLocalProcess($Process, [ValidateRange(1, 60000)] [int]$TimeoutMilliseconds = 5000) {
    if ($null -eq $Process -or $Process.HasExited) { return }
    try {
        $Process.Kill()
    } catch {
        # A natural exit between HasExited and Kill does not require cleanup.
        if (-not $Process.HasExited) { throw }
    }
    if (-not $Process.HasExited -and -not $Process.WaitForExit($TimeoutMilliseconds) -and -not $Process.HasExited) {
        throw "Owned process $($Process.Id) did not terminate within $TimeoutMilliseconds ms after cleanup."
    }
}

function Start-SessionServer([int]$ListenPort, [string]$LogPrefix, [hashtable]$Launch) {
    $questJourney = $Launch.AcceptancePhase -in @('NativeQuestJourney', 'NativeQuestResume')
    $startingArguments = $Launch.StartingArguments
    if ($Launch.AcceptancePhase -eq 'NativeQuestJourney') {
        $startingArguments = '--starting-level 0 --random-seed {0} --native-quests {1}' -f $Launch.QuestSeed, $Launch.QuestMode
    } elseif ($questJourney) {
        $startingArguments = '--starting-level 0'
    }
    # Quest runs compare the restored hero with the save, so monsters must not act before the client joins.
    if ($questJourney) { $startingArguments += ' --hold-clock-until-join true' }
    $checkpointPath = Join-Path $Launch.SessionDirectory 'save/authoritative-cohort.json'
    $restoringCohort = $Launch.PersistenceMode -eq 'cohort' -and (Test-Path -LiteralPath $checkpointPath -PathType Leaf)
    $resumeContentHash = $null
    if ($Launch.AcceptancePhase -eq 'NativeQuestJourney' -and $restoringCohort) {
        throw 'A new native quest journey requires a fresh session without a checkpoint.'
    }
    if ($Launch.AcceptancePhase -eq 'NativeQuestResume') {
        if (!$restoringCohort) { throw 'A native quest resume requires an existing cohort checkpoint.' }
        # Pin the retained world before the host can publish a new checkpoint.
        $checkpoint = Get-Content -LiteralPath $checkpointPath -Raw | ConvertFrom-Json
        $resumeContentHash = [string]$checkpoint.Identity.ContentManifestHash
        if ($resumeContentHash -cnotmatch '^[0-9a-fA-F]{64}$') {
            throw 'The native quest checkpoint has an invalid content identity.'
        }
    }
    $commandTimingArguments = if ($Launch.CommandTimingTrace) { '--command-timing-trace true' } else { '' }
    $testParticipantArguments = if ($Launch.TestParticipantPath) { '--test-participant "{0}"' -f [IO.Path]::GetFullPath($Launch.TestParticipantPath) } else { '' }
    $serverArguments = '--port {0} --protocol-version 0.2.0 --game-mode {4} --command-scheduling clock-gated --save-root "{1}/save" {2} {3} --persistence-mode {5} {6} {7} --tick-rate {8}' -f $ListenPort, $Launch.SessionDirectory, $startingArguments, $Launch.ContentArguments, $Launch.GameMode, $Launch.PersistenceMode, $commandTimingArguments, $testParticipantArguments, $Launch.TickRateHz
    $stdoutPath = Join-Path $Launch.CaptureRoot ($LogPrefix + '.stdout.log')
    $stderrPath = Join-Path $Launch.CaptureRoot ($LogPrefix + '.stderr.log')
    $savedMenuEnvironment = @{}
    try {
        if ($Launch['DiabloArchiveOwner']) {
            # Exercise the same Save Game permission and archive writer as the normal local menu.
            # PowerShell binds $null as an empty string, which .NET 9+ keeps in the environment.
            $menu = @{
                GODEVILUTION_MENU_CHILD = '1'
                GODEVILUTION_MENU_OWNER = $Launch.DiabloArchiveOwner
                GODEVILUTION_MENU_SAVE = Join-Path $Launch.SessionDirectory 'diablo-victory.zip'
                GODEVILUTION_MENU_LOAD = '0'
                GODEVILUTION_MENU_PASSWORD = [NullString]::Value
                GODEVILUTION_MENU_MULTIPLAYER_HEROES = [NullString]::Value
            }
            foreach ($variable in $menu.Keys) {
                $previous = [Environment]::GetEnvironmentVariable($variable)
                $savedMenuEnvironment[$variable] = if ($null -eq $previous) { [NullString]::Value } else { $previous }
                [Environment]::SetEnvironmentVariable($variable, $menu[$variable])
            }
        }
        $serverProcess = Start-Process -FilePath $Launch.Executable -ArgumentList $serverArguments -WorkingDirectory $Launch.RepositoryRoot -WindowStyle Hidden -RedirectStandardOutput $stdoutPath -RedirectStandardError $stderrPath -PassThru
    } finally {
        foreach ($variable in $savedMenuEnvironment.Keys) {
            [Environment]::SetEnvironmentVariable($variable, $savedMenuEnvironment[$variable])
        }
    }
    try {
        Write-GodevilutionTempOwner $Launch.CaptureRoot $serverProcess -Child
        # Retain the native handle before startup polling can observe an
        # exit. Terminal evidence must come from this owned handle, never
        # a PID lookup after termination or a synthesized exit code.
        $null = $serverProcess.Handle
        $actualPort = $null
        $contentHash = $null
        $rulesetHash = $null
        $gameMode = $null
        $commandScheduling = $null
        $persistence = $null
        # A populated Caves/Hell cohort reconstructs every visited native floor before binding.
        # Keep new-world failures quick, but allow the bounded cold restore to finish in Debug.
        $startupTimeoutSeconds = if ($restoringCohort) { 180 } else { 30 }
        for ($attempt = 0; $attempt -lt ($startupTimeoutSeconds * 4); $attempt++) {
            if ($serverProcess.HasExited) { throw "Authoritative server exited during startup. See $stderrPath" }
            # A [string] keeps -match scalar, so a partly written log still sets $Matches.
            $output = [string](Get-Content -LiteralPath $stdoutPath -Raw -ErrorAction SilentlyContinue)
            if ($output -match 'listening on [^:]+:(\d+)') { $actualPort = [int]$Matches[1] }
            if ($output -match 'Content manifest: ([0-9a-fA-F]{64})') { $contentHash = $Matches[1] }
            if ($output -match 'Ruleset identity: ([0-9a-fA-F]{64})') { $rulesetHash = $Matches[1] }
            if ($output -match 'Game mode: (\w+)') { $gameMode = $Matches[1] }
            if ($output -match 'Command scheduling: ([a-z-]+)') { $commandScheduling = $Matches[1] }
            if ($output -match 'Persistence: (complete cohort|legacy per-session)') { $persistence = $Matches[1] }
            if ($actualPort -and $contentHash -and $rulesetHash -and $gameMode -and $commandScheduling -and $persistence) { break }
            Start-Sleep -Milliseconds 250
        }
        if (-not ($actualPort -and $contentHash -and $rulesetHash -and $gameMode -and $commandScheduling -and $persistence)) {
            $lastStage = @($output -split '\r?\n' | Where-Object { $_ -like 'Server startup:*' } | Select-Object -Last 1)
            throw "Timed out waiting for the authoritative server identity after $startupTimeoutSeconds s. Last stage: $lastStage. See $stdoutPath and $stderrPath"
        }
        if ($gameMode -ne $Launch.ExpectedGameMode) { throw "Unexpected server mode: $gameMode" }
        if ($commandScheduling -ne 'clock-gated') { throw "Unexpected command scheduling: $commandScheduling" }
        $expectedPersistence = if ($Launch.PersistenceMode -eq 'cohort') { 'complete cohort' } else { 'legacy per-session' }
        if ($persistence -cne $expectedPersistence) { throw "Unexpected server persistence mode: $persistence" }
        if ($Launch.ContentPin -and $contentHash -cne $Launch.ContentPin.Hash) {
            throw $Launch.ContentPin.Message
        }
        if ($Launch.NativeTownProfile) {
            $pinnedHash = $Launch.NativeTownProfile.Metadata.contentManifestHash
            $baseHash = $contentHash
            if ($questJourney) {
                $baseHash = if ($output -cmatch '(?m)^Base content identity: ([0-9a-fA-F]{64})\r?$') { $Matches[1] }
            }
            if ($baseHash -cne $pinnedHash) {
                throw 'The native Town host loaded a different content identity than the compiled Town-enabled profile.'
            }
            if ($questJourney) {
                $expectedHash = if ($Launch.AcceptancePhase -eq 'NativeQuestResume') { $resumeContentHash }
                    elseif ($output -cmatch '(?m)^New quest campaign identity: ([0-9a-fA-F]{64})\r?$') { $Matches[1] }
                if (!$expectedHash -or $expectedHash -ceq $baseHash -or $contentHash -cne $expectedHash) {
                    throw 'The native Town host loaded a different content identity than the selected quest campaign.'
                }
            }
        }
        return [pscustomobject]@{ Process = $serverProcess; Port = $actualPort; ContentHash = $contentHash; RulesetHash = $rulesetHash; Mode = $gameMode; Persistence = $persistence }
    } catch {
        if ($null -ne $serverProcess) {
            try {
                Stop-OwnedLocalProcess $serverProcess
            } catch { Write-Warning "Could not stop the failed server process: $($_.Exception.Message)" }
            try { $serverProcess.Dispose() }
            catch { Write-Warning "Could not dispose the failed server process: $($_.Exception.Message)" }
        }
        throw
    }
}
