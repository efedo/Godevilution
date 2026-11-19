using System.Text;
using Devilution.Client.PresentationAssets;
using Godevilution.Tools.Setup;

namespace Devilution.Diablo.Tests;

/** Two generated 4x4 frames: a fill, a retained block, two palette packets, and track-zero DPCM. */
internal static class NativeSetupMovieFixture
{
    public static (string Resource, string PackId) Write(string repository, string? directory = null)
    {
        directory ??= Path.Combine(NativeSetupBuilder.ClientAssetsDirectory(repository), NativeMovieCatalogFormat.Folder, "setup-fixture");
        var data = NativeMovieCompiler.Build(directory, _ => Source());
        return (NativeSetupBuilder.FileToResource(repository, directory, NativeMovieCatalogFormat.FileName), data.PackId);
    }

    public static byte[] Source(bool stereo = false)
    {
        var tree = new Bits();
        tree.Put(0, 3); // MMAP, MCLR and FULL trees are absent.
        tree.Put(1, 1); // TYPE uses two low-byte symbols and one high-byte symbol.
        tree.Put(1, 1); tree.Put(1, 1);
        tree.Leaf(3); tree.Leaf(2);
        tree.Put(0, 1);
        tree.Small(1);
        foreach (var escape in new[] { 0xffff, 0xfffe, 0xfffd }) tree.Put(escape, 16);
        tree.Put(1, 1); tree.Put(0, 1); tree.Put(0, 1); tree.Put(0, 1); tree.Put(1, 1);
        tree.Put(0, 1);

        var audio = new Bits();
        audio.Put(stereo ? 8 : 3, 32);
        audio.Put(stereo ? 7 : 1, 3); // Present, stereo, sixteen-bit.
        if (stereo) {
            foreach (var code in new[] { 1, 0, 2, 0 }) audio.Small(code);
            audio.Put(2, 8); audio.Put(0, 8); // Right predictor 512.
            audio.Put(0, 16); // Left predictor zero.
        } else {
            audio.Small(1); audio.Put(128, 8);
        }
        byte[] firstPalette = [3, 0, 0, 0, 63, 32, 16, 0xff, 0xfd, 0, 0, 0];
        byte[] second = [2, 0x80, 0, 16, 63, 0xff, 0xfd, 0, 1, 0, 0, 0];
        using var stream = new MemoryStream();
        using var writer = new BinaryWriter(stream, Encoding.ASCII, leaveOpen: true);
        writer.Write("SMK2"u8);
        writer.Write(4); writer.Write(4); writer.Write(2); writer.Write(100); writer.Write(0);
        writer.Write(new byte[28]); // Track sizes are advisory.
        writer.Write(tree.Bytes.Count);
        writer.Write(0); writer.Write(0); writer.Write(0); writer.Write(16);
        writer.Write(stereo ? 0xb0005622U : 0x80001f40U);
        writer.Write(new byte[28]); // Other track descriptors and padding.
        var first = (firstPalette.Length + 4 + audio.Bytes.Count + 1 + 3) & ~3;
        writer.Write(first);
        writer.Write(second.Length);
        writer.Write((byte)3); writer.Write((byte)1);
        writer.Write(tree.Bytes.ToArray());
        var position = stream.Position;
        writer.Write(firstPalette);
        writer.Write(4 + audio.Bytes.Count);
        writer.Write(audio.Bytes.ToArray());
        writer.Write(new byte[first - (int)(stream.Position - position)]);
        writer.Write(second);
        return stream.ToArray();
    }

    private sealed class Bits
    {
        public List<byte> Bytes { get; } = [];
        private int position;
        public void Put(int value, int count)
        {
            for (var bit = 0; bit < count; bit++, position++) {
                if ((position & 7) == 0) Bytes.Add(0);
                Bytes[position / 8] |= (byte)(((value >> bit) & 1) << (position & 7));
            }
        }
        public void Leaf(int value) { Put(0, 1); Put(value, 8); }
        public void Small(int value) { Put(1, 1); Leaf(value); Put(0, 1); }
    }
}
