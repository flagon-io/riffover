using System;
using System.Collections.Generic;
using System.Linq;
using System.Threading;
using System.Threading.Tasks;

namespace Riffover.Charts.Learn;

/// <summary>
/// librosa.cqt(y, sr, hop_length, fmin, n_bins, bins_per_octave=12) magnitudes (librosa 1.0.1,
/// tuning=0, filter_scale=1, norm=1, sparsity=0.01, Hann, scale=True), evaluated only at the
/// frames we need.
///
/// Same multirate algorithm as librosa: an early 2x downsample when the top octave allows it,
/// then per octave (top first) an FFT-domain wavelet basis at the current rate, sparsified to
/// drop 1% of each row's L1 mass, applied to a rectangular-window STFT frame; the signal is
/// halved between octaves. All the sqrt(rate) scalings and the final 1/sqrt(length) are kept.
/// The only intentional difference is the 2:1 resampler (see <see cref="Resampler"/>; librosa
/// uses soxr HQ), which is flat well past the band each octave uses.
/// </summary>
public sealed class ConstantQ
{
    private sealed class Octave
    {
        public double Sr;
        public int Hop;
        public int NFft;
        public int FirstBin; // global index of row 0
        public int[][] Idx = Array.Empty<int[]>(); // nonzero FFT bins per row
        public double[][] Re = Array.Empty<double[]>();
        public double[][] Im = Array.Empty<double[]>();
    }

    private readonly int _earlyDownsample;
    private readonly Octave[] _octaves;
    private readonly double[] _scale; // 1 / sqrt(length at the post-early-downsample rate)

    public int NBins { get; }
    public double FMin { get; }

    public ConstantQ(double sr, int hop, double fmin, int nBins, int binsPerOctave = 12)
    {
        NBins = nBins;
        FMin = fmin;

        // interval_frequencies(intervals="equal"): fmin * 2 ** (k / bpo), octave by octave.
        var freqs = new double[nBins];
        for (int k = 0; k < nBins; k++)
        {
            freqs[k] = fmin * Math.Pow(2.0, (double)(k % binsPerOctave) / binsPerOctave) * Math.Pow(2.0, k / binsPerOctave);
        }

        var alpha = RelativeBandwidth(freqs);
        const double windowBandwidth = 1.50018310546875; // WINDOW_BANDWIDTHS["hann"]
        double cutoff = 0;
        for (int k = 0; k < nBins; k++)
        {
            double q = 1.0 / alpha[k];
            cutoff = Math.Max(cutoff, freqs[k] * (1 + 0.5 * windowBandwidth / q));
        }

        double nyquist = sr / 2.0;
        int nOctaves = (int)Math.Ceiling((double)nBins / binsPerOctave);
        int nFilters = Math.Min(binsPerOctave, nBins);

        // __early_downsample_count
        int count1 = Math.Max(0, (int)(Math.Ceiling(Math.Log2(nyquist / cutoff)) - 1) - 1);
        int twos = 0;
        for (int h = hop; h > 0 && h % 2 == 0; h /= 2)
        {
            twos++;
        }

        int count2 = Math.Max(0, twos - nOctaves + 1);
        int early = Math.Min(count1, count2);
        _earlyDownsample = 1 << early;
        double srE = sr / _earlyDownsample;
        int hopE = hop / _earlyDownsample;

        _scale = new double[nBins];
        for (int k = 0; k < nBins; k++)
        {
            _scale[k] = 1.0 / Math.Sqrt(srE / (freqs[k] * alpha[k]));
        }

        var octaves = new List<Octave>();
        double mySr = srE;
        int myHop = hopE;
        for (int i = 0; i < nOctaves; i++)
        {
            int hi = nBins - nFilters * i; // exclusive
            int lo = Math.Max(0, hi - nFilters);
            var oct = BuildOctave(mySr, myHop, freqs, alpha, lo, hi);
            // fft_basis *= sqrt(sr / my_sr)
            double g = Math.Sqrt(srE / mySr);
            for (int r = 0; r < oct.Re.Length; r++)
            {
                for (int j = 0; j < oct.Re[r].Length; j++)
                {
                    oct.Re[r][j] *= g;
                    oct.Im[r][j] *= g;
                }
            }

            octaves.Add(oct);
            if (i < nOctaves - 1)
            {
                double fMaxNext = freqs[lo - 1];
                if (myHop % 2 == 0 && fMaxNext <= mySr / 5)
                {
                    myHop /= 2;
                    mySr /= 2.0;
                }
                else
                {
                    throw new NotSupportedException("CQT layout without per-octave downsampling isn't ported.");
                }
            }
        }

        _octaves = octaves.ToArray();
    }

    /// <summary>filters._relative_bandwidth.</summary>
    private static double[] RelativeBandwidth(double[] freqs)
    {
        int n = freqs.Length;
        var logf = freqs.Select(Math.Log2).ToArray();
        var alpha = new double[n];
        for (int k = 0; k < n; k++)
        {
            double bpo = k == 0 ? 1 / (logf[1] - logf[0])
                : k == n - 1 ? 1 / (logf[k] - logf[k - 1])
                : 2 / (logf[k + 1] - logf[k - 1]);
            double r = Math.Pow(2.0, 2 / bpo);
            alpha[k] = (r - 1) / (r + 1);
        }

        return alpha;
    }

    /// <summary>__vqt_filter_fft for bins [lo, hi) at rate sr.</summary>
    private static Octave BuildOctave(double sr, int hop, double[] freqs, double[] alpha, int lo, int hi)
    {
        int rows = hi - lo;
        var lengths = new double[rows];
        var filters = new (double[] Re, double[] Im)[rows];
        double maxLen = 0;
        for (int r = 0; r < rows; r++)
        {
            int k = lo + r;
            double len = (1.0 / alpha[k]) * sr / freqs[k];
            lengths[r] = len;
            maxLen = Math.Max(maxLen, len);
            int a = (int)Math.Floor(-len / 2), b = (int)Math.Floor(len / 2);
            int count = b - a;
            var win = Spectral.HannPeriodic(count);
            var re = new double[count];
            var im = new double[count];
            double l1 = 0;
            for (int j = 0; j < count; j++)
            {
                double ph = (a + j) * 2 * Math.PI * freqs[k] / sr;
                re[j] = Math.Cos(ph) * win[j];
                im[j] = Math.Sin(ph) * win[j];
                l1 += Math.Sqrt(re[j] * re[j] + im[j] * im[j]);
            }

            for (int j = 0; j < count; j++)
            {
                re[j] /= l1;
                im[j] /= l1;
            }

            filters[r] = (re, im);
        }

        int nFft = (int)Math.Pow(2.0, Math.Ceiling(Math.Log2(maxLen)));
        var oct = new Octave
        {
            Sr = sr,
            Hop = hop,
            NFft = nFft,
            FirstBin = lo,
            Idx = new int[rows][],
            Re = new double[rows][],
            Im = new double[rows][],
        };

        int nb = nFft / 2 + 1;
        var bufRe = new double[nFft];
        var bufIm = new double[nFft];
        for (int r = 0; r < rows; r++)
        {
            // pad_center, scale by length / n_fft, full complex FFT, keep n_fft // 2 + 1 bins.
            Array.Clear(bufRe);
            Array.Clear(bufIm);
            var (fr, fi) = filters[r];
            int lpad = (nFft - fr.Length) / 2;
            double s = lengths[r] / nFft;
            for (int j = 0; j < fr.Length; j++)
            {
                bufRe[lpad + j] = fr[j] * s;
                bufIm[lpad + j] = fi[j] * s;
            }

            var specRe = new double[nb];
            var specIm = new double[nb];
            ComplexDftHalf(bufRe, bufIm, specRe, specIm);

            // sparsify_rows(quantile=0.01): drop the smallest entries holding < 1% of the L1 mass.
            var mags = new double[nb];
            double norm = 0;
            for (int f = 0; f < nb; f++)
            {
                mags[f] = Math.Sqrt(specRe[f] * specRe[f] + specIm[f] * specIm[f]);
                norm += mags[f];
            }

            var sorted = (double[])mags.Clone();
            Array.Sort(sorted);
            double cum = 0;
            int thrIdx = 0;
            for (int f = 0; f < nb; f++)
            {
                cum += sorted[f] / norm;
                if (!(cum < 0.01))
                {
                    thrIdx = f;
                    break;
                }
            }

            double thresh = sorted[thrIdx];
            var idx = new List<int>();
            for (int f = 0; f < nb; f++)
            {
                if (mags[f] >= thresh)
                {
                    idx.Add(f);
                }
            }

            oct.Idx[r] = idx.ToArray();
            oct.Re[r] = idx.Select(f => specRe[f]).ToArray();
            oct.Im[r] = idx.Select(f => specIm[f]).ToArray();
        }

        return oct;
    }

    /// <summary>First n/2+1 bins of the forward DFT of a complex sequence (setup only, so O(n^2) is fine).</summary>
    private static void ComplexDftHalf(double[] re, double[] im, double[] outRe, double[] outIm)
    {
        int n = re.Length;
        for (int f = 0; f < outRe.Length; f++)
        {
            double sr = 0, si = 0;
            for (int j = 0; j < n; j++)
            {
                if (re[j] == 0 && im[j] == 0)
                {
                    continue;
                }

                double a = -2 * Math.PI * ((long)f * j % n) / n;
                double c = Math.Cos(a), s = Math.Sin(a);
                sr += re[j] * c - im[j] * s;
                si += re[j] * s + im[j] * c;
            }

            outRe[f] = sr;
            outIm[f] = si;
        }
    }

    /// <summary>MIDI note of each bin: hz_to_midi(fmin) + k.</summary>
    public double[] MidiOfBin()
    {
        double m0 = 12 * (Math.Log2(FMin) - Math.Log2(440.0)) + 69;
        return Enumerable.Range(0, NBins).Select(k => m0 + k).ToArray();
    }

    /// <summary>The per-octave signals: early downsample, then halved per octave (resample scale=True).</summary>
    private double[][] OctaveSignals(double[] y, CancellationToken ct)
    {
        var signals = new double[_octaves.Length][];
        double[] cur = y;
        if (_earlyDownsample > 1)
        {
            cur = Resampler.Resample(cur, _earlyDownsample, 1, ct);
            double g = Math.Sqrt(_earlyDownsample);
            for (int i = 0; i < cur.Length; i++)
            {
                cur[i] *= g;
            }
        }

        for (int o = 0; o < _octaves.Length; o++)
        {
            signals[o] = cur;
            if (o < _octaves.Length - 1)
            {
                cur = Resampler.Resample(cur, 2, 1, ct);
                double g = Math.Sqrt(2.0);
                for (int i = 0; i < cur.Length; i++)
                {
                    cur[i] *= g;
                }
            }
        }

        return signals;
    }

    /// <summary>Number of CQT frames librosa returns for these signals (the shortest octave).</summary>
    private int FrameCount(double[][] signals)
    {
        int frames = int.MaxValue;
        for (int o = 0; o < _octaves.Length; o++)
        {
            frames = Math.Min(frames, 1 + signals[o].Length / _octaves[o].Hop);
        }

        return frames;
    }

    private void Column(double[][] signals, int frame, Span<double> outp, double[] buf, double[] scratch, double[] re, double[] im)
    {
        for (int o = 0; o < _octaves.Length; o++)
        {
            var oct = _octaves[o];
            var y = signals[o];
            int nFft = oct.NFft;
            long start = (long)frame * oct.Hop - nFft / 2;
            for (int j = 0; j < nFft; j++)
            {
                long idx = start + j;
                buf[j] = (ulong)idx < (ulong)y.Length ? y[idx] : 0.0; // window="ones"
            }

            Fft.Get(nFft).RealForward(buf.AsSpan(0, nFft), re, im, scratch);
            for (int r = 0; r < oct.Idx.Length; r++)
            {
                var ix = oct.Idx[r];
                var br = oct.Re[r];
                var bi = oct.Im[r];
                double sr = 0, si = 0;
                for (int j = 0; j < ix.Length; j++)
                {
                    double dr = re[ix[j]], di = im[ix[j]];
                    sr += br[j] * dr - bi[j] * di;
                    si += br[j] * di + bi[j] * dr;
                }

                int k = oct.FirstBin + r;
                outp[k] = Math.Sqrt(sr * sr + si * si) * _scale[k];
            }
        }
    }

    /// <summary>Full |CQT| for testing: [frame][bin].</summary>
    public double[][] Magnitudes(double[] y, CancellationToken ct = default)
    {
        var signals = OctaveSignals(y, ct);
        int frames = FrameCount(signals);
        return ColumnsAt(signals, Enumerable.Range(0, frames).ToArray(), ct);
    }

    private double[][] ColumnsAt(double[][] signals, int[] frames, CancellationToken ct)
    {
        int maxFft = _octaves.Max(o => o.NFft);
        var cols = new double[frames.Length][];
        var po = new ParallelOptions { CancellationToken = ct };
        Parallel.For(0, frames.Length, po,
            () => (Buf: new double[maxFft], Scratch: new double[maxFft], Re: new double[maxFft / 2 + 1], Im: new double[maxFft / 2 + 1]),
            (i, _, b) =>
            {
                var col = new double[NBins];
                Column(signals, frames[i], col, b.Buf, b.Scratch, b.Re, b.Im);
                cols[i] = col;
                return b;
            },
            _ => { });
        return cols;
    }

    /// <summary>
    /// The prototype's pitch heights: pitch_at(cqt, f, midi_of_bin) for each onset frame. Only the
    /// CQT columns those need (frame .. frame + span - 1) are computed.
    /// </summary>
    public double[] PitchesAt(double[] y, IReadOnlyList<int> onsetFrames, int span = 6, int top = 3, CancellationToken ct = default)
        => PitchesFromSpectra(SpectraAt(y, onsetFrames, span, ct), top);

    /// <summary>
    /// The mean |CQT| over frames f .. f + span - 1 for each onset frame (null when there's no
    /// audio there). What sounds right after each note starts: pitch and timbre both come from it.
    /// </summary>
    public double[]?[] SpectraAt(double[] y, IReadOnlyList<int> onsetFrames, int span = 6, CancellationToken ct = default)
    {
        if (onsetFrames.Count == 0)
        {
            return Array.Empty<double[]?>();
        }

        var signals = OctaveSignals(y, ct);
        int nFrames = FrameCount(signals);
        var needed = new SortedSet<int>();
        foreach (int f in onsetFrames)
        {
            for (int t = f; t < Math.Min(nFrames, f + span); t++)
            {
                needed.Add(t);
            }
        }

        var frames = needed.ToArray();
        var cols = ColumnsAt(signals, frames, ct);
        var index = new Dictionary<int, int>(frames.Length);
        for (int i = 0; i < frames.Length; i++)
        {
            index[frames[i]] = i;
        }

        var result = new double[]?[onsetFrames.Count];
        for (int o = 0; o < onsetFrames.Count; o++)
        {
            int f = onsetFrames[o];
            int end = Math.Min(nFrames, f + span);
            if (end <= f)
            {
                continue;
            }

            var spectrum = new double[NBins];
            for (int t = f; t < end; t++)
            {
                var col = cols[index[t]];
                for (int k = 0; k < NBins; k++)
                {
                    spectrum[k] += col[k];
                }
            }

            for (int k = 0; k < NBins; k++)
            {
                spectrum[k] /= end - f;
            }

            result[o] = spectrum;
        }

        return result;
    }

    /// <summary>
    /// Pitch height of each spectrum (NaN when silent). Method 0: magnitude-weighted MIDI note of
    /// the top bins (the original method). Method 1: harmonic sum, the bin whose harmonics (octave, 12th,
    /// two octaves...) together are loudest, so a distorted power chord reads as its root.
    /// Method 2: the lowest bin within half the peak (a riff's root note is usually lowest).
    /// </summary>
    public double[] PitchesFromSpectra(IReadOnlyList<double[]?> spectra, int top = 3, int method = 0)
    {
        if (method != 0)
        {
            return PitchesByRoot(spectra, method);
        }

        var midi = MidiOfBin();
        var result = new double[spectra.Count];
        for (int o = 0; o < spectra.Count; o++)
        {
            var spectrum = spectra[o];
            if (spectrum is null || spectrum.Max() <= 1e-6)
            {
                result[o] = double.NaN;
                continue;
            }

            // idx = np.argsort(spectrum)[-top:], summed in ascending order like numpy.
            var order = Enumerable.Range(0, NBins).OrderBy(k => spectrum[k]).ToArray();
            double num = 0, den = 0;
            for (int j = NBins - top; j < NBins; j++)
            {
                int k = order[j];
                num += midi[k] * spectrum[k];
                den += spectrum[k];
            }

            result[o] = num / den;
        }

        return result;
    }

    private double[] PitchesByRoot(IReadOnlyList<double[]?> spectra, int method)
    {
        var midi = MidiOfBin();
        // Harmonic h of a root lies 12*log2(h) semitones up.
        int[] offsets = { 0, 12, 19, 24, 28, 31 };
        double[] weights = { 1.0, 0.8, 0.6, 0.5, 0.4, 0.35 };
        var result = new double[spectra.Count];
        for (int o = 0; o < spectra.Count; o++)
        {
            var sp = spectra[o];
            double max = sp?.Max() ?? 0;
            if (sp is null || max <= 1e-6)
            {
                result[o] = double.NaN;
                continue;
            }

            int best = 0;
            if (method == 2)
            {
                for (int k = 0; k < NBins; k++)
                {
                    if (sp[k] >= 0.5 * max)
                    {
                        best = k;
                        break;
                    }
                }
            }
            else
            {
                double bestScore = -1;
                for (int k = 0; k < NBins; k++)
                {
                    double score = 0;
                    for (int h = 0; h < offsets.Length && k + offsets[h] < NBins; h++)
                    {
                        score += weights[h] * Math.Sqrt(sp[k + offsets[h]]);
                    }

                    if (score > bestScore)
                    {
                        bestScore = score;
                        best = k;
                    }
                }
            }

            result[o] = midi[best];
        }

        return result;
    }
}
