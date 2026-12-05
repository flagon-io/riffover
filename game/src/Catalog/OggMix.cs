using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using NVorbis;
using Riffover.Audio;

namespace Riffover.Catalog;

/// <summary>
/// Decodes a downloaded song's Ogg Vorbis files (backing track and guitar stem) and mixes them to
/// one mono clip, the same audio a learn pass would have heard, so the charter can chart a
/// downloaded song without playing it. Same mixing as tools/eval.
/// </summary>
public static class OggMix
{
    public static LearnClip Decode(IEnumerable<string> files)
    {
        float[]? mix = null;
        var rate = 0;
        foreach (var f in files)
        {
            using var r = new VorbisReader(f);
            if (rate == 0)
            {
                rate = r.SampleRate;
            }
            else if (r.SampleRate != rate)
            {
                throw new InvalidDataException($"{Path.GetFileName(f)} is {r.SampleRate} Hz, the other audio is {rate} Hz");
            }

            var ch = r.Channels;
            var buf = new float[rate * ch];
            var mono = new List<float>((int)Math.Min(int.MaxValue, r.TotalSamples));
            int n;
            while ((n = r.ReadSamples(buf, 0, buf.Length)) > 0)
            {
                for (var i = 0; i + ch <= n; i += ch)
                {
                    float s = 0;
                    for (var c = 0; c < ch; c++)
                    {
                        s += buf[i + c];
                    }

                    mono.Add(s / ch);
                }
            }

            if (mix == null)
            {
                mix = mono.ToArray();
                continue;
            }

            if (mono.Count > mix.Length)
            {
                Array.Resize(ref mix, mono.Count);
            }

            for (var i = 0; i < mono.Count; i++)
            {
                mix[i] += mono[i];
            }
        }

        if (mix == null || rate == 0)
        {
            throw new InvalidDataException("The song has no audio.");
        }

        var peak = mix.Length == 0 ? 0 : mix.Max(MathF.Abs);
        if (peak > 1)
        {
            for (var i = 0; i < mix.Length; i++)
            {
                mix[i] /= peak;
            }
        }

        return new LearnClip(mix, rate);
    }
}
