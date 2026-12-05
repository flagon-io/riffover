using System;
using System.IO;
using System.Text;

namespace Riffover.Charts.Learn;

/// <summary>
/// Minimal WAV reader/writer for fixtures and debugging: PCM 16/24/32-bit and IEEE float
/// 32/64-bit, plain or WAVE_FORMAT_EXTENSIBLE. Reading mixes down to mono by averaging
/// channels, like librosa.load(mono=True).
/// </summary>
public static class WavFile
{
    private const ushort FormatPcm = 1;
    private const ushort FormatFloat = 3;
    private const ushort FormatExtensible = 0xFFFE;

    public static (float[] Samples, int SampleRate) ReadMono(string path)
    {
        using var fs = File.OpenRead(path);
        return ReadMono(fs);
    }

    public static (float[] Samples, int SampleRate) ReadMono(Stream stream)
    {
        using var br = new BinaryReader(stream, Encoding.ASCII, leaveOpen: true);
        if (new string(br.ReadChars(4)) != "RIFF")
        {
            throw new InvalidDataException("Not a RIFF file.");
        }

        br.ReadUInt32();
        if (new string(br.ReadChars(4)) != "WAVE")
        {
            throw new InvalidDataException("Not a WAVE file.");
        }

        ushort format = 0, channels = 0, bits = 0;
        int rate = 0;
        byte[]? data = null;
        while (stream.Position + 8 <= stream.Length)
        {
            string id = new string(br.ReadChars(4));
            long size = br.ReadUInt32();
            long next = stream.Position + size + (size & 1);
            if (id == "fmt ")
            {
                format = br.ReadUInt16();
                channels = br.ReadUInt16();
                rate = br.ReadInt32();
                br.ReadInt32(); // byte rate
                br.ReadUInt16(); // block align
                bits = br.ReadUInt16();
                if (format == FormatExtensible && size >= 40)
                {
                    br.ReadUInt16(); // cbSize
                    br.ReadUInt16(); // valid bits
                    br.ReadUInt32(); // channel mask
                    format = br.ReadUInt16(); // first two bytes of the subformat GUID
                }
            }
            else if (id == "data")
            {
                // Some writers leave the size at 0 or 0xFFFFFFFF while streaming.
                long avail = stream.Length - stream.Position;
                if (size == 0 || size > avail)
                {
                    size = avail;
                }

                data = br.ReadBytes((int)size);
                next = stream.Position + (size & 1);
            }

            if (next > stream.Length)
            {
                break;
            }

            stream.Position = next;
        }

        if (data == null || channels == 0 || rate <= 0)
        {
            throw new InvalidDataException("WAV is missing fmt or data.");
        }

        int bytesPer = bits / 8;
        if (!((format == FormatPcm && (bits == 16 || bits == 24 || bits == 32 || bits == 8))
              || (format == FormatFloat && (bits == 32 || bits == 64))))
        {
            throw new InvalidDataException($"Unsupported WAV encoding (format {format}, {bits}-bit).");
        }

        int frames = data.Length / (bytesPer * channels);
        var mono = new float[frames];
        for (int f = 0; f < frames; f++)
        {
            double acc = 0;
            for (int c = 0; c < channels; c++)
            {
                int o = (f * channels + c) * bytesPer;
                acc += Sample(data, o, format, bits);
            }

            mono[f] = (float)(acc / channels);
        }

        return (mono, rate);
    }

    private static double Sample(byte[] d, int o, ushort format, ushort bits)
    {
        if (format == FormatFloat)
        {
            return bits == 32 ? BitConverter.ToSingle(d, o) : BitConverter.ToDouble(d, o);
        }

        switch (bits)
        {
            case 8:
                return (d[o] - 128) / 128.0;
            case 16:
                return BitConverter.ToInt16(d, o) / 32768.0;
            case 24:
                int v = d[o] | (d[o + 1] << 8) | ((sbyte)d[o + 2] << 16);
                return v / 8388608.0;
            default:
                return BitConverter.ToInt32(d, o) / 2147483648.0;
        }
    }

    /// <summary>Write mono 32-bit float WAV.</summary>
    public static void WriteFloat32(string path, ReadOnlySpan<float> samples, int sampleRate)
    {
        using var fs = File.Create(path);
        using var bw = new BinaryWriter(fs);
        int dataBytes = samples.Length * 4;
        bw.Write(Encoding.ASCII.GetBytes("RIFF"));
        bw.Write(36 + dataBytes);
        bw.Write(Encoding.ASCII.GetBytes("WAVE"));
        bw.Write(Encoding.ASCII.GetBytes("fmt "));
        bw.Write(16);
        bw.Write(FormatFloat);
        bw.Write((ushort)1);
        bw.Write(sampleRate);
        bw.Write(sampleRate * 4);
        bw.Write((ushort)4);
        bw.Write((ushort)32);
        bw.Write(Encoding.ASCII.GetBytes("data"));
        bw.Write(dataBytes);
        foreach (var s in samples)
        {
            bw.Write(s);
        }
    }

    /// <summary>Write mono 16-bit PCM WAV (samples clipped to -1..1).</summary>
    public static void WritePcm16(string path, ReadOnlySpan<float> samples, int sampleRate)
    {
        using var fs = File.Create(path);
        using var bw = new BinaryWriter(fs);
        int dataBytes = samples.Length * 2;
        bw.Write(Encoding.ASCII.GetBytes("RIFF"));
        bw.Write(36 + dataBytes);
        bw.Write(Encoding.ASCII.GetBytes("WAVE"));
        bw.Write(Encoding.ASCII.GetBytes("fmt "));
        bw.Write(16);
        bw.Write(FormatPcm);
        bw.Write((ushort)1);
        bw.Write(sampleRate);
        bw.Write(sampleRate * 2);
        bw.Write((ushort)2);
        bw.Write((ushort)16);
        bw.Write(Encoding.ASCII.GetBytes("data"));
        bw.Write(dataBytes);
        foreach (var s in samples)
        {
            bw.Write((short)Math.Clamp(Math.Round(s * 32767.0), -32768, 32767));
        }
    }
}
