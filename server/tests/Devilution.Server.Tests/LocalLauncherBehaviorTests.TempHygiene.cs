using Xunit;

namespace Devilution.Server.Tests;

public sealed partial class LocalLauncherBehaviorTests
{
    [Fact]
    public void TempSweepMigratesBeforeRemovingVerifiedOrphansAndRejectsOverLimit()
    {
        if (!OperatingSystem.IsWindows()) return;
        var script = BuildPowerShellHarness([], """
            $repo = Split-Path (Split-Path $launcherPath -Parent) -Parent
            . (Join-Path $repo 'tools/TempHygiene.ps1')
            $work = Join-Path ([IO.Path]::GetTempPath()) ('Godevilution-TempHygiene-' + [guid]::NewGuid().ToString('N'))
            $temp = Join-Path $work 'temp'
            [void][IO.Directory]::CreateDirectory($temp)
            $process = [Diagnostics.Process]::GetCurrentProcess()
            function Directory-Fixture([string]$Name) {
                return [IO.Directory]::CreateDirectory((Join-Path $temp $Name)).FullName
            }
            try {
                $owner = Directory-Fixture 'Godevilution-live'
                Write-GodevilutionTempOwner $owner $process
                $reused = Directory-Fixture 'Godevilution-reused'
                [IO.File]::WriteAllText((Join-Path $reused 'owner.pid'), "$($process.Id) 1")
                $child = Directory-Fixture 'Godevilution-live-child'
                [IO.File]::WriteAllText((Join-Path $child 'owner.pid'), "$($process.Id) 1")
                Write-GodevilutionTempOwner $child $process -Child
                $unknown = Directory-Fixture 'Godevilution-no-owner'
                [IO.File]::WriteAllText((Join-Path $unknown 'data'), ('x' * 512))
                [IO.Directory]::SetLastWriteTimeUtc($unknown, [datetime]::UtcNow.AddDays(-3))
                $unrelated = Directory-Fixture 'other-data'
                $legacy = Directory-Fixture ('Godevilution-Godot-' + ('a' * 32))
                $relative = 'Godot/app_userdata/Godevilution Authoritative Client/settings.cfg'
                $oldSettings = Join-Path $legacy ('engine-state/client-1/AppData/' + $relative)
                [void][IO.Directory]::CreateDirectory([IO.Path]::GetDirectoryName($oldSettings))
                [IO.File]::WriteAllText($oldSettings, 'keep legacy settings')
                [void][IO.Directory]::CreateDirectory((Join-Path $legacy 'processes'))
                $oldRecord = @{ ProcessId=$process.Id; StartedUtc='2020-01-01T00:00:00.0000000Z' } | ConvertTo-Json
                [IO.File]::WriteAllText((Join-Path $legacy 'processes/import.json'), $oldRecord)
                [IO.Directory]::SetLastWriteTimeUtc($legacy, [datetime]::UtcNow.AddDays(-3))
                $logParent = Directory-Fixture ('Godevilution-Host-' + ('b' * 32) + '-command-logs')
                [void][IO.Directory]::CreateDirectory((Join-Path $logParent "20200101-000000-$($process.Id)"))
                [IO.Directory]::SetLastWriteTimeUtc($logParent, [datetime]::UtcNow.AddDays(-3))

                $app = Join-Path $work 'AppData'
                Invoke-GodevilutionTempCheck $temp $app
                foreach ($removed in @($legacy, $logParent, $reused)) {
                    if ([IO.Directory]::Exists($removed)) { throw "Stale directory remains: $removed" }
                }
                foreach ($saved in @($owner, $child, $unknown, $unrelated)) {
                    if (-not [IO.Directory]::Exists($saved)) { throw "Deleted an active or unowned directory: $saved" }
                }
                if ([IO.File]::ReadAllText((Join-Path $app $relative)) -cne 'keep legacy settings') {
                    throw 'The sweep removed settings before migration.'
                }

                $expected = (Get-GodevilutionEntryBytes ([IO.DirectoryInfo]::new($owner))) +
                    (Get-GodevilutionEntryBytes ([IO.DirectoryInfo]::new($child))) + 512
                Invoke-GodevilutionTempCheck $temp $app $expected
                $refused = $false
                try { Invoke-GodevilutionTempCheck $temp $app ($expected - 1) }
                catch { if ($_.Exception.Message -notlike "*exceeds the $($expected - 1) byte limit*") { throw }; $refused = $true }
                if (-not $refused) { throw 'The remaining bytes exceeded the limit.' }
                'PASS'
            } finally {
                $process.Dispose()
                Remove-GodevilutionDirectory ([IO.Path]::GetTempPath()) $work
            }
            """);
        Assert.Contains("PASS", RunPowerShell(script), StringComparison.Ordinal);
    }

    [Fact]
    public void LauncherRetainsOnlySmallDiagnosticFilesFromTheNewestTwentyRuns()
    {
        if (!OperatingSystem.IsWindows()) return;
        var script = BuildPowerShellHarness([], """
            $repo = Split-Path (Split-Path $launcherPath -Parent) -Parent
            . (Join-Path $repo 'tools/TempHygiene.ps1')
            $work = Join-Path ([IO.Path]::GetTempPath()) ('Godevilution-LogRetention-' + [guid]::NewGuid().ToString('N'))
            [void][IO.Directory]::CreateDirectory($work)
            try {
                $logs = Join-Path $work '.local/logs'
                for ($i = 0; $i -lt 22; $i++) {
                    $run = Join-Path $logs ('Godevilution-Godot-' + $i.ToString('x32'))
                    [void][IO.Directory]::CreateDirectory($run)
                    [IO.Directory]::SetLastWriteTimeUtc($run, [datetime]::UtcNow.AddDays(-30 + $i))
                }
                $ignored = Join-Path $logs 'unrelated'
                [void][IO.Directory]::CreateDirectory($ignored)
                $stage = Join-Path $work ('Godevilution-Godot-' + [guid]::NewGuid().ToString('N'))
                [void][IO.Directory]::CreateDirectory($stage)
                foreach ($name in @('godot.log', 'import.log', 'server-restarted.stderr.log', 'project-stage.json', 'screen.png', 'owner.pid')) {
                    $stream = [IO.File]::Create((Join-Path $stage $name))
                    try { $stream.SetLength($(if ($name -eq 'import.log') { 5MB + 1 } elseif ($name -eq 'godot.log') { 5MB } else { 1 })) }
                    finally { $stream.Dispose() }
                }
                $destination = Save-GodevilutionLaunchLogs $stage $work
                $names = @([IO.DirectoryInfo]::new($destination).EnumerateFiles() | ForEach-Object Name | Sort-Object)
                if (($names -join ',') -cne 'godot.log,project-stage.json,server-restarted.stderr.log') {
                    throw "Wrong files in the retained log directory: $names"
                }
                if (@(Get-ChildItem -LiteralPath $logs -Directory -Filter 'Godevilution-Godot-*').Count -ne 20 -or
                    (Test-Path -LiteralPath (Join-Path $logs ('Godevilution-Godot-' + ('0' * 32)))) -or
                    -not [IO.Directory]::Exists($ignored)) { throw 'The retention sweep removed the wrong entries.' }
                'PASS'
            } finally {
                Remove-GodevilutionDirectory ([IO.Path]::GetTempPath()) $work
            }
            """);
        Assert.Contains("PASS", RunGuard(script), StringComparison.Ordinal);
    }

    [Fact]
    public void LauncherRemovesItsStageWhenSessionCreationFails()
    {
        if (!OperatingSystem.IsWindows()) return;
        var script = BuildPowerShellHarness([], """
            $source = Split-Path -Parent $launcherPath
            $repo = Split-Path -Parent $source
            . (Join-Path $repo 'tools/TempHygiene.ps1')
            $originalTemp = [IO.Path]::GetTempPath()
            $work = Join-Path $originalTemp ('Godevilution-StageFailure-' + [guid]::NewGuid().ToString('N'))
            $temp = Join-Path $work 'temp'
            $app = Join-Path $work 'AppData'
            $envBefore = @{ TMP = $env:TMP; TEMP = $env:TEMP; APPDATA = $env:APPDATA }
            foreach ($folder in @($temp, $app, (Join-Path $work 'tools'), (Join-Path $work 'godot-client'))) {
                [void][IO.Directory]::CreateDirectory($folder)
            }
            try {
                foreach ($name in @('run-local-client.ps1', 'LocalClient.ProfileHelpers.ps1', 'LocalClient.ImportCache.ps1', 'LocalClient.Server.ps1')) {
                    Copy-Item -LiteralPath (Join-Path $source $name) -Destination (Join-Path $work "godot-client/$name")
                }
                Copy-Item -LiteralPath (Join-Path $repo 'tools/TempHygiene.ps1') -Destination (Join-Path $work 'tools')
                $blocked = Join-Path $work 'session'
                [IO.File]::WriteAllText($blocked, 'file occupies the session directory')
                $env:TMP = $env:TEMP = $temp
                $env:APPDATA = $app
                $failure = $null
                try { & (Join-Path $work 'godot-client/run-local-client.ps1') -Headless -SessionDirectory $blocked -GodotExecutable (Join-Path $PSHOME 'powershell.exe') }
                catch { $failure = $_ }
                $retained = Join-Path $work '.local/logs'
                if ($null -eq $failure -or -not [IO.Directory]::Exists($retained) -or
                    @(Get-ChildItem -LiteralPath $retained -Directory -Filter 'Godevilution-Godot-*').Count -ne 1 -or
                    @(Get-ChildItem -LiteralPath $temp -Directory -Filter 'Godevilution-Godot-*').Count -ne 0) {
                    throw "A failing launch did not finalize its owned stage: $failure"
                }
                'PASS'
            } finally {
                foreach ($key in $envBefore.Keys) { [Environment]::SetEnvironmentVariable($key, $envBefore[$key]) }
                Remove-GodevilutionDirectory $originalTemp $work
            }
            """);
        Assert.Contains("PASS", RunPowerShell(script), StringComparison.Ordinal);
    }
}
