[CmdletBinding()]
param(
    [ValidateSet('Debug', 'Release')] [string]$ClientBuildConfiguration = 'Debug',
    # Reuse an existing setup; the run's session (save, roster and menu worlds) lives under its profile and is deleted.
    [string]$SetupStatePath,
    [string]$GodotExecutable
)

# Windowed Classic screen capture: drives the Classic front end and in-game screens automatically and writes the PNGs,
# outlined reference copies and manifest.json to .local/captures/classic-<stamp>. Only the latest capture is kept.
$ErrorActionPreference = 'Stop'
$repositoryRoot = Split-Path -Parent $PSScriptRoot
. (Join-Path $repositoryRoot 'godot-client/LocalClient.ProfileHelpers.ps1')

function Get-ClassicCaptureLaunchArguments([string]$Profile, [string]$Configuration) {
    # Native Town sessions must live under the profile's sessions directory; evidence is copied out afterwards.
    $session = Join-Path ([IO.Path]::GetFullPath($Profile)) (
        'sessions/classic-capture-' + $Configuration.ToLowerInvariant() + '-' + [guid]::NewGuid().ToString('N'))
    @{
        Automated = $true; AcceptancePhase = 'ClassicCapture'; PersistenceMode = 'cohort'
        CathedralNativeTownProfileDirectory = $Profile; SessionDirectory = $session
        ClientBuildConfiguration = $Configuration; TickRateHz = 20; QuitAfterSeconds = 480
    }
}

function Get-ClassicCaptureOutputDirectory([string]$RepositoryRoot, [datetime]$Now) {
    $root = Join-Path ([IO.Path]::GetFullPath($RepositoryRoot)) '.local/captures'
    return Join-Path $root ('classic-' + $Now.ToString('yyyyMMdd-HHmmss', [Globalization.CultureInfo]::InvariantCulture))
}

# Bounded retention: every other classic-<stamp> capture directory beside the kept one is removed.
function Remove-OlderClassicCaptures([string]$Keep) {
    $kept = [IO.Path]::GetFullPath($Keep)
    $root = Split-Path -Parent $kept
    if (-not (Test-Path -LiteralPath $root -PathType Container)) { return }
    foreach ($directory in Get-ChildItem -LiteralPath $root -Directory -Force) {
        if ($directory.Name -notmatch '^classic-\d{8}-\d{6}$' -or $directory.FullName -eq $kept) { continue }
        if (($directory.Attributes -band [IO.FileAttributes]::ReparsePoint) -ne 0) { throw "Refusing to remove a linked capture: $($directory.FullName)" }
        Remove-Item -LiteralPath $directory.FullName -Recurse -Force
    }
}

# Copies the screens and the manifest out of the session, then deletes the session (also after a failed run).
function Copy-ClassicCaptureEvidence([string]$Session, [string]$Destination) {
    if (-not (Test-Path -LiteralPath $Session -PathType Container)) { return $false }
    try {
        $manifest = Get-ChildItem -LiteralPath $Session -Recurse -File -Filter 'classiccapture.json' | Select-Object -First 1
        if ($null -eq $manifest) { return $false }
        New-Item -ItemType Directory -Path $Destination -Force | Out-Null
        Get-ChildItem -LiteralPath $manifest.DirectoryName -File -Filter '*.png' | Copy-Item -Destination $Destination -Force
        Copy-Item -LiteralPath $manifest.FullName -Destination (Join-Path $Destination 'manifest.json') -Force
        return $true
    } finally {
        Remove-Item -LiteralPath $Session -Recurse -Force
    }
}

if (-not $SetupStatePath) {
    $SetupStatePath = Join-Path $repositoryRoot '.local/godot/native/current.json'
    & (Join-Path $repositoryRoot 'run-godot-client.ps1') -SetupOnly
    if ($LASTEXITCODE -ne 0) { throw 'Native setup failed. Run run-godot-client.ps1 -SetupOnly first.' }
}
$destination = Get-ClassicCaptureOutputDirectory $repositoryRoot (Get-Date)
if (Test-Path -LiteralPath $destination) { throw "Capture output must be fresh: $destination" }
$setup = Read-PublishedNativeSetup $repositoryRoot $SetupStatePath
$previous = @{}
$captureError = $null
$copied = $false
try {
    $state = $setup.State
    $settings = @{
        GODEVILUTION_NATIVE_PLAYER_PACK = [string]$state.playerPack
        GODEVILUTION_NATIVE_SCENE_PACK = [string]$state.scenePack
        GODEVILUTION_NATIVE_TOWNER_PACK = [string]$state.townerPack
        GODEVILUTION_NATIVE_OBJECT_PACK = [string]$state.objectPack
        GODEVILUTION_NATIVE_MONSTER_PACK = [string]$state.monsterPack
        GODEVILUTION_NATIVE_ITEM_PACK = [string]$state.itemPack
        GODEVILUTION_NATIVE_MISSILE_PACK = [string]$state.missilePack
        GODEVILUTION_NATIVE_UI_PACK = [string]$state.uiPack
        GODEVILUTION_NATIVE_AUDIO_PACK = [string]$state.audioPack
        GODEVILUTION_NATIVE_MOVIE_PACK = [string]$state.moviePack
        GODEVILUTION_CLIENT_PERFORMANCE_OUTPUT = $null
        GODEVILUTION_CLIENT_FRAME_CAPTURE = $null
        GODEVILUTION_INTERFACE = $null
        MSBUILDDISABLENODEREUSE = '1'; DOTNET_CLI_USE_MSBUILD_SERVER = '0'; UseSharedCompilation = 'false'
    }
    if ([string]::IsNullOrWhiteSpace($settings.GODEVILUTION_NATIVE_UI_PACK)) { throw 'The Classic capture needs the native UI pack.' }
    foreach ($name in $settings.Keys) { $previous[$name] = [Environment]::GetEnvironmentVariable($name) }
    foreach ($name in $settings.Keys) { [Environment]::SetEnvironmentVariable($name, $settings[$name]) }
    $launch = Get-ClassicCaptureLaunchArguments $state.profileDirectory $ClientBuildConfiguration
    if ($GodotExecutable) { $launch.GodotExecutable = $GodotExecutable }
    Write-Host 'Capturing the Classic screens in a normal window; the run drives itself, please leave its controls alone.'
    try {
        & (Join-Path $repositoryRoot 'godot-client/run-local-client.ps1') @launch
        $exitCode = $LASTEXITCODE
    } finally {
        $copied = Copy-ClassicCaptureEvidence $launch.SessionDirectory $destination
    }
    if ($exitCode -ne 0) { throw "Classic capture failed with exit $exitCode. Partial evidence: $destination" }
} catch {
    $captureError = $_
    throw
} finally {
    try {
        $setup.Lease.Dispose()
        foreach ($name in $previous.Keys) { [Environment]::SetEnvironmentVariable($name, $previous[$name]) }
        if ($copied) { Remove-OlderClassicCaptures $destination }
    } finally {
        try { & (Join-Path $PSScriptRoot 'check-temp-leaks.ps1') }
        catch {
            if ($null -eq $captureError) { throw }
            Write-Warning $_.Exception.Message
        }
    }
}
Write-Host "Classic capture: $destination"
