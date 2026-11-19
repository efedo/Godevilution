using System.Text.Json;
using Devilution.Client.PresentationAssets;
using Godevilution.Tools.Archive;
using Godevilution.Tools.Setup;
using Xunit;

namespace Devilution.Diablo.Tests;

public sealed class NativeMovieImportTests : IDisposable
{
    private readonly string root = Directory.CreateTempSubdirectory("native-movie-").FullName;

    [Theory]
    [InlineData(false)]
    [InlineData(true)]
    public void ConvertsSmackerFillSkipPaletteAndDpcmToStreamedPrivateAssets(bool stereo)
    {
        var catalog = NativeMovieCompiler.Build(root, _ => NativeSetupMovieFixture.Source(stereo));
        var pack = Open();
        Assert.Equal(catalog.PackId, pack.Data.PackId);
        Assert.Equal(NativeMovieCatalogFormat.Inventory, pack.Data.Movies.Select(movie => movie.Id));
        pack.Preflight();

        using var reader = pack.OpenVideo(NativeMovie.Diablo1);
        Assert.Equal(new NativeMovieVideo(4, 4, 2, 10000), reader.Video);
        var rgb = new byte[48];
        Assert.True(reader.Advance());
        reader.CopyRgb(rgb);
        Assert.Equal(new byte[] { 255, 130, 65 }, rgb[..3]);
        Assert.All(reader.Pixels.ToArray(), index => Assert.Equal(1, index));
        Assert.True(reader.Advance());
        reader.CopyRgb(rgb);
        Assert.Equal(new byte[] { 0, 65, 255 }, rgb[..3]);
        Assert.All(reader.Pixels.ToArray(), index => Assert.Equal(1, index));
        Assert.False(reader.Advance());
        reader.Rewind();
        Assert.True(reader.Advance());
        Assert.Equal(new byte[] { 255, 130, 65 }, reader.Palette.Slice(3, 3).ToArray());

        using var wave = pack.OpenAudio(NativeMovie.Diablo1);
        Assert.NotNull(wave);
        Assert.Equal(stereo ? new NativeWaveFormat(22050, 2, 16, 2) : new NativeWaveFormat(8000, 1, 8, 3), wave.Format);
        Assert.Equal(stereo ? new byte[] { 0, 0, 0, 2, 1, 0, 2, 2 } : new byte[] { 128, 129, 130 },
            File.ReadAllBytes(Path.Combine(root, "diablo1.wav"))[44..]);
    }

    [Fact]
    public void RejectsTruncationAndAnInternallyConsistentButIncompleteCatalog()
    {
        var data = NativeMovieCompiler.Build(root, _ => NativeSetupMovieFixture.Source());
        var damaged = Path.Combine(root, "fprst3.nvm");
        using (var file = File.OpenWrite(damaged)) file.SetLength(file.Length - 1);
        Assert.Throws<InvalidDataException>(Open().Preflight);

        var incomplete = data with { Movies = data.Movies.Skip(1).ToArray() };
        incomplete = incomplete with { PackId = NativeMovieCatalogFormat.PackId(incomplete) };
        File.WriteAllBytes(Path.Combine(root, NativeMovieCatalogFormat.FileName),
            JsonSerializer.SerializeToUtf8Bytes(incomplete, NativeMovieCatalogFormat.Json));
        Assert.Throws<InvalidDataException>(() => Open());

        var source = NativeSetupMovieFixture.Source();
        Assert.Throws<InvalidDataException>(() => new SmackerDecoder(source[..^1]));
    }

    [Fact(Explicit = true)]
    public void ImportsAllEightVanillaMoviesFromThePlayersPrivateArchive()
    {
        var path = Environment.GetEnvironmentVariable("GODEVILUTION_DIABDAT");
        if (string.IsNullOrWhiteSpace(path)) Assert.Skip("Set GODEVILUTION_DIABDAT to a private retail archive.");
        using var archive = MpqArchive.Open(path!);
        NativeMovieCompiler.Build(root, new NativeArchiveSource(archive));
        var pack = Open();
        pack.Preflight();
        foreach (var entry in pack.Data.Movies) {
            using var reader = pack.OpenVideo(entry.Id);
            Assert.Equal(entry.Video, reader.Video);
            var nonblank = false;
            while (reader.Advance()) nonblank |= reader.Pixels.IndexOfAnyExcept((byte)0) >= 0;
            Assert.True(nonblank, $"The converted {entry.Id} is blank.");
            Assert.Equal(entry.Video.Frames, reader.Position);
        }
        Assert.NotNull(pack.Data.Movies.Single(movie => movie.Id == NativeMovie.Diablo1).Audio);
    }

    private NativeMoviePack Open() => NativeMoviePack.Open(Path.Combine(root, NativeMovieCatalogFormat.FileName));
    public void Dispose() => Directory.Delete(root, recursive: true);
}
