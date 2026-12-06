using System;

namespace Riffover.Game.Vocals;

/// <summary>What the singer is doing at one moment: a pitch (as a MIDI note, fractional) or no pitch at all.</summary>
/// <param name="T">When, in seconds of the stream it was read from (the middle of the window).</param>
/// <param name="Midi">The sung pitch as a MIDI note number (69 = A440; 60.5 is a quarter tone above middle C). NaN when unvoiced.</param>
/// <param name="Clarity">How periodic the window was, 0 (noise) to 1 (a pure tone).</param>
/// <param name="Level">The window's loudness, RMS in dBFS (silence is far below -60).</param>
public readonly record struct PitchReading(double T, double Midi, double Clarity, double Level)
{
    public bool Voiced => !double.IsNaN(Midi);

    public double Hz => Voiced ? PitchDetector.HzOf(Midi) : 0;

    public static PitchReading Unvoiced(double t, double level) => new(t, double.NaN, 0, level);
}

/// <summary>
/// Reads the pitch of a singing voice from a window of mono samples with YIN (de Cheveigné and
/// Kawahara, 2002): the cumulative-mean-normalised difference function, the first dip under a
/// threshold, then a parabola through that dip for the fractional period. Tuned for voices: it
/// looks from about 60 Hz (below a low C2) to 1100 Hz (above C6), the span charts sing in (MIDI
/// 36-84), and calls a window unvoiced when it's quiet or not periodic enough. Engine-free, no
/// allocation per window once built; one detector per stream, not thread-safe.
/// </summary>
public sealed class PitchDetector
{
    /// <summary>The lowest and highest pitch it reports, in Hz.</summary>
    public const double LowestHz = 60, HighestHz = 1100;

    /// <summary>The first dip of the normalised difference under this is the period (YIN's absolute threshold).</summary>
    public double Threshold { get; init; } = 0.15;

    /// <summary>A window with no dip under this isn't sung (noise, breath, a consonant).</summary>
    public double UnvoicedAbove { get; init; } = 0.35;

    /// <summary>Quieter than this (RMS dBFS) is silence, whatever its shape.</summary>
    public double SilenceDb { get; init; } = -50;

    public int SampleRate { get; }

    /// <summary>The samples one reading needs: the integration window plus the longest period.</summary>
    public int WindowSize { get; }

    private readonly int _tauMin, _tauMax, _integrate;
    private readonly double[] _diff;

    public PitchDetector(int sampleRate)
    {
        if (sampleRate < 4000)
        {
            throw new ArgumentOutOfRangeException(nameof(sampleRate), "Too low a rate to hear a voice.");
        }

        SampleRate = sampleRate;
        _tauMin = Math.Max(2, (int)Math.Floor(sampleRate / HighestHz));
        _tauMax = (int)Math.Ceiling(sampleRate / LowestHz);
        _integrate = _tauMax; // a window as long as the longest period: about 17 ms
        WindowSize = _integrate + _tauMax + 1;
        _diff = new double[_tauMax + 2];
    }

    public static double MidiOf(double hz) => 69 + 12 * Math.Log2(hz / 440);

    public static double HzOf(double midi) => 440 * Math.Pow(2, (midi - 69) / 12);

    /// <summary>The pitch of <c>samples[offset .. offset + WindowSize]</c>; <paramref name="t"/> is stamped on the reading.</summary>
    public PitchReading Read(ReadOnlySpan<float> samples, double t = 0)
    {
        if (samples.Length < WindowSize)
        {
            throw new ArgumentException($"Needs {WindowSize} samples, got {samples.Length}.", nameof(samples));
        }

        var x = samples[..WindowSize];
        var level = LevelDb(x);
        if (level < SilenceDb)
        {
            return PitchReading.Unvoiced(t, level);
        }

        // d(tau) = sum (x[j] - x[j + tau])^2, then normalised by its running mean (d'(0) = 1).
        _diff[0] = 1;
        double running = 0;
        for (var tau = 1; tau <= _tauMax + 1; tau++)
        {
            double sum = 0;
            for (var j = 0; j < _integrate; j++)
            {
                var delta = x[j] - x[j + tau];
                sum += delta * delta;
            }

            running += sum;
            _diff[tau] = running > 0 ? sum * tau / running : 1;
        }

        // The first dip under the threshold, followed down to its bottom; else the deepest dip in range.
        var best = -1;
        for (var tau = _tauMin; tau <= _tauMax; tau++)
        {
            if (_diff[tau] < Threshold)
            {
                while (tau + 1 <= _tauMax && _diff[tau + 1] < _diff[tau])
                {
                    tau++;
                }

                best = tau;
                break;
            }
        }

        if (best < 0)
        {
            best = _tauMin;
            for (var tau = _tauMin + 1; tau <= _tauMax; tau++)
            {
                if (_diff[tau] < _diff[best])
                {
                    best = tau;
                }
            }
        }

        var dip = _diff[best];
        if (dip > UnvoicedAbove)
        {
            return PitchReading.Unvoiced(t, level);
        }

        // A parabola through the dip and its neighbours finds the period between samples.
        double period = best;
        if (best > 1 && best < _tauMax + 1)
        {
            double a = _diff[best - 1], b = _diff[best], c = _diff[best + 1];
            var denom = a - 2 * b + c;
            if (denom > 1e-12)
            {
                period = best + 0.5 * (a - c) / denom;
            }
        }

        var hz = SampleRate / period;
        if (hz < LowestHz * 0.97 || hz > HighestHz * 1.03)
        {
            return PitchReading.Unvoiced(t, level);
        }

        return new PitchReading(t, MidiOf(hz), Math.Clamp(1 - dip, 0, 1), level);
    }

    private static double LevelDb(ReadOnlySpan<float> x)
    {
        double sum = 0;
        foreach (var s in x)
        {
            sum += s * s;
        }

        var rms = Math.Sqrt(sum / x.Length);
        return rms > 1e-9 ? 20 * Math.Log10(rms) : -180;
    }
}

/// <summary>
/// Feeds a <see cref="PitchDetector"/> from a stream that arrives in chunks of any size (a
/// microphone's capture buffer, a synthesized singer) and reads it every <see cref="Hop"/>
/// seconds. Times are seconds since the first sample pushed; each reading is stamped with the
/// middle of its window.
/// </summary>
public sealed class PitchTracker
{
    public PitchDetector Detector { get; }

    /// <summary>Seconds between readings.</summary>
    public double Hop { get; }

    private readonly float[] _ring;
    private readonly float[] _window;
    private readonly int _hopSamples;
    private long _written;
    private long _nextRead;

    public PitchTracker(int sampleRate, double hop = 0.01)
    {
        Detector = new PitchDetector(sampleRate);
        _hopSamples = Math.Max(1, (int)Math.Round(hop * sampleRate));
        Hop = _hopSamples / (double)sampleRate;
        _ring = new float[Detector.WindowSize * 2];
        _window = new float[Detector.WindowSize];
        _nextRead = Detector.WindowSize;
    }

    /// <summary>Seconds of stream pushed so far.</summary>
    public double Time => _written / (double)Detector.SampleRate;

    /// <summary>Adds samples; calls <paramref name="onReading"/> for each reading they complete.</summary>
    public void Push(ReadOnlySpan<float> samples, Action<PitchReading> onReading)
    {
        foreach (var s in samples)
        {
            _ring[_written % _ring.Length] = s;
            _written++;
            if (_written == _nextRead)
            {
                var start = _written - _window.Length;
                for (var i = 0; i < _window.Length; i++)
                {
                    _window[i] = _ring[(start + i) % _ring.Length];
                }

                var mid = (start + _window.Length / 2.0) / Detector.SampleRate;
                onReading(Detector.Read(_window, mid));
                _nextRead += _hopSamples;
            }
        }
    }

    public void Reset()
    {
        _written = 0;
        _nextRead = Detector.WindowSize;
    }
}
