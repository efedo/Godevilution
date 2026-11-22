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
    [InlineData("Combat", 19)]
    [InlineData("Cathedral", 20)]
    [InlineData("Caves", 22)]
    [InlineData("Hell", 24)]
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
                    $node -is [Management.Automation.Language.IfStatementAst] -and $node.Clauses[0].Item1.Extent.Text -ceq '$QuestStage'
                }, $true)
                if ($questBlock.Count -ne 1) { throw 'Quest stage dispatch block is missing or ambiguous.' }
                $runStage = [scriptblock]::Create($questBlock[0].Extent.Text)
                $options = $ast.Find({ param($node) $node -is [Management.Automation.Language.FunctionDefinitionAst] -and
                    $node.Name -eq 'Resolve-NativeQuestJourneyOptions' }, $true)
                . ([scriptblock]::Create($options.Extent.Text))
                $custom = Resolve-NativeQuestJourneyOptions 'Catacombs' 'full' 17 $true $true ''
                if ($custom.Mode -ne 'full' -or $custom.Seed -ne 17) { throw 'Explicit Catacombs options were lost.' }
                $rejected = $false
                try { Resolve-NativeQuestJourneyOptions 'Catacombs' 'pooled' 0 $true $false '' } catch { $rejected = $true }
                if (!$rejected) { throw 'An explicit pooled Catacombs campaign was accepted.' }
                $repositoryRoot = {{QuotePowerShell(FindRepositoryRoot())}}
                $profileRoot = {{QuotePowerShell(profile.FullName)}}
                $setupState = [pscustomobject]@{ schemaVersion = {{schema}}; profileDirectory = $profileRoot; missilePack = 'test-missiles' }
                $QuestStage = {{QuotePowerShell(stage)}}; $QuestSeed = 0; $QuestMode = 'pooled'; $QuitAfterSeconds = 100; $QuestSetLevel = ''
                $launcher = {
                    param($AcceptancePhase, $SessionDirectory, $QuestStage, $QuestMode, $QuestSeed, $QuitAfterSeconds, $TestParticipantPath, $QuestSetLevel)
                    $case.Calls++
                    $journey = $AcceptancePhase -eq 'NativeQuestJourney'
                    if ($journey -and $QuestStage -in @('Cathedral', 'Catacombs', 'Caves', 'SetLevels', 'Hell')) {
                        $expectedHero = switch ($QuestStage) {
                            Hell { 'warrior-l16.json' }
                            Caves { 'warrior-l12.json' }
                            default { 'warrior-l8.json' }
                        }
                        if ([IO.Path]::GetFileName($TestParticipantPath) -ne $expectedHero) { throw 'The quest stage lost its combat hero.' }
                    } elseif ($TestParticipantPath) { throw 'Unexpected combat hero argument.' }
                    if ($QuestStage -eq 'Hell' -and ($env:GODEVILUTION_NATIVE_DEPTH_CAVES -ne '1' -or
                        $env:GODEVILUTION_NATIVE_MISSILE_PACK -ne 'test-missiles')) {
                        throw 'The Hell quest launcher did not enable deep content and stage the missile pack.'
                    }
                    if ($QuestStage -eq 'Catacombs') {
                        if ($env:GODEVILUTION_NATIVE_MONSTER_PACK -ne 'test-monsters' -or
                            $env:GODEVILUTION_NATIVE_OBJECT_PACK -ne 'test-objects' -or
                            $env:GODEVILUTION_NATIVE_ITEM_PACK -ne 'test-items' -or
                            $env:GODEVILUTION_NATIVE_MISSILE_PACK -ne 'test-missiles') {
                            throw 'The Catacombs quest launcher did not stage all native world packs.'
                        }
                        if ($journey -and ([IO.Path]::GetFileName($TestParticipantPath) -ne 'warrior-l8.json' -or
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
                    @{ Passed = $passed; Killed = $true; Reward = 'quest reward' } | ConvertTo-Json |
                        Set-Content -LiteralPath (Join-Path $SessionDirectory ($phase + '.json'))
                    $id = if ($journey) { 101 } else { $case.ResumeHost }
                    @{ HostProcessId = $id; HostStartedUtc = '2026-01-01T00:00:00Z' } | ConvertTo-Json |
                        Set-Content -LiteralPath (Join-Path $SessionDirectory ($phase + '-processes.json'))
                    $script:LASTEXITCODE = 0
                }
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
                    @{ Name = 'Set levels on schema 22'; SetLevels = $true; Schema = 22; Maps = 'maps'; ExpectedCalls = 0; Pass = $false; Calls = 0 },
                    @{ Name = 'Set levels with no maps'; SetLevels = $true; Schema = 23; ExpectedCalls = 0; Pass = $false; Calls = 0 }
                )) {
                    $sessionDirectory = Join-Path $profileRoot ('sessions/quest-test-' + [guid]::NewGuid().ToString('N'))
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
                        $selected = Resolve-NativeQuestJourneyOptions $QuestStage 'pooled' 0 $false $false ''
                        $QuestSeed = $selected.Seed; $QuestMode = $selected.Mode
                        $catacombsSchema = if ($case.Schema) { $case.Schema } else { 21 }
                        $setupState = [pscustomobject]@{ schemaVersion = $catacombsSchema; profileDirectory = $profileRoot
                            catacombsQuestFingerprint = $case.Maps; objectPack = 'test-objects'; monsterPack = 'test-monsters'
                            itemPack = 'test-items'; missilePack = 'test-missiles' }
                    }
                    if ($case.SetLevels) {
                        $QuestStage = 'SetLevels'; $QuestSetLevel = 'Leoric'
                        $selected = Resolve-NativeQuestJourneyOptions $QuestStage 'pooled' 0 $false $false $QuestSetLevel
                        $QuestSeed = $selected.Seed; $QuestMode = $selected.Mode
                        $setupState = [pscustomobject]@{ schemaVersion = $case.Schema; profileDirectory = $profileRoot
                            setLevelFingerprint = $case.Maps }
                    }
                    if ($case.ExpectedCalls -gt 0) { [IO.Directory]::CreateDirectory($sessionDirectory) | Out-Null }
                    $arguments = @{ SessionDirectory = $sessionDirectory }
                    $failure = $null
                    try { & $runStage } catch { $failure = $_ }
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
    public void TownHostIdentityPinsCurrentCampaignForNewGameAndRetainedCampaignForResume()
    {
        var launcherPath = Path.Combine(FindRepositoryRoot(), "godot-client/run-local-client.ps1");
        var session = Directory.CreateTempSubdirectory("native-quest-identity-");
        try {
            var script = $$"""
                $ErrorActionPreference = 'Stop'
                $ast = [Management.Automation.Language.Parser]::ParseFile({{QuotePowerShell(launcherPath)}}, [ref]$null, [ref]$null)
                $start = $ast.Find({ param($node) $node -is [Management.Automation.Language.FunctionDefinitionAst] -and
                    $node.Name -eq 'Start-SessionServer' }, $true)
                . ([scriptblock]::Create($start.Extent.Text))
                $SessionDirectory = $captureRoot = $repositoryRoot = {{QuotePowerShell(session.FullName)}}
                $checkpointPath = Join-Path $SessionDirectory 'save/authoritative-cohort.json'
                [void][IO.Directory]::CreateDirectory((Split-Path -Parent $checkpointPath))
                $PersistenceMode = 'cohort'
                $TickRateHz = 20
                $serverExecutable = 'identity-fixture.exe'
                $serverGameMode = 'single-player'
                $expectedGameMode = 'SinglePlayer'
                $cathedralNativeTown = $true
                $ordinary = 'a' * 64; $current = 'b' * 64; $retained = 'c' * 64
                $cathedralNativeTownProfile = @{ Metadata = @{ contentManifestHash = $ordinary } }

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
                    $AcceptancePhase = $case.Phase
                    $questJourney = $AcceptancePhase -in @('NativeQuestJourney', 'NativeQuestResume')
                    $started = $null
                    $failure = $null
                    try { $started = Start-SessionServer 0 'fixture-host' }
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
