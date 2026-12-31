[CmdletBinding()]
param(
    [Parameter(Mandatory)] [string]$ProfileDirectory,
    [string]$GodotExecutable,
    [ValidateRange(1, 7200)] [int]$QuitAfterSeconds = 3600,
    [ValidateSet('Debug', 'Release')] [string]$ServerBuildConfiguration = 'Debug',
    [switch]$CommandTimingTrace,
    [ValidateSet('Cathedral', 'Catacombs', 'Caves', 'Hell')] [string]$Section,
    # Legacy depth arguments still work; -Section supplies its own four-floor range and played hero.
    # An omitted section is inferred from TargetDepth; legacy Cathedral runs may still start fresh.
    [ValidateRange(1, 16)] [int]$TargetDepth = 4,
    # Development runs may skip kills before this floor; the default is the section's first floor.
    [ValidateRange(1, 16)] [int]$FirstFightDepth = 1,
    [string]$TestParticipant,
    # Legacy opt-in to deep profile inputs; -Section Caves/Hell enables it automatically.
    [Alias('IncludeHell')] [switch]$IncludeCaves,
    # Optional C2 dungeon seed; omitted preserves the existing fixed seed 2588.
    [Nullable[System.UInt32]]$CatacombsSeed,
    [switch]$RequireTrappedDoor,
    [switch]$RequireTrappedSarcophagus,
    [switch]$RequireShrine,
    [switch]$RequireThemeObject,
    # All-class profile only: run windowed and capture each floor, fight target and its corpse.
    # With -QuestStage Diablo: show the fight and the ending movies, and keep their frames in .local/captures.
    # With -QuestStage SetLevels: run windowed and keep pictures of the quest level in .local/captures.
    [switch]$Visible,
    # Development runs: server simulation rate for both phases; acceptance evidence uses the default 20 Hz.
    [ValidateRange(1, 200)] [int]$TickRateHz = 20,
    [switch]$TownSmoke,
    [string]$QuestStage,
    [ValidateSet('pooled', 'full')] [string]$QuestMode = 'pooled',
    [uint32]$QuestSeed = 0,
    [ValidateSet('Leoric', 'Water', 'Chamber')] [string]$QuestSetLevel,
    # Diablo only: the class whose ending is played; the default is the Warrior.
    [ValidateSet('Warrior', 'Rogue', 'Sorcerer')] [string]$QuestClass,
    # Diablo only: keep the opened-seals checkpoint here, or start from it when it exists. Delete it after the batch.
    [string]$QuestCheckpoint
)

$ErrorActionPreference = 'Stop'
$repositoryRoot = (Resolve-Path -LiteralPath (Join-Path $PSScriptRoot '..')).ProviderPath
$profileRoot = (Resolve-Path -LiteralPath $ProfileDirectory).ProviderPath
# The separate Rogue depth profile (format 3) or the default all-class Town profile (format 6), played as the Warrior.
$allClassPath = Join-Path $profileRoot 'cathedral-native-all-class-town-playtest.json'
$allClass = Test-Path -LiteralPath $allClassPath -PathType Leaf
if ($QuestStage -and (!$allClass -or $TownSmoke -or ($Visible -and $QuestStage -notin @('Diablo', 'SetLevels')) -or $TestParticipant -or
    $PSBoundParameters.ContainsKey('CatacombsSeed') -or $RequireTrappedDoor -or
    $RequireTrappedSarcophagus -or $RequireShrine -or $RequireThemeObject)) {
    throw '-QuestStage needs an all-class native profile and a fresh headless campaign.'
}
if ($QuestStage) {
    . (Join-Path $PSScriptRoot 'NativeQuestStages.ps1')
    $questOptions = Resolve-NativeQuestJourneyOptions $QuestStage $QuestMode $QuestSeed (
        $PSBoundParameters.ContainsKey('QuestMode')) ($PSBoundParameters.ContainsKey('QuestSeed')) $QuestSetLevel $QuestClass
    $QuestMode = $questOptions.Mode
    $QuestSeed = $questOptions.Seed
} elseif ($QuestSetLevel) {
    throw 'SetLevels requires -QuestSetLevel and a full campaign.'
} elseif ($QuestClass) {
    throw '-QuestClass requires -QuestStage Diablo.'
}
if ($QuestCheckpoint) {
    if ($QuestStage -ne 'Diablo') { throw '-QuestCheckpoint requires -QuestStage Diablo.' }
    $localRoot = [IO.Path]::GetFullPath((Join-Path $repositoryRoot '.local')) + [IO.Path]::DirectorySeparatorChar
    $QuestCheckpoint = [IO.Path]::GetFullPath($(if ([IO.Path]::IsPathRooted($QuestCheckpoint)) { $QuestCheckpoint } else { Join-Path $repositoryRoot $QuestCheckpoint }))
    $QuestCheckpoint = $QuestCheckpoint.TrimEnd('\', '/')
    if (!$QuestCheckpoint.StartsWith($localRoot, [StringComparison]::OrdinalIgnoreCase)) {
        throw '-QuestCheckpoint must be a directory under .local.'
    }
    if (Test-Path -LiteralPath $QuestCheckpoint) {
        # Never copy an unrelated directory into the session root, or report a seed the checkpoint did not use.
        $start = Join-Path $QuestCheckpoint 'nativequestjourney.json'
        if (!(Test-Path -LiteralPath $start -PathType Leaf) -or
            (Get-Content -LiteralPath $start -Raw | ConvertFrom-Json).Step -ne 'seals-open') {
            throw "-QuestCheckpoint exists but is not a Diablo seals checkpoint: $QuestCheckpoint"
        }
        if ($PSBoundParameters.ContainsKey('QuestSeed') -or $PSBoundParameters.ContainsKey('QuestMode')) {
            throw 'A saved Diablo start keeps its own campaign; omit -QuestSeed and -QuestMode.'
        }
    }
}
if (!$QuestStage -and ($PSBoundParameters.ContainsKey('QuestMode') -or $PSBoundParameters.ContainsKey('QuestSeed'))) {
    throw '-QuestMode and -QuestSeed require -QuestStage.'
}
if ($TownSmoke) {
    if (-not $allClass -or $Visible -or $RequireTrappedDoor -or $RequireTrappedSarcophagus -or $RequireShrine -or $RequireThemeObject) {
        throw '-TownSmoke requires the all-class Town profile, headless, without required dungeon checks.'
    }
    if ($PSBoundParameters.ContainsKey('TickRateHz') -and $TickRateHz -ne 200) { throw '-TownSmoke runs at 200 Hz.' }
    $TickRateHz = 200
    $QuitAfterSeconds = [Math]::Min($QuitAfterSeconds, 120)
}
$profileMetadataPath = if ($allClass) { $allClassPath } else { Join-Path $profileRoot 'cathedral-native-depth-progression-playtest.json' }
$profileMetadata = Get-Content -LiteralPath $profileMetadataPath -Raw -ErrorAction Stop | ConvertFrom-Json
$depthProfileMetadata = if ($allClass) { $profileMetadata.classProfile } else { $profileMetadata }
$expectedFormat = if ($allClass) { 4 } else { 3 }
$expectedAdapter = if ($allClass) { 'devilution.diablo.cathedral-native-class-progression.v1' } else { 'devilution.diablo.cathedral-native-depth-progression.v1' }
$expectedPolicy = if ($allClass) { 'original-diablo-single-player-normal-all-classes-town-l1-l4' } else { 'original-diablo-single-player-normal-rogue-town-l1-l4' }
if (($allClass -and ($profileMetadata.formatVersion -ne 6 -or
        $profileMetadata.adapterId -cne 'devilution.diablo.cathedral-native-all-class-town.v1' -or
        @($profileMetadata.classes | Where-Object classId -eq 0).Count -ne 1)) -or
    $depthProfileMetadata.formatVersion -ne $expectedFormat -or
    $depthProfileMetadata.adapterId -cne $expectedAdapter -or
    $depthProfileMetadata.populationPolicy -cne $expectedPolicy -or
    $depthProfileMetadata.nativeDepth -ne 4 -or $depthProfileMetadata.nativePopulation -ne $true -or $depthProfileMetadata.nativePopulationClaim -ne $false -or
    [string]::Join(',', [string[]]@($depthProfileMetadata.depthSeeds)) -cne '2588,2588,1,4294967295' -or
    @($depthProfileMetadata.levels).Count -ne 4 -or @($depthProfileMetadata.routes).Count -ne 8 -or @($depthProfileMetadata.doorMappings).Count -ne 4) {
    throw 'The supplied directory is not the explicit native Town/L1-L4 profile.'
}

# Pure derivation shared with the managed journey; callable by launcher regression tests without Godot.
function Resolve-NativeDepthJourneySection([string]$Section, [uint32]$Target, [bool]$ExplicitTarget,
    [uint32]$FirstFight, [bool]$ExplicitFirstFight, [bool]$Sarc, [bool]$Door, [bool]$Shrine, [bool]$Theme) {
    if (-not ('Devilution.Client.Acceptance.NativeDepthJourneySection' -as [type])) {
        Add-Type -Path (Join-Path $repositoryRoot 'godot-client/Devilution.Client/Acceptance/NativeDepthJourneySection.cs') -ErrorAction Stop
    }
    [Devilution.Client.Acceptance.NativeDepthJourneySection]::Resolve($Section, $Target, $ExplicitTarget,
        $FirstFight, $ExplicitFirstFight, $Sarc, $Door, $Shrine, $Theme)
}
# Copies the frames out of the session, also after a failed run, and keeps only the latest set.
function Save-NativeEndingCapture([string]$Session, [string]$CaptureRoot, [string]$Filter = 'ending-*.png', [string]$Label = 'diablo-ending') {
    if (-not (Test-Path -LiteralPath $Session -PathType Container)) { return }
    $files = @(Get-ChildItem -LiteralPath $Session -Recurse -File -Filter $Filter)
    if ($files.Count -eq 0) { return }
    $name = "$Label-" + (Get-Date).ToString('yyyyMMdd-HHmmss', [Globalization.CultureInfo]::InvariantCulture)
    $destination = Join-Path $CaptureRoot $name
    New-Item -ItemType Directory -Path $destination -Force | Out-Null
    $files | Copy-Item -Destination $destination -Force
    Get-ChildItem -LiteralPath $Session -Recurse -File -Filter 'nativequestresume.json' | Copy-Item -Destination $destination -Force
    foreach ($old in Get-ChildItem -LiteralPath $CaptureRoot -Directory -Filter "$Label-*") {
        if ($old.Name -notmatch "^$Label-\d{8}-\d{6}`$" -or $old.Name -eq $name) { continue }
        if ($old.Attributes -band [IO.FileAttributes]::ReparsePoint) { throw "Refusing to remove a linked capture: $($old.FullName)" }
        [IO.Directory]::Delete($old.FullName, $true)
    }
    Write-Host "Windowed capture: $destination"
}
# Hell quests enter through the native Hell warp and require both deep profile inputs.
if ($QuestStage -in @('Hell', 'Betrayer', 'Diablo') -and !$Section) { $Section = 'Hell' }
# Town Smoke uses the standard Cathedral test hero and does not stage deeper server content.
if ($TownSmoke) {
    $Section = 'Cathedral'
    $TargetDepth = 4
    $FirstFightDepth = 1
    $IncludeCaves = $false
}
$sectionPlan = Resolve-NativeDepthJourneySection $Section $TargetDepth ($PSBoundParameters.ContainsKey('TargetDepth')) `
    $FirstFightDepth ($PSBoundParameters.ContainsKey('FirstFightDepth')) ([bool]$RequireTrappedSarcophagus) `
    ([bool]$RequireTrappedDoor) ([bool]$RequireShrine) ([bool]$RequireThemeObject)
$Section = $sectionPlan.Name
$StartDepth = $sectionPlan.StartDepth
$TargetDepth = $sectionPlan.TargetDepth
$FirstFightDepth = $sectionPlan.FirstFightDepth
if ($sectionPlan.NeedsDeepProfile) { $IncludeCaves = $true }
if (-not $allClass -and $StartDepth -ne 1) { throw 'Section warps require the all-class Town profile.' }

function Assert-NativeDepthHeroWarpFlags($Hero, [uint32]$Required) {
    # Older fixtures omit this optional field; strict-mode callers must still see native zero flags.
    $flags = if ($null -ne $Hero.PSObject.Properties['townWarpUnlocks']) { [uint32]$Hero.townWarpUnlocks } else { [uint32]0 }
    if ($flags -gt 7 -or ($flags -band $Required) -ne $Required) {
        throw "The played hero needs valid saved native pTownWarps flags including bit $Required."
    }
}

function Assert-NativeDepthJourneyDestination([bool]$AllClass, [bool]$IncludeCaves, [uint32]$TargetDepth, [uint32]$FirstFightDepth) {
    if (-not ('Devilution.Client.Acceptance.NativeDepthResumeEvidence' -as [type])) {
        Add-Type -Path (Join-Path $repositoryRoot 'godot-client/Devilution.Client/Acceptance/NativeDepthResumeEvidence.cs') -ErrorAction Stop
    }
    [Devilution.Client.Acceptance.NativeDepthResumeEvidence]::VerifyCavesOption($IncludeCaves, $AllClass, $TargetDepth, $FirstFightDepth)
}
Assert-NativeDepthJourneyDestination $allClass $IncludeCaves $TargetDepth $FirstFightDepth
if ($IncludeCaves -and -not (Test-Path -LiteralPath (Join-Path $profileRoot 'native_caves_population') -PathType Container)) {
    throw '-IncludeCaves requires the setup-built Caves metadata sidecar in this profile.'
}
if ($TargetDepth -ge 13 -and -not (Test-Path -LiteralPath (Join-Path $profileRoot 'native_hell_population') -PathType Container)) {
    throw 'L13-L16 requires the setup-built Hell metadata sidecar in this profile.'
}
$sessionDirectory = Join-Path $profileRoot ('sessions/depth-progression-' + [guid]::NewGuid().ToString('N'))
$launcher = Join-Path $repositoryRoot 'godot-client/run-local-client.ps1'
$arguments = @{
    PersistenceMode = 'cohort'; Headless = $true; Automated = $true
    SessionDirectory = $sessionDirectory; QuitAfterSeconds = $QuitAfterSeconds
    ServerBuildConfiguration = $ServerBuildConfiguration; TickRateHz = $TickRateHz
}
if (($RequireTrappedDoor -and $TargetDepth -lt 5) -or
    (-not $allClass -and ($PSBoundParameters.ContainsKey('CatacombsSeed') -or $RequireTrappedDoor))) {
    throw 'Catacombs seed and required-door checks need an all-class journey through L5 or deeper.'
}
if ($RequireTrappedSarcophagus -and (-not $allClass -or $TargetDepth -lt 4)) {
    throw '-RequireTrappedSarcophagus needs an all-class journey through L4 for the default-seed sarcophagus at (33,62).'
}
if ($RequireShrine -and (-not $allClass -or $TargetDepth -lt 5)) {
    throw '-RequireShrine needs an all-class journey through L5 or deeper.'
}
if ($RequireThemeObject -and (-not $allClass -or $TargetDepth -lt 5 -or -not $PSBoundParameters.ContainsKey('CatacombsSeed'))) {
    throw '-RequireThemeObject needs an all-class journey with an explicit -CatacombsSeed through L5 or deeper.'
}
if ($RequireTrappedDoor -and (-not $PSBoundParameters.ContainsKey('CatacombsSeed') -or $CatacombsSeed -ne 0 -or $TargetDepth -lt 7)) {
    throw '-RequireTrappedDoor needs -CatacombsSeed 0 and -TargetDepth 7 or 8 for the known L7 door at (68,74).'
}
if (-not $allClass -and ($TestParticipant -or $TargetDepth -ne 4 -or $Visible)) {
    throw '-TestParticipant, -TargetDepth and -Visible apply only to the all-class Town profile.'
}
if ($allClass) {
    $arguments.CathedralNativeTownProfileDirectory = $profileRoot
    if (-not $QuestStage -and -not $TestParticipant -and ($TownSmoke -or $StartDepth -gt 1 -or $PSBoundParameters.ContainsKey('Section'))) {
        $TestParticipant = Join-Path $PSScriptRoot ('native-test-heroes/' + $sectionPlan.HeroFile)
    }
    if ($TestParticipant) {
        $arguments.TestParticipantPath = (Resolve-Path -LiteralPath $TestParticipant).ProviderPath
        $hero = Get-Content -LiteralPath $arguments.TestParticipantPath -Raw | ConvertFrom-Json
        Assert-NativeDepthHeroWarpFlags $hero $sectionPlan.RequiredTownWarp
    }
} else { $arguments.CathedralNativeDepthProgressionProfileDirectory = $profileRoot }
$previousCatacombsSeed = $env:GODEVILUTION_NATIVE_CATACOMBS_SEED
$previousRequiredDoor = $env:GODEVILUTION_NATIVE_DEPTH_REQUIRE_TRAPPED_DOOR
$previousRequiredSarcophagus = $env:GODEVILUTION_NATIVE_DEPTH_REQUIRE_TRAPPED_SARCOPHAGUS
$previousRequiredShrine = $env:GODEVILUTION_NATIVE_DEPTH_REQUIRE_SHRINE
$previousRequiredThemeObject = $env:GODEVILUTION_NATIVE_DEPTH_REQUIRE_THEME_OBJECT
$previousDoorLevel = $env:GODEVILUTION_NATIVE_DEPTH_TRAPPED_DOOR_LEVEL
$previousDoorX = $env:GODEVILUTION_NATIVE_DEPTH_TRAPPED_DOOR_X
$previousDoorY = $env:GODEVILUTION_NATIVE_DEPTH_TRAPPED_DOOR_Y
# Native sprites are mandatory in this journey, including headless fights.
. (Join-Path $PSScriptRoot 'NativeMonsterPack.ps1')
. (Join-Path $PSScriptRoot 'NativeSpritePacks.ps1')
. (Join-Path $repositoryRoot 'godot-client/LocalClient.ProfileHelpers.ps1')
$previousUiPack = $env:GODEVILUTION_NATIVE_UI_PACK
$previousRequiredUi = $env:GODEVILUTION_NATIVE_DEPTH_REQUIRE_UI
$previousMissilePack = $env:GODEVILUTION_NATIVE_MISSILE_PACK
$previousRequiredMissileArt = $env:GODEVILUTION_NATIVE_DEPTH_REQUIRE_MISSILE_ART
$previousItemPack = $env:GODEVILUTION_NATIVE_ITEM_PACK
$previousRequiredItemArt = $env:GODEVILUTION_NATIVE_DEPTH_REQUIRE_ITEM_ART
$previousRequiredObjectArt = $env:GODEVILUTION_NATIVE_DEPTH_REQUIRE_OBJECT_ART
$previousMonsterPack = $env:GODEVILUTION_NATIVE_MONSTER_PACK
$previousRequiredMonsterArt = $env:GODEVILUTION_NATIVE_DEPTH_REQUIRE_MONSTER_ART
$previousCaves = $env:GODEVILUTION_NATIVE_DEPTH_CAVES
$previousTarget = $env:GODEVILUTION_NATIVE_DEPTH_TARGET
$previousFirstFight = $env:GODEVILUTION_NATIVE_DEPTH_FIRST_FIGHT
$previousSection = $env:GODEVILUTION_NATIVE_DEPTH_SECTION
$setup = $null
$journeyError = $null
try {
# Select setup defaults from one generation and hold its reader lease until
# the Journey and Resume launcher runs have both staged their packs.
$setupPath = Join-Path $repositoryRoot '.local/godot/native/current.json'
if ($QuestStage -or (Test-Path -LiteralPath $setupPath -PathType Leaf) -or @(
        $previousMonsterPack, $previousItemPack, $previousMissilePack, $previousUiPack |
            Where-Object { [string]::IsNullOrWhiteSpace($_) }).Count -ne 0) {
    $setup = Read-PublishedNativeSetup $repositoryRoot $setupPath
}
$setupState = if ($null -ne $setup) { $setup.State } else { $null }
$contentManifestHash = [string]$profileMetadata.contentManifestHash
if ($QuestStage) {
    $stageDefinition = Get-NativeQuestStage $QuestStage
    Assert-NativeQuestSetup $QuestStage $setupState $profileRoot
    $stagePacks = [ordered]@{
        GODEVILUTION_NATIVE_PLAYER_PACK = 'playerPack'
        GODEVILUTION_NATIVE_SCENE_PACK = 'scenePack'
        GODEVILUTION_NATIVE_TOWNER_PACK = 'townerPack'
        GODEVILUTION_NATIVE_UI_PACK = 'uiPack'
        GODEVILUTION_NATIVE_AUDIO_PACK = 'audioPack'
    }
    if ($stageDefinition.Hero) {
        $stagePacks['GODEVILUTION_NATIVE_MONSTER_PACK'] = 'monsterPack'
        $stagePacks['GODEVILUTION_NATIVE_ITEM_PACK'] = 'itemPack'
        $stagePacks['GODEVILUTION_NATIVE_OBJECT_PACK'] = 'objectPack'
        $stagePacks['GODEVILUTION_NATIVE_MISSILE_PACK'] = 'missilePack'
    }
    if ($stageDefinition.SetLevel) { $arguments.QuestSetLevel = $QuestSetLevel }
    if ($Visible -and $stageDefinition.SetLevel) {
        $arguments.Headless = $false
    } elseif ($Visible) {
        if ([string]::IsNullOrWhiteSpace($setupState.moviePack)) { throw 'The visible Diablo ending needs the native movie pack.' }
        $stagePacks['GODEVILUTION_NATIVE_MOVIE_PACK'] = 'moviePack'
    }
    $previousStagePacks = @{}
    $stageResume = Join-Path $profileRoot ('sessions/quest-resume-' + [guid]::NewGuid().ToString('N'))
    $postKillResume = Join-Path $profileRoot ('sessions/quest-resume-' + [guid]::NewGuid().ToString('N'))
    try {
        foreach ($variable in $stagePacks.Keys) {
            $previousStagePacks[$variable] = [Environment]::GetEnvironmentVariable($variable)
            [Environment]::SetEnvironmentVariable($variable, [string]$setupState.($stagePacks[$variable]))
        }
        $env:GODEVILUTION_NATIVE_DEPTH_CAVES = if ($stageDefinition.CatacombsOnly) { $null } else { '1' }
        $env:GODEVILUTION_NATIVE_CATACOMBS_SEED = $null
        $arguments.QuitAfterSeconds = Get-NativeQuestTimeout $stageDefinition $TickRateHz $QuitAfterSeconds (
            $PSBoundParameters.ContainsKey('QuitAfterSeconds'))
        $arguments.QuestStage = $QuestStage
        if ($GodotExecutable) { $arguments.GodotExecutable = $GodotExecutable }
        if ($CommandTimingTrace) { $arguments.CommandTimingTrace = $true }
        $startArguments = @{}
        if ($questOptions.TestParticipantPath) {
            $startArguments.TestParticipantPath = $questOptions.TestParticipantPath
        }
        $savedStart = $QuestCheckpoint -and (Test-Path -LiteralPath $QuestCheckpoint -PathType Container)
        if ($savedStart) {
            Copy-Item -LiteralPath $QuestCheckpoint -Destination $sessionDirectory -Recurse
        } else {
            & $launcher @arguments @startArguments -AcceptancePhase NativeQuestJourney -QuestSeed $QuestSeed -QuestMode $QuestMode
            if ($LASTEXITCODE -ne 0) { throw "Native quest $QuestStage journey failed with exit $LASTEXITCODE." }
        }
        $created = Get-Content -LiteralPath (Join-Path $sessionDirectory 'nativequestjourney.json') -Raw | ConvertFrom-Json
        if ($created.Passed -isnot [bool] -or !$created.Passed) {
            throw "Native quest $QuestStage did not report a passing journey result."
        }
        if ($QuestCheckpoint -and !$savedStart) {
            # Rename a finished copy, so an interrupted save is never taken for a start.
            Copy-Item -LiteralPath $sessionDirectory -Destination "$QuestCheckpoint.partial" -Recurse
            [IO.Directory]::Move("$QuestCheckpoint.partial", $QuestCheckpoint)
        }
        Copy-Item -LiteralPath $sessionDirectory -Destination $stageResume -Recurse
        $arguments.SessionDirectory = $stageResume
        if ($Visible) { $arguments.Headless = $false }
        try {
            & $launcher @arguments -AcceptancePhase NativeQuestResume
        } finally {
            if ($Visible -and !$stageDefinition.SetLevel) {
                $arguments.Headless = $true
                $label = if ($QuestClass) { "diablo-ending-$($QuestClass.ToLowerInvariant())" } else { 'diablo-ending' }
                Save-NativeEndingCapture $stageResume (Join-Path $repositoryRoot '.local/captures') -Label $label
            }
        }
        if ($LASTEXITCODE -ne 0) { throw "Native quest $QuestStage resume failed with exit $LASTEXITCODE." }
        $resumed = Get-Content -LiteralPath (Join-Path $stageResume 'nativequestresume.json') -Raw | ConvertFrom-Json
        if ($resumed.Passed -isnot [bool] -or !$resumed.Passed) {
            throw "Native quest $QuestStage did not report a passing resume result."
        }
        $firstHost = Get-Content -LiteralPath (Join-Path $sessionDirectory 'nativequestjourney-processes.json') -Raw | ConvertFrom-Json
        $secondHost = Get-Content -LiteralPath (Join-Path $stageResume 'nativequestresume-processes.json') -Raw | ConvertFrom-Json
        if ([int]$firstHost.HostProcessId -le 0 -or [int]$secondHost.HostProcessId -le 0 -or
            !$firstHost.HostStartedUtc -or !$secondHost.HostStartedUtc -or
            ($firstHost.HostProcessId -eq $secondHost.HostProcessId -and $firstHost.HostStartedUtc -eq $secondHost.HostStartedUtc)) {
            throw "Native quest $QuestStage did not prove a fresh host on resume."
        }
        # These stages save twice, so a third host continues from the second save.
        $steps = switch ($QuestStage) {
            Betrayer { 'before-greeting', 'after-kill', 'pentagram' }
            Diablo { 'seals-open', 'victory', 'victory-reload' }
        }
        if ($steps) {
            if ($created.Step -ne $steps[0] -or $resumed.Step -ne $steps[1]) {
                throw "The $QuestStage stage did not capture both required checkpoints."
            }
            Copy-Item -LiteralPath $stageResume -Destination $postKillResume -Recurse
            [IO.File]::Copy((Join-Path $postKillResume 'nativequestresume.json'),
                (Join-Path $postKillResume 'nativequestjourney.json'), $true)
            # The third launch repeats the resume phase, and its evidence files are write-once.
            Get-ChildItem -LiteralPath $postKillResume -Filter 'nativequestresume*.json' -File |
                ForEach-Object { [IO.File]::Delete($_.FullName) }
            $arguments.SessionDirectory = $postKillResume
            & $launcher @arguments -AcceptancePhase NativeQuestResume
            if ($LASTEXITCODE -ne 0) { throw "Native $QuestStage post-kill resume failed with exit $LASTEXITCODE." }
            $returned = Get-Content -LiteralPath (Join-Path $postKillResume 'nativequestresume.json') -Raw | ConvertFrom-Json
            $thirdHost = Get-Content -LiteralPath (Join-Path $postKillResume 'nativequestresume-processes.json') -Raw | ConvertFrom-Json
            if ($returned.Passed -isnot [bool] -or !$returned.Passed -or $returned.Step -ne $steps[2] -or
                [int]$thirdHost.HostProcessId -le 0 -or !$thirdHost.HostStartedUtc -or
                ($thirdHost.HostProcessId -eq $secondHost.HostProcessId -and $thirdHost.HostStartedUtc -eq $secondHost.HostStartedUtc)) {
                throw "The $QuestStage stage did not prove its fresh-host $($steps[2]) step after the kill."
            }
        }
        $campaign = if ($savedStart) { 'from its saved start' } else { "at seed $QuestSeed ($QuestMode)" }
        Write-Output "Native quest $QuestStage passed $campaign, including fresh-host resume."
    } finally {
        foreach ($variable in $previousStagePacks.Keys) {
            [Environment]::SetEnvironmentVariable($variable, $previousStagePacks[$variable])
        }
        if ($Visible -and $stageDefinition.SetLevel) {
            # The resume copy holds the pictures of both launches; a failed journey only has its own.
            $pictured = if (Test-Path -LiteralPath $stageResume -PathType Container) { $stageResume } else { $sessionDirectory }
            Save-NativeEndingCapture $pictured (Join-Path $repositoryRoot '.local/captures') 'set-level-*.png' "set-level-$($QuestSetLevel.ToLowerInvariant())"
        }
        $sessionRoot = [IO.Path]::GetFullPath((Join-Path $profileRoot 'sessions'))
        foreach ($directory in @($sessionDirectory, $stageResume, $postKillResume)) {
            if (-not (Test-Path -LiteralPath $directory -PathType Container)) { continue }
            $run = Get-Item -LiteralPath $directory
            if ($run.Parent.FullName -ne $sessionRoot -or ($run.Attributes -band [IO.FileAttributes]::ReparsePoint)) {
                throw "Refusing to remove a quest stage outside its isolated session root: $directory"
            }
            [IO.Directory]::Delete($run.FullName, $true)
        }
    }
    return
}
$resolvedMonsterPack = Resolve-NativeMonsterPack $repositoryRoot $contentManifestHash $setupState
$resolvedItemPack = Resolve-NativeSpritePack $repositoryRoot $contentManifestHash 'Item' $setupState
$resolvedMissilePack = Resolve-NativeSpritePack $repositoryRoot $contentManifestHash 'Missile' $setupState
$resolvedUiPack = Resolve-NativeSpritePack $repositoryRoot $contentManifestHash 'Ui' $setupState
$env:GODEVILUTION_NATIVE_CATACOMBS_SEED = if ($PSBoundParameters.ContainsKey('CatacombsSeed')) { [string]$CatacombsSeed } else { $null }
$env:GODEVILUTION_NATIVE_DEPTH_REQUIRE_TRAPPED_DOOR = if ($RequireTrappedDoor) { '1' } else { $null }
$env:GODEVILUTION_NATIVE_DEPTH_REQUIRE_TRAPPED_SARCOPHAGUS = if ($RequireTrappedSarcophagus) { '1' } else { $null }
$env:GODEVILUTION_NATIVE_DEPTH_REQUIRE_SHRINE = if ($RequireShrine) { '1' } else { $null }
$env:GODEVILUTION_NATIVE_DEPTH_REQUIRE_THEME_OBJECT = if ($RequireThemeObject) { '1' } else { $null }
# Acceptance-only destination, paired with the explicit seed; normal journeys have none.
$env:GODEVILUTION_NATIVE_DEPTH_TRAPPED_DOOR_LEVEL = if ($RequireTrappedDoor) { '7' } else { $null }
$env:GODEVILUTION_NATIVE_DEPTH_TRAPPED_DOOR_X = if ($RequireTrappedDoor) { '68' } else { $null }
$env:GODEVILUTION_NATIVE_DEPTH_TRAPPED_DOOR_Y = if ($RequireTrappedDoor) { '74' } else { $null }
$env:GODEVILUTION_NATIVE_UI_PACK = $resolvedUiPack
$env:GODEVILUTION_NATIVE_DEPTH_REQUIRE_UI = '1'
$env:GODEVILUTION_NATIVE_MONSTER_PACK = $resolvedMonsterPack
$env:GODEVILUTION_NATIVE_DEPTH_REQUIRE_MONSTER_ART = '1'
$env:GODEVILUTION_NATIVE_ITEM_PACK = $resolvedItemPack
$env:GODEVILUTION_NATIVE_DEPTH_REQUIRE_OBJECT_ART = '1'
$env:GODEVILUTION_NATIVE_DEPTH_REQUIRE_ITEM_ART = '1'
$env:GODEVILUTION_NATIVE_MISSILE_PACK = $resolvedMissilePack
$env:GODEVILUTION_NATIVE_DEPTH_REQUIRE_MISSILE_ART = '1'
$env:GODEVILUTION_NATIVE_DEPTH_CAVES = if ($IncludeCaves) { '1' } else { $null }
$env:GODEVILUTION_NATIVE_DEPTH_TARGET = [string]$TargetDepth
$env:GODEVILUTION_NATIVE_DEPTH_FIRST_FIGHT = [string]$FirstFightDepth
$env:GODEVILUTION_NATIVE_DEPTH_SECTION = $Section
$journeyPhase = if ($TownSmoke) { 'TownSmoke' } elseif ($allClass) { 'NativeDepthJourney' } else { 'CathedralNativeDepthProgressionJourney' }
$resumePhase = if ($allClass) { 'NativeDepthResume' } else { 'CathedralNativeDepthProgressionResume' }
if ($GodotExecutable) { $arguments.GodotExecutable = $GodotExecutable }
if ($CommandTimingTrace) { $arguments.CommandTimingTrace = $true }

# Times one launcher run and prints where it went: process startup, shared session checks and
# teardown outside the journey, then the Warrior journey's own <phase>-timing.json (wall time against server ticks).
function Invoke-TimedLauncher([string]$directory, [string]$phase, [hashtable]$launcherArguments) {
    $clock = [Diagnostics.Stopwatch]::StartNew()
    try { & $launcher @launcherArguments -AcceptancePhase $phase }
    finally {
        $launcherSeconds = [math]::Round($clock.Elapsed.TotalSeconds, 1)
        $timingPath = Join-Path $directory ($phase.ToLowerInvariant() + '-timing.json')
        if (Test-Path -LiteralPath $timingPath -PathType Leaf) {
            $timing = Get-Content -LiteralPath $timingPath -Raw | ConvertFrom-Json
            $kinds = [string]::Join('; ', @($timing.Kinds | ForEach-Object {
                '{0} x{1} {2:0.0}s clock {3:0.00}' -f $_.Kind, $_.Count, $_.WallSeconds, $_.ClockShare }))
            Write-Output ("$phase timing: launcher {0:0.0}s, outside the journey {1:0.0}s, journey {2:0.0}s for {3} ticks at {4} Hz (clock share {5:0.00}); {6}; untimed {7:0.0}s" -f
                $launcherSeconds, ($launcherSeconds - $timing.WallSeconds), $timing.WallSeconds, $timing.Ticks,
                $timing.TickRateHz, $timing.ClockShare, $kinds, $timing.UntimedSeconds)
            Write-Output ("Catacombs chest/pickup and required-door added time: {0:0.0}s" -f $timing.AddedObjectSeconds)
        } else { Write-Output "$phase timing: launcher ${launcherSeconds}s (no acceptance timing written)" }
    }
}

# Validate object evidence without launching a client; also exercised directly by focused tests.
function Assert-NativeDepthObjectEvidence($journey, [int]$TargetDepth, [bool]$HasExplicitCatacombsSeed,
    [bool]$RequireTrappedDoor, [bool]$RequireShrine, [bool]$RequireThemeObject = $false, [bool]$RequireTrappedSarcophagus = $false, [uint32]$StartDepth = 1) {
    # Compile the same scalar policy used by the managed journey and resume.
    if (-not ('Devilution.Client.Acceptance.NativeDepthResumeEvidence' -as [type])) {
        Add-Type -Path (Join-Path $repositoryRoot 'godot-client/Devilution.Client/Acceptance/NativeDepthResumeEvidence.cs') -ErrorAction Stop
    }
    $route = $journey.NativeDepthWarrior
    $objects = $route.Objects
    $requiresChest = [Devilution.Client.Acceptance.NativeDepthResumeEvidence]::RequiresChestEvidence($HasExplicitCatacombsSeed)
    $hasChest = $null -ne $objects -and $objects.ChestEntity -gt 0 -and $objects.DropEntity -gt 0
    $partialChest = $null -ne $objects -and ($objects.ChestEntity -gt 0 -or $objects.DropEntity -gt 0) -and -not $hasChest
    if ($StartDepth -le 8 -and $TargetDepth -ge 5 -and (($requiresChest -and -not $hasChest) -or $partialChest)) {
        throw 'The Catacombs journey lacks complete chest/pickup evidence.'
    }
    [Devilution.Client.Acceptance.NativeDepthResumeEvidence]::Verify($RequireShrine, ($null -ne $route.Shrine),
        $RequireTrappedDoor, [uint32]$objects.DoorEntity, [uint32]$objects.DoorTrapSource, [uint64]$objects.DoorTrapTick)
    [Devilution.Client.Acceptance.NativeDepthResumeEvidence]::VerifyThemeObject($RequireThemeObject, ($null -ne $route.ThemeObject))
    $sarcophagus = $route.TrappedSarcophagus
    $hasRelease = @($sarcophagus.Drops | Where-Object { $_ -gt 0 }).Count -gt 0 -or @($sarcophagus.Skeletons | Where-Object { $_ -gt 0 }).Count -gt 0
    [Devilution.Client.Acceptance.NativeDepthResumeEvidence]::VerifyTrappedSarcophagus($RequireTrappedSarcophagus,
        ($null -ne $sarcophagus), [uint32]$sarcophagus.Level, [uint32]$sarcophagus.Entity, [uint32]$sarcophagus.TrapSource,
        [uint64]$sarcophagus.OpeningTick, [uint64]$sarcophagus.FiringTick, $hasRelease)
    if ($RequireTrappedSarcophagus -and ($journey.TrappedSarcophagusOpened -ne $true -or $journey.RequiredTrappedSarcophagus -ne $true -or
        $sarcophagus.Level -ne [Devilution.Client.Acceptance.NativeDepthResumeEvidence]::TrappedSarcophagusLevel -or
        $sarcophagus.X -ne [Devilution.Client.Acceptance.NativeDepthResumeEvidence]::TrappedSarcophagusX -or
        $sarcophagus.Y -ne [Devilution.Client.Acceptance.NativeDepthResumeEvidence]::TrappedSarcophagusY -or
        $sarcophagus.Sequence -le 0 -or $sarcophagus.TerminalFrame -le 0 -or $sarcophagus.FiringTick -ge $sarcophagus.DeadlineTick -or
        [string]$sarcophagus.Before -notmatch '^[A-Za-z0-9+/]+={0,2}$' -or [string]$sarcophagus.After -notmatch '^[A-Za-z0-9+/]+={0,2}$')) {
        throw 'The journey lacks its required default L4 trapped sarcophagus opening, firing and release evidence.'
    }
    if ($RequireThemeObject) {
        $theme = $route.ThemeObject
        $type = [uint32]$theme.Type
        if ($journey.ThemeObjectOperated -ne $true -or $theme.Entity -le 0 -or $theme.Level -lt 5 -or $theme.Level -gt $TargetDepth -or
            -not [Devilution.Client.Acceptance.NativeDepthResumeEvidence]::IsDemonstrableThemeObject($type) -or $theme.Frame -le 0 -or
            [string]$theme.PlayerBeforeEffect -notmatch '^[A-Za-z0-9+/]+={0,2}$' -or
            [string]$theme.PlayerAfterEffect -notmatch '^[A-Za-z0-9+/]+={0,2}$' -or
            ([Devilution.Client.Acceptance.NativeDepthResumeEvidence]::IsThemeItemObject($type) -and @($theme.Drops).Count -eq 0)) {
            throw 'The journey lacks its required native theme object and effect evidence.'
        }
    }
    if ($RequireTrappedDoor -and ($journey.TrappedDoorOperated -ne $true -or $objects.DoorLevel -ne 7 -or
        $journey.RequiredDoorTarget.Level -ne 7 -or $journey.RequiredDoorTarget.X -ne 68 -or $journey.RequiredDoorTarget.Y -ne 74)) {
        throw 'The Catacombs journey lacks its required door-trap evidence.'
    }
    if ($RequireShrine -and ($journey.ShrineOperated -ne $true -or $route.Shrine.Entity -le 0 -or
        $route.Shrine.Level -lt 1 -or $route.Shrine.Level -gt $TargetDepth -or [string]::IsNullOrWhiteSpace($route.Shrine.Message) -or
        [string]$route.Shrine.PlayerAfterEffect -notmatch '^[A-Za-z0-9+/]+={0,2}$')) {
        throw 'The Catacombs journey lacks its required shrine and lasting-effect evidence.'
    }
}

if ($TownSmoke) { Write-Output "Native Town Smoke session: $sessionDirectory" }
else { Write-Output "Native $Section L$StartDepth-L$TargetDepth Journey session: $sessionDirectory" }
$journeyArguments = $arguments.Clone()
if ($Visible) { $journeyArguments.Headless = $false }
Invoke-TimedLauncher $sessionDirectory $journeyPhase $journeyArguments
if ($LASTEXITCODE -ne 0) { throw "Native $journeyPhase failed with exit $LASTEXITCODE." }
$journeyPath = Join-Path $sessionDirectory ($journeyPhase.ToLowerInvariant() + '.json')
$journey = Get-Content -LiteralPath $journeyPath -Raw -ErrorAction Stop | ConvertFrom-Json
Assert-NativeHudEvidence (Get-Content -LiteralPath (Join-Path $sessionDirectory ($journeyPhase.ToLowerInvariant() + '-native-hud.json')) -Raw | ConvertFrom-Json)
if ($TownSmoke) {
    if ($journey.Passed -ne $true -or $journey.LevelId -ne 0 -or $journey.ClassId -ne 0 -or $journey.TickRateHz -ne 200 -or
        $null -eq $journey.NativePanels.SmithItemSeed -or $journey.NativePanels.GoldAfterSell -le $journey.NativePanels.GoldAfterBuy) {
        throw 'Town Smoke lacks its 200 Hz Town and Smith buy/sell evidence.'
    }
    Write-Output "Native Town Smoke passed: $journeyPath"
    return
}
if ($allClass) {
    # Entry and retained floors belong to this section, including after the fresh-host resume.
    [Devilution.Client.Acceptance.NativeDepthJourneySection]::VerifyFloors([uint32]$StartDepth, [uint32]$TargetDepth,
        [uint32[]]@($journey.NativeDepthWarrior.Floors | ForEach-Object { $_.LevelId }))
    if ($journey.StartDepth -ne $StartDepth -or $journey.Section -cne $Section -or
        $journey.SectionEntry.From -ne 0 -or $journey.SectionEntry.Target -ne $StartDepth -or
        $journey.SectionEntry.EntranceAvailable -ne $true -or $journey.SectionEntry.Sequence -le 0) {
        throw 'The journey did not enter its own section through the available native Town entrance.'
    }
    $route = $journey.NativeDepthWarrior
    if ($journey.Passed -ne $true -or $journey.LevelId -ne 0 -or $journey.ClassId -ne 0 -or $null -eq $route -or
        [string]::Join(',', [string[]]@($route.Floors | ForEach-Object { $_.LevelId })) -cne [string]::Join(',', $StartDepth..$TargetDepth) -or
        $route.Sequence -ne $journey.Sequence -or [string]$route.PlayerPayload -notmatch '^[A-Za-z0-9+/]+={0,2}$' -or
        [string]$route.WorldHash -cnotmatch '^[0-9A-Fa-f]{64}$' -or
        @($route.Floors | Where-Object { [string]$_.GeometryHash -cnotmatch '^[0-9A-Fa-f]{64}$' -or ($_.LevelId -ge $FirstFightDepth -and (
            $_.MonsterEntityId -le 0 -or $_.ExperienceAfter -le $_.ExperienceBefore -or $_.Attacks -le 0)) -or
            ($_.LevelId -lt $FirstFightDepth -and $_.MonsterEntityId -ne 0) }).Count -ne 0) {
        throw "The Warrior Journey lacks its Town checkpoint or a kill with XP on every floor through L$TargetDepth."
    }
    Assert-NativeDepthMonsterEvidence $journey $FirstFightDepth $TargetDepth
    Assert-NativeWorldArtEvidence $journey.NativeWorldArt
    Assert-NativeSpriteEvidence $journey.NativeObjectArt 'object'
    Assert-NativeSpriteEvidence $journey.NativeItemArt 'item'
    Assert-NativeSpriteEvidence $journey.NativeMissileArt 'missile' $journey.NativeMissileArtExpectedLevels
    if ($Visible) { Assert-NativeDepthFightCaptures $journey $FirstFightDepth $TargetDepth $sessionDirectory }
    Assert-NativeDepthObjectEvidence $journey $TargetDepth ($null -ne $env:GODEVILUTION_NATIVE_CATACOMBS_SEED) ([bool]$RequireTrappedDoor) ([bool]$RequireShrine) ([bool]$RequireThemeObject) ([bool]$RequireTrappedSarcophagus) $StartDepth
    # Deep runs return through L13 (Hell), L9 (Caves) or L5 (Catacombs) and unlock that Town shortcut.
    [Devilution.Client.Acceptance.NativeDepthResumeEvidence]::VerifyReturnWarp([uint32]$TargetDepth,
        ($journey.TownWarp.Opened -eq $true), [int]$journey.TownWarp.ArrivalX, [int]$journey.TownWarp.ArrivalY)
    # Town, each floor on first entry, and Town again, each drawn with native scene layers;
    # L5-L8 with the Catacombs family and the native player (batch 2.3).
    $draws = @($journey.NativeDraws)
    if ([string]::Join(',', [string[]]@($draws | ForEach-Object { $_.LevelId })) -cne [string]::Join(',', @(0) + @($StartDepth..$TargetDepth) + @(0)) -or
        @($draws | Where-Object { $_.FloorDraws -le 0 -or $_.ContentDraws -le 0 -or $_.ActorDraws -le 0 }).Count -ne 0 -or
        @($draws | Where-Object { $_.LevelId -ge 5 -and ($_.Location -cne [Devilution.Client.Acceptance.NativeDepthResumeEvidence]::ExpectedSceneLocation([uint32]$_.LevelId) -or $_.NativePlayer -ne $true) }).Count -ne 0 -or
        $journey.Visible -ne [bool]$Visible -or
        ($Visible -and @($draws | Where-Object { -not $_.Capture -or
            -not (Test-Path -LiteralPath (Join-Path $sessionDirectory $_.Capture) -PathType Leaf) }).Count -ne 0)) {
        throw 'The Warrior Journey did not draw every floor natively or lacks a floor capture.'
    }
    # Hero, Items and Trade panels driven with real controls in Town.
    $panels = $journey.NativePanels
    if ($null -eq $panels -or -not $panels.Attributes -or -not $panels.SkillSource -or $panels.WeaponSeed -le 0 -or
        ($null -ne $panels.SmithItemSeed -and ($panels.GoldAfterBuy -ne $panels.GoldBefore - $panels.SmithPrice -or
            $panels.GoldAfterSell -le $panels.GoldAfterBuy)) -or
        ($env:GODEVILUTION_NATIVE_TOWNER_PACK -and $panels.NativeResidents -le 0) -or
        ($Visible -and @($panels.Captures).Count -lt 3)) {
        throw 'The Warrior Journey lacks its Hero, Items and Trade panel evidence.'
    }
    # Click walk, held WASD walk and the native brightness keys in Town.
    $controls = $journey.NativeControls
    if ($null -eq $controls -or $controls.SpellDisarmed -ne $true -or $controls.ClickWalked -ne $true -or
        $controls.HeldWalkTiles -lt 3 -or $controls.Brightness -ne 50 -or
        ($Visible -and $controls.BrightLuminance -le $controls.DarkLuminance)) {
        throw 'The Warrior Journey lacks its walking and brightness control evidence.'
    }
    if ($Visible) { Write-Output "Floor captures: $sessionDirectory" }
} else {
    if ($journey.Passed -ne $true -or $journey.LevelId -ne 0 -or $null -eq $journey.NativeDepthProgression) {
        throw 'The native four-floor Journey did not save a passed Town checkpoint.'
    }
    $route = $journey.NativeDepthProgression
    if ([string]::Join(',', [string[]]@($route.Floors | ForEach-Object { $_.LevelId })) -cne '1,2,3,4' -or
        [string]::Join(',', [string[]]@($route.Combat | ForEach-Object { $_.LevelId })) -cne '2,3,4' -or
        $route.Sequence -ne $journey.Sequence -or [string]$route.PlayerPayload -notmatch '^[A-Za-z0-9+/]+={0,2}$' -or
        [string]$route.WorldHash -cnotmatch '^[0-9A-Fa-f]{64}$' -or
        @($route.Floors | Where-Object { [string]$_.Hash -cnotmatch '^[0-9A-Fa-f]{64}$' }).Count -ne 0) {
        throw 'The native Journey checkpoint is missing exact Town, RNG/player or ordered L1-L4 retention evidence.'
    }

    $l1 = $route.L1
    $gold = $journey.GoldCollection
    $healer = $journey.HealerPreparation
    if ($null -eq $l1 -or @($l1.Kills).Count -lt 1 -or $l1.DropEntityId -le 0 -or
        $l1.StableItemId -le 0 -or $l1.EquipmentSlot -le 0 -or
        $null -eq $gold -or @($gold.Pickups).Count -lt 1 -or $gold.GoldAfter -le $gold.GoldBefore -or
        $null -eq $healer -or $healer.PurchaseVerified -ne $true -or @($healer.Purchases).Count -lt 1 -or
        $null -eq $route.HealerStock -or [string]$route.HealerStock.Hash -cnotmatch '^[0-9A-Fa-f]{64}$') {
        throw 'The native Journey lacks mandatory earned L1 equipment, Gold or Pepin purchase evidence.'
    }
    foreach ($pickup in @($gold.Pickups)) {
        if ($pickup.EntityId -le 0 -or $pickup.StableItemId -le 0 -or $pickup.GoldValue -le 0 -or
            $pickup.GoldAfter -le $pickup.GoldBefore -or $pickup.Sequence -le 0 -or $pickup.AppliedTick -le 0) {
            throw 'An L1 Gold pickup is missing its accepted receipt or positive wallet change.'
        }
    }
    foreach ($purchase in @($healer.Purchases)) {
        if ($purchase.StableItemId -le 0 -or $purchase.Price -le 0 -or
            $purchase.GoldAfter -ge $purchase.GoldBefore -or $purchase.Sequence -le 0 -or $purchase.AppliedTick -le 0) {
            throw 'A Pepin purchase is missing its accepted receipt, item identity or Gold debit.'
        }
    }

    function Assert-NativeDepthProgressionKill($kill, [uint32]$levelId, [string]$floorLabel) {
        $matchingCorpses = @($kill.EncounterCorpses | Where-Object {
            $_.EntityId -eq $kill.MonsterEntityId -and $_.LevelId -eq $levelId
        })
        if ($kill.MonsterEntityId -le 0 -or $kill.ExperienceAfter -le $kill.ExperienceBefore -or
            $matchingCorpses.Count -ne 1 -or @($kill.AcceptedShots).Count -lt 1) {
            throw "$floorLabel kill lacks its retained corpse, XP or accepted-shot proof."
        }
        foreach ($shot in @($kill.AcceptedShots)) {
            if ($shot.TargetEntityId -ne $kill.MonsterEntityId -or $shot.Sequence -le 0 -or $shot.AppliedTick -le 0) {
                throw "$floorLabel accepted shot is not bound to its defeated actor and receipt."
            }
        }
    }
    foreach ($kill in @($l1.Kills)) { Assert-NativeDepthProgressionKill $kill 1 'Native L1' }

    foreach ($floor in @($route.Combat)) {
        $combat = $floor.Combat
        if ($null -eq $combat -or @($combat.Kills).Count -lt 1 -or
            $combat.ExperienceAfter -le $combat.ExperienceBefore -or
            $combat.WorkUsed -le 0 -or $combat.WorkUsed -gt 576 -or
            $null -eq $combat.EntryGroundItemIds -or $null -eq $combat.ObservedNewDropEntityIds) {
            throw "Native L$($floor.LevelId) combat has no bounded kill/XP evidence."
        }
        if (@($combat.ObservedNewDropEntityIds | Where-Object { $combat.EntryGroundItemIds -contains $_ }).Count -gt 0) {
            throw "Native L$($floor.LevelId) encounter evidence includes a pre-existing ground item."
        }
        foreach ($kill in @($combat.Kills)) {
            Assert-NativeDepthProgressionKill $kill ([uint32]$floor.LevelId) "Native L$($floor.LevelId)"
        }
    }
}

# Keep Journey untouched and resume from an isolated copy of its exact saved checkpoint.
$resumeDirectory = Join-Path $profileRoot ('sessions/depth-progression-resume-' + [guid]::NewGuid().ToString('N'))
Copy-Item -LiteralPath $sessionDirectory -Destination $resumeDirectory -Recurse -ErrorAction Stop
$arguments.SessionDirectory = $resumeDirectory
Write-Output "Native $Section L$StartDepth-L$TargetDepth Resume session: $resumeDirectory"
Invoke-TimedLauncher $resumeDirectory $resumePhase $arguments
if ($LASTEXITCODE -ne 0) { throw "Native $Section L$StartDepth-L$TargetDepth Resume failed with exit $LASTEXITCODE." }
$resume = Get-Content -LiteralPath (Join-Path $resumeDirectory ($resumePhase.ToLowerInvariant() + '.json')) -Raw -ErrorAction Stop | ConvertFrom-Json
Assert-NativeHudEvidence (Get-Content -LiteralPath (Join-Path $resumeDirectory ($resumePhase.ToLowerInvariant() + '-native-hud.json')) -Raw | ConvertFrom-Json)
if ($allClass) {
    if ($resume.Passed -ne $true -or $resume.LevelId -ne 0 -or $resume.ClassId -ne 0 -or
        $resume.ExactColdBaseline -ne $true -or $resume.AllFloorsRetained -ne $true -or
        $resume.StartDepth -ne $StartDepth -or $resume.TargetDepth -ne $TargetDepth -or $resume.Section -cne $Section) {
        throw 'The fresh-host Resume did not prove the exact cold baseline and four retained floors.'
    }
    [Devilution.Client.Acceptance.NativeDepthJourneySection]::VerifyFloors([uint32]$StartDepth, [uint32]$TargetDepth,
        [uint32[]]@($resume.RevisitedFloors))
    if ($RequireTrappedSarcophagus -and $resume.TrappedSarcophagusRetained -ne $true) {
        throw 'The fresh-host Resume did not retain the opened sarcophagus and disarmed wall-trap firing state.'
    }
    if ($RequireThemeObject -and ($resume.ThemeObjectRetained -ne $true -or
        ([Devilution.Client.Acceptance.NativeDepthResumeEvidence]::IsReusableThemeObject([uint32]$route.ThemeObject.Type) -and
            $resume.ThemeObjectReusableVerified -ne $true))) {
        throw 'The fresh-host Resume did not prove the required theme object use state or fountain reuse.'
    }
} else {
    if ($resume.Passed -ne $true -or $resume.LevelId -ne 0 -or $resume.ExactColdBaseline -ne $true -or
        $resume.AllFloorsRetained -ne $true -or $null -eq $resume.Healer -or $null -eq $resume.HealerStockContinuation -or
        $resume.HealerStockContinuation.RetainedStockMatched -ne $true -or
        $resume.HealerStockContinuation.Stock.Hash -cne $route.HealerStock.Hash -or
        $resume.HealerStockContinuation.PurchaseVerified -isnot [bool] -or
        ($resume.HealerStockContinuation.PurchaseVerified -and @($resume.HealerStockContinuation.Purchases).Count -ne 1) -or
        (-not $resume.HealerStockContinuation.PurchaseVerified -and @($resume.HealerStockContinuation.Purchases).Count -ne 0)) {
        throw 'The fresh-host Resume did not prove the exact cold baseline, four retained floors and honest Pepin stock continuation.'
    }
}

$tokens = $null; $errors = $null
$ast = [Management.Automation.Language.Parser]::ParseFile(
    (Join-Path $repositoryRoot 'tools/test-godot-session.ps1'), [ref]$tokens, [ref]$errors)
if ($errors.Count) { throw 'The shared process validator source did not parse.' }
foreach ($name in @('Read-ModeProcessEvidence', 'Assert-FreshProcessEvidence')) {
    $definitions = @($ast.FindAll({ param($node)
        $node -is [Management.Automation.Language.FunctionDefinitionAst] -and $node.Name -ceq $name
    }, $true))
    if ($definitions.Count -ne 1) { throw "Expected one shared process validator: $name" }
    Invoke-Expression $definitions[0].Extent.Text
}
$PersistenceMode = 'cohort'
$journeyProcess = Read-ModeProcessEvidence $journeyPhase
$sessionDirectory = $resumeDirectory
$resumeProcess = Read-ModeProcessEvidence $resumePhase
Assert-FreshProcessEvidence $journeyProcess $resumeProcess 1
$profileHash = (Get-FileHash -LiteralPath $profileMetadataPath -Algorithm SHA256).Hash.ToUpperInvariant()
if ($journeyProcess.ServerBuildConfiguration -cne $ServerBuildConfiguration -or
    $resumeProcess.ServerBuildConfiguration -cne $ServerBuildConfiguration -or
    $journeyProcess.ContentHash -cne $contentManifestHash -or
    $journeyProcess.ProfileHash -cne $profileHash -or $resumeProcess.ProfileHash -cne $profileHash) {
    throw 'The native Journey and Resume changed build or compiled content identity.'
}
foreach ($field in @('ContentHash', 'RulesetHash', 'ProfileHash', 'ContentTreeHash', 'PopulationTreeHash', 'RuntimeTreeHash')) {
    if ([string]$journeyProcess.$field -cnotmatch '^[0-9A-Fa-f]{64}$' -or
        [string]$resumeProcess.$field -cnotmatch '^[0-9A-Fa-f]{64}$' -or
        $journeyProcess.$field -cne $resumeProcess.$field) {
        throw "The native Journey and Resume changed $field."
    }
}
foreach ($process in @($journeyProcess, $resumeProcess)) {
    $expectedKind = if ($allClass) { 'cathedral-native-all-class-town-playtest' } else { 'cathedral-native-depth-progression-playtest' }
    if ($process.ProfileKind -cne $expectedKind -or $process.AdapterId -cne $profileMetadata.adapterId -or
        ($allClass -and $process.ClassId -ne 0)) {
        throw 'The native Journey and Resume did not use the explicit four-floor profile adapter.'
    }
    $owned = @([pscustomobject]@{ ProcessId = $process.HostProcessId; StartedUtc = $process.HostStartedUtc }) + @($process.Clients)
    foreach ($identity in $owned) {
        try { $ownedProcess = [Diagnostics.Process]::GetProcessById([int]$identity.ProcessId) }
        catch [ArgumentException] { continue }
        try {
            if ($ownedProcess.StartTime.ToUniversalTime() -eq ([DateTimeOffset]$identity.StartedUtc).UtcDateTime) {
                throw "An owned native depth-progression process is still running: $($identity.ProcessId)."
            }
        } finally { $ownedProcess.Dispose() }
    }
}
$summary = if ($allClass) { "Warrior kill on each of L$FirstFightDepth-L$TargetDepth, native draws through L$TargetDepth, Town resume." } else { 'L1 gear/earned Gold, L2-L4 combat, Town resume.' }
Write-Output "Native $Section L$StartDepth-L$TargetDepth Journey and fresh-host retention passed: $summary"
} catch {
    $journeyError = $_
    throw
} finally {
    if ($null -ne $setup) { $setup.Lease.Dispose() }
    $env:GODEVILUTION_NATIVE_UI_PACK = $previousUiPack
    $env:GODEVILUTION_NATIVE_DEPTH_REQUIRE_UI = $previousRequiredUi
    $env:GODEVILUTION_NATIVE_MISSILE_PACK = $previousMissilePack
    $env:GODEVILUTION_NATIVE_DEPTH_REQUIRE_MISSILE_ART = $previousRequiredMissileArt
    $env:GODEVILUTION_NATIVE_ITEM_PACK = $previousItemPack
    $env:GODEVILUTION_NATIVE_DEPTH_REQUIRE_ITEM_ART = $previousRequiredItemArt
    $env:GODEVILUTION_NATIVE_DEPTH_REQUIRE_OBJECT_ART = $previousRequiredObjectArt
    $env:GODEVILUTION_NATIVE_MONSTER_PACK = $previousMonsterPack
    $env:GODEVILUTION_NATIVE_DEPTH_REQUIRE_MONSTER_ART = $previousRequiredMonsterArt
    $env:GODEVILUTION_NATIVE_CATACOMBS_SEED = $previousCatacombsSeed
    $env:GODEVILUTION_NATIVE_DEPTH_REQUIRE_TRAPPED_DOOR = $previousRequiredDoor
    $env:GODEVILUTION_NATIVE_DEPTH_REQUIRE_TRAPPED_SARCOPHAGUS = $previousRequiredSarcophagus
    $env:GODEVILUTION_NATIVE_DEPTH_REQUIRE_SHRINE = $previousRequiredShrine
    $env:GODEVILUTION_NATIVE_DEPTH_REQUIRE_THEME_OBJECT = $previousRequiredThemeObject
    $env:GODEVILUTION_NATIVE_DEPTH_TRAPPED_DOOR_LEVEL = $previousDoorLevel
    $env:GODEVILUTION_NATIVE_DEPTH_TRAPPED_DOOR_X = $previousDoorX
    $env:GODEVILUTION_NATIVE_DEPTH_TRAPPED_DOOR_Y = $previousDoorY
    $env:GODEVILUTION_NATIVE_DEPTH_CAVES = $previousCaves
    $env:GODEVILUTION_NATIVE_DEPTH_TARGET = $previousTarget
    $env:GODEVILUTION_NATIVE_DEPTH_FIRST_FIGHT = $previousFirstFight
    $env:GODEVILUTION_NATIVE_DEPTH_SECTION = $previousSection
    try { & (Join-Path $PSScriptRoot 'check-temp-leaks.ps1') }
    catch {
        if ($null -eq $journeyError) { throw }
        Write-Warning $_.Exception.Message
    }
}
