using System;
using System.Collections.Generic;
using System.IO;

namespace Riffover.Audio;

/// <summary>
/// A stretch of an Ogg Opus file, without decoding what comes before it (a song preview starts a minute in, and decoding
/// a whole song's stems takes seconds). It keeps the header pages and the pages around the stretch, renumbered so a
/// reader takes them for a whole file, and says where the first kept sample is. Engine-free.
/// </summary>
public static class OpusCut
{
    /// <summary>Opus needs about 80 ms before a point to sound right from it.</summary>
    private const int PreRoll = OpusFile.SampleRate * 80 / 1000;

    private readonly record struct Page(int At, int Length, long Granule, bool Continued);

    /// <summary>Interleaved stereo samples from <paramref name="startSec"/>, for at most <paramref name="seconds"/>; empty past the end.</summary>
    public static short[] Decode(byte[] bytes, double startSec, double seconds)
    {
        var (_, preSkip) = OpusFile.ReadHead(bytes);
        var from = (long)(Math.Max(0, startSec) * OpusFile.SampleRate) + preSkip;
        var to = from + (long)(Math.Max(0, seconds) * OpusFile.SampleRate);

        var pages = Pages(bytes);
        var audio = pages.FindIndex(p => p.Granule > 0);
        if (audio < 0)
        {
            return Array.Empty<short>();
        }

        // Start at the last page that begins a packet and has the pre-roll before the stretch. A page's granule is where it ends.
        var first = audio;
        long firstAt = 0;
        for (var i = audio; i < pages.Count - 1; i++)
        {
            if (pages[i].Granule > from - PreRoll)
            {
                break;
            }

            if (pages[i].Granule > 0 && !pages[i + 1].Continued)
            {
                first = i + 1;
                firstAt = pages[i].Granule;
            }
        }

        var cut = new MemoryStream();
        var sequence = 0;
        void Copy(Page page)
        {
            var copy = bytes.AsSpan(page.At, page.Length).ToArray();
            BitConverter.TryWriteBytes(copy.AsSpan(18), sequence++);
            copy.AsSpan(22, 4).Clear();
            BitConverter.TryWriteBytes(copy.AsSpan(22), Crc(copy));
            cut.Write(copy);
        }

        for (var i = 0; i < audio; i++)
        {
            Copy(pages[i]);
        }

        for (var i = first; i < pages.Count; i++)
        {
            Copy(pages[i]);
            if (pages[i].Granule >= to)
            {
                break;
            }
        }

        var pcm = OpusFile.DecodePackets(cut.ToArray());
        var skip = (int)Math.Min(pcm.Length, (from - firstAt) * OpusFile.Channels);
        var take = (int)Math.Min(pcm.Length - skip, (to - from) * OpusFile.Channels);
        return pcm.AsSpan(skip, take).ToArray();
    }

    /// <summary>The file's length in seconds, from its last page.</summary>
    public static double LengthSec(byte[] bytes)
    {
        var (_, preSkip) = OpusFile.ReadHead(bytes);
        var pages = Pages(bytes);
        long end = 0;
        foreach (var p in pages)
        {
            end = Math.Max(end, p.Granule);
        }

        return Math.Max(0, end - preSkip) / (double)OpusFile.SampleRate;
    }

    private static List<Page> Pages(byte[] b)
    {
        var pages = new List<Page>();
        var at = 0;
        while (at + 27 <= b.Length)
        {
            if (b[at] != 'O' || b[at + 1] != 'g' || b[at + 2] != 'g' || b[at + 3] != 'S')
            {
                throw new InvalidDataException("the Ogg file is damaged");
            }

            var segments = b[at + 26];
            var length = 27 + segments;
            for (var i = 0; i < segments && at + 27 + i < b.Length; i++)
            {
                length += b[at + 27 + i];
            }

            if (at + length > b.Length)
            {
                break; // cut short: play what's whole
            }

            pages.Add(new Page(at, length, BitConverter.ToInt64(b, at + 6), (b[at + 5] & 1) != 0));
            at += length;
        }

        return pages;
    }

    private static readonly uint[] CrcTable = MakeCrcTable();

    private static uint[] MakeCrcTable()
    {
        var table = new uint[256];
        for (uint i = 0; i < 256; i++)
        {
            var r = i << 24;
            for (var k = 0; k < 8; k++)
            {
                r = (r & 0x80000000) != 0 ? (r << 1) ^ 0x04C11DB7 : r << 1;
            }

            table[i] = r;
        }

        return table;
    }

    private static uint Crc(byte[] page)
    {
        uint crc = 0;
        foreach (var b in page)
        {
            crc = (crc << 8) ^ CrcTable[(crc >> 24) ^ b];
        }

        return crc;
    }
}
