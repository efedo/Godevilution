// SPDX-License-Identifier: LGPL-2.1-or-later
// Smacker DPCM ordering follows libsmackerdec (Barry Duncan, 2011)
// and FFmpeg's smacker.c (Konstantin Shishkov, 2006).
using System.Buffers.Binary;

namespace Godevilution.Tools.Setup;

internal sealed partial class SmackerDecoder
{
    private int audioLength;

    private void ReadAudio(ReadOnlySpan<byte> packet)
    {
        if (Audio.Channels == 0) throw new InvalidDataException("A Smacker audio packet has no track descriptor.");
        if (!packedAudio) {
            PrepareAudioBuffer(packet.Length, allowEmpty: true);
            packet.CopyTo(pcm);
            return;
        }

        // libsmackerdec DecodeAudio. The predictor is big endian and the delta bytes are low then high.
        var input = new Bits(packet);
        var length = input.Read(32);
        if (!input.Bit()) return;
        var channels = input.Bit() ? 2 : 1;
        var sampleBytes = input.Bit() ? 2 : 1;
        if (channels != Audio.Channels || sampleBytes * 8 != Audio.BitsPerSample)
            throw new InvalidDataException("Smacker audio packet format disagrees with its track.");
        PrepareAudioBuffer(length, allowEmpty: false);
        var trees = new Huffman[channels * sampleBytes];
        for (var tree = 0; tree < trees.Length; tree++) trees[tree] = Huffman.ReadSmall(ref input);
        Span<int> predictor = stackalloc int[channels];
        for (var channel = channels - 1; channel >= 0; channel--)
            predictor[channel] = sampleBytes == 1 ? input.Read(8) : (input.Read(8) << 8) | input.Read(8);
        for (var offset = 0; offset < length;) {
            for (var channel = 0; channel < channels; channel++, offset += sampleBytes) {
                if (offset >= sampleBytes * channels) {
                    var tree = channel * sampleBytes;
                    var delta = trees[tree].Decode(ref input);
                    if (sampleBytes == 2) delta |= trees[tree + 1].Decode(ref input) << 8;
                    predictor[channel] += delta;
                }
                if (sampleBytes == 1) pcm[offset] = (byte)predictor[channel];
                else BinaryPrimitives.WriteUInt16LittleEndian(pcm.AsSpan(offset, 2), (ushort)predictor[channel]);
            }
        }
    }

    private void PrepareAudioBuffer(int length, bool allowEmpty)
    {
        var frameBytes = Audio.Channels * Audio.BitsPerSample / 8;
        if (length < (allowEmpty ? 0 : frameBytes) || length > 4 * 1024 * 1024 || length % frameBytes != 0)
            throw new InvalidDataException("Smacker audio packet exceeds its PCM bounds.");
        if (pcm.Length < length) pcm = new byte[length];
        audioLength = length;
    }
}
