using System;
using System.IO;
using Concentus;
using Concentus.Oggfile;

namespace Riffover.Audio;

/// <summary>
/// Decodes an Ogg Opus file (.opus) to 16-bit PCM with Concentus, a managed port of the Opus
/// codec (BSD 3-clause) and its Ogg reader Concentus.Oggfile (MIT). Always 48 kHz stereo (Opus
/// decodes mono to stereo itself). The reader skips the OpusHead header without applying its
/// pre-skip (the encoder's priming samples), so that's read here and trimmed, or every stem
/// would start a few milliseconds late. Engine-free: the game turns the PCM into a stream.
/// </summary>
public static class OpusFile
{
    public const int SampleRate = 48000;
    public const int Channels = 2;

    /// <summary>Interleaved stereo samples at <see cref="SampleRate"/>.</summary>
    public static short[] Decode(byte[] bytes)
    {
        var (_, preSkip) = ReadHead(bytes);
        var pcm = DecodePackets(bytes);
        return pcm.AsSpan(Math.Min(pcm.Length, preSkip * Channels)).ToArray();
    }

    /// <summary>Every sample in the file's packets, the pre-skip included.</summary>
    internal static short[] DecodePackets(byte[] bytes)
    {
        OpusCodecFactory.AttemptToUseNativeLibrary = false; // managed only: no native DLL to ship or miss
        var decoder = OpusCodecFactory.CreateDecoder(SampleRate, Channels);
        var ogg = new OpusOggReadStream(decoder, new MemoryStream(bytes, writable: false));
        var pcm = new short[Math.Max(SampleRate * Channels, bytes.Length * 12)];
        var count = 0;
        while (ogg.HasNextPacket)
        {
            var packet = ogg.DecodeNextPacket();
            if (packet == null)
            {
                continue;
            }

            if (count + packet.Length > pcm.Length)
            {
                Array.Resize(ref pcm, Math.Max(count + packet.Length, pcm.Length * 2));
            }

            Array.Copy(packet, 0, pcm, count, packet.Length);
            count += packet.Length;
        }

        return pcm.AsSpan(0, count).ToArray();
    }

    /// <summary>
    /// The channel count and pre-skip (samples at 48 kHz) from the OpusHead packet at the start of
    /// the first Ogg page. Throws if the file doesn't start with one.
    /// </summary>
    public static (int Channels, int PreSkip) ReadHead(byte[] b)
    {
        // Ogg page: "OggS", version, type, granule (8), serial (4), sequence (4), CRC (4), segment count, segment table.
        if (b.Length < 27 || b[0] != 'O' || b[1] != 'g' || b[2] != 'g' || b[3] != 'S')
        {
            throw new InvalidDataException("not an Ogg file");
        }

        var head = 27 + b[26];
        if (b.Length < head + 19 || System.Text.Encoding.ASCII.GetString(b, head, 8) != "OpusHead")
        {
            throw new InvalidDataException("not an Ogg Opus file");
        }

        return (b[head + 9], b[head + 10] | (b[head + 11] << 8));
    }
}
