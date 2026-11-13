using System.Text.Json;
using Devilution.Client.PresentationAssets;
using Xunit;

namespace Devilution.Client.Protocol.Tests;

public sealed class NativeMonsterCatalogTests
{
    [Theory]
    [InlineData("binding")] [InlineData("duplicate-binding")] [InlineData("duplicate-clip")] [InlineData("atlas")]
    [InlineData("anchor")] [InlineData("bounds")] [InlineData("frame-order")] [InlineData("frame-count")]
    [InlineData("rate")] [InlineData("metadata-hash")] [InlineData("path")] [InlineData("missing-source")]
    public void RefusesInconsistentCatalogsEvenWithARecomputedPackIdentity(string kind)
    {
        var data = NativeMonsterPresentationTests.Data(); var clip = data.Clips[0];
        data = kind switch {
            "binding" => data with { ProfileBindings = [new(NativeMonsterArtFixture.Hash, 5, "cathedral")] },
            "duplicate-binding" => data with { ProfileBindings = [data.ProfileBindings[0], data.ProfileBindings[0]] },
            "duplicate-clip" => data with { Clips = [clip, clip] },
            "atlas" => data with { Atlases = [data.Atlases[0] with { Width = 8193 }] },
            "anchor" => data with { Clips = [clip with { Frames = [clip.Frames[0] with { AnchorX = 0 }, .. clip.Frames.Skip(1)] }] },
            "bounds" => data with { Clips = [clip with { Frames = [clip.Frames[0] with { X = int.MaxValue }, .. clip.Frames.Skip(1)] }] },
            "frame-order" => data with { Clips = [clip with { Frames = [clip.Frames[0] with { Direction = 1 }, .. clip.Frames.Skip(1)] }] },
            "frame-count" => data with { Clips = [clip with { FrameCount = 65 }] },
            "rate" => data with { Clips = [clip with { TicksPerFrame = 0 }] },
            "metadata-hash" => data with { SourceHashes = [data.SourceHashes[0] with { Sha256 = "wrong" }, data.SourceHashes[1]] },
            "path" => data with { Atlases = [data.Atlases[0] with { Path = "../outside.png" }] },
            "missing-source" => data with { MissingAssets = ["monsters/monstdat.tsv"] },
            _ => throw new ArgumentOutOfRangeException(nameof(kind)),
        };
        data = data with { PackId = NativeMonsterCatalogFormat.PackId(data) };
        Assert.False(NativeMonsterCatalog.TryParse(JsonSerializer.Serialize(data, NativeMonsterCatalogFormat.Json), out _, out var errors));
        Assert.NotEmpty(errors);
    }

    [Fact]
    public void RejectsWrongIdentityUnknownRepeatedAndOmittedProperties()
    {
        var data = NativeMonsterPresentationTests.Data();
        var valid = JsonSerializer.Serialize(data, NativeMonsterCatalogFormat.Json);
        Assert.False(NativeMonsterCatalog.TryParse(valid.Replace(data.PackId, "wrong", StringComparison.Ordinal), out _, out _));
        Assert.False(NativeMonsterCatalog.TryParse(valid.Replace("\"schemaVersion\":1", "\"schemaVersion\":1,\"schemaVersion\":1", StringComparison.Ordinal), out _, out _));
        Assert.False(NativeMonsterCatalog.TryParse(valid.Replace("\"schemaVersion\":1", "\"unknown\":1", StringComparison.Ordinal), out _, out _));
        Assert.False(NativeMonsterCatalog.TryParse("{}", out _, out _));
    }

    [Fact]
    public void ValidatesActualAtlasHashAndDimensionsBeforeImageAdmission()
    {
        using var fixture = new NativeMonsterArtFixture(); var options = fixture.Options();
        var result = Devilution.Tools.NativeMonsterArt.NativeMonsterArtCompiler.Import(options, NativeMonsterArtFixture.Selection());
        var data = JsonSerializer.Deserialize<NativeMonsterCatalogData>(File.ReadAllText(Path.Combine(result.OutputDirectory, NativeMonsterCatalogFormat.FileName)), NativeMonsterCatalogFormat.Json)!;
        var atlas = data.Atlases[0]; var bytes = File.ReadAllBytes(Path.Combine(result.OutputDirectory, atlas.Path));
        Assert.True(NativeMonsterAtlasValidation.HasExpectedPng(bytes, atlas));
        Assert.False(NativeMonsterAtlasValidation.HasExpectedPng(bytes, atlas with { Width = atlas.Width + 1 }));
        Assert.False(NativeMonsterAtlasValidation.HasExpectedPng(bytes[..32], atlas));
        bytes[^1] ^= 1;
        Assert.False(NativeMonsterAtlasValidation.HasExpectedPng(bytes, atlas));
    }
    [Fact(Explicit = true)]
    [Trait("Category", "Slow")]
    public void ImportedUserPackAdmitsEveryAtlasWhenOptedIn()
    {
        var path = Environment.GetEnvironmentVariable("GODEVILUTION_NATIVE_MONSTER_IMPORTED_CATALOG")
            ?? throw new InvalidOperationException("Set GODEVILUTION_NATIVE_MONSTER_IMPORTED_CATALOG to the private imported catalog.");
        Assert.True(NativeMonsterCatalog.TryParse(File.ReadAllText(path), out var catalog, out var errors), string.Join(" ", errors));
        Assert.NotEmpty(catalog!.Atlases);
        foreach (var atlas in catalog.Atlases)
            Assert.True(NativeMonsterAtlasValidation.HasExpectedPng(File.ReadAllBytes(Path.Combine(Path.GetDirectoryName(path)!, atlas.Path)), atlas), atlas.Path);
    }

}
