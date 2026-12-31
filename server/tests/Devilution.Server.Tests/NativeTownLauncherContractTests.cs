using System.Diagnostics;
using System.Text;
using Devilution.Server.Host;
using Xunit;

namespace Devilution.Server.Tests;

/** Behavior checks for the opt-in format-5 Town launcher boundary. */
[Trait("Category", "Slow")]
public sealed class NativeTownLauncherContractTests
{
    public static bool IsWindows => OperatingSystem.IsWindows();

    [Theory]
    [InlineData("Pooled", AuthoritativeQuestMode.Pooled)]
    [InlineData("Full", AuthoritativeQuestMode.Full)]
    [InlineData("multiplayer", AuthoritativeQuestMode.Multiplayer)]
    public void NativeQuestModesAreExplicitLaunchOptions(string value, AuthoritativeQuestMode mode)
    {
        Assert.True(ServerHostOptions.TryParse([], out var legacy, out var legacyError), legacyError);
        Assert.Null(legacy!.QuestMode);
        Assert.True(ServerHostOptions.TryParse(["--native-quests", value], out var options, out var error), error);
        Assert.Equal(mode, options!.QuestMode);
        Assert.False(ServerHostOptions.TryParse(["--native-quests", "unknown"], out _, out _));
    }

    [Fact(SkipUnless = nameof(IsWindows), Skip = "Uses the Windows PowerShell launcher runtime.")]
    public void TownAcceptanceRequiresExplicitTownOrClassProfileBeforeLaunchingProcesses()
    {
        var root = FindRepositoryRoot();
        var launcherPath = Path.Combine(root, "godot-client/run-local-client.ps1");
        var script = string.Join("\r\n", [
            "$ErrorActionPreference = 'Stop'",
            $"$launcherPath = {QuotePowerShell(launcherPath)}",
            "function Assert-Rejected([scriptblock]$Action, [string]$ExpectedMessage) {",
            "    try { & $Action; throw 'Expected the launcher guard to reject this invocation.' }",
            "    catch { if ($_.Exception.Message -cnotlike ('*' + $ExpectedMessage + '*')) { throw ('Unexpected launcher failure: ' + $_.Exception.Message) } }",
            "}",
            "Assert-Rejected { & $launcherPath -AcceptancePhase NativeWarriorJourney -Headless -Automated -PersistenceMode cohort -SessionDirectory (Join-Path $env:TEMP 'town-guard-no-profile') } 'Native class acceptance requires its explicit class profile and automated headless cohort session.'",
            "Assert-Rejected { & $launcherPath -AcceptancePhase Resume -Headless -Automated -PersistenceMode cohort -SessionDirectory (Join-Path $env:TEMP 'town-guard-wrong-phase') -CathedralNativeTownProfileDirectory 'unused' } 'explicit acceptance phases'",
            "Assert-Rejected { & $launcherPath -AcceptancePhase NativeSorcererJourney -Headless -Automated -PersistenceMode cohort -SessionDirectory (Join-Path $env:TEMP 'town-guard-conflict') -CathedralNativeTownProfileDirectory 'unused' -CathedralNativeClassProfileDirectory 'unused' } 'Choose one explicit native Cathedral profile'",
            "Assert-Rejected { & $launcherPath -AcceptancePhase NativeQuestResume -Headless -Automated -PersistenceMode cohort -QuestStage Town -QuestMode full -CathedralNativeTownProfileDirectory 'unused' } 'new quest journey only'",
            "Assert-Rejected { & $launcherPath -AcceptancePhase NativeQuestJourney -Headless -Automated -PersistenceMode cohort -QuestStage Town -QuestMode pooled -CathedralNativeTownProfileDirectory 'unused' } 'new quest journey only'",
            "Write-Output 'PASS'",
        ]) + "\r\n";

        Assert.Contains("PASS", RunPowerShell(script), StringComparison.Ordinal);
    }

    [Fact(SkipUnless = nameof(IsWindows), Skip = "Uses the Windows PowerShell launcher runtime.")]
    public void TownSessionMarkerBindsProfileClassAndAllPackIdentities()
    {
        var root = FindRepositoryRoot();
        var helperPath = Path.Combine(root, "tools/NativeTownProfile.ps1");
        var script = string.Join("\r\n", [
            "$ErrorActionPreference = 'Stop'",
            $"$helperPath = {QuotePowerShell(helperPath)}",
            "$helperText = [IO.File]::ReadAllText($helperPath)",
            "$tokens = $null; $parseErrors = $null",
            "$helperAst = [System.Management.Automation.Language.Parser]::ParseInput($helperText, [ref]$tokens, [ref]$parseErrors)",
            "if ($parseErrors.Count -ne 0) { throw ($parseErrors | Out-String) }",
            "$functionAst = $helperAst.FindAll({ param($node) $node -is [System.Management.Automation.Language.FunctionDefinitionAst] -and $node.Name -eq 'Initialize-CathedralNativeTownSession' }, $true) | Select-Object -First 1",
            "if ($null -eq $functionAst) { throw 'Could not extract native Town session initializer.' }",
            ". ([scriptblock]::Create($functionAst.Extent.Text))",
            "function Assert-Rejected([scriptblock]$Action, [string]$ExpectedMessage) {",
            "    try { & $Action; throw 'Expected the Town session marker to reject this profile.' }",
            "    catch { if ($_.Exception.Message -cnotlike ('*' + $ExpectedMessage + '*')) { throw ('Unexpected marker rejection: ' + $_.Exception.Message) } }",
            "}",
            "$root = Join-Path $env:TEMP ('native-town-marker-' + [guid]::NewGuid().ToString('N'))",
            "$session = Join-Path $root 'sessions/local'; New-Item -ItemType Directory -Path $session -Force | Out-Null",
            "$profile = [pscustomobject]@{ Metadata = [pscustomobject]@{ contentManifestHash = 'A' * 64; townCatalogFingerprint = 'B' * 64; townInitialSeed = 123 }; MetadataHash = 'C' * 64; ContentTreeHash = 'D' * 64; PopulationTreeHash = 'E' * 64; RuntimeTreeHash = 'F' * 64; TownTreeHash = '1' * 64; ClassId = 0; ClassSymbol = 'warrior' }",
            "Initialize-CathedralNativeTownSession $profile $session",
            "$markerPath = Join-Path $session 'cathedral-native-town-progression-session.json'; $marker = Get-Content -LiteralPath $markerPath -Raw | ConvertFrom-Json",
            "if ($marker.ContentManifestHash -cne $profile.Metadata.contentManifestHash -or $marker.TownTreeHash -cne $profile.TownTreeHash -or $marker.ClassId -ne 0) { throw 'The Town marker omitted a bound profile identity.' }",
            "Initialize-CathedralNativeTownSession $profile $session",
            "$changedHash = [pscustomobject]@{ Metadata = [pscustomobject]@{ contentManifestHash = '2' * 64; townCatalogFingerprint = 'B' * 64; townInitialSeed = 123 }; MetadataHash = 'C' * 64; ContentTreeHash = 'D' * 64; PopulationTreeHash = 'E' * 64; RuntimeTreeHash = 'F' * 64; TownTreeHash = '1' * 64; ClassId = 0; ClassSymbol = 'warrior' }",
            "Assert-Rejected { Initialize-CathedralNativeTownSession $changedHash $session } 'profile changed'",
            "$changedClass = [pscustomobject]@{ Metadata = $profile.Metadata; MetadataHash = $profile.MetadataHash; ContentTreeHash = $profile.ContentTreeHash; PopulationTreeHash = $profile.PopulationTreeHash; RuntimeTreeHash = $profile.RuntimeTreeHash; TownTreeHash = $profile.TownTreeHash; ClassId = 2; ClassSymbol = 'sorcerer' }",
            "Assert-Rejected { Initialize-CathedralNativeTownSession $changedClass $session } 'profile changed'",
            "$other = Join-Path $root 'sessions/other'; New-Item -ItemType Directory -Path $other -Force | Out-Null; Set-Content -LiteralPath (Join-Path $other 'cathedral-native-class-progression-session.json') 'legacy'",
            "Assert-Rejected { Initialize-CathedralNativeTownSession $profile $other } 'another Cathedral profile'",
            "$unmarked = Join-Path $root 'sessions/unmarked'; New-Item -ItemType Directory -Path $unmarked -Force | Out-Null; Set-Content -LiteralPath (Join-Path $unmarked 'save.dat') 'save'",
            "Assert-Rejected { Initialize-CathedralNativeTownSession $profile $unmarked } 'unmarked existing save profile'",
            "Remove-Item -LiteralPath $root -Recurse -Force",
            "Write-Output 'PASS'",
        ]) + "\r\n";

        Assert.Contains("PASS", RunPowerShell(script), StringComparison.Ordinal);
    }

    [Fact(SkipUnless = nameof(IsWindows), Skip = "Uses the Windows PowerShell launcher runtime.")]
    public void ResidentArtAcceptanceRequiresWholeRosterDrawsAndHonestParityLimits()
    {
        var wrapper = Path.Combine(FindRepositoryRoot(), "tools/test-godot-native-classes.ps1");
        var script = "$ErrorActionPreference = 'Stop'\r\n$wrapperPath = " + QuotePowerShell(wrapper) + "\r\n" + """
            $tokens = $null; $errors = $null
            $ast = [System.Management.Automation.Language.Parser]::ParseInput([IO.File]::ReadAllText($wrapperPath), [ref]$tokens, [ref]$errors)
            if ($errors.Count -ne 0) { throw ($errors | Out-String) }
            $function = $ast.FindAll({ param($node) $node -is [System.Management.Automation.Language.FunctionDefinitionAst] -and $node.Name -eq 'Assert-NativeTownerEvidence' }, $true) | Select-Object -First 1
            . ([scriptblock]::Create($function.Extent.Text))
            $env:GODEVILUTION_NATIVE_TOWNER_PACK = 'requested'
            $scene = [pscustomobject]@{
                ContentHash = 'a' * 64; NativeTown = [pscustomobject]@{ CatalogFingerprint = 'b' * 64 }
                NativeTowners = [pscustomobject]@{
                    Passed = $true; CosmeticAnimation = $true; NativeInitializationAndColdPhaseParity = $false
                    RenderedParity = $false; CompleteRosterRoaming = $true
                    ColdReadiness = [pscustomobject]@{ Passed = $true; StartTimestamp = 100; StopwatchFrequency = 1000
                        StartRevision = 1; EndRevision = 3; StartTick = 10; EndTick = 12
                        Probe = [pscustomobject]@{ TimingRequestId = 1; TransportGeneration = 1; SentStopwatchTimestamp = 101
                            WriteStartStopwatchTimestamp = 102; WriteEndStopwatchTimestamp = 103; WriteOutcome = 1 }
                        Reply = [pscustomobject]@{ TimingRequestId = 1; TransportGeneration = 1; Outcome = 0
                            OutcomeStopwatchTimestamp = 104; TimingCalibrationReady = $true }
                        Snapshots = @([pscustomobject]@{ TransportGeneration = 1; SnapshotTick = 11; ReceivedStopwatchTimestamp = 105 },
                            [pscustomobject]@{ TransportGeneration = 1; SnapshotTick = 12; ReceivedStopwatchTimestamp = 106 }) }
                    Pack = [pscustomobject]@{ IsLoaded = $true; IdentityMatched = $true; AtlasesReady = $true
                        ContentManifestHash = 'a' * 64; TownCatalogFingerprint = 'b' * 64
                        MissingAtlasPaths = @(); LoadedAtlasPaths = @('atlas.png') }
                    Samples = @(foreach ($slot in 0..10) { foreach ($frame in 0..1) {
                        [pscustomobject]@{ ResidentSlot = $slot; FrameIndex = $frame; NativeArt = $true
                            GenericFallback = $false; AtlasPath = 'atlas.png'; AnchorInsideViewport = $true }
                    } })
                }
            }
            Assert-NativeTownerEvidence $scene $false
            Assert-NativeTownerEvidence $scene $true
            foreach ($mutation in @('cow', 'frame', 'fallback', 'anchor', 'content', 'fingerprint', 'atlas', 'phase', 'rendered', 'roam')) {
                $bad = $scene | ConvertTo-Json -Depth 32 | ConvertFrom-Json
                switch ($mutation) {
                    cow { $bad.NativeTowners.Samples = @($bad.NativeTowners.Samples | Where-Object ResidentSlot -ne 10) }
                    frame { $bad.NativeTowners.Samples = @($bad.NativeTowners.Samples | Where-Object { $_.ResidentSlot -ne 0 -or $_.FrameIndex -eq 0 }) }
                    fallback { $bad.NativeTowners.Samples[0].GenericFallback = $true }
                    anchor { $bad.NativeTowners.Samples[0].AnchorInsideViewport = $false }
                    content { $bad.NativeTowners.Pack.ContentManifestHash = 'c' * 64 }
                    fingerprint { $bad.NativeTowners.Pack.TownCatalogFingerprint = 'c' * 64 }
                    atlas { $bad.NativeTowners.Pack.AtlasesReady = $false }
                    phase { $bad.NativeTowners.NativeInitializationAndColdPhaseParity = $true }
                    rendered { $bad.NativeTowners.RenderedParity = $true }
                    roam { $bad.NativeTowners.CompleteRosterRoaming = $false }
                }
                $rejected = $false
                try { Assert-NativeTownerEvidence $bad $false } catch { $rejected = $true }
                if (-not $rejected) { throw "Resident art gate accepted invalid $mutation evidence." }
            }
            foreach ($mutation in @('missing', 'backlog', 'probe', 'reply', 'calibration', 'generation', 'snapshots', 'tick', 'revision')) {
                $bad = $scene | ConvertTo-Json -Depth 32 | ConvertFrom-Json
                switch ($mutation) {
                    missing { $bad.NativeTowners.ColdReadiness = $null }
                    backlog { $bad.NativeTowners.ColdReadiness.Snapshots[0].ReceivedStopwatchTimestamp = 99 }
                    probe { $bad.NativeTowners.ColdReadiness.Probe.SentStopwatchTimestamp = 99 }
                    reply { $bad.NativeTowners.ColdReadiness.Reply.Outcome = 1 }
                    calibration { $bad.NativeTowners.ColdReadiness.Reply.TimingCalibrationReady = $false }
                    generation { $bad.NativeTowners.ColdReadiness.Snapshots[0].TransportGeneration = 2 }
                    snapshots { $bad.NativeTowners.ColdReadiness.Snapshots = @($bad.NativeTowners.ColdReadiness.Snapshots[0]) }
                    tick { $bad.NativeTowners.ColdReadiness.Snapshots[1].SnapshotTick = 11 }
                    revision { $bad.NativeTowners.ColdReadiness.EndRevision = 2 }
                }
                $rejected = $false
                try { Assert-NativeTownerEvidence $bad $true } catch { $rejected = $true }
                if (-not $rejected) { throw "Resident cold gate accepted invalid $mutation evidence." }
            }
            Write-Output 'PASS'
            """;
        Assert.Contains("PASS", RunPowerShell(script), StringComparison.Ordinal);
    }

    [Theory(SkipUnless = nameof(IsWindows), Skip = "Uses the Windows PowerShell launcher runtime.")]
    [InlineData("Town", 19)]
    [InlineData("Cathedral", 20)]
    [InlineData("Caves", 22)]
    [InlineData("Hell", 24)]
    [InlineData("Diablo", 25)]
    public void QuestStageLauncherAcceptsOtherStageEvidenceAndRequiresAFreshHost(string stage, int schema)
    {
        var launcherPath = Path.Combine(FindRepositoryRoot(), "tools/test-godot-native-depth-progression.ps1");
        var profile = Directory.CreateTempSubdirectory("native-quest-stage-");
        try {
            var script = $$"""
                $ErrorActionPreference = 'Stop'
                $ast = [Management.Automation.Language.Parser]::ParseFile({{QuotePowerShell(launcherPath)}}, [ref]$null, [ref]$null)
                $questBlock = $ast.FindAll({
                    param($node)
                    $node -is [Management.Automation.Language.IfStatementAst] -and $node.Clauses[0].Item1.Extent.Text -ceq '$QuestStage' -and
                    $node.Clauses[0].Item2.Extent.Text.Contains('-AcceptancePhase NativeQuestJourney')
                }, $true)
                if ($questBlock.Count -ne 1) { throw 'Quest stage dispatch block is missing or ambiguous.' }
                $runStage = [scriptblock]::Create($questBlock[0].Extent.Text)
                . {{QuotePowerShell(Path.Combine(FindRepositoryRoot(), "tools/NativeQuestStages.ps1"))}}
                $custom = Resolve-NativeQuestJourneyOptions 'Catacombs' 'full' 17 $true $true ''
                if ($custom.Mode -ne 'full' -or $custom.Seed -ne 17) { throw 'Explicit Catacombs options were lost.' }
                $rejected = $false
                try { Resolve-NativeQuestJourneyOptions 'Catacombs' 'pooled' 0 $true $false '' } catch { $rejected = $true }
                if (!$rejected) { throw 'An explicit pooled Catacombs campaign was accepted.' }
                foreach ($class in 'Rogue', 'Sorcerer') {
                    $ending = Resolve-NativeQuestJourneyOptions 'Diablo' 'pooled' 0 $false $false '' $class
                    if ($ending.Mode -ne 'full' -or (Get-Content -LiteralPath $ending.TestParticipantPath -Raw | ConvertFrom-Json).classSymbol -ne $class.ToLowerInvariant()) {
                        throw "The Diablo stage did not choose the $class test hero."
                    }
                }
                $rejected = $false
                try { Resolve-NativeQuestJourneyOptions 'Hell' 'pooled' 0 $false $false '' 'Rogue' } catch { $rejected = $true }
                if (!$rejected) { throw 'A class was accepted outside the Diablo stage.' }
                $repositoryRoot = {{QuotePowerShell(FindRepositoryRoot())}}
                $profileRoot = {{QuotePowerShell(profile.FullName)}}
                $QuitAfterSeconds = 100
                $defaultSetup = [pscustomobject]@{ schemaVersion = {{schema}}; profileDirectory = $profileRoot
                    setLevelFingerprint = 'maps'; missilePack = 'test-missiles' }
                $launcher = {
                    param($AcceptancePhase, $SessionDirectory, $QuestStage, $QuestMode, $QuestSeed, $QuitAfterSeconds, $TestParticipantPath, $QuestSetLevel, $Headless)
                    $case.Calls++
                    # Visible set levels show both launches. Of Diablo, only the fight, the second launch, may open a window and play movies.
                    if ($case.Visible -and $case.SetLevels) {
                        if ($Headless) { throw "Launch $($case.Calls) of the visible set level had no window." }
                    } elseif ($case.Visible -and ($Headless -ne ($case.Calls -ne 2) -or $env:GODEVILUTION_NATIVE_MOVIE_PACK -ne 'test-movies')) {
                        throw "Launch $($case.Calls) of the visible Diablo stage had the wrong window or movie pack."
                    }
                    $journey = $AcceptancePhase -eq 'NativeQuestJourney'
                    if ($QuestStage -ne 'Town' -and $env:GODEVILUTION_NATIVE_MISSILE_PACK -ne 'test-missiles') {
                        throw "The $QuestStage quest launcher did not stage the missile pack for $AcceptancePhase."
                    }
                    if ($journey -and $QuestStage -ne 'Town') {
                        $expectedHero = switch ($QuestStage) {
                            Hell { 'warrior-l16.json' }
                            { $_ -in 'Catacombs', 'Betrayer', 'Diablo' } { 'warrior-lair.json' }
                            Caves { 'warrior-l12.json' }
                            default { 'warrior-l8.json' }
                        }
                        if ([IO.Path]::GetFileName($TestParticipantPath) -ne $expectedHero) { throw 'The quest stage lost its combat hero.' }
                    } elseif ($TestParticipantPath) { throw 'Unexpected combat hero argument.' }
                    if ($QuestStage -in 'Caves', 'Hell', 'Betrayer', 'Diablo' -and $env:GODEVILUTION_NATIVE_DEPTH_CAVES -ne '1') {
                        throw "The $QuestStage quest launcher did not enable deep content for $AcceptancePhase."
                    }
                    if ($QuestStage -eq 'Diablo' -and $journey -and $QuestMode -ne 'full') {
                        throw 'The Diablo journey did not start the full campaign.'
                    }
                    if ($QuestStage -eq 'Catacombs') {
                        if ($env:GODEVILUTION_NATIVE_MONSTER_PACK -ne 'test-monsters' -or
                            $env:GODEVILUTION_NATIVE_OBJECT_PACK -ne 'test-objects' -or
                            $env:GODEVILUTION_NATIVE_ITEM_PACK -ne 'test-items' -or
                            $env:GODEVILUTION_NATIVE_MISSILE_PACK -ne 'test-missiles') {
                            throw 'The Catacombs quest launcher did not stage all native world packs.'
                        }
                        if ($journey -and ([IO.Path]::GetFileName($TestParticipantPath) -ne 'warrior-lair.json' -or
                            $QuestSeed -ne 10 -or $QuestMode -ne 'full')) {
                            throw 'The Catacombs quest journey did not start the selected campaign with its test hero.'
                        }
                        if (!$journey -and ($TestParticipantPath -or $PSBoundParameters.ContainsKey('QuestMode') -or
                            $PSBoundParameters.ContainsKey('QuestSeed'))) {
                            throw 'The Catacombs quest launcher tried to replace the resumed hero or campaign.'
                        }
                    }
                    if ($QuestStage -eq 'SetLevels' -and ($QuestSetLevel -ne 'Leoric' -or $journey -and ($QuestMode -ne 'full' -or $QuestSeed -ne 10))) {
                        throw 'The private Leoric stage or its campaign was lost.'
                    }
                    $phase = $AcceptancePhase.ToLowerInvariant()
                    $passed = if ($journey) { $case.JourneyPassed } else { $case.ResumePassed }
                    $steps = if ($QuestStage -eq 'Diablo') { 'seals-open', 'victory', 'victory-reload' }
                        else { 'before-greeting', 'after-kill', 'pentagram' }
                    $resume = if ($case.SavedStart) { $case.Calls } else { $case.Calls - 1 }
                    $step = $steps[$resume]
                    if ($case.WrongCheckpoint -and $case.Calls -eq 2) { $step = $steps[0] }
                    @{ Passed = $passed; Step = $step; Killed = $true; Reward = 'quest reward' } | ConvertTo-Json |
                        Set-Content -LiteralPath (Join-Path $SessionDirectory ($phase + '.json'))
                    $id = if ($journey) { 101 } elseif ($resume -eq 2 -and !$case.RepeatHost) { 103 } else { $case.ResumeHost }
                    @{ HostProcessId = $id; HostStartedUtc = '2026-01-01T00:00:00Z' } | ConvertTo-Json |
                        Set-Content -LiteralPath (Join-Path $SessionDirectory ($phase + '-processes.json'))
                    $script:LASTEXITCODE = 0
                }
                function Save-NativeEndingCapture { $script:captured++ }
                foreach ($case in @(
                    @{ Name = 'distinct hosts and combat evidence'; JourneyPassed = $true; ResumePassed = $true; ResumeHost = 102; ExpectedCalls = 2; Pass = $true; Calls = 0 },
                    @{ Name = 'failed journey'; JourneyPassed = $false; ResumePassed = $true; ResumeHost = 102; ExpectedCalls = 1; Pass = $false; Calls = 0 },
                    @{ Name = 'failed resume'; JourneyPassed = $true; ResumePassed = $false; ResumeHost = 102; ExpectedCalls = 2; Pass = $false; Calls = 0 },
                    @{ Name = 'same host'; JourneyPassed = $true; ResumePassed = $true; ResumeHost = 101; ExpectedCalls = 2; Pass = $false; Calls = 0 },
                    @{ Name = 'missing host identity'; JourneyPassed = $true; ResumePassed = $true; ResumeHost = $null; ExpectedCalls = 2; Pass = $false; Calls = 0 },
                    @{ Name = 'Hell with pre-Hell setup schema'; Hell = $true; JourneyPassed = $true; ResumePassed = $true; ResumeHost = 102; ExpectedCalls = 0; Pass = $false; Calls = 0 },
                    @{ Name = 'Caves with Catacombs-only setup schema'; Caves = $true; JourneyPassed = $true; ResumePassed = $true; ResumeHost = 102; ExpectedCalls = 0; Pass = $false; Calls = 0 },
                    @{ Name = 'Catacombs setup and saved participant'; Catacombs = $true; Maps = 'test-maps'; JourneyPassed = $true; ResumePassed = $true; ResumeHost = 102; ExpectedCalls = 2; Pass = $true; Calls = 0 },
                    @{ Name = 'Catacombs with Cathedral-only setup schema'; Catacombs = $true; Schema = 20; Maps = 'test-maps'; JourneyPassed = $true; ResumePassed = $true; ResumeHost = 102; ExpectedCalls = 0; Pass = $false; Calls = 0 },
                    @{ Name = 'Catacombs with missing quest maps'; Catacombs = $true; JourneyPassed = $true; ResumePassed = $true; ResumeHost = 102; ExpectedCalls = 0; Pass = $false; Calls = 0 },
                    @{ Name = 'Set-level setup and cold resume'; SetLevels = $true; Schema = 23; Maps = 'maps'; JourneyPassed = $true; ResumePassed = $true; ResumeHost = 102; ExpectedCalls = 2; Pass = $true; Calls = 0 },
                    @{ Name = 'Set levels in a window'; SetLevels = $true; Visible = $true; Schema = 23; Maps = 'maps'; JourneyPassed = $true; ResumePassed = $true; ResumeHost = 102; ExpectedCalls = 2; Pass = $true; Calls = 0 },
                    @{ Name = 'Set levels on schema 22'; SetLevels = $true; Schema = 22; Maps = 'maps'; ExpectedCalls = 0; Pass = $false; Calls = 0 },
                    @{ Name = 'Set levels with no maps'; SetLevels = $true; Schema = 23; ExpectedCalls = 0; Pass = $false; Calls = 0 },
                    @{ Name = 'Betrayer with both cold resumes'; Betrayer = $true; Schema = 25; JourneyPassed = $true; ResumePassed = $true; ResumeHost = 102; ExpectedCalls = 3; Pass = $true; Calls = 0 },
                    @{ Name = 'Betrayer before schema 25'; Betrayer = $true; Schema = 24; ExpectedCalls = 0; Pass = $false; Calls = 0 },
                    @{ Name = 'Diablo before schema 25'; Diablo = $true; Schema = 24; Maps = 'maps'; ExpectedCalls = 0; Pass = $false; Calls = 0 },
                    @{ Name = 'Diablo without the Betrayer maps'; Diablo = $true; Schema = 25; ExpectedCalls = 0; Pass = $false; Calls = 0 },
                    @{ Name = 'Diablo with both cold resumes, saving its start'; Diablo = $true; Schema = 25; Maps = 'maps'; Checkpoint = $true; JourneyPassed = $true; ResumePassed = $true; ResumeHost = 102; ExpectedCalls = 3; Pass = $true; Calls = 0 },
                    @{ Name = 'Diablo from its saved start'; Diablo = $true; Schema = 25; Maps = 'maps'; Checkpoint = $true; SavedStart = $true; JourneyPassed = $true; ResumePassed = $true; ResumeHost = 102; ExpectedCalls = 2; Pass = $true; Calls = 0 },
                    @{ Name = 'Diablo with a visible fight'; Diablo = $true; Visible = $true; Movies = 'test-movies'; Schema = 25; Maps = 'maps'; JourneyPassed = $true; ResumePassed = $true; ResumeHost = 102; ExpectedCalls = 3; Pass = $true; Calls = 0 },
                    @{ Name = 'Diablo visible without movies'; Diablo = $true; Visible = $true; Schema = 25; Maps = 'maps'; ExpectedCalls = 0; Pass = $false; Calls = 0 },
                    @{ Name = 'Diablo omitted its victory'; Diablo = $true; Schema = 25; Maps = 'maps'; WrongCheckpoint = $true; JourneyPassed = $true; ResumePassed = $true; ResumeHost = 102; ExpectedCalls = 2; Pass = $false; Calls = 0 },
                    @{ Name = 'Betrayer omitted post-kill checkpoint'; Betrayer = $true; Schema = 25; WrongCheckpoint = $true; JourneyPassed = $true; ResumePassed = $true; ResumeHost = 102; ExpectedCalls = 2; Pass = $false; Calls = 0 },
                    @{ Name = 'Betrayer reused the post-kill host'; Betrayer = $true; Schema = 25; RepeatHost = $true; JourneyPassed = $true; ResumePassed = $true; ResumeHost = 102; ExpectedCalls = 3; Pass = $false; Calls = 0 }
                )) {
                    $sessionDirectory = Join-Path $profileRoot ('sessions/quest-test-' + [guid]::NewGuid().ToString('N'))
                    $QuestStage = {{QuotePowerShell(stage)}}
                    $QuestSetLevel = ''
                    $setupState = $defaultSetup
                    if ($case.Hell) {
                        $QuestStage = 'Hell'
                        $setupState = [pscustomobject]@{ schemaVersion = 23; profileDirectory = $profileRoot }
                    }
                    if ($case.Caves) {
                        $QuestStage = 'Caves'
                        $setupState = [pscustomobject]@{ schemaVersion = 21; profileDirectory = $profileRoot }
                    }
                    if ($case.Catacombs) {
                        $QuestStage = 'Catacombs'
                        $catacombsSchema = if ($case.Schema) { $case.Schema } else { 21 }
                        $setupState = [pscustomobject]@{ schemaVersion = $catacombsSchema; profileDirectory = $profileRoot
                            catacombsQuestFingerprint = $case.Maps; objectPack = 'test-objects'; monsterPack = 'test-monsters'
                            itemPack = 'test-items'; missilePack = 'test-missiles' }
                    }
                    if ($case.SetLevels) {
                        $QuestStage = 'SetLevels'; $QuestSetLevel = 'Leoric'
                        $setupState = [pscustomobject]@{ schemaVersion = $case.Schema; profileDirectory = $profileRoot
                            setLevelFingerprint = $case.Maps; missilePack = 'test-missiles' }
                    }
                    if ($case.Betrayer) {
                        $QuestStage = 'Betrayer'
                        $setupState = [pscustomobject]@{ schemaVersion = $case.Schema; profileDirectory = $profileRoot
                            setLevelFingerprint = 'maps'; missilePack = 'test-missiles' }
                    }
                    if ($case.Diablo) {
                        $QuestStage = 'Diablo'
                        $setupState = [pscustomobject]@{ schemaVersion = $case.Schema; profileDirectory = $profileRoot
                            setLevelFingerprint = $case.Maps; missilePack = 'test-missiles'; moviePack = $case.Movies }
                    }
                    $questOptions = Resolve-NativeQuestJourneyOptions $QuestStage 'pooled' 0 $false $false $QuestSetLevel
                    $QuestSeed = $questOptions.Seed; $QuestMode = $questOptions.Mode
                    if ($case.Betrayer -and $QuestMode -ne 'full') { throw 'Betrayer needs a full campaign by default.' }
                    if ($case.ExpectedCalls -gt 0) { [IO.Directory]::CreateDirectory($sessionDirectory) | Out-Null }
                    $arguments = @{ SessionDirectory = $sessionDirectory; Headless = $true }
                    $Visible = [bool]$case.Visible; $script:captured = 0
                    $QuestCheckpoint = if ($case.Checkpoint) { Join-Path $profileRoot 'saved-start' }
                    if ($case.SavedStart) { [IO.Directory]::Delete($sessionDirectory) }
                    # A stage run as Diablo has one more launch than the generic two-host cases.
                    if ($case.Pass -and $QuestStage -eq 'Diablo' -and !$case.Diablo) { $case.ExpectedCalls = 3 }
                    $failure = $null
                    try { & $runStage } catch { $failure = $_ }
                    if ($captured -ne [int]($case.Visible -and $case.Pass)) { throw "Unexpected ending captures for $($case.Name)." }
                    if (($null -eq $failure) -ne $case.Pass -or $case.Calls -ne $case.ExpectedCalls) {
                        throw ("Unexpected result for {0}, launcher calls {1}: {2}" -f $case.Name, $case.Calls, $failure)
                    }
                }
                Write-Output 'PASS'
                """;
            Assert.Contains("PASS", RunPowerShell(script), StringComparison.Ordinal);
            Assert.Empty(Directory.EnumerateFileSystemEntries(Path.Combine(profile.FullName, "sessions")));
        } finally {
            profile.Delete(recursive: true);
        }
    }

    [Fact(SkipUnless = nameof(IsWindows), Skip = "Uses the Windows PowerShell launcher runtime.")]
    public void EndingCaptureKeepsOnlyTheLatestFrames()
    {
        var launcherPath = Path.Combine(FindRepositoryRoot(), "tools/test-godot-native-depth-progression.ps1");
        var root = Directory.CreateTempSubdirectory("native-ending-capture-");
        try {
            var session = root.CreateSubdirectory("session/client");
            var captures = root.CreateSubdirectory("captures");
            captures.CreateSubdirectory("diablo-ending-20260101-000000");
            captures.CreateSubdirectory("classic-20260101-000000");
            File.WriteAllText(Path.Combine(session.FullName, "other.png"), "");
            var save = $$"""
                $ErrorActionPreference = 'Stop'
                $ast = [Management.Automation.Language.Parser]::ParseFile({{QuotePowerShell(launcherPath)}}, [ref]$null, [ref]$null)
                $save = $ast.Find({ param($node) $node -is [Management.Automation.Language.FunctionDefinitionAst] -and $node.Name -eq 'Save-NativeEndingCapture' }, $true)
                . ([scriptblock]::Create($save.Extent.Text))
                Save-NativeEndingCapture {{QuotePowerShell(Path.Combine(root.FullName, "session"))}} {{QuotePowerShell(captures.FullName)}}
                """;
            RunPowerShell(save);
            Assert.True(Directory.Exists(Path.Combine(captures.FullName, "diablo-ending-20260101-000000")));

            File.WriteAllText(Path.Combine(session.FullName, "ending-01.png"), "");
            File.WriteAllText(Path.Combine(session.FullName, "nativequestresume.json"), "{}");
            RunPowerShell(save);
            var kept = Assert.Single(captures.GetDirectories("diablo-ending-*"));
            Assert.NotEqual("diablo-ending-20260101-000000", kept.Name);
            Assert.Equal(["ending-01.png", "nativequestresume.json"], kept.GetFiles().Select(file => file.Name).Order());
            Assert.True(Directory.Exists(Path.Combine(captures.FullName, "classic-20260101-000000")));
        } finally {
            root.Delete(recursive: true);
        }
    }

    [Fact(SkipUnless = nameof(IsWindows), Skip = "Uses the Windows PowerShell launcher runtime.")]
    public void QuestLaunchLimitsKeepTheir200HzValuesAndScaleForSlowerServers()
    {
        var script = $$"""
            $ErrorActionPreference = 'Stop'
            . {{QuotePowerShell(Path.Combine(FindRepositoryRoot(), "tools/NativeQuestStages.ps1"))}}
            foreach ($case in @(
                @('Town', 200, 3600, $false, 180), @('Cathedral', 200, 3600, $false, 720), @('Diablo', 200, 3600, $false, 1800),
                @('Catacombs', 200, 3600, $false, 3600), @('Catacombs', 50, 3600, $false, 3600),
                @('Cathedral', 100, 3600, $false, 1440), @('Hell', 150, 3600, $false, 960),
                @('Hell', 80, 3600, $false, 1800), @('Hell', 60, 3600, $false, 2400), @('Hell', 50, 3600, $false, 2880), @('Hell', 20, 3600, $false, 2880),
                @('Diablo', 50, 3600, $false, 7200), @('Diablo', 1, 3600, $false, 7200), @('Diablo', 50, 900, $true, 900)
            )) {
                $actual = Get-NativeQuestTimeout (Get-NativeQuestStage $case[0]) $case[1] $case[2] $case[3]
                if ($actual -ne $case[4]) { throw "$($case[0]) at $($case[1]) Hz: $actual, expected $($case[4])." }
            }
            Write-Output 'PASS'
            """;
        Assert.Contains("PASS", RunPowerShell(script), StringComparison.Ordinal);
    }

    [Fact(SkipUnless = nameof(IsWindows), Skip = "Uses the Windows PowerShell launcher runtime.")]
    public void QuestLaunchLimitsOutlastTheClientDeadlineAtEveryRate()
    {
        var output = RunPowerShell($$"""
            $ErrorActionPreference = 'Stop'
            . {{QuotePowerShell(Path.Combine(FindRepositoryRoot(), "tools/NativeQuestStages.ps1"))}}
            foreach ($rate in 200, 150, 100, 80, 60, 50, 20) {
                foreach ($stage in $nativeQuestStages.Keys) {
                    "LIMIT $stage $rate $(Get-NativeQuestTimeout (Get-NativeQuestStage $stage) $rate 3600 $false)"
                }
            }
            """);
        var limits = output.Split('\n').Where(line => line.StartsWith("LIMIT ", StringComparison.Ordinal))
            .Select(line => line.Trim().Split(' ')).ToArray();
        Assert.Equal(7 * 8, limits.Length);
        Assert.All(limits, limit => {
            var client = Devilution.Client.Acceptance.AcceptanceTickBudget.QuestRunWallSeconds(limit[1], uint.Parse(limit[2]));
            Assert.True(int.Parse(limit[3]) > client, $"{limit[1]} at {limit[2]} Hz: launcher {limit[3]} s, client {client} s.");
        });
    }

    [Fact(SkipUnless = nameof(IsWindows), Skip = "Uses the Windows PowerShell launcher runtime.")]
    public void TownHostIdentityPinsCurrentCampaignForNewGameAndRetainedCampaignForResume()
    {
        var helperPath = Path.Combine(FindRepositoryRoot(), "godot-client/LocalClient.Server.ps1");
        var session = Directory.CreateTempSubdirectory("native-quest-identity-");
        try {
            var script = $$"""
                $ErrorActionPreference = 'Stop'
                . {{QuotePowerShell(helperPath)}}
                $session = {{QuotePowerShell(session.FullName)}}
                $checkpointPath = Join-Path $session 'save/authoritative-cohort.json'
                [void][IO.Directory]::CreateDirectory((Split-Path -Parent $checkpointPath))
                $ordinary = 'a' * 64; $current = 'b' * 64; $retained = 'c' * 64
                $launch = @{
                    Executable = 'identity-fixture.exe'; RepositoryRoot = $session; SessionDirectory = $session; CaptureRoot = $session
                    PersistenceMode = 'cohort'; TickRateHz = 20; GameMode = 'single-player'; ExpectedGameMode = 'SinglePlayer'
                    NativeTownProfile = @{ Metadata = @{ contentManifestHash = $ordinary } }
                    QuestMode = 'pooled'; QuestSeed = 0
                }

                function Start-Process($FilePath, $ArgumentList, $WorkingDirectory, $WindowStyle,
                    $RedirectStandardOutput, $RedirectStandardError, [switch]$PassThru) {
                    $identity = @('listening on 127.0.0.1:12345', "Content manifest: $($case.Active)",
                        "Ruleset identity: $('d' * 64)", 'Game mode: SinglePlayer',
                        'Command scheduling: clock-gated', 'Persistence: complete cohort')
                    if ($case.Base) { $identity += "Base content identity: $($case.Base)" }
                    if ($case.NewHash) { $identity += "New quest campaign identity: $($case.NewHash)" }
                    [IO.File]::WriteAllLines($RedirectStandardOutput, [string[]]$identity)
                    return [Diagnostics.Process]::GetCurrentProcess()
                }
                function Write-GodevilutionTempOwner($Root, $Process, [switch]$Child) {}
                function Stop-OwnedLocalProcess($Process) {}
                $cases = @(
                    @{ Name='ordinary Town'; Active=$ordinary },
                    @{ Name='ordinary Town wrong identity'; Active=$current; Error='compiled Town-enabled profile' },
                    @{ Name='new campaign'; Phase='NativeQuestJourney'; Base=$ordinary; NewHash=$current; Active=$current },
                    @{ Name='new campaign selects retained'; Phase='NativeQuestJourney'; Base=$ordinary; NewHash=$current; Active=$retained; Error='selected quest campaign' },
                    @{ Name='new campaign without a quest pack'; Phase='NativeQuestJourney'; Base=$ordinary; Active=$ordinary; Error='selected quest campaign' },
                    @{ Name='new campaign on checkpoint root'; Phase='NativeQuestJourney'; Saved=$retained; Error='fresh session' },
                    @{ Name='retained campaign'; Phase='NativeQuestResume'; Base=$ordinary; Saved=$retained; Active=$retained },
                    @{ Name='resume selects current instead of retained'; Phase='NativeQuestResume'; Base=$ordinary; Saved=$retained; Active=$current; Error='selected quest campaign' },
                    @{ Name='resume selects unpinned ordinary pack'; Phase='NativeQuestResume'; Base=$current; Saved=$retained; Active=$retained; Error='compiled Town-enabled profile' },
                    @{ Name='resume with invalid checkpoint identity'; Phase='NativeQuestResume'; Saved='invalid'; Error='invalid content identity' },
                    @{ Name='resume without checkpoint'; Phase='NativeQuestResume'; Error='existing cohort checkpoint' }
                )
                foreach ($case in $cases) {
                    [IO.File]::Delete($checkpointPath)
                    if ($case.Saved) {
                        @{ Identity = @{ ContentManifestHash = $case.Saved } } | ConvertTo-Json |
                            Set-Content -LiteralPath $checkpointPath
                    }
                    $launch.AcceptancePhase = $case.Phase
                    $started = $null
                    $failure = $null
                    try { $started = Start-SessionServer 0 'fixture-host' $launch }
                    catch { $failure = $_.Exception.Message }
                    finally { if ($started) { $started.Process.Dispose() } }
                    if ($case.Error) {
                        if ($failure -cnotlike ('*' + $case.Error + '*')) {
                            throw "Unexpected rejection for $($case.Name): $failure"
                        }
                    } elseif ($failure -or $started.ContentHash -cne $case.Active) {
                        throw "Could not start $($case.Name): $failure"
                    }
                }
                'PASS'
                """;
            Assert.Contains("PASS", RunPowerShell(script), StringComparison.Ordinal);
        } finally {
            session.Delete(recursive: true);
        }
    }

    [Fact(SkipUnless = nameof(IsWindows), Skip = "Uses the Windows PowerShell launcher runtime.")]
    public void QuestStartupUsesJourneyArgumentsAndCleansUpAfterSuccessAndFailure()
    {
        var source = FindRepositoryRoot();
        var fixture = Directory.CreateTempSubdirectory("native-quest-startup-");
        try {
            var script = $$"""
                $ErrorActionPreference = 'Stop'
                $source = {{QuotePowerShell(source)}}
                $fixture = {{QuotePowerShell(fixture.FullName)}}
                foreach ($file in @('tools/test-quest-startup.ps1', 'tools/NativeQuestStages.ps1', 'tools/TempHygiene.ps1',
                    'godot-client/LocalClient.ProfileHelpers.ps1', 'godot-client/LocalClient.Server.ps1')) {
                    $destination = Join-Path $fixture $file
                    [void][IO.Directory]::CreateDirectory((Split-Path -Parent $destination))
                    [IO.File]::Copy((Join-Path $source $file), $destination)
                }
                $profile = Join-Path $fixture 'published/profile with spaces'
                $pointer = Join-Path $fixture 'published/current.json'
                $events = Join-Path $fixture 'events'
                foreach ($directory in @($profile, $events, (Join-Path $fixture '.local'))) { [void][IO.Directory]::CreateDirectory($directory) }
                . (Join-Path $source 'tools/NativeQuestStages.ps1')
                $setup = @{ schemaVersion = ($nativeQuestStages.Values.Schema | Measure-Object -Maximum).Maximum; profileDirectory = $profile }
                foreach ($definition in $nativeQuestStages.Values) {
                    if ($definition.Fingerprint) { $setup[$definition.Fingerprint] = 'fixture-maps' }
                }
                $setup | ConvertTo-Json | Set-Content -LiteralPath $pointer
                $savedPointer = [IO.File]::ReadAllText($pointer)
                $keep = Join-Path $fixture '.local/keep.txt'
                [IO.File]::WriteAllText($keep, 'keep')
                Set-Content -LiteralPath (Join-Path $fixture 'tools/NativeTownProfile.ps1') -Value @'
                function Get-CathedralNativeTownProfile($Directory, $Session) {
                    if ($PSBoundParameters.ContainsKey('Session')) { throw 'Startup tried to allocate a profile session.' }
                    $profile = @{ AllClass = $true; Metadata = @{
                        contentManifestHash = 'a' * 64; adapterId = 'town'
                        classProfile = @{ contentId = 'native'; contentVersion = '1.0.0' }
                    } }
                    foreach ($pack in @('Content', 'Population', 'Runtime', 'Town', 'Catacombs', 'Caves', 'Hell', 'CathedralQuest')) {
                        $profile[$pack + 'Root'] = Join-Path $Directory $pack
                    }
                    return $profile
                }
                '@
                Add-Content -LiteralPath (Join-Path $fixture 'godot-client/LocalClient.Server.ps1') -Value @'
                function dotnet {
                    [IO.File]::AppendAllLines((Join-Path $PSScriptRoot '../builds.txt'), [string[]]@($args -join ' '))
                    $global:LASTEXITCODE = 0
                }
                function Write-GodevilutionTempOwner($Directory, $Process, [switch]$Child) {}
                function Start-Process($FilePath, $ArgumentList, $WorkingDirectory, $WindowStyle,
                    $RedirectStandardOutput, $RedirectStandardError, [switch]$PassThru) {
                    if ($ArgumentList -cnotmatch '--save-root "([^"]+)"') { throw 'Missing save root.' }
                    $save = $Matches[1]
                    $directory = [IO.Path]::GetDirectoryName([IO.Path]::GetFullPath($save))
                    $name = [IO.Path]::GetFileName($directory)
                    $phase = [IO.Path]::GetFileName($RedirectStandardOutput).Split('.')[0]
                    $event = Join-Path $WorkingDirectory "events/$name-$phase"
                    [IO.File]::WriteAllText("$event.args", $ArgumentList)
                    $checkpoint = Join-Path $save 'authoritative-cohort.json'
                    $campaign = 'b' * 64
                    if ($phase -eq 'new') {
                        [void][IO.Directory]::CreateDirectory($save)
                        @{ Identity = @{ ContentManifestHash = $campaign } } | ConvertTo-Json | Set-Content -LiteralPath $checkpoint
                    } elseif (!(Test-Path -LiteralPath (Join-Path $WorkingDirectory "events/$name-new.dispose"))) {
                        throw 'The first host was not stopped and disposed before resume.'
                    }
                    $active = if ($phase -eq 'resume' -and $name -eq $env:QUEST_STARTUP_FIXTURE_FAIL) { 'e' * 64 } else { $campaign }
                    $lines = @('listening on 127.0.0.1:12345', "Base content identity: $('a' * 64)", "Content manifest: $active",
                        "Ruleset identity: $('c' * 64)", 'Game mode: SinglePlayer', 'Command scheduling: clock-gated', 'Persistence: complete cohort')
                    if ($phase -eq 'new') { $lines += "New quest campaign identity: $campaign" }
                    [IO.File]::WriteAllLines($RedirectStandardOutput, [string[]]$lines)
                    $id = if ($phase -eq 'new') { 101 } else { 102 }
                    $process = [pscustomobject]@{ Id = $id; StartTime = [DateTime]'2026-01-01T00:00:00Z'; HasExited = $false; Handle = 1; Event = $event }
                    $process | Add-Member ScriptMethod Kill {
                        $this.HasExited = $true
                        [IO.File]::WriteAllText(($this.Event + '.kill'), '')
                    }
                    $process | Add-Member ScriptMethod Dispose { [IO.File]::WriteAllText(($this.Event + '.dispose'), '') }
                    return $process
                }
                '@
                function Assert-Clean {
                    if (@(Get-ChildItem -LiteralPath (Join-Path $fixture '.local') -Force).Count -ne 1 -or
                        [IO.File]::ReadAllText($keep) -ne 'keep' -or [IO.File]::ReadAllText($pointer) -ne $savedPointer -or
                        @(Get-ChildItem -LiteralPath $profile -Force).Count -ne 0) {
                        throw 'The probe leaked staging or wrote into the published profile.'
                    }
                }
                function Assert-Stage([string]$Name, [string]$Mode, [int]$Seed, [string]$Hero) {
                    $new = [IO.File]::ReadAllText((Join-Path $events "$Name-new.args"))
                    $resume = [IO.File]::ReadAllText((Join-Path $events "$Name-resume.args"))
                    if (!$new.Contains("--starting-level 0 --random-seed $Seed --native-quests $Mode") -or
                        $resume -match '--native-quests|--random-seed|--test-participant' -or
                        ($Hero -and !$new.Contains((Join-Path $fixture "tools/native-test-heroes/$Hero"))) -or
                        (!$Hero -and $new -match '--test-participant')) {
                        throw "Quest arguments differ for $Name."
                    }
                    foreach ($command in @($new, $resume)) {
                        if ($command -notmatch '--port 0 --protocol-version 0\.2\.0 --game-mode single-player --command-scheduling clock-gated' -or
                            $command -notmatch '--starting-level 0' -or $command -notmatch '--hold-clock-until-join true' -or $command -notmatch '--persistence-mode cohort .*--tick-rate 20' -or
                            !$command.Contains('--content-root "' + (Join-Path $profile 'Content') + '"') -or
                            !$command.Contains('--cathedral-quest-content "' + (Join-Path $profile 'CathedralQuest') + '"')) {
                            throw "The host did not receive the native profile or cohort arguments for $Name."
                        }
                    }
                    foreach ($phase in @('new', 'resume')) {
                        foreach ($operation in @('kill', 'dispose')) {
                            if (!(Test-Path -LiteralPath (Join-Path $events "$Name-$phase.$operation"))) {
                                throw "The $Name $phase host missed $operation."
                            }
                        }
                    }
                }
                $tool = Join-Path $fixture 'tools/test-quest-startup.ps1'
                $env:QUEST_STARTUP_FIXTURE_FAIL = $null
                $lines = @(& $tool -ProfileDirectory $profile)
                $status = $LASTEXITCODE
                $passingStages = @($lines | Where-Object { $_ -like '* PASS *' } | ForEach-Object { ($_ -split ' ', 2)[0] })
                if ($status -ne 0 -or $lines.Count -ne $nativeQuestStages.Count -or
                    ($passingStages -join ',') -cne ($nativeQuestStages.Keys -join ',')) {
                    throw "Default startup probe failed: $lines"
                }
                Assert-Stage Town pooled 0 ''
                Assert-Stage Cathedral full 0 'warrior-l8.json'
                Assert-Stage Catacombs full 10 'warrior-lair.json'
                Assert-Stage Caves full 0 'warrior-l12.json'
                Assert-Stage SetLevels full 10 'warrior-l8.json'
                Assert-Stage Hell pooled 0 'warrior-l16.json'
                Assert-Clean
                Get-ChildItem -LiteralPath $events -File | ForEach-Object { [IO.File]::Delete($_.FullName) }
                $env:QUEST_STARTUP_FIXTURE_FAIL = 'Hell'
                $lines = @(& $tool -ProfileDirectory $profile -Stage Hell,Catacombs)
                if ($LASTEXITCODE -ne 1 -or $lines.Count -ne 2 -or $lines[0] -notlike 'Catacombs PASS *' -or
                    $lines[1] -notlike 'Hell FAIL resume *selected quest campaign*') {
                    throw "The stage filter or identity failure was lost: $lines"
                }
                Assert-Stage Catacombs full 10 'warrior-lair.json'
                Assert-Stage Hell pooled 0 'warrior-l16.json'
                if (@(Get-ChildItem -LiteralPath $events -Filter '*.args').Count -ne 4 -or
                    @(Get-Content -LiteralPath (Join-Path $fixture 'builds.txt')).Count -ne 2) {
                    throw 'The probe did not select the requested stages or built the host more than once per run.'
                }
                Assert-Clean
                'PASS'
                """;
            Assert.Contains("PASS", RunPowerShell(script), StringComparison.Ordinal);
        } finally {
            fixture.Delete(recursive: true);
        }
    }

    private static string RunPowerShell(string script)
    {
        var scriptPath = Path.Combine(Path.GetTempPath(), $"godevilution-native-town-test-{Guid.NewGuid():N}.ps1");
        File.WriteAllText(scriptPath, script, new UTF8Encoding(encoderShouldEmitUTF8Identifier: false));
        try {
            using var process = new Process {
                StartInfo = new ProcessStartInfo {
                    FileName = "powershell.exe",
                    Arguments = $"-NoLogo -NoProfile -NonInteractive -ExecutionPolicy Bypass -File \"{scriptPath}\"",
                    UseShellExecute = false,
                    RedirectStandardOutput = true,
                    RedirectStandardError = true,
                    CreateNoWindow = true,
                },
            };
            Assert.True(process.Start(), "Could not start Windows PowerShell.");
            var stdout = process.StandardOutput.ReadToEndAsync();
            var stderr = process.StandardError.ReadToEndAsync();
            if (!process.WaitForExit(30_000)) {
                process.Kill(entireProcessTree: true);
                Assert.True(process.WaitForExit(10_000), "Timed out PowerShell process did not exit after termination.");
                Assert.Fail("Windows PowerShell behavior harness timed out.");
            }
            Assert.True(stdout.Wait(10_000) && stderr.Wait(10_000), "PowerShell output did not drain after exit.");
            var output = stdout.GetAwaiter().GetResult() + stderr.GetAwaiter().GetResult();
            Assert.True(process.ExitCode == 0, $"PowerShell behavior harness failed ({process.ExitCode}):{Environment.NewLine}{output}");
            return output;
        } finally {
            if (File.Exists(scriptPath))
                File.Delete(scriptPath);
        }
    }

    private static string QuotePowerShell(string value) => "'" + value.Replace("'", "''", StringComparison.Ordinal) + "'";

    private static string FindRepositoryRoot()
    {
        var configuredRoot = Environment.GetEnvironmentVariable("GODEVILUTION_REPOSITORY_ROOT");
        var searchRoots = string.IsNullOrWhiteSpace(configuredRoot)
            ? new[] { Directory.GetCurrentDirectory(), AppContext.BaseDirectory }
            : new[] { configuredRoot!, Directory.GetCurrentDirectory(), AppContext.BaseDirectory };
        foreach (var start in searchRoots) {
            for (var directory = new DirectoryInfo(start); directory is not null; directory = directory.Parent) {
                if (File.Exists(Path.Combine(directory.FullName, "AGENTS.md")))
                    return directory.FullName;
            }
        }
        throw new DirectoryNotFoundException("Could not locate the Godevilution repository root.");
    }
}
