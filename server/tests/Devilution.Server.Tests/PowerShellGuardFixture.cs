using System.Diagnostics;
using System.Globalization;
using System.Text;
using System.Text.Json;
using Xunit;

namespace Devilution.Server.Tests;

/** Reuses PowerShell startup for data guards. Each script gets a new runspace and an owned temp directory. */
public sealed class PowerShellGuardFixture : IDisposable
{
    private static readonly Encoding Utf8 = new UTF8Encoding(encoderShouldEmitUTF8Identifier: false);
    private static readonly TimeSpan ShutdownTimeout = TimeSpan.FromSeconds(10);
    private DirectoryInfo? directory;
    private Process? worker;
    private Task<string>? workerErrors;
    private int scriptNumber;

    internal string Run(string script, int timeoutMilliseconds = 60_000)
    {
        var process = GetWorker();
        var scratch = directory!.CreateSubdirectory((++scriptNumber).ToString(CultureInfo.InvariantCulture));
        try {
            var scriptPath = Path.Combine(scratch.FullName, "guard.ps1");
            File.WriteAllText(scriptPath, script, Utf8);
            Reply reply;
            try {
                process.StandardInput.WriteLine(scriptPath);
                process.StandardInput.Flush();
                var response = process.StandardOutput.ReadLineAsync()
                    .WaitAsync(TimeSpan.FromMilliseconds(timeoutMilliseconds)).GetAwaiter().GetResult();
                reply = response is not null
                    ? JsonSerializer.Deserialize<Reply>(response)
                        ?? throw new InvalidDataException("PowerShell guard worker returned an empty response.")
                    : throw new InvalidOperationException("PowerShell guard worker exited before replying: "
                        + workerErrors!.WaitAsync(ShutdownTimeout).GetAwaiter().GetResult());
            } catch (TimeoutException) {
                StopWorker(abort: true);
                throw new TimeoutException($"PowerShell guard timed out after {timeoutMilliseconds} ms.");
            } catch {
                StopWorker(abort: true);
                throw;
            }

            Assert.True(reply.Succeeded, "PowerShell behavioral harness failed (1):"
                + Environment.NewLine + reply.Output);
            return reply.Output;
        } finally {
            DeleteOwnedDirectory(scratch);
        }
    }

    private Process GetWorker()
    {
        if (worker is { HasExited: false })
            return worker;
        StopWorker(abort: false);

        directory ??= Directory.CreateTempSubdirectory("Godevilution-PSGuards-");
        var driver = Path.Combine(directory.FullName, "worker.ps1");
        File.WriteAllText(driver, WorkerScript, Utf8);
        var start = new ProcessStartInfo("powershell.exe") {
            UseShellExecute = false,
            CreateNoWindow = true,
            RedirectStandardInput = true,
            RedirectStandardOutput = true,
            RedirectStandardError = true,
            StandardInputEncoding = Utf8,
            StandardOutputEncoding = Utf8,
            StandardErrorEncoding = Utf8,
        };
        foreach (var argument in new[] { "-NoProfile", "-NonInteractive", "-ExecutionPolicy", "Bypass", "-File", driver })
            start.ArgumentList.Add(argument);
        worker = Process.Start(start) ?? throw new InvalidOperationException("Could not start the PowerShell guard worker.");
        workerErrors = worker.StandardError.ReadToEndAsync();
        return worker;
    }

    private void StopWorker(bool abort)
    {
        var process = worker;
        worker = null;
        workerErrors = null;
        if (process is null)
            return;

        using (process) {
            if (process.HasExited)
                return;
            if (!abort) {
                try { process.StandardInput.Close(); }
                catch (IOException) { abort = true; }
            }
            if (!abort && process.WaitForExit((int)ShutdownTimeout.TotalMilliseconds))
                return;
            try { process.Kill(entireProcessTree: true); }
            catch (InvalidOperationException) when (process.HasExited) { }
            if (!process.WaitForExit((int)ShutdownTimeout.TotalMilliseconds))
                throw new InvalidOperationException("PowerShell guard worker did not exit during cleanup.");
        }
    }

    public void Dispose()
    {
        try {
            StopWorker(abort: false);
        } finally {
            if (directory is not null)
                DeleteOwnedDirectory(directory);
        }
    }

    private static void DeleteOwnedDirectory(DirectoryInfo directory)
    {
        directory.Refresh();
        if (!directory.Exists)
            return;
        if ((directory.Attributes & FileAttributes.ReparsePoint) != 0)
            throw new IOException($"PowerShell test directory was replaced with a link: {directory.FullName}");
        directory.Delete(recursive: true);
    }

    private sealed record Reply(bool Succeeded, string Output);

    private const string WorkerScript = """
        [Console]::InputEncoding = [Text.UTF8Encoding]::new($false)
        [Console]::OutputEncoding = [Text.UTF8Encoding]::new($false)
        $ErrorActionPreference = 'Stop'

        while ($null -ne ($scriptFile = [Console]::ReadLine())) {
            $savedTemp = @($env:TEMP, $env:TMP, $env:TMPDIR)
            $scratch = [IO.Path]::GetDirectoryName($scriptFile)
            $env:TEMP = $env:TMP = $env:TMPDIR = $scratch
            $runspace = $null
            $pipeline = $null
            $success = $false
            $output = @()
            try {
                $runspace = [System.Management.Automation.Runspaces.RunspaceFactory]::CreateRunspace()
                $runspace.Open()
                $pipeline = [PowerShell]::Create()
                $pipeline.Runspace = $runspace
                [void]$pipeline.AddCommand($scriptFile).AddCommand('Out-String').AddParameter('Stream')
                $output += @($pipeline.Invoke() | ForEach-Object { [string]$_ })
                $success = $pipeline.InvocationStateInfo.State -eq 'Completed'
            } catch {
                $output += ($_ | Out-String)
            } finally {
                if ($null -ne $pipeline) {
                    foreach ($stream in @($pipeline.Streams.Information, $pipeline.Streams.Warning, $pipeline.Streams.Error)) {
                        $output += @($stream | ForEach-Object { [string]$_ })
                    }
                    $pipeline.Dispose()
                }
                if ($null -ne $runspace) { $runspace.Dispose() }
                $env:TEMP, $env:TMP, $env:TMPDIR = $savedTemp
            }
            [Console]::WriteLine((@{ Succeeded = $success; Output = ($output -join [Environment]::NewLine) } | ConvertTo-Json -Compress))
        }
        """;
}

