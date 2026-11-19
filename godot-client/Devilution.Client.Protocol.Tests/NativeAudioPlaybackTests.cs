using System.Buffers.Binary;
using System.Numerics;
using Devilution.Client.PresentationAssets;
using Xunit;

namespace Devilution.Client.Protocol.Tests;

public sealed class NativeAudioPlaybackTests
{
    [Theory]
    [InlineData(0, 0, 0, 0, true)]
    [InlineData(1, 0, 256, -64, true)]
    [InlineData(0, 1, -256, -64, true)]
    [InlineData(8, 8, 0, -704, true)]
    [InlineData(16, 1, 3840, -1024, true)]
    [InlineData(25, 0, 6400, -1600, true)]
    [InlineData(2, 28, -6400, -1728, true)]
    public void NativeWorldTilePositionUsesTheApproximateDistanceAndIsometricPan(int dx, int dy,
        int pan, int attenuation, bool audible)
    {
        Assert.Equal(audible, NativeAudioPosition.TryCalculate(new NativeSoundTiles(10, 12, 10 + dx, 12 + dy), out var sound));
        Assert.Equal(new NativeAudioPosition(pan, attenuation), sound);
    }

    [Fact]
    public void SpatialModelCullsExactlyAtOneHundredApproximateTiles()
    {
        Assert.True(NativeAudioPosition.TryCalculate(new(0, 0, 101, 0), out var last));
        Assert.Equal(-6336, last.Attenuation);
        Assert.False(NativeAudioPosition.TryCalculate(new(0, 0, 102, 0), out var firstOutside));
        Assert.Equal(NativeAudioPosition.CullAttenuation, firstOutside.Attenuation);
        Assert.False(NativeAudioPosition.TryCalculate(new(int.MinValue, int.MinValue, int.MaxValue, int.MaxValue), out _));
    }

    [Fact]
    public void StereoBalanceAttenuatesOnlyTheFarChannelAtAnEqualDistance()
    {
        var left = new NativeAudioPosition(-6000, -640).Gains();
        var right = new NativeAudioPosition(6000, -640).Gains();
        Assert.Equal(left.X, right.Y);
        Assert.Equal(left.Y, right.X);
        Assert.Equal(left.X / 10, left.Y, precision: 6);
        Assert.Equal(0.5f, left.X, precision: 5);
        Assert.Equal(Vector2.One, default(NativeAudioPosition).Gains());
    }

    [Fact]
    public void PcmDecodesUnsignedMono8AndSignedStereo16AndSkipsTrailingTags()
    {
        var monoBytes = NativeAudioTestWave.Pcm([0, 128, 255], extraHeader: true, trailingTag: true);
        using var mono = NativeWaveReader.Open(new MemoryStream(monoBytes));
        Assert.Equal(new NativeWaveFormat(22050, 1, 8, 3), mono.Format);
        Span<Vector2> mixed = stackalloc Vector2[4];
        Assert.Equal(3, mono.ReadFrames(mixed, loop: false));
        Assert.Equal(new Vector2(-1, -1), mixed[0]);
        Assert.Equal(Vector2.Zero, mixed[1]);
        Assert.Equal(new Vector2(127 / 128f), mixed[2]);
        Assert.True(mono.AtEnd);

        using var stereo = NativeWaveReader.Open(new MemoryStream(
            NativeAudioTestWave.Pcm([0x00, 0x80, 0x00, 0x40, 0xff, 0x7f, 0, 0], channels: 2, bits: 16)));
        Assert.Equal(new NativeWaveFormat(22050, 2, 16, 2), stereo.Format);
        Assert.Equal(4, stereo.ReadFrames(mixed, loop: true));
        Assert.Equal(new Vector2(-1, 0.5f), mixed[0]);
        Assert.Equal(new Vector2(32767 / 32768f, 0), mixed[1]);
        Assert.Equal(mixed[0], mixed[2]);
        Assert.Equal(mixed[1], mixed[3]);
    }

    [Theory]
    [InlineData(0, 0)]      // Missing RIFF signature.
    [InlineData(4, 255)]    // RIFF extends past EOF.
    [InlineData(16, 15)]    // Short format descriptor.
    [InlineData(20, 17)]    // ADPCM is outside the stock archive's PCM contract.
    [InlineData(22, 3)]     // Unsupported channel count.
    [InlineData(28, 0)]     // Inconsistent byte rate.
    [InlineData(32, 0)]     // Bad block alignment.
    [InlineData(34, 24)]    // Unsupported sample size.
    [InlineData(40, 255)]   // PCM extends past EOF.
    [InlineData(40, 3)]     // Incomplete stereo PCM frame.
    public void InvalidWaveHeadersAreRejectedBeforeDecodingSamples(int offset, byte value)
    {
        var data = NativeAudioTestWave.Pcm([0, 0, 0, 0], channels: 2, bits: 16);
        data[offset] = value;
        Assert.Throws<InvalidDataException>(() => NativeWaveReader.Open(new MemoryStream(data)));
    }

    [Fact]
    public void PerEffectVolumeScalesTheMixedPositionalChannels()
    {
        var sample = new NativeWaveSample(new(8000, 1, 8, 1), [64]);
        var pool = new NativeAudioVoicePool(sample.Format.SampleRate);
        var clip = new NativeAudioClip("sfx/Walk", NativeSoundFlags.Misc, "walk");
        var position = new NativeAudioPosition(3200, -64);
        Assert.True(pool.TryStart(clip, positional: true, singleVoice: false, 0, 0, position, _ => sample, gain: 0.25f));
        Span<Vector2> output = stackalloc Vector2[1];
        Assert.Equal(1, pool.Mix(output));
        Assert.Equal(position.Gains() * -0.125f, output[0]);
    }

    [Fact]
    public void StreamReadsBoundedBlocksAndClosesTheReplacedSpeechReader()
    {
        var original = new ObservedStream(NativeAudioTestWave.Pcm(new byte[24000]));
        using var channel = new NativeAudioStreamVoice();
        channel.Replace(NativeWaveReader.Open(original), Vector2.One, loop: false);
        Assert.Equal(44, original.BytesRead);
        Span<Vector2> output = stackalloc Vector2[12];
        Assert.Equal(12, channel.Read(output));
        Assert.Equal(56, original.BytesRead);
        Assert.Equal(new Vector2(-1), output[0]);

        var replacement = new ObservedStream(NativeAudioTestWave.Pcm([128, 64]));
        channel.Replace(NativeWaveReader.Open(replacement), new Vector2(1, 0.5f), loop: false);
        Assert.True(original.Disposed);
        Assert.Equal(2, channel.Read(output));
        Assert.Equal(Vector2.Zero, output[0]);
        Assert.Equal(new Vector2(-0.5f, -0.25f), output[1]);
        Assert.True(channel.AtEnd);
        channel.Replace(null, default, false);
        Assert.True(replacement.Disposed);
        Assert.Equal(0, channel.Read(output));
    }

    [Theory]
    [InlineData("sfx/Rogue14", NativeSoundFlags.Rogue)]
    [InlineData("sfx/TitleMove", NativeSoundFlags.Ui)]
    [InlineData("monster/1/hit/2", NativeSoundFlags.None)]
    public void OrdinaryEffectsAndMonsterSamplesBlockOverlapUntilSubmittedFramesHavePlayed(string id, NativeSoundFlags flags)
    {
        var pool = new NativeAudioVoicePool(8000);
        var clip = new NativeAudioClip(id, flags, "shared");
        Assert.True(Start(pool, clip, now: 0));
        var output = new Vector2[128];
        var rendered = pool.Mix(output);
        Assert.Equal(output.Length, rendered);
        Assert.True(pool.IsPlaying(id, playedThrough: 0));
        Assert.False(Start(pool, clip, now: 100, playedThrough: 0));
        Assert.Equal(72, pool.Mix(output));
        Assert.True(pool.RetireAndHasAudio(199));
        Assert.False(pool.RetireAndHasAudio(200));
        Assert.True(Start(pool, clip, now: 100, playedThrough: 200));
    }

    [Fact]
    public void MiscCopiesWaitEightyMillisecondsAndUseTheLogicalIdInsteadOfTheWaveHash()
    {
        var pool = new NativeAudioVoicePool(8000, 3);
        var clip = new NativeAudioClip("sfx/BarrelBreak", NativeSoundFlags.Misc, "shared");
        var alias = clip with { Id = "sfx/BarrelExpload" };
        Assert.True(Start(pool, clip, now: 0));
        Assert.False(Start(pool, clip, now: 79));
        Assert.False(Start(pool, clip, now: 80, singleVoice: true));
        Assert.True(Start(pool, clip, now: 80));
        Assert.True(Start(pool, alias, now: 80));
        Assert.False(Start(pool, alias, now: 160)); // Pool is full.
        Span<Vector2> output = stackalloc Vector2[200];
        Assert.Equal(200, pool.Mix(output));
        Assert.Equal(new Vector2(1.5f), output[0]);
        Assert.True(pool.IsPlaying(clip.Id, playedThrough: 199));
        Assert.False(pool.RetireAndHasAudio(playedThrough: 200));
        Assert.False(Start(pool, alias, now: 159, playedThrough: 200));
        Assert.True(Start(pool, alias, now: 160, playedThrough: 200));
    }

    [Theory]
    [InlineData("Walk", true)]
    [InlineData("ShootBow", true)]
    [InlineData("CastSpell", true)]
    [InlineData("Swing", true)]
    [InlineData("Swing2", false)]
    public void OnlyTheSelectedNativePositionalIdsBypassThrottle(string name, bool resets)
    {
        var pool = new NativeAudioVoicePool(8000);
        var clip = new NativeAudioClip(NativeSoundId.Effect(name), NativeSoundFlags.Misc, "shared");
        Assert.True(Start(pool, clip, now: 0));
        Assert.False(Start(pool, clip, now: 1));
        Assert.Equal(resets, Start(pool, clip, now: 1, positional: true));
    }

    [Fact]
    public void VoiceResamplerPreservesDurationAcrossNativeSampleRates()
    {
        var pool = new NativeAudioVoicePool(16000);
        var clip = new NativeAudioClip("sfx/Walk", NativeSoundFlags.Misc, "shared");
        var source = new NativeWaveSample(new(8000, 1, 8, 2), [128, 192]);
        Assert.True(pool.TryStart(clip, false, false, 0, 0, default, _ => source));
        Span<Vector2> samples = stackalloc Vector2[8];
        Assert.Equal(4, pool.Mix(samples));
        Assert.Equal(Vector2.Zero, samples[0]);
        Assert.Equal(new Vector2(0.25f), samples[1]);
        Assert.Equal(new Vector2(0.5f), samples[2]);
        Assert.Equal(new Vector2(0.5f), samples[3]);
    }

    private static bool Start(NativeAudioVoicePool pool, NativeAudioClip clip, long now, long playedThrough = 0,
        bool singleVoice = false, bool positional = false)
        => pool.TryStart(clip, positional, singleVoice, now, playedThrough, default,
            _ => new NativeWaveSample(new(8000, 1, 8, 200), Enumerable.Repeat((byte)192, 200).ToArray()));

    private sealed class ObservedStream(byte[] data) : MemoryStream(data)
    {
        public int BytesRead { get; private set; }
        public bool Disposed { get; private set; }

        public override int Read(Span<byte> buffer)
        {
            var count = base.Read(buffer);
            BytesRead += count;
            return count;
        }

        protected override void Dispose(bool disposing)
        {
            Disposed = true;
            base.Dispose(disposing);
        }
    }
}

internal static class NativeAudioTestWave
{
    public static byte[] Pcm(byte[] data, int rate = 22050, short channels = 1, short bits = 8,
        bool extraHeader = false, bool trailingTag = false)
    {
        using var stream = new MemoryStream();
        using var writer = new BinaryWriter(stream);
        writer.Write("RIFF"u8);
        writer.Write(0);
        writer.Write("WAVE"u8);
        if (extraHeader) {
            writer.Write("JUNK"u8);
            writer.Write(1);
            writer.Write((short)0); // Chunk and padding.
        }
        writer.Write("fmt "u8);
        writer.Write(16);
        writer.Write((short)1);
        writer.Write(channels);
        writer.Write(rate);
        var align = (short)(channels * bits / 8);
        writer.Write(rate * align);
        writer.Write(align);
        writer.Write(bits);
        writer.Write("data"u8);
        writer.Write(data.Length);
        writer.Write(data);
        if (trailingTag) {
            writer.Write("LIST"u8);
            writer.Write(4);
            writer.Write("INFO"u8);
        }
        var result = stream.ToArray();
        BinaryPrimitives.WriteInt32LittleEndian(result.AsSpan(4), result.Length - 8);
        return result;
    }
}
