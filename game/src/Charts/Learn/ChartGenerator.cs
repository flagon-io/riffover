using System;
using System.Collections.Generic;
using System.Globalization;
using System.Linq;
using System.Text;
using System.Threading;

namespace Riffover.Charts.Learn;

/// <summary>One gem in a generated chart (song time).</summary>
public readonly record struct ChartJsonNote(double T, int Lane, double Len);

/// <summary>The onset envelope block of a generated chart.</summary>
public sealed class ChartJsonEnvelope
{
    public double Rate { get; set; }
    public double StartSec { get; set; }
    public int[] Data { get; set; } = Array.Empty<int>();
}

/// <summary>A generated chart, field for field what tools/learn/learn.py writes (docs/chart-format.md).</summary>
public sealed class ChartJson
{
    public int Version { get; set; } = 1;
    public string Title { get; set; } = "";
    public string Artist { get; set; } = "";
    public double DurationSec { get; set; }
    public double Bpm { get; set; }
    public double ChartStartSec { get; set; }
    public double[] Beats { get; set; } = Array.Empty<double>();

    /// <summary>easy / medium / hard / expert, written in that order.</summary>
    public Dictionary<string, List<ChartJsonNote>> Difficulties { get; set; } = new();

    public ChartJsonEnvelope Envelope { get; set; } = new();
    public string Generator { get; set; } = ChartGenerator.GeneratorName;

    /// <summary>
    /// Drum notes per difficulty (lane 0 kick, 1-4 pads; see <see cref="DrumCharter"/>). Not part
    /// of <see cref="ChartGenerator.ToJson"/>, which stays identical to tools/learn; the game
    /// stores them under "parts.drums".
    /// </summary>
    public Dictionary<string, List<ChartJsonNote>> Drums { get; set; } = new();
}

/// <summary>Everything the analysis stage hands the charting rules, in recording time.</summary>
public sealed class LearnAnalysis
{
    public double Duration { get; init; }
    public double Bpm { get; init; }
    public double[] Beats { get; init; } = Array.Empty<double>();
    public double[] Onsets { get; init; } = Array.Empty<double>();
    public double[] Strengths { get; init; } = Array.Empty<double>();
    public double[] Pitches { get; init; } = Array.Empty<double>();
    public double[] Envelope { get; init; } = Array.Empty<double>();
    public double EnvelopeRate { get; init; }
    public IReadOnlyList<DrumHit> DrumHits { get; init; } = Array.Empty<DrumHit>();

    /// <summary>
    /// Pitch-class profile (12 values, unit length) of what sounds just after each onset; all
    /// zeros when silent. Tells repeated notes and repeated riffs apart from new ones.
    /// </summary>
    public double[][] Chroma { get; init; } = Array.Empty<double[]>();

    /// <summary>Loudness of the harmonic (sustained) part in dB, one value per <see cref="EnvelopeRate"/> frame. Tells held notes from short ones.</summary>
    public double[] Sustain { get; init; } = Array.Empty<double>();
}

/// <summary>
/// C# port of the Python learn pass (tools/learn/learn.py + chartgen.py): song audio in memory
/// -> chart. Engine-free (no Godot / WinRT / NAudio) so it can be unit tested and scored by
/// tools/eval. The listening half is still checked against the Python reference (tempo, beats,
/// envelope); note placement is this code's own and is tuned against hand-made charts.
/// </summary>
public static class ChartGenerator
{
    public const int SampleRate = 22050;
    public const int OnsetHop = 256;
    public const int BeatHop = 512;
    public const string GeneratorName = "riffover-learn-cs/1.0 (port of riffover-learn/0.1)";

    /// <summary>Stable id of this charter, recorded in every chart's provenance.</summary>
    public const string GeneratorId = "riffover-learn-cs";

    /// <summary>
    /// This charter's version (semver). Bump it whenever the notes it writes change, even
    /// slightly: charts made by an older version are offered a re-learn.
    /// </summary>
    public const string GeneratorVersion = "1.3.0"; // 1.1.0: drum parts. 1.2.0: tuned against hand-made charts (tools/eval). 1.3.0: repeated riffs, holds, chords

    /// <summary>
    /// Analyze mono PCM (any sample rate; resampled to 22050 Hz) and build a chart. Throws
    /// <see cref="InvalidOperationException"/> with a player-facing message for under 5 s of audio.
    /// </summary>
    /// <param name="samples">Mono float PCM, nominally -1..1.</param>
    /// <param name="sampleRate">Rate of <paramref name="samples"/> in Hz.</param>
    /// <param name="title">Song title written into the chart.</param>
    /// <param name="artist">Artist written into the chart.</param>
    /// <param name="songDurationSec">Song length from the music app; 0 if unknown.</param>
    /// <param name="startOffsetSec">Song position where the recording starts.</param>
    /// <param name="ct">Cancels the analysis (throws OperationCanceledException).</param>
    public static ChartJson Generate(
        ReadOnlySpan<float> samples,
        int sampleRate,
        string title,
        string artist,
        double songDurationSec,
        double startOffsetSec,
        CancellationToken ct = default)
    {
        var analysis = Analyze(samples, sampleRate, ct);
        return BuildChart(analysis, title, artist, songDurationSec, startOffsetSec);
    }

    /// <summary>learn.analyze(): the listening half of the pass.</summary>
    public static LearnAnalysis Analyze(ReadOnlySpan<float> samples, int sampleRate, CancellationToken ct = default)
    {
        if (sampleRate <= 0)
        {
            throw new ArgumentOutOfRangeException(nameof(sampleRate), "Sample rate must be positive.");
        }

        // Cheap early exit before resampling anything.
        double rawDuration = (double)Resampler.OutputLength(samples.Length, sampleRate, SampleRate) / SampleRate;
        if (rawDuration < 5)
        {
            throw new InvalidOperationException(
                string.Format(CultureInfo.InvariantCulture, "Only heard {0:0.0}s of audio; nothing to chart.", rawDuration));
        }

        var y = Resampler.Resample(samples, sampleRate, SampleRate, ct);
        return Analyze(y, ct);
    }

    /// <summary>Analysis of audio already at 22050 Hz.</summary>
    public static LearnAnalysis Analyze(double[] y, CancellationToken ct = default)
    {
        double sr = SampleRate;
        double duration = y.Length / sr;
        if (duration < 5)
        {
            throw new InvalidOperationException(
                string.Format(CultureInfo.InvariantCulture, "Only heard {0:0.0}s of audio; nothing to chart.", duration));
        }

        ct.ThrowIfCancellationRequested();
        var fe = Spectral.FrontEnd(y, sr, ct);
        ct.ThrowIfCancellationRequested();

        // Beats from the full mix (beat_track computes its own median-aggregated envelope at hop 512).
        var db512 = Spectral.PowerToDb(fe.MelPower, fe.Frames256, 2, out int f512);
        var beatEnv = Spectral.OnsetStrengthMedian(db512, f512, BeatHop);
        var (bpm, beatFrames) = BeatTracker.Track(beatEnv, sr, BeatHop, ct);
        var beats = beatFrames.Select(f => (double)f * BeatHop / sr).ToArray();
        ct.ThrowIfCancellationRequested();

        // Onsets at hop 256, median aggregation.
        var db256 = Spectral.PowerToDb(fe.MelPower, fe.Frames256, 1, out int f256);
        var onsetEnv = Spectral.OnsetStrengthMedian(db256, f256, OnsetHop);
        var onsetFrames = Spectral.OnsetDetect(onsetEnv, sr, OnsetHop);
        var onsetTimes = onsetFrames.Select(f => (double)f * OnsetHop / sr).ToArray();
        var strengths = onsetFrames.Select(f => onsetEnv[f]).ToArray();
        ct.ThrowIfCancellationRequested();

        // Pitch height from the CQT of the harmonic component, just after each onset.
        var yHarm = Hpss.Harmonic(y, fe, ct);
        ct.ThrowIfCancellationRequested();
        double fmin = 440.0 * Math.Pow(2.0, (40 - 69) / 12.0); // note_to_hz("E2")
        var cqt = new ConstantQ(sr, OnsetHop, fmin, nBins: 60);
        var spectra = cqt.SpectraAt(yHarm, onsetFrames, ct: ct);
        var pitches = cqt.PitchesFromSpectra(spectra);
        var chroma = spectra.Select(ChartRules.ToChroma).ToArray();
        var sustain = ChartRules.FrameLoudness(yHarm, OnsetHop);
        ct.ThrowIfCancellationRequested();
        // Drums from band-filtered energy of the full mix (see DrumCharter for why not HPSS).
        var drumHits = DrumCharter.Detect(y, sr);

        return new LearnAnalysis
        {
            Duration = duration,
            Bpm = bpm,
            Beats = beats,
            Onsets = onsetTimes,
            Strengths = strengths,
            Pitches = pitches,
            Envelope = onsetEnv,
            EnvelopeRate = sr / OnsetHop,
            DrumHits = drumHits,
            Chroma = chroma,
            Sustain = sustain,
        };
    }

    /// <summary>learn.build_chart(): the charting half, in song time.</summary>
    public static ChartJson BuildChart(LearnAnalysis analysis, string title, string artist, double songDuration, double startOffset)
    {
        double duration = analysis.Duration;
        var beats = ChartRules.CorrectHalfTempo(analysis.Beats, analysis.Onsets, analysis.Strengths);
        double bpm = beats.Length > analysis.Beats.Length ? analysis.Bpm * 2 : analysis.Bpm;
        var (grid, levels) = ChartRules.BuildGrid(beats, duration);
        var onsets = analysis.Onsets.Select(t => t - ChartRules.OnsetLatency).ToArray();
        var chroma = analysis.Chroma.Length == analysis.Onsets.Length ? analysis.Chroma : null;
        var events = ChartRules.Quantize(onsets, analysis.Strengths, analysis.Pitches, grid, levels, chroma: chroma);
        var notes = ChartRules.BuildChartNotes(events, beats, duration, analysis.Sustain, analysis.EnvelopeRate, analysis.Envelope, analysis.EnvelopeRate);

        var difficulties = Shift(notes, songDuration, startOffset);
        var drums = Shift(DrumCharter.Build(analysis.DrumHits, beats, duration), songDuration, startOffset);

        return new ChartJson
        {
            Version = 1,
            Title = title ?? "",
            Artist = artist ?? "",
            DurationSec = NumpyCompat.PyRound(songDuration > 0 ? songDuration : duration + startOffset, 3),
            Bpm = NumpyCompat.PyRound(bpm, 2),
            ChartStartSec = NumpyCompat.PyRound(startOffset, 3),
            Beats = beats.Select(b => NumpyCompat.PyRound(b + startOffset, 3)).ToArray(),
            Difficulties = difficulties,
            Envelope = new ChartJsonEnvelope
            {
                Rate = NumpyCompat.PyRound(analysis.EnvelopeRate, 4),
                StartSec = NumpyCompat.PyRound(startOffset, 3),
                Data = ChartRules.CompressEnvelope(analysis.Envelope),
            },
            Generator = GeneratorName,
            Drums = drums,
        };
    }

    /// <summary>Recording time to song time, dropping notes past the song's end.</summary>
    private static Dictionary<string, List<ChartJsonNote>> Shift(Dictionary<string, List<ChartRules.NoteOut>> notes, double songDuration, double startOffset)
    {
        var difficulties = new Dictionary<string, List<ChartJsonNote>>();
        foreach (var (name, list) in notes)
        {
            var shifted = new List<ChartJsonNote>(list.Count);
            foreach (var n in list)
            {
                double t = NumpyCompat.PyRound(n.T + startOffset, 3);
                if (songDuration > 0 && !(t < songDuration))
                {
                    continue;
                }

                shifted.Add(new ChartJsonNote(t, n.Lane, n.Len));
            }

            difficulties[name] = shifted;
        }

        return difficulties;
    }

    /// <summary>
    /// Compact JSON exactly as learn.py writes it (json.dumps, separators=(",", ":")): same key
    /// order, Python float formatting, ASCII-escaped strings. Loads with Riffover.Charts.Chart.
    /// </summary>
    public static string ToJson(ChartJson chart)
    {
        var sb = new StringBuilder(64 * 1024);
        sb.Append("{\"version\":").Append(chart.Version.ToString(CultureInfo.InvariantCulture));
        sb.Append(",\"title\":").Append(NumpyCompat.PyJsonString(chart.Title));
        sb.Append(",\"artist\":").Append(NumpyCompat.PyJsonString(chart.Artist));
        sb.Append(",\"durationSec\":").Append(NumpyCompat.PyFloatRepr(chart.DurationSec));
        sb.Append(",\"bpm\":").Append(NumpyCompat.PyFloatRepr(chart.Bpm));
        sb.Append(",\"chartStartSec\":").Append(NumpyCompat.PyFloatRepr(chart.ChartStartSec));
        sb.Append(",\"beats\":[");
        for (int i = 0; i < chart.Beats.Length; i++)
        {
            if (i > 0)
            {
                sb.Append(',');
            }

            sb.Append(NumpyCompat.PyFloatRepr(chart.Beats[i]));
        }

        sb.Append("],\"difficulties\":{");
        var order = ChartRules.Difficulties.Select(d => d.Name).Where(chart.Difficulties.ContainsKey)
            .Concat(chart.Difficulties.Keys.Where(k => ChartRules.Difficulties.All(d => d.Name != k)));
        bool firstDiff = true;
        foreach (var name in order)
        {
            if (!firstDiff)
            {
                sb.Append(',');
            }

            firstDiff = false;
            sb.Append(NumpyCompat.PyJsonString(name)).Append(":[");
            var list = chart.Difficulties[name];
            for (int i = 0; i < list.Count; i++)
            {
                if (i > 0)
                {
                    sb.Append(',');
                }

                var n = list[i];
                sb.Append("{\"t\":").Append(NumpyCompat.PyFloatRepr(n.T))
                    .Append(",\"lane\":").Append(n.Lane.ToString(CultureInfo.InvariantCulture))
                    .Append(",\"len\":").Append(NumpyCompat.PyFloatRepr(n.Len))
                    .Append('}');
            }

            sb.Append(']');
        }

        sb.Append("},\"envelope\":{\"rate\":").Append(NumpyCompat.PyFloatRepr(chart.Envelope.Rate));
        sb.Append(",\"startSec\":").Append(NumpyCompat.PyFloatRepr(chart.Envelope.StartSec));
        sb.Append(",\"data\":[");
        var data = chart.Envelope.Data;
        for (int i = 0; i < data.Length; i++)
        {
            if (i > 0)
            {
                sb.Append(',');
            }

            sb.Append(data[i].ToString(CultureInfo.InvariantCulture));
        }

        sb.Append("]},\"generator\":").Append(NumpyCompat.PyJsonString(chart.Generator)).Append('}');
        return sb.ToString();
    }
}
