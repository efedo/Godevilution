[CmdletBinding()]
param(
    # DIABDAT.MPQ to use; remembered for later launches. Otherwise it is found automatically.
    [string]$DiabloArchive,
    # Skip native setup and start the authored content.
    [switch]$AuthoredContent,
    # Build or reuse the native setup and print the launch configuration without starting the game.
    [switch]$SetupOnly,
    [ValidateSet('Debug', 'Release')] [string]$ClientBuildConfiguration = 'Debug',
    # Interface for this run only: Classic (the original 640x480 UI) or Debug (developer panels).
    # Omitted, the client uses the choice saved in settings.cfg, which defaults to Classic; Insert switches at runtime.
    # With -Interface the run is forced: the Insert switch does nothing and the saved choice is kept.
    [ValidateSet('Classic', 'Debug')] [string]$Interface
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
    moviePack = 'GODEVILUTION_NATIVE_MOVIE_PACK'
}

if (-not (Test-Path -LiteralPath $godotLauncher -PathType Leaf)) {
    throw "The Godot client launcher was not found at $godotLauncher."
}
if ($AuthoredContent -and ($SetupOnly -or $DiabloArchive)) {
    throw '-AuthoredContent cannot be combined with native setup options.'
}

. (Join-Path $repositoryRoot 'godot-client/LocalClient.ProfileHelpers.ps1')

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
        $setup = Read-PublishedNativeSetup $repositoryRoot (Join-Path $setupRoot 'current.json') -WithoutLease:$SetupOnly
        $state = $setup.State
        $artLease = $setup.Lease
        foreach ($name in $packVariables.Keys) { $packs[$packVariables[$name]] = [string]$state.$name }
        # One profile offers Warrior, Rogue and Sorcerer. Its saves live in its own sessions folder,
        # which setup keeps while a rebuild produces the same profile content.
        $sessionDirectory = Join-Path $state.profileDirectory 'sessions/local'
        $launchArguments = @{
            CathedralNativeTownProfileDirectory = $state.profileDirectory
            PersistenceMode = 'cohort'
            NativeCampaignProfile = $true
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
foreach ($variable in @($packVariables.Values) + 'GODEVILUTION_INTERACTIVE_SESSION_MENU' + 'GODEVILUTION_INTERFACE') { $previous[$variable] = [Environment]::GetEnvironmentVariable($variable) }
try {
    foreach ($variable in $packs.Keys) { [Environment]::SetEnvironmentVariable($variable, $packs[$variable]) }
    $launchArguments.ClientBuildConfiguration = $ClientBuildConfiguration
    $env:GODEVILUTION_INTERACTIVE_SESSION_MENU = '1'
    if ($Interface) { $env:GODEVILUTION_INTERFACE = $Interface }
    & $godotLauncher @launchArguments
    $exitCode = $LASTEXITCODE
} finally {
    if ($null -ne $artLease) { $artLease.Dispose() }
    foreach ($variable in $previous.Keys) { [Environment]::SetEnvironmentVariable($variable, $previous[$variable]) }
}
exit $exitCode
