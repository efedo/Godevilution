[CmdletBinding()]
param(
    # DIABDAT.MPQ to use; remembered for later launches. Otherwise it is found automatically.
    [string]$DiabloArchive,
    # Skip native setup and start the authored content.
    [switch]$AuthoredContent,
    # Build or reuse the native setup and print the launch configuration without starting the game.
    [switch]$SetupOnly,
    [ValidateSet('Debug', 'Release')] [string]$ClientBuildConfiguration = 'Debug'
)

$ErrorActionPreference = 'Stop'
$repositoryRoot = (Resolve-Path -LiteralPath $PSScriptRoot).Path
$godotLauncher = Join-Path $repositoryRoot 'godot-client/run-local-client.ps1'
$setupRoot = Join-Path $repositoryRoot '.local/godot/native'
$packVariables = [ordered]@{
    playerPack = 'GODEVILUTION_NATIVE_PLAYER_PACK'
    scenePack = 'GODEVILUTION_NATIVE_SCENE_PACK'
    townerPack = 'GODEVILUTION_NATIVE_TOWNER_PACK'
    objectPack = 'GODEVILUTION_NATIVE_OBJECT_PACK'
    monsterPack = 'GODEVILUTION_NATIVE_MONSTER_PACK'
    itemPack = 'GODEVILUTION_NATIVE_ITEM_PACK'
    missilePack = 'GODEVILUTION_NATIVE_MISSILE_PACK'
    uiPack = 'GODEVILUTION_NATIVE_UI_PACK'
    audioPack = 'GODEVILUTION_NATIVE_AUDIO_PACK'
}

if (-not (Test-Path -LiteralPath $godotLauncher -PathType Leaf)) {
    throw "The Godot client launcher was not found at $godotLauncher."
}
if ($AuthoredContent -and ($SetupOnly -or $DiabloArchive)) {
    throw '-AuthoredContent cannot be combined with native setup options.'
}

function Read-NativeSetupForLaunch {
    # Share the publication mutex until the selected generation has a reader lease.
    $sceneRoot = Join-Path $repositoryRoot 'godot-client/Devilution.Client/assets/native-scenes'
    $lockPath = Join-Path $sceneRoot '.native-art-publication.lock'
    $wait = [Diagnostics.Stopwatch]::StartNew()
    while ($true) {
        try {
            $publication = [IO.File]::Open($lockPath, 'OpenOrCreate', 'ReadWrite', 'None')
            break
        } catch [IO.IOException] {
            if ($wait.Elapsed.TotalSeconds -ge 30) { throw }
            Start-Sleep -Milliseconds 25
        }
    }
    try {
        $state = Get-Content -LiteralPath (Join-Path $setupRoot 'current.json') -Raw | ConvertFrom-Json
        $lease = $null
        if (-not $SetupOnly) {
            $catalog = Join-Path $repositoryRoot ('godot-client/Devilution.Client/' + $state.scenePack.Substring('res://'.Length))
            if (-not (Test-Path -LiteralPath $catalog -PathType Leaf)) { throw "The published scene catalog disappeared: $catalog" }
            $lease = [IO.File]::Open((Join-Path (Split-Path $catalog -Parent) '.lease'), 'OpenOrCreate', 'Read', 'Read')
        }
        return @{ State = $state; Lease = $lease }
    } finally {
        $publication.Dispose()
    }
}

$launchArguments = @{}
$packs = @{}
$artLease = $null
if (-not $AuthoredContent) {
    # Native.Setup builds the profiles and art once per input fingerprint and reuses them afterwards.
    $setupArguments = @('run', '--project', (Join-Path $repositoryRoot 'tools/Native.Setup/Native.Setup.csproj'), '-c', 'Release', '--',
        'ensure', '--repository-root', $repositoryRoot, '--setup-root', $setupRoot)
    if ($DiabloArchive) { $setupArguments += @('--archive', [IO.Path]::GetFullPath($DiabloArchive)) }
    & dotnet @setupArguments
    $setupExit = $LASTEXITCODE
    if ($setupExit -eq 3) {
        if ($SetupOnly) { exit 3 }
        Write-Host 'Starting the authored content instead.'
    } elseif ($setupExit -ne 0) {
        throw "Native setup failed with exit $setupExit."
    } else {
        $setup = Read-NativeSetupForLaunch
        $state = $setup.State
        $artLease = $setup.Lease
        foreach ($name in $packVariables.Keys) { $packs[$packVariables[$name]] = [string]$state.$name }
        # One profile offers Warrior, Rogue and Sorcerer. Its saves live in its own sessions folder,
        # which setup keeps while a rebuild produces the same profile content.
        $sessionDirectory = Join-Path $state.profileDirectory 'sessions/local'
        $launchArguments = @{
            CathedralNativeTownProfileDirectory = $state.profileDirectory
            PersistenceMode = 'cohort'
            SessionDirectory = $sessionDirectory
        }
        if ($SetupOnly) {
            [ordered]@{
                ProfileDirectory = $state.profileDirectory
                SessionDirectory = $sessionDirectory
                Packs = $packs
            } | ConvertTo-Json -Depth 4
            exit 0
        }
    }
}

$previous = @{}
foreach ($variable in @($packVariables.Values) + 'GODEVILUTION_INTERACTIVE_SESSION_MENU') { $previous[$variable] = [Environment]::GetEnvironmentVariable($variable) }
try {
    foreach ($variable in $packs.Keys) { [Environment]::SetEnvironmentVariable($variable, $packs[$variable]) }
    $launchArguments.ClientBuildConfiguration = $ClientBuildConfiguration
    $env:GODEVILUTION_INTERACTIVE_SESSION_MENU = '1'
    & $godotLauncher @launchArguments
    $exitCode = $LASTEXITCODE
} finally {
    if ($null -ne $artLease) { $artLease.Dispose() }
    foreach ($variable in $previous.Keys) { [Environment]::SetEnvironmentVariable($variable, $previous[$variable]) }
}
exit $exitCode
