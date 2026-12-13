using System.Diagnostics;
using System.Text.Json;
using Devilution.Client.PresentationAssets;
using Xunit;

namespace Devilution.Client.Protocol.Tests;

public sealed class NativeAudioGodotPlaybackTests
{
    [Fact(Explicit = true)]
    [Trait("Category", "Slow")]
    public Task GodotMixerSustainsLowFrameRateAndStopsAtMinimumVolume()
        => RunProbe("NativeAudioPlaybackProbe", "Native audio playback probe passed.");

    /** Checks generator lifetime, not the crash itself: a stale read faults only once the heap page is gone. */
    [Fact(Explicit = true)]
    [Trait("Category", "Slow")]
    public Task GodotMixerKeepsGeneratorsAliveUntilTheirPlaybacksEnd()
        => RunProbe("NativeAudioShutdownProbe", "Native audio shutdown probe passed.");

    private static async Task RunProbe(string scene, string passed)
    {
        var engine = Environment.GetEnvironmentVariable("GODEVILUTION_GODOT_MONO_EXE");
        if (string.IsNullOrWhiteSpace(engine)) Assert.Skip("Set GODEVILUTION_GODOT_MONO_EXE to the local Godot Mono executable.");
        Assert.True(File.Exists(engine), "The configured Godot Mono executable is missing or inaccessible.");

        var project = ClientProject();
        var binaries = Path.Combine(project, ".godot", "mono", "temp", "bin", "Debug");
        Assert.True(File.Exists(Path.Combine(binaries, "Devilution.Client.dll")), "Build the Debug Godot client before running this test.");
        var stage = Directory.CreateTempSubdirectory("native-audio-godot-").FullName;
        try {
            StageProject(project, binaries, stage, scene);
            var start = new ProcessStartInfo(engine!) {
                WorkingDirectory = stage, UseShellExecute = false, CreateNoWindow = true,
                RedirectStandardOutput = true, RedirectStandardError = true,
            };
            foreach (var arg in new[] { "--headless", "--audio-driver", "Dummy", "--path", stage, "--log-file", Path.Combine(stage, "probe.log") })
                start.ArgumentList.Add(arg);
            start.Environment["APPDATA"] = Directory.CreateDirectory(Path.Combine(stage, "appdata")).FullName;
            start.Environment["LOCALAPPDATA"] = Directory.CreateDirectory(Path.Combine(stage, "localappdata")).FullName;
            start.Environment["XDG_DATA_HOME"] = start.Environment["APPDATA"];
            start.Environment["XDG_CONFIG_HOME"] = start.Environment["LOCALAPPDATA"];
            start.Environment["GODEVILUTION_NATIVE_AUDIO_PACK"] = "res://audio/native-audio-catalog.json";
            using var process = Process.Start(start) ?? throw new InvalidOperationException("Could not start the Godot audio probe.");
            var stdout = process.StandardOutput.ReadToEndAsync();
            var stderr = process.StandardError.ReadToEndAsync();
            try {
                await process.WaitForExitAsync().WaitAsync(TimeSpan.FromSeconds(30));
            } catch (TimeoutException) {
                if (!process.HasExited) process.Kill(entireProcessTree: true);
                await process.WaitForExitAsync().WaitAsync(TimeSpan.FromSeconds(5));
                throw;
            }
            var logFile = Path.Combine(stage, "probe.log");
            var log = (File.Exists(logFile) ? File.ReadAllText(logFile) : "") + "\n" + await stdout + "\n" + await stderr;
            Assert.True(process.ExitCode == 0, $"Exit code {process.ExitCode}.\n{log}");
            Assert.Contains(passed, log, StringComparison.Ordinal);
        } finally {
            Directory.Delete(stage, recursive: true);
        }
    }

    private static void StageProject(string project, string binaries, string stage, string scene)
    {
        File.WriteAllText(Path.Combine(stage, "project.godot"), $"""
            config_version=5

            [application]
            config/name="{scene}"
            run/main_scene="res://Tests/{scene}.tscn"

            [dotnet]
            project/assembly_name="Devilution.Client"

            [rendering]
            renderer/rendering_method="gl_compatibility"
            """);
        var tests = Directory.CreateDirectory(Path.Combine(stage, "Tests")).FullName;
        foreach (var name in new[] { $"{scene}.cs", $"{scene}.tscn" })
            File.Copy(Path.Combine(project, "Tests", name), Path.Combine(tests, name));
        foreach (var source in Directory.EnumerateFiles(binaries, "*", SearchOption.AllDirectories)) {
            var target = Path.Combine(stage, ".godot", "mono", "temp", "bin", "Debug", Path.GetRelativePath(binaries, source));
            Directory.CreateDirectory(Path.GetDirectoryName(target)!);
            File.Copy(source, target);
        }

        var audio = Path.Combine(stage, "audio");
        Directory.CreateDirectory(Path.Combine(audio, "waves"));
        var pcm = Enumerable.Repeat((byte)160, 22050 * 4).ToArray();
        var file = NativeAudioTestWave.Pcm(pcm);
        var sha = NativeAudioCatalogFormat.Sha256(file);
        File.WriteAllBytes(Path.Combine(audio, NativeAudioCatalogFormat.WaveFile(sha)), file);
        var low = NativeAudioTestWave.Pcm(pcm, 11025);
        var lowSha = NativeAudioCatalogFormat.Sha256(low);
        File.WriteAllBytes(Path.Combine(audio, NativeAudioCatalogFormat.WaveFile(lowSha)), low);
        var data = new NativeAudioCatalogData(NativeAudioCatalogFormat.SchemaVersion, "",
            [new(sha, file.Length, new(22050, 1, 8, pcm.Length)), new(lowSha, low.Length, new(11025, 1, 8, pcm.Length))],
            [new("sfx/Probe", NativeSoundFlags.Misc, sha), new("sfx/ProbeSpeech", NativeSoundFlags.Stream, sha),
                new("sfx/ProbeSpeechLow", NativeSoundFlags.Stream, lowSha), new("music/town", NativeSoundFlags.Stream, sha)],
            [new("TEXT_PROBE", "sfx/ProbeSpeech"), new("TEXT_PROBE_LOW", "sfx/ProbeSpeechLow")]);
        data = data with { PackId = NativeAudioCatalogFormat.PackId(data) };
        File.WriteAllBytes(Path.Combine(audio, NativeAudioCatalogFormat.FileName),
            JsonSerializer.SerializeToUtf8Bytes(data, NativeAudioCatalogFormat.Json));
    }

    private static string ClientProject()
    {
        for (DirectoryInfo? directory = new(AppContext.BaseDirectory); directory is not null; directory = directory.Parent) {
            var project = Path.Combine(directory.FullName, "godot-client", "Devilution.Client");
            if (File.Exists(Path.Combine(project, "project.godot"))) return project;
        }
        throw new InvalidOperationException("Could not locate the Godot client.");
    }
}
