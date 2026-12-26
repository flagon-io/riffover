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

/// <summary>A generated chart in the version 1 chart format (docs/chart-format.md).</summary>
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
    /// of <see cref="ChartGenerator.ToJson"/>, which keeps the version 1 shape; the game
    /// stores them under "parts.drums".
    /// </summary>
    public Dictionary<string, List<ChartJsonNote>> Drums { get; set; } = new();

    /// <summary>Bass notes per difficulty (see <see cref="BassCharter"/>), stored under "parts.bass" the same way; empty when there's no bass line.</summary>
    public Dictionary<string, List<ChartJsonNote>> Bass { get; set; } = new();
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
    public BassLine Bass { get; init; } = BassLine.None;

    /// <summary>
    /// Pitch-class profile (12 values, unit length) of what sounds just after each onset; all
    /// zeros when silent. Tells repeated notes and repeated riffs apart from new ones.
    /// </summary>
    public double[][] Chroma { get; init; } = Array.Empty<double[]>();

    /// <summary>Loudness of the harmonic (sustained) part in dB, one value per <see cref="EnvelopeRate"/> frame. Tells held notes from short ones.</summary>
    public double[] Sustain { get; init; } = Array.Empty<double>();
}

/// <summary>
/// The charter: song audio in memory -> chart. Engine-free (no Godot / WinRT / NAudio) so it can
/// be unit tested and scored by tools/eval, and the single source of truth for how Riffover
/// learns a song. It began as a port of a Python/librosa prototype (since removed), which is why
/// some DSP mirrors librosa; its listening results are pinned by golden tests and its charts are
/// tuned against hand-made ones with tools/eval.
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
    public const string GeneratorVersion = "1.5.0"; // 1.1.0: drum parts. 1.2.0: tuned against hand-made charts (tools/eval). 1.3.0: repeated riffs, holds, chords. 1.3.1: root-note pitch. 1.4.0: beat grid aligned to the hits. 1.5.0: bass parts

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

    /// <summary>
    /// Analysis with the charted part separated out (e.g. the guitar, from a source-separation
    /// model or a song's own stems). <paramref name="mix"/> is what the player hears; tempo and
    /// beats come from it. Which notes count, and their pitch, harmony and sustain, come mostly
    /// from <paramref name="part"/>, so drum hits and singing stop turning into notes.
    /// </summary>
    public static LearnAnalysis Analyze(ReadOnlySpan<float> mix, ReadOnlySpan<float> part, int sampleRate, CancellationToken ct = default)
    {
        var y = Resampler.Resample(mix, sampleRate, SampleRate, ct);
        var p = Resampler.Resample(part, sampleRate, SampleRate, ct);
        return Analyze(y, p, ct);
    }

    /// <summary>How pitch is read from each onset's spectrum; see <see cref="ConstantQ.PitchesFromSpectra"/>.</summary>
    public static int PitchMethod { get; set; } = 1;

    /// <summary>How much a note's strength comes from the separated part (the rest from the mix).</summary>
    public static double PartWeight { get; set; } = 0.8;

    /// <summary>A mix onset with no part onset near it is kept only if the part is at least this loud there (share of its 98th-percentile peak).</summary>
    public static double MixOnlyMinPart { get; set; } = 0.3;

    /// <summary>Analysis of audio already at 22050 Hz.</summary>
    public static LearnAnalysis Analyze(double[] y, CancellationToken ct = default) => Analyze(y, null, ct);

    /// <summary>Analysis of audio already at 22050 Hz, optionally with the charted part separated (see above).</summary>
    public static LearnAnalysis Analyze(double[] y, double[]? part, CancellationToken ct = default)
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
        var strengths = onsetFrames.Select(f => onsetEnv[f]).ToArray();
        ct.ThrowIfCancellationRequested();

        // Pitch and harmony come from the harmonic component of the charted sound: the part
        // when it's separated, else the whole mix.
        double[] tonal = y;
        Spectral.FrontEndResult tonalFe = fe;
        if (part is { Length: > 0 })
        {
            var pfe = Spectral.FrontEnd(part, sr, ct);
            var pdb = Spectral.PowerToDb(pfe.MelPower, pfe.Frames256, 1, out int pf);
            var partEnv = Spectral.OnsetStrengthMedian(pdb, pf, OnsetHop);
            var partFrames = Spectral.OnsetDetect(partEnv, sr, OnsetHop);
            (onsetFrames, strengths) = MergeOnsets(onsetFrames, onsetEnv, partFrames, partEnv);
            tonal = part;
            tonalFe = pfe;
            ct.ThrowIfCancellationRequested();
        }

        var onsetTimes = onsetFrames.Select(f => (double)f * OnsetHop / sr).ToArray();

        // Pitch height from the CQT of the harmonic component, just after each onset.
        var yHarm = Hpss.Harmonic(tonal, tonalFe, ct);
        ct.ThrowIfCancellationRequested();
        double fmin = 440.0 * Math.Pow(2.0, (40 - 69) / 12.0); // note_to_hz("E2")
        var cqt = new ConstantQ(sr, OnsetHop, fmin, nBins: 60);
        var spectra = cqt.SpectraAt(yHarm, onsetFrames, ct: ct);
        var pitches = cqt.PitchesFromSpectra(spectra, method: PitchMethod);
        var chroma = spectra.Select(ChartRules.ToChroma).ToArray();
        var sustain = ChartRules.FrameLoudness(yHarm, OnsetHop);
        ct.ThrowIfCancellationRequested();
        // Drums from band-filtered energy of the full mix (see DrumCharter for why not HPSS).
        var drumHits = DrumCharter.Detect(y, sr);
        ct.ThrowIfCancellationRequested();
        var bass = BassCharter.Detect(y, sr, onsetTimes.Select(t => Math.Max(0, t - ChartRules.OnsetLatency)).ToArray(), strengths, ct);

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
            Bass = bass,
            Chroma = chroma,
            Sustain = sustain,
        };
    }

    /// <summary>
    /// Note candidates from both the mix and the separated part. The part's onsets are kept, plus
    /// the mix's that aren't within ~35 ms of one. Strength is mostly how hard the part hits
    /// there (each envelope scaled by its 98th percentile), so a loud drum hit with no guitar
    /// under it ranks low.
    /// </summary>
    public static (int[] Frames, double[] Strengths) MergeOnsets(int[] mixFrames, double[] mixEnv, int[] partFrames, double[] partEnv)
    {
        const int near = 3; // frames at hop 256 / 22050 Hz, about 35 ms
        double mixScale = Math.Max(1e-9, NumpyCompat.Percentile(mixEnv, 98));
        double partScale = Math.Max(1e-9, NumpyCompat.Percentile(partEnv, 98));
        double Peak(double[] env, int f)
        {
            double m = 0;
            for (int k = Math.Max(0, f - 2); k <= Math.Min(env.Length - 1, f + 2); k++)
            {
                m = Math.Max(m, env[k]);
            }

            return m;
        }

        var sortedPart = partFrames.OrderBy(f => f).ToArray();
        var frames = new List<int>(sortedPart);
        foreach (int f in mixFrames)
        {
            int j = Array.BinarySearch(sortedPart, f);
            if (j < 0)
            {
                j = ~j;
            }

            bool close = (j < sortedPart.Length && sortedPart[j] - f <= near) || (j > 0 && f - sortedPart[j - 1] <= near);
            if (!close && Peak(partEnv, f) / partScale >= MixOnlyMinPart)
            {
                frames.Add(f);
            }
        }

        frames.Sort();
        var strengths = frames
            .Select(f => PartWeight * Peak(partEnv, f) / partScale + (1 - PartWeight) * Peak(mixEnv, f) / mixScale)
            .ToArray();
        return (frames.ToArray(), strengths);
    }

    /// <summary>learn.build_chart(): the charting half, in song time.</summary>
    public static ChartJson BuildChart(LearnAnalysis analysis, string title, string artist, double songDuration, double startOffset)
    {
        double duration = analysis.Duration;
        var beats = ChartRules.CorrectHalfTempo(analysis.Beats, analysis.Onsets, analysis.Strengths);
        double bpm = beats.Length > analysis.Beats.Length ? analysis.Bpm * 2 : analysis.Bpm;
        var onsets = analysis.Onsets.Select(t => t - ChartRules.OnsetLatency).ToArray();
        beats = ChartRules.AlignBeats(beats, onsets, analysis.Strengths);
        var (grid, levels) = ChartRules.BuildGrid(beats, duration);
        var chroma = analysis.Chroma.Length == analysis.Onsets.Length ? analysis.Chroma : null;
        var events = ChartRules.Quantize(onsets, analysis.Strengths, analysis.Pitches, grid, levels, chroma: chroma);
        var notes = ChartRules.BuildChartNotes(events, beats, duration, analysis.Sustain, analysis.EnvelopeRate, analysis.Envelope, analysis.EnvelopeRate);

        var difficulties = Shift(notes, songDuration, startOffset);

        var bassEvents = ChartRules.Quantize(analysis.Bass.Times, analysis.Bass.Strengths, analysis.Bass.Pitches, grid, levels,
            chroma: analysis.Bass.Pitches.Select(BassCharter.PitchClass).ToArray());
        var bass = Shift(ChartRules.BuildChartNotes(bassEvents, beats, duration, analysis.Sustain, analysis.EnvelopeRate, analysis.Envelope, analysis.EnvelopeRate, BassCharter.Style), songDuration, startOffset);
        if (bass["expert"].Count < BassCharter.FewestNotes)
        {
            bass.Clear();
        }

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
            Bass = bass,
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
    /// Compact JSON in the version 1 layout (as the prototype's json.dumps wrote it): fixed key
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
