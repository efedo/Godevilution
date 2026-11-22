[CmdletBinding()]
param(
    [Parameter(Mandatory)] [string]$ProfileDirectory,
    [ValidateNotNullOrEmpty()] [string[]]$Stage
)

$ErrorActionPreference = 'Stop'
$repositoryRoot = Split-Path $PSScriptRoot -Parent
. (Join-Path $PSScriptRoot 'NativeQuestStages.ps1')
. (Join-Path $PSScriptRoot 'NativeTownProfile.ps1')
. (Join-Path $PSScriptRoot 'TempHygiene.ps1')
. (Join-Path $repositoryRoot 'godot-client/LocalClient.ProfileHelpers.ps1')
. (Join-Path $repositoryRoot 'godot-client/LocalClient.Server.ps1')

foreach ($name in $Stage) { $null = Get-NativeQuestStage $name }
$stages = @($nativeQuestStages.Keys | Where-Object { !$Stage -or $_ -in $Stage })
try {
    $profileRoot = (Resolve-Path -LiteralPath $ProfileDirectory).ProviderPath
    $profile = Get-CathedralNativeTownProfile $profileRoot
    if (!$profile.AllClass) { throw 'Quest stages require a published all-class native Town profile.' }
    # The setup publishes this pointer atomically. The probe reads only server content.
    $setupPath = Join-Path (Split-Path $profileRoot -Parent) 'current.json'
    $setupState = Get-Content -LiteralPath $setupPath -Raw | ConvertFrom-Json
    $null = Build-LocalAuthoritativeServer $repositoryRoot 'Debug'
    $executable = Get-LocalServerExecutable $repositoryRoot 'Debug'
    $contentArguments = Get-NativeTownServerContentArguments $profile
} catch {
    $detail = $_.Exception.Message -replace '[\r\n]+', ' '
    foreach ($name in $stages) { "$name FAIL $detail" }
    exit 1
}

$runStage = {
    param($Name, $RepositoryRoot, $ScratchRoot, $ProfileRoot, $SetupState, $Profile, $Executable, $ContentArguments)

    $ErrorActionPreference = 'Stop'
    . (Join-Path $RepositoryRoot 'tools/NativeQuestStages.ps1')
    . (Join-Path $RepositoryRoot 'tools/TempHygiene.ps1')
    . (Join-Path $RepositoryRoot 'godot-client/LocalClient.Server.ps1')
    $directory = Join-Path $ScratchRoot $Name
    $phase = 'new'
    $timer = [Diagnostics.Stopwatch]::StartNew()
    try {
        Assert-NativeQuestSetup $Name $SetupState $ProfileRoot
        $definition = Get-NativeQuestStage $Name
        $options = Resolve-NativeQuestJourneyOptions $Name 'pooled' 0 $false $false $definition.SetLevel
        $null = [IO.Directory]::CreateDirectory($directory)
        $launch = @{
            Executable = $Executable; RepositoryRoot = $RepositoryRoot
            SessionDirectory = $directory; CaptureRoot = $directory
            GameMode = 'single-player'; ExpectedGameMode = 'SinglePlayer'
            PersistenceMode = 'cohort'; TickRateHz = 20
            ContentArguments = $ContentArguments; NativeTownProfile = $Profile
            AcceptancePhase = 'NativeQuestJourney'; QuestMode = $options.Mode; QuestSeed = $options.Seed
            TestParticipantPath = $options.TestParticipantPath
        }
        # Readiness includes the host's initial checkpoint. Finish this process before reusing its save root.
        $initial = Start-SessionServer 0 $phase $launch
        try {
            $initialPid = $initial.Process.Id
            $initialStart = $initial.Process.StartTime
        } finally {
            try { Stop-OwnedLocalProcess $initial.Process } finally { $initial.Process.Dispose() }
        }

        $phase = 'resume'
        $launch.AcceptancePhase = 'NativeQuestResume'
        $launch.TestParticipantPath = $null
        $resumed = Start-SessionServer 0 $phase $launch
        try {
            if ($resumed.Process.Id -eq $initialPid -and $resumed.Process.StartTime -eq $initialStart) {
                throw 'Resume reused the New Game host.'
            }
            if ($resumed.ContentHash -cne $initial.ContentHash -or $resumed.RulesetHash -cne $initial.RulesetHash) {
                throw 'Fresh host changed the campaign content or ruleset identity.'
            }
        } finally {
            try { Stop-OwnedLocalProcess $resumed.Process } finally { $resumed.Process.Dispose() }
        }
        return @{ Passed = $true; Line = ('{0} PASS New Game and fresh-host resume ({1:F1} s)' -f $Name, $timer.Elapsed.TotalSeconds) }
    } catch {
        $stderr = Join-Path $directory "$phase.stderr.log"
        $detail = $_.Exception.Message -replace '\. See .*$', '.'
        $serverError = Get-Content -LiteralPath $stderr -TotalCount 1 -ErrorAction SilentlyContinue
        if ($serverError) { $detail += " $serverError" }
        $detail = $detail -replace '[\r\n]+', ' '
        return @{ Passed = $false; Line = "$Name FAIL $phase - $detail" }
    }
}

$scratchParent = Join-Path $repositoryRoot '.local'
$scratchRoot = Join-Path $scratchParent ('Godevilution-QuestStartup-' + [guid]::NewGuid().ToString('N'))
Assert-NoCathedralReparsePoint $scratchParent
$workers = [Collections.Generic.List[object]]::new()
$pool = $null
$failed = $false
$previousSeed = $env:GODEVILUTION_NATIVE_CATACOMBS_SEED
try {
    $null = [IO.Directory]::CreateDirectory($scratchRoot)
    $owner = [Diagnostics.Process]::GetCurrentProcess()
    try { Write-GodevilutionTempOwner $scratchRoot $owner } finally { $owner.Dispose() }
    $env:GODEVILUTION_NATIVE_CATACOMBS_SEED = $null
    # Overlap independent cold restores while leaving cores free for host warm-up.
    $parallelism = [Math]::Min($stages.Count, [Math]::Max(1, [int][Math]::Floor([Environment]::ProcessorCount / 2)))
    $pool = [RunspaceFactory]::CreateRunspacePool(1, $parallelism)
    $pool.Open()
    foreach ($name in $stages) {
        $shell = [PowerShell]::Create()
        $worker = @{ Name = $name; Shell = $shell; Pending = $null }
        $workers.Add($worker)
        $shell.RunspacePool = $pool
        $null = $shell.AddScript($runStage.ToString()).AddArgument($name).AddArgument($repositoryRoot).
            AddArgument($scratchRoot).AddArgument($profileRoot).AddArgument($setupState).AddArgument($profile).
            AddArgument($executable).AddArgument($contentArguments)
        $worker.Pending = $shell.BeginInvoke()
    }
    foreach ($worker in $workers) {
        try {
            $result = $worker.Shell.EndInvoke($worker.Pending)
            if ($result.Count -ne 1 -or !$result[0].Line) { throw 'The stage did not return a startup result.' }
            $result[0].Line
            if (!$result[0].Passed) { $failed = $true }
        } catch {
            $failed = $true
            $detail = $_.Exception.Message -replace '[\r\n]+', ' '
            "$($worker.Name) FAIL $detail"
        } finally { $worker.Pending = $null }
    }
} finally {
    try {
        # Even if scheduling fails, let started workers finish their bounded process cleanup.
        foreach ($worker in $workers) {
            try {
                if ($worker.Pending) { $null = $worker.Shell.EndInvoke($worker.Pending) }
            } catch {} finally { $worker.Shell.Dispose() }
        }
    } finally {
        try { if ($pool) { $pool.Dispose() } } finally {
            $env:GODEVILUTION_NATIVE_CATACOMBS_SEED = $previousSeed
            Remove-GodevilutionDirectory $scratchParent $scratchRoot
        }
    }
}
if ($failed) { exit 1 }
exit 0
