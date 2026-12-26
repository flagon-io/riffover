using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using NVorbis;

namespace Riffover.Audio;

/// <summary>Stretches of an audio stem as mono samples, for looking at rather than playing. Ogg Vorbis and Opus; anything else gives none.</summary>
public static class StemClip
{
    /// <summary>One clip for each stretch, in the order asked for; empty where the stem has nothing there.</summary>
    public static (float[][] Clips, int Rate) Read(byte[] bytes, string extension, IReadOnlyList<(double Start, double Seconds)> stretches) => extension switch
    {
        ".opus" => (stretches.Select(s => Mix(OpusCut.Decode(bytes, s.Start, s.Seconds))).ToArray(), OpusFile.SampleRate),
        ".ogg" => Vorbis(bytes, stretches),
        _ => (stretches.Select(_ => Array.Empty<float>()).ToArray(), 44100),
    };

    private static float[] Mix(short[] stereo)
    {
        var mono = new float[stereo.Length / 2];
        for (var i = 0; i < mono.Length; i++)
        {
            mono[i] = (stereo[i * 2] + stereo[i * 2 + 1]) / 65536f;
        }

        return mono;
    }

    /// <summary>Reads through from the start: NVorbis's seeking never returns on some files (0.10.5), and reading is quick.</summary>
    private static (float[][], int) Vorbis(byte[] bytes, IReadOnlyList<(double Start, double Seconds)> stretches)
    {
        using var reader = new VorbisReader(new MemoryStream(bytes));
        var (rate, channels) = (reader.SampleRate, reader.Channels);
        var wanted = stretches.Select(s => (From: (long)(Math.Max(0, s.Start) * rate), To: (long)((Math.Max(0, s.Start) + s.Seconds) * rate), Got: new List<float>())).ToList();
        var end = wanted.Count == 0 ? 0 : wanted.Max(w => w.To);
        var buffer = new float[rate / 4 * channels];
        int read;
        for (long at = 0; at < end && (read = reader.ReadSamples(buffer, 0, buffer.Length)) > 0; at += read / channels)
        {
            foreach (var (from, to, got) in wanted)
            {
                var last = Math.Min(at + read / channels, to);
                for (var t = Math.Max(at, from); t < last; t++)
                {
                    var sum = 0f;
                    for (var c = 0; c < channels; c++)
                    {
                        sum += buffer[(t - at) * channels + c];
                    }

                    got.Add(sum / channels);
                }
            }
        }

        return (wanted.Select(w => w.Got.ToArray()).ToArray(), rate);
    }
}
