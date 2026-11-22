# The copied launchers run their real routing and guards. Only external builds
# and processes are substituted. No installed game, editor, or server is used.
function Assert-Case([bool]$Condition, [string]$Message) {
    if (-not $Condition) { throw $Message }
}

function Assert-CaseRejected([scriptblock]$Action, [string]$Reason) {
    try { & $Action | Out-Null }
    catch {
        if ($_.Exception.Message -notlike "*$Reason*") { throw }
        return
    }
    throw "Accepted invalid input/evidence (expected $Reason)."
}

function Invoke-LauncherCases([hashtable[]]$Cases) {
    $failures = [Collections.Generic.List[string]]::new()
    foreach ($case in $Cases) {
        try {
            Reset-LauncherFixture
            & $case.Run $case
            Write-Output "CASE $($case.Name)"
        } catch {
            $failures.Add("$($case.Name): $($_.Exception.Message) $($_.ScriptStackTrace)")
        }
    }
    if ($failures.Count -gt 0) { throw ($failures -join [Environment]::NewLine) }
}

function Copy-FixtureFile([string]$RelativePath) {
    $destination = Join-Path $fixtureRoot $RelativePath
    [void][IO.Directory]::CreateDirectory((Split-Path $destination -Parent))
    [IO.File]::Copy((Join-Path $sourceRoot $RelativePath), $destination, $true)
}

function Write-FixtureFile([string]$Path, [string]$Text) {
    [void][IO.Directory]::CreateDirectory((Split-Path $Path -Parent))
    [IO.File]::WriteAllText($Path, $Text)
}

function Get-FixtureFunction([string]$Path, [string]$Name) {
    $file = [IO.File]::ReadAllText($Path)
    $parseErrors = $null
    $tokens = $null
    $ast = [Management.Automation.Language.Parser]::ParseInput($file, [ref]$tokens, [ref]$parseErrors)
    Assert-Case ($parseErrors.Count -eq 0) "Could not parse $Path."
    $definitions = @($ast.FindAll({
        param($node)
        $node -is [Management.Automation.Language.FunctionDefinitionAst] -and $node.Name -ceq $Name
    }, $true))
    Assert-Case ($definitions.Count -eq 1) "Expected one process seam $Name in $Path."
    return $definitions[0].Extent
}

function Set-FixtureFunction([string]$Path, [string]$Name, [string]$Body) {
    $extent = Get-FixtureFunction $Path $Name
    $file = [IO.File]::ReadAllText($Path)
    [IO.File]::WriteAllText($Path, $file.Substring(0, $extent.StartOffset) +
        "function $Name $Body" + $file.Substring($extent.EndOffset))
}

function Initialize-LauncherFixture {
    foreach ($file in @('run-authoritative-client.ps1', 'run-godot-client.ps1', 'run-godot-preview.ps1',
        'run-godot-portal-preview.ps1', 'run-godot-lifecycle-preview.ps1', 'run-godot-multiplayer.ps1',
        'tools/run-native-acceptance.ps1', 'tools/measure-godot-client.ps1', 'tools/measure-authoritative-host.ps1',
        'tools/test-godot-session.ps1', 'tools/TempHygiene.ps1', 'godot-client/run-local-client.ps1',
        'godot-client/LocalClient.ProfileHelpers.ps1', 'godot-client/LocalClient.ImportCache.ps1',
        'godot-client/LocalClient.Server.ps1', 'tools/NativeQuestStages.ps1')) {
        Copy-FixtureFile $file
    }
    $startChild = '($StartInfo) { return Start-FixtureGodot $StartInfo }'
    Set-FixtureFunction (Join-Path $fixtureRoot 'godot-client/run-local-client.ps1') Start-GodotChildProcess $startChild
    # Fake child handles do not have OS PIDs. The real hygiene routines still own the launcher stage.
    $writeOwner = '([string]$Directory, $Process, [switch]$Child) { if (-not $Child) { [IO.File]::WriteAllText((Join-Path $Directory "owner.pid"), "fixture") } }'
    Set-FixtureFunction (Join-Path $fixtureRoot 'tools/TempHygiene.ps1') Write-GodevilutionTempOwner $writeOwner
    $project = '<Project Sdk="Godot.NET.Sdk/4.7.1"><PropertyGroup><TargetFramework>net8.0</TargetFramework></PropertyGroup></Project>'
    Write-FixtureFile (Join-Path $fixtureRoot 'godot-client/NuGet.Config') '<configuration/>'
    Write-FixtureFile (Join-Path $fixtureRoot 'godot-client/Devilution.Client/Devilution.Client.csproj') $project
    Write-FixtureFile (Join-Path $fixtureRoot 'godot-client/Devilution.Client/project.godot') 'config_version=5'
    Write-FixtureFile (Join-Path $fixtureRoot 'server/content/native-start/content-pack.json') '{}'
    Write-FixtureFile (Join-Path $fixtureRoot 'server/src/Devilution.Server/bin/Debug/net10.0/Devilution.Server.exe') ''
    Write-FixtureFile (Join-Path $fixtureRoot 'build/x64-Debug/CMakeCache.txt') 'DEVILUTIONX_ENABLE_SERVER_BACKED_CLIENT:BOOL=OFF'
    Write-FixtureFile (Join-Path $fixtureRoot 'build/x64-Debug-authoritative/CMakeCache.txt') 'DEVILUTIONX_ENABLE_SERVER_BACKED_CLIENT:BOOL=ON'
    Write-FixtureFile (Join-Path $fixtureRoot 'build/x64-Debug-authoritative/devilutionx.exe') ''
    $script:fakeEngine = Join-Path $fixtureRoot 'engine.exe'
    Write-FixtureFile $fakeEngine ''
    $env:ProgramFiles = Join-Path $fixtureRoot 'programs'
    $env:ComSpec = 'Invoke-FixtureNativeBuild'
    $visualStudio = Join-Path $env:ProgramFiles 'Microsoft Visual Studio/2022/Build'
    Write-FixtureFile (Join-Path $visualStudio 'Common7/Tools/VsDevCmd.bat') ''
    Write-FixtureFile (Join-Path $visualStudio 'Common7/IDE/CommonExtensions/Microsoft/CMake/CMake/bin/cmake.exe') ''
}

function Reset-LauncherFixture {
    $script:state = @{
        Events = [Collections.Generic.List[string]]::new()
        Children = [Collections.Generic.List[object]]::new()
        Clients = [Collections.Generic.List[object]]::new()
        Hosts = [Collections.Generic.List[object]]::new()
        Mutation = ''
    }
    $env:GODEVILUTION_NATIVE_ACCEPTANCE_DIRECTORY = $null
    $env:GODEVILUTION_NATIVE_ACCEPTANCE_RESUME = $null
    $env:GODEVILUTION_INTERACTIVE_SESSION_MENU = $null
    $global:LASTEXITCODE = 0
    $script:session = Join-Path $fixtureRoot ('session-' + [guid]::NewGuid().ToString('N'))
}

function Split-FixtureArguments([string[]]$ArgumentList) {
    if ($ArgumentList.Length -ne 1) { return @($ArgumentList | ForEach-Object { $_.Trim('"') }) }
    return @([regex]::Matches($ArgumentList[0], '"[^"]*"|\S+') | ForEach-Object { $_.Value.Trim('"') })
}

function Get-FixtureArgument([string[]]$Arguments, [string]$Option) {
    $index = [Array]::IndexOf($Arguments, $Option)
    if ($index -ge 0) { return $Arguments[$index + 1] }
}

function New-FixtureProcess([string]$Role, [bool]$Exited = $false, [int]$ExitCode = 0) {
    $process = [pscustomobject]@{
        Id = 4000 + $state.Children.Count; Role = $Role; StartTime = [DateTime]::UtcNow;
        HasExited = $Exited; ExitCode = $ExitCode; Handle = 1; Killed = $false;
        WaitMilliseconds = 0; InterruptWait = $state.Mutation -eq 'native-wait';
    }
    $process | Add-Member ScriptMethod WaitForExit {
        if ($args.Count -ne 0) { $this.WaitMilliseconds = [int]$args[0] }
        if ($this.Role -eq 'native-client' -and -not $this.HasExited) {
            if ($this.InterruptWait) { throw 'synthetic interrupted wait' }
            $this.HasExited = $true
        }
        return $this.HasExited
    }
    $process | Add-Member ScriptMethod Kill { $this.Killed = $true; $this.HasExited = $true }
    $process | Add-Member ScriptMethod Dispose {}
    $state.Children.Add($process)
    return $process
}

function Start-Sleep { }
function Get-Process { throw 'A launcher tried to enumerate processes instead of using owned handles.' }

function Stop-Process([int]$Id, [switch]$Force) {
    $owned = @($state.Children | Where-Object Id -eq $Id)
    Assert-Case ($owned.Count -eq 1) "Attempted to stop a process outside this run: $Id."
    $owned[0].Kill()
}

function Invoke-FixtureNativeBuild {
    Assert-Case ($args[-1] -match '--target devilutionx$' -and
        $args[-1].Contains((Join-Path $fixtureRoot 'build/x64-Debug-authoritative'))) 'The authoritative CMake build was not selected.'
    $state.Events.Add('build-native')
    $global:LASTEXITCODE = 0
}

function dotnet {
    Assert-Case ($args[0] -eq 'build') 'The fixture expected a project build.'
    if ($args[1] -like '*Devilution.Server.csproj') {
        $state.Events.Add('build-host')
    } elseif ($args[1] -like '*Devilution.Client.csproj') {
        Assert-Case ($args[1].StartsWith($env:TEMP + '\', [StringComparison]::OrdinalIgnoreCase)) 'The source project was built in place.'
        $state.Events.Add('build-client')
        $runtime = Get-FixtureArgument $args '--output'
        if ($runtime) {
            [void][IO.Directory]::CreateDirectory($runtime)
            [IO.File]::Copy($fixtureAssembly, (Join-Path $runtime 'Devilution.Client.dll'))
            [IO.File]::Copy($protocolAssembly, (Join-Path $runtime 'Devilution.Client.Protocol.dll'))
        }
    } else { throw "Unexpected project build: $($args[1])" }
    $global:LASTEXITCODE = 0
}

function Start-Process([string]$FilePath, [string[]]$ArgumentList, [string]$WorkingDirectory, [string]$WindowStyle,
    [string]$RedirectStandardOutput, [string]$RedirectStandardError, [switch]$PassThru, [switch]$Wait) {
    Assert-Case (-not $Wait -and $PassThru) 'The launcher must own the child before waiting for it.'
    $argv = @(Split-FixtureArguments $ArgumentList)
    if ([IO.Path]::GetFileName($FilePath) -eq 'Devilution.Server.exe') {
        $state.Events.Add('start-host')
        $mode = if ((Get-FixtureArgument $argv '--game-mode') -eq 'multiplayer') { 'Multiplayer' } else { 'SinglePlayer' }
        $persistence = if ((Get-FixtureArgument $argv '--persistence-mode') -eq 'cohort') { 'complete cohort' } else { 'legacy per-session' }
        $scheduling = Get-FixtureArgument $argv '--command-scheduling'
        if ($state.Mutation -eq 'host-mode') { $mode = 'Unexpected' }
        if ($state.Mutation -eq 'host-scheduling') { $scheduling = 'immediate' }
        if ($state.Mutation -eq 'host-persistence') { $persistence = 'complete cohort' }
        $stdout = @('listening on 127.0.0.1:42010', ('Content manifest: ' + ('a' * 64)), ('Ruleset identity: ' + ('b' * 64)),
            "Game mode: $mode", "Command scheduling: $scheduling", "Persistence: $persistence")
        Write-FixtureFile $RedirectStandardOutput ($stdout -join [Environment]::NewLine)
        Write-FixtureFile $RedirectStandardError ''
        [void][IO.Directory]::CreateDirectory((Get-FixtureArgument $argv '--save-root'))
        $state.Hosts.Add([pscustomobject]@{ Arguments = $argv; Hidden = $WindowStyle -eq 'Hidden'; Log = $RedirectStandardOutput })
        return New-FixtureProcess 'host'
    }
    Assert-Case ($FilePath -eq (Join-Path $fixtureRoot 'build/x64-Debug-authoritative/devilutionx.exe')) "Unexpected native executable: $FilePath."
    $state.Events.Add('start-native')
    $state.Clients.Add([pscustomobject]@{ Arguments = $argv })
    return New-FixtureProcess 'native-client'
}

function Start-FixtureGodot([Diagnostics.ProcessStartInfo]$StartInfo) {
    Assert-Case ($StartInfo.FileName -eq $fakeEngine) 'The staged launch selected an unexpected engine executable.'
    $argv = @(Split-FixtureArguments @($StartInfo.Arguments))
    if ($argv -contains '--version') {
        $process = New-FixtureProcess 'version' $true
        $process | Add-Member NoteProperty StandardOutput ([IO.StringReader]::new('4.7.2.stable.mono.fixture'))
        $process | Add-Member NoteProperty StandardError ([IO.StringReader]::new(''))
        return $process
    }
    $log = Get-FixtureArgument $argv '--log-file'
    if ($argv -contains '--import') {
        $state.Events.Add('import')
        if ($state.Mutation -ne 'no-import-log') { Write-FixtureFile $log 'Import completed.' }
        $project = Join-Path (Get-FixtureArgument $argv '--path') 'Devilution.Client.csproj'
        [IO.File]::WriteAllText($project, [IO.File]::ReadAllText($project).Replace('4.7.1', '4.7.2'))
        return New-FixtureProcess 'import' $true
    }
    $state.Events.Add('start-scene')
    $envVars = @{}
    foreach ($key in $StartInfo.EnvironmentVariables.Keys) { $envVars[$key] = $StartInfo.EnvironmentVariables[$key] }
    $state.Clients.Add([pscustomobject]@{ Arguments = $argv; Environment = $envVars; Hidden = $StartInfo.CreateNoWindow })
    Write-FixtureFile $log 'Simulated Godot scene.'
    $phase = $envVars.GODEVILUTION_ACCEPTANCE_PHASE
    $directory = $envVars.GODEVILUTION_ACCEPTANCE_DIRECTORY
    $performance = $phase -in @('Performance', 'PerformanceCreate')
    if ($phase -and $state.Mutation -ne 'no-scene-evidence') {
        $evidence = @{
            Passed = $state.Mutation -ne 'unpassed-scene'
            Mode = if ((Get-FixtureArgument $state.Hosts[-1].Arguments '--game-mode') -eq 'multiplayer') { 'Multiplayer' } else { 'SinglePlayer' }
            ContentHash = $envVars.DEVILUTION_CONTENT_HASH; RulesetHash = $envVars.DEVILUTION_RULESET_HASH
            ClassId = 2
        }
        if ($state.Mutation -eq 'scene-mode') { $evidence.Mode = 'wrong' }
        if ($state.Mutation -eq 'scene-content') { $evidence.ContentHash = 'wrong' }
        if ($state.Mutation -eq 'scene-ruleset') { $evidence.RulesetHash = 'wrong' }
        $evidenceFile = if ($phase -eq 'PerformanceCreate') { 'performance.json' } else { $phase.ToLowerInvariant() + '.json' }
        if ($performance) {
            $slot = [int]$envVars.GODEVILUTION_LOCAL_PLAYER
            $count = [int]$envVars.GODEVILUTION_PERFORMANCE_PARTICIPANTS
            $phaseRoot = $envVars.GODEVILUTION_PERFORMANCE_SHARED_DIRECTORY
            Assert-Case ($slot -gt 0 -and $count -ge $slot -and $phaseRoot -eq $session -and
                (Get-FixtureArgument $argv '--max-fps') -eq '60' -and
                $envVars.GODEVILUTION_CLIENT_PERFORMANCE_OUTPUT -eq (Join-Path $directory 'frame-measurement')) 'Performance client was not bound to the expected workload, slot, output, and cap.'
            $ready = @{ Ready=$true; Slot=$slot; ParticipantCount=$count }
            $evidence += @{ Phase=$phase; Slot=$slot; ParticipantCount=$count; WarmupRounds=5; MeasuredRounds=15 }
            if ($state.Mutation -eq 'wrong-ready') { $ready.Slot += 1 }
            if ($state.Mutation -eq 'wrong-workload') { $evidence.Phase = 'incorrect' }
            if ($state.Mutation -eq 'wrong-rounds') { $evidence.MeasuredRounds = 14 }
            Write-FixtureFile (Join-Path $phaseRoot "performance-ready-$slot.json") ($ready | ConvertTo-Json)
        }
        Write-FixtureFile (Join-Path $directory $evidenceFile) ($evidence | ConvertTo-Json)
        if ($state.Mutation -ne 'no-checkpoint') {
            $slot = if ($envVars.GODEVILUTION_LOCAL_PLAYER) { $envVars.GODEVILUTION_LOCAL_PLAYER } else { '1' }
            $index = if ($state.Mutation -eq 'one-checkpoint') { '1' } else { $slot }
            $saveRoot = Get-FixtureArgument $state.Hosts[-1].Arguments '--save-root'
            Write-FixtureFile (Join-Path $saveRoot "$index.session.json") '{}'
            $bookmark = if ($state.Mutation -eq 'same-bookmark') { 'test-token' } else { "test-token-$slot" }
            Write-FixtureFile $envVars.DEVILUTION_RESUME_TOKEN_PATH $bookmark
        }
    }
    return New-FixtureProcess 'scene' $true
}

