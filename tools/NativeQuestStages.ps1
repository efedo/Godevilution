# Shared stage defaults for the journey and the server-only startup check.
$nativeQuestStages = [ordered]@{
    Town = @{ Schema = 19; Timeout = 180 }
    Cathedral = @{ Schema = 20; Mode = 'full'; Hero = 'warrior-l8.json'; Timeout = 720 }
    Catacombs = @{ Schema = 21; Mode = 'full'; Seed = 10; Hero = 'warrior-l8.json'; Missiles = $true; CatacombsOnly = $true; Fingerprint = 'catacombsQuestFingerprint' }
    Caves = @{ Schema = 22; Mode = 'full'; Hero = 'warrior-l12.json'; Missiles = $true; Timeout = 720 }
    SetLevels = @{ Schema = 23; Mode = 'full'; Seed = 10; Hero = 'warrior-l8.json'; Missiles = $true; SetLevel = 'Leoric'; Fingerprint = 'setLevelFingerprint' }
    Hell = @{ Schema = 24; Hero = 'warrior-l16.json'; Missiles = $true; Timeout = 720 }
    Betrayer = @{ Schema = 25; Mode = 'full'; Hero = 'warrior-l16.json'; Missiles = $true; Timeout = 720; Fingerprint = 'setLevelFingerprint' }
    Diablo = @{ Schema = 25; Mode = 'full'; Hero = 'warrior-l16.json'; Missiles = $true; Timeout = 1800; Fingerprint = 'setLevelFingerprint' }
}

function Get-NativeQuestStage([string]$Stage) {
    $definition = $nativeQuestStages[$Stage]
    if ($null -eq $definition) {
        throw "Unknown quest stage '$Stage'. Choose $($nativeQuestStages.Keys -join ', ')."
    }
    return $definition
}

function Resolve-NativeQuestJourneyOptions([string]$Stage, [string]$Mode, [uint32]$Seed,
    [bool]$ExplicitMode, [bool]$ExplicitSeed, [string]$SetLevel) {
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
    $testParticipant = if ($definition.Hero) { Join-Path $PSScriptRoot "native-test-heroes/$($definition.Hero)" }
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
