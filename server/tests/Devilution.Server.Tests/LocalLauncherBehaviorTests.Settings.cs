using Xunit;

namespace Devilution.Server.Tests;

public sealed partial class LocalLauncherBehaviorTests
{
    [Fact]
    public void SecondaryMenuLaunchDoesNotTakeTheExistingLegacySaveLease()
    {
        if (!OperatingSystem.IsWindows()) return;
        var script = BuildPowerShellHarness(["Open-LocalLauncherSession"], """
            $root = Join-Path ([IO.Path]::GetTempPath()) ('Godevilution-C2Test-' + [guid]::NewGuid().ToString('N'))
            $original = Join-Path $root 'original'
            [void][IO.Directory]::CreateDirectory($original)
            try {
                $first = Open-LocalLauncherSession $original $true
                try {
                    $second = Open-LocalLauncherSession $original $true
                    try {
                        if ($first.Directory -cne $original -or $second.Directory -notmatch 'original-menu-[0-9a-f]{32}$') {
                            throw 'The second window did not isolate its legacy host.'
                        }
                        $refused = $false
                        try {
                            $unexpected = Open-LocalLauncherSession $original $false
                            $unexpected.Lease.Dispose()
                        } catch [IO.IOException] { $refused = $true }
                        if (!$refused) { throw 'Non-menu launch unexpectedly took a second save directory.' }
                    } finally { $second.Lease.Dispose() }
                } finally { $first.Lease.Dispose() }
                'PASS'
            } finally {
                $resolved = [IO.Path]::GetFullPath($root)
                if ([IO.Path]::GetDirectoryName($resolved) -ne [IO.Path]::GetTempPath().TrimEnd('\') -or
                    [IO.Path]::GetFileName($resolved) -notmatch '^Godevilution-C2Test-[a-f0-9]{32}$') { throw 'Unexpected cleanup path.' }
                [IO.Directory]::Delete($resolved, $true)
            }
            """);
        Assert.Contains("PASS", RunPowerShell(script), StringComparison.Ordinal);
    }

    [Fact]
    public void NormalChildMigratesLatestLegacySettingsOnceAndIsolatedChildLeavesThemAlone()
    {
        if (!OperatingSystem.IsWindows()) return;
        var script = BuildPowerShellHarness(["Import-LegacyGodotSettings", "New-GodotProcess"], """
            $work = Join-Path ([IO.Path]::GetTempPath()) ('Godevilution-SettingsMigration-' + [guid]::NewGuid().ToString('N'))
            $captureRoot = Join-Path $work ('Godevilution-Godot-' + ('0' * 32))
            $permanent = Join-Path $work 'permanent'
            $app = 'Godot/app_userdata/Godevilution Authoritative Client'
            $destination = Join-Path (Join-Path $permanent $app) 'settings.cfg'
            $repositoryRoot = $work
            $processEvidenceRoot = $work
            $PersistenceMode = 'legacy'
            $GodotExecutable = Join-Path $work 'mock-godot.exe'
            $script:childAppData = $null
            function Assert-WritableDirectory($path, $name) { [IO.Directory]::CreateDirectory($path) | Out-Null }
            function Write-ProcessEvidence($tracked) {}
            function Start-GodotChildProcess($info) {
                $script:childAppData = $info.EnvironmentVariables['APPDATA']
                $script:settingsAtSpawn = if ([IO.File]::Exists((Join-Path (Join-Path $childAppData $app) 'settings.cfg'))) {
                    [IO.File]::ReadAllText((Join-Path (Join-Path $childAppData $app) 'settings.cfg'))
                }
                [pscustomobject]@{ Id = 17; StartTime = [DateTime]::UtcNow }
            }
            function Write-Legacy($id, $slot, $text, [int]$hours) {
                $path = Join-Path (Join-Path $work ('Godevilution-Godot-' + ($id * 32))) ("engine-state/client-$slot/AppData/" + $app)
                [IO.Directory]::CreateDirectory($path) | Out-Null
                $file = Join-Path $path 'settings.cfg'
                [IO.File]::WriteAllText($file, $text)
                [IO.File]::SetLastWriteTimeUtc($file, [DateTime]::UtcNow.AddHours($hours))
                return $file
            }
            try {
                [void](Write-Legacy 'a' 1 "[graphics]`r`nbrightness=20" -4)
                $latest = "[graphics]`r`nbrightness=80`r`n[other]`r`nkeep=12"
                [void](Write-Legacy 'b' 2 $latest -2)

                New-GodotProcess 'client-1' '' @{} $true $false | Out-Null
                if ($null -ne $settingsAtSpawn -or [IO.File]::Exists($destination)) { throw 'An isolated launch migrated settings.' }
                $environment = @{ APPDATA = $permanent }
                New-GodotProcess 'client-1' '' $environment $false $false -UsePersistentUserData | Out-Null
                if ($childAppData -ne $permanent -or $settingsAtSpawn -cne $latest) { throw 'The normal child missed legacy settings.' }
                [IO.File]::WriteAllText($destination, 'new permanent preferences')
                [void](Write-Legacy 'c' 1 'late legacy preferences' -1)
                New-GodotProcess 'client-2' '' $environment $false $false -UsePersistentUserData | Out-Null
                if ($settingsAtSpawn -cne 'new permanent preferences') { throw 'Migration overwrote the permanent file.' }
                [IO.File]::Delete($destination)
                New-GodotProcess 'client-2' '' $environment $false $false -UsePersistentUserData | Out-Null
                if ($null -ne $settingsAtSpawn) { throw 'Migration repeated after the preferences were removed.' }

                $other = Join-Path $work 'existing-appdata'
                $existing = Join-Path (Join-Path $other $app) 'settings.cfg'
                [IO.Directory]::CreateDirectory([IO.Path]::GetDirectoryName($existing)) | Out-Null
                [IO.File]::WriteAllText($existing, 'already migrated')
                New-GodotProcess 'client-1' '' @{ APPDATA = $other } $false $false -UsePersistentUserData | Out-Null
                if ($settingsAtSpawn -cne 'already migrated') { throw 'The existing settings file lost precedence.' }
                'PASS'
            } finally {
                if (Test-Path -LiteralPath $work) {
                    $resolved = [IO.Path]::GetFullPath($work)
                    if ([IO.Path]::GetDirectoryName($resolved) -ne [IO.Path]::GetFullPath([IO.Path]::GetTempPath()).TrimEnd('\') -or
                        [IO.Path]::GetFileName($resolved) -notmatch '^Godevilution-SettingsMigration-[a-f0-9]{32}$') { throw 'Unexpected test cleanup path.' }
                    [IO.Directory]::Delete($resolved, $true)
                }
            }
            """);
        Assert.Contains("PASS", RunPowerShell(script), StringComparison.Ordinal);
    }
}
