using System;
using System.Buffers.Binary;
using System.Collections.Generic;
using System.Runtime.InteropServices;

namespace Riffover.Audio;

/// <summary>A learn pass's audio, held in memory: mono float samples at the capture rate.</summary>
public sealed record LearnClip(float[] Samples, int SampleRate)
{
    public double Seconds => SampleRate == 0 ? 0 : (double)Samples.Length / SampleRate;
}

/// <summary>Sample formats a capture device can deliver.</summary>
public enum SampleKind
{
    Float32,
    Pcm16,
    Pcm24,
    Pcm32,
}

/// <summary>
/// Collects interleaved capture buffers as mono float samples, in fixed-size chunks so a long
/// song never needs one huge reallocation (a 4-minute song at 48 kHz is ~46 MB of floats).
/// Not thread-safe: the recorder serializes access.
/// </summary>
public sealed class MonoAccumulator
{
    private const int ChunkSamples = 1 << 16;

    private readonly List<float[]> _chunks = new();
    private float[]? _current;
    private int _used;

    public SampleKind Kind { get; }
    public int Channels { get; }
    public int SampleRate { get; }

    /// <summary>Mono samples collected so far.</summary>
    public long Count { get; private set; }

    /// <summary>Peak absolute level of the last appended buffer, 0..1.</summary>
    public float LastPeak { get; private set; }

    public MonoAccumulator(SampleKind kind, int channels, int sampleRate)
    {
        if (channels < 1)
        {
            throw new ArgumentOutOfRangeException(nameof(channels));
        }

        Kind = kind;
        Channels = channels;
        SampleRate = sampleRate;
    }

    public int BytesPerSample => Kind switch
    {
        SampleKind.Pcm16 => 2,
        SampleKind.Pcm24 => 3,
        _ => 4,
    };

    /// <summary>Appends interleaved frames, averaging channels to mono. A trailing partial frame is ignored.</summary>
    public void Append(ReadOnlySpan<byte> interleaved)
    {
        var frameBytes = BytesPerSample * Channels;
        var frames = interleaved.Length / frameBytes;
        var peak = 0f;
        for (var f = 0; f < frames; f++)
        {
            var frame = interleaved.Slice(f * frameBytes, frameBytes);
            var sum = 0f;
            for (var c = 0; c < Channels; c++)
            {
                sum += Read(frame.Slice(c * BytesPerSample, BytesPerSample));
            }

            var mono = sum / Channels;
            peak = Math.Max(peak, Math.Abs(mono));
            Push(mono);
        }

        LastPeak = Math.Min(peak, 1f);
    }

    private float Read(ReadOnlySpan<byte> s) => Kind switch
    {
        SampleKind.Float32 => MemoryMarshal.Read<float>(s),
        SampleKind.Pcm16 => BinaryPrimitives.ReadInt16LittleEndian(s) / 32768f,
        SampleKind.Pcm24 => ((s[0] | (s[1] << 8) | (s[2] << 16)) << 8 >> 8) / 8388608f,
        _ => BinaryPrimitives.ReadInt32LittleEndian(s) / 2147483648f,
    };

    private void Push(float sample)
    {
        if (_current == null || _used == _current.Length)
        {
            _current = new float[ChunkSamples];
            _chunks.Add(_current);
            _used = 0;
        }

        _current[_used++] = float.IsFinite(sample) ? sample : 0f;
        Count++;
    }

    /// <summary>Everything collected, as one array.</summary>
    public LearnClip ToClip()
    {
        var all = new float[Count];
        var offset = 0;
        foreach (var chunk in _chunks)
        {
            var n = (int)Math.Min(chunk.Length, Count - offset);
            Array.Copy(chunk, 0, all, offset, n);
            offset += n;
        }

        return new LearnClip(all, SampleRate);
    }
}
