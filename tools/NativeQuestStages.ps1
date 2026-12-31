# Shared stage defaults for the journey and the server-only startup check.
$nativeQuestStages = [ordered]@{
    Town = @{ Schema = 19; Timeout = 180 }
    Cathedral = @{ Schema = 20; Mode = 'full'; Hero = 'warrior-l8.json'; Timeout = 720 }
    # Wounded Zhar can only be hit between retreats and heals 8/64 life a tick, which outpaces the
    # warrior-l8 hero and stalls warrior-l12. The lair hero covers the quest route; it is no evidence of balance.
    Catacombs = @{ Schema = 21; Mode = 'full'; Seed = 10; Hero = 'warrior-lair.json'; CatacombsOnly = $true; Fingerprint = 'catacombsQuestFingerprint' }
    Caves = @{ Schema = 22; Mode = 'full'; Hero = 'warrior-l12.json'; Timeout = 720 }
    SetLevels = @{ Schema = 23; Mode = 'full'; Seed = 10; Hero = 'warrior-l8.json'; SetLevel = 'Leoric'; Fingerprint = 'setLevelFingerprint' }
    Hell = @{ Schema = 24; Hero = 'warrior-l16.json'; Timeout = 720 }
    Betrayer = @{ Schema = 25; Mode = 'full'; Hero = 'warrior-lair.json'; Timeout = 720; Fingerprint = 'setLevelFingerprint' }
    Diablo = @{ Schema = 25; Mode = 'full'; Hero = 'warrior-lair.json'; Timeout = 1800; Fingerprint = 'setLevelFingerprint' }
}

$nativeQuestMaximumTimeout = 7200

# Seconds one launch may take. The limits above hold at 200 Hz; a slower server needs more wall time for the
# same game ticks, capped at four times (AcceptanceTickBudget.QuestWallSeconds) and at two hours.
function Get-NativeQuestTimeout($Definition, [int]$TickRateHz, [int]$QuitAfterSeconds, [bool]$ExplicitQuitAfter) {
    if (!$Definition.Timeout) { return $QuitAfterSeconds }
    # Doubles throughout: an integer argument picks the integer overload and rounds the factor.
    [double]$factor = if ($TickRateHz -gt 0) { [Math]::Min(4.0, [Math]::Max(1.0, 200.0 / $TickRateHz)) } else { 1.0 }
    $timeout = [Math]::Min($nativeQuestMaximumTimeout, [int][Math]::Ceiling($Definition.Timeout * $factor))
    if ($ExplicitQuitAfter) { return [Math]::Min($QuitAfterSeconds, $timeout) }
    return $timeout
}

function Get-NativeQuestStage([string]$Stage) {
    $definition = $nativeQuestStages[$Stage]
    if ($null -eq $definition) {
        throw "Unknown quest stage '$Stage'. Choose $($nativeQuestStages.Keys -join ', ')."
    }
    return $definition
}

function Resolve-NativeQuestJourneyOptions([string]$Stage, [string]$Mode, [uint32]$Seed,
    [bool]$ExplicitMode, [bool]$ExplicitSeed, [string]$SetLevel, [string]$Class) {
    if (!$Stage) { return @{ Mode = $Mode; Seed = $Seed } }
    $definition = Get-NativeQuestStage $Stage
    if (!$ExplicitMode -and $definition.Mode) { $Mode = $definition.Mode }
    if (!$ExplicitSeed -and $definition.ContainsKey('Seed')) { $Seed = $definition.Seed }
    if ([bool]$definition.SetLevel -ne [bool]$SetLevel -or ($SetLevel -and $Mode -ne 'full')) {
        throw 'SetLevels requires -QuestSetLevel and a full campaign.'
    }
    if ($definition.CatacombsOnly -and $Mode -ne 'full') {
        throw '-QuestStage Catacombs needs -QuestMode full to exercise all five quest owners.'
    }
    if ($Class -and $Stage -ne 'Diablo') { throw '-QuestClass requires -QuestStage Diablo.' }
    $hero = if ($Class) { "$($Class.ToLowerInvariant())-lair.json" } else { $definition.Hero }
    $testParticipant = if ($hero) { Join-Path $PSScriptRoot "native-test-heroes/$hero" }
    return @{ Mode = $Mode; Seed = $Seed; TestParticipantPath = $testParticipant }
}

function Assert-NativeQuestSetup([string]$Stage, $SetupState, [string]$ProfileRoot) {
    $definition = Get-NativeQuestStage $Stage
    if ($null -eq $SetupState -or $SetupState.schemaVersion -lt $definition.Schema -or
        (Resolve-Path -LiteralPath $SetupState.profileDirectory).ProviderPath -ne $ProfileRoot) {
        throw "Quest stage $Stage needs the current SetupOnly profile (schema $($definition.Schema) or newer)."
    }
    if ($definition.Fingerprint -and [string]::IsNullOrWhiteSpace($SetupState.($definition.Fingerprint))) {
        $maps = if ($definition.SetLevel) { 'set' } else { 'quest' }
        throw "The $Stage quest stage needs the private $maps maps from SetupOnly."
    }
}
