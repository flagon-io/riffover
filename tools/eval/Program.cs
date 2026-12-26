using System.Globalization;
using System.Text.Json;
using NVorbis;
using Riffover.Charts.Learn;
using Riffover.Eval;

// Usage: dotnet run --project tools/eval -- <songs folder> [--fresh] [--song=name] [--diff=expert] [--detail]
//
// A songs folder holds one folder per song with notes.mid (the hand-made chart) and its audio as
// .ogg files (song.ogg, guitar.ogg, rhythm.ogg... all mixed, the way a player hears it; crowd.ogg left out). The
// analysis (the slow, listening half) is cached next to the binary per song, so changing the
// charting rules and re-running takes seconds. --fresh ignores the cache.

CultureInfo.DefaultThreadCurrentCulture = CultureInfo.InvariantCulture;
CultureInfo.CurrentCulture = CultureInfo.InvariantCulture;

var root = args.FirstOrDefault(a => !a.StartsWith("--"));
if (root is null || !Directory.Exists(root))
{
    Console.Error.WriteLine("usage: eval <songs folder> [--fresh] [--song=name] [--diff=expert] [--detail]");
    return 2;
}

bool fresh = args.Contains("--fresh");
// Analysis settings changed from the command line: analyze fresh, and keep the result out of the
// cache so the next plain run still measures the shipped settings.
bool experiment = false;
// Tuning knobs for experiments: --pct=0.98 --delta=0.07 (onset peak picking). Implies --fresh.
foreach (var a in args)
{
    if (a.StartsWith("--pct=")) { Spectral.NormPercentile = double.Parse(a[6..], CultureInfo.InvariantCulture); fresh = true; experiment = true; }
    // --spec=easy:1:30:0.9:0.26:3 (name:maxLevel:minStrengthPct:minGapBeats:minGapSec:lanes); repeatable.
    if (a.StartsWith("--spec="))
    {
        var f = a[7..].Split(':');
        var spec = new ChartRules.DifficultySpec(f[0], int.Parse(f[1]), double.Parse(f[2], CultureInfo.InvariantCulture),
            double.Parse(f[3], CultureInfo.InvariantCulture), double.Parse(f[4], CultureInfo.InvariantCulture), int.Parse(f[5]));
        ChartRules.Difficulties = ChartRules.Difficulties.Select(d => d.Name == spec.Name ? spec : d).ToArray();
    }

    // --set=Name=value sets a numeric static property of ChartRules (SameRiff, SustainDropDb...); repeatable.
    if (a.StartsWith("--set="))
    {
        var kv = a[6..].Split('=');
        var prop = typeof(ChartRules).GetProperty(kv[0]) ?? typeof(ChartGenerator).GetProperty(kv[0]) ?? typeof(DrumCharter).GetProperty(kv[0])
            ?? throw new ArgumentException($"no ChartRules, ChartGenerator or DrumCharter setting {kv[0]}");
        if (prop.DeclaringType == typeof(ChartGenerator) || prop.Name is nameof(DrumCharter.MinFlatness) or nameof(DrumCharter.SnareDelta)) { fresh = true; experiment = true; } // analysis-time setting
        var num = double.Parse(kv[1], CultureInfo.InvariantCulture);
        prop.SetValue(null, prop.PropertyType == typeof(int) ? (object)(int)num : prop.PropertyType == typeof(bool) ? (object)(num != 0) : num);
    }

    if (a.StartsWith("--delta=")) { Spectral.PeakDelta = double.Parse(a[8..], CultureInfo.InvariantCulture); fresh = true; experiment = true; }
}
bool detail = args.Contains("--detail");
bool pitchDiag = args.Contains("--pitch");
bool stats = args.Contains("--stats");
// --drums also scores the drum part against the hand-made one, where the chart has one (PART DRUMS).
// --bass scores the bass part instead of the guitar's, where the chart has one (PART BASS).
bool bassEval = args.Contains("--bass");
bool drumsEval = args.Contains("--drums");
// --snarediag (with --drums): where the hand-made expert snares went, summed over songs.
bool snareDiag = args.Contains("--snarediag");
var snareWhy = new Dictionary<string, int>();
void SnareDiagnostic(List<RefNote> refDrums, List<ChartJsonNote> ours, IReadOnlyList<DrumHit> hits)
{
    const double w = 0.06;
    foreach (var n in refDrums.Where(n => n.Lane == 1))
    {
        var near = hits.Where(h => Math.Abs(h.T - n.T) <= w).ToList();
        var ourNear = ours.Where(o => Math.Abs(o.T - n.T) <= w).ToList();
        string why = ourNear.Any(o => o.Lane == 1) ? "charted red"
            : near.Any(h => h.Kind == DrumKind.Snare) ? (ourNear.Count > 0 ? $"heard snare, charted lane {string.Join("+", ourNear.Select(o => o.Lane).Distinct().OrderBy(x => x))}" : "heard snare, dropped")
            : near.Count > 0 ? $"heard only {string.Join("+", near.Select(h => h.Kind).Distinct().OrderBy(k => k))}"
            : "heard nothing";
        snareWhy[why] = snareWhy.GetValueOrDefault(why) + 1;
    }
}
string? only = args.FirstOrDefault(a => a.StartsWith("--song="))?[7..];
string? onlyDiff = args.FirstOrDefault(a => a.StartsWith("--diff="))?[7..];
// --stem=guitar analyzes one stem alone (an upper bound: what a perfectly separated part would give).
string? stems = args.FirstOrDefault(a => a.StartsWith("--stem="))?[7..];
// --part=guitar analyzes the full mix with that stem as the separated charted part (tempo from the
// mix, notes from the part): what a perfect source-separation model would give.
string? part = args.FirstOrDefault(a => a.StartsWith("--part="))?[7..];
// --partdir=DIR with --part=NAME reads the part from DIR/<song>/NAME.wav (a separation model's output) instead of the song's stem.
string? partDir = args.FirstOrDefault(a => a.StartsWith("--partdir="))?[10..];
// --drumsfrom=stems hears the drums from the song's own drum stems (drums*.ogg, summed): what a perfectly separated drum
// track would give. --drumsfrom=DIR reads DIR/<song>/drums.wav (a separation model's output). Tempo and the rest still come from the mix.
string? drumsFrom = args.FirstOrDefault(a => a.StartsWith("--drumsfrom="))?[12..];
var JsonOpts = new JsonSerializerOptions { NumberHandling = System.Text.Json.Serialization.JsonNumberHandling.AllowNamedFloatingPointLiterals };
string cacheDir = Path.Combine(AppContext.BaseDirectory, "analysis-cache");
Directory.CreateDirectory(cacheDir);

var songs = Directory.EnumerateFiles(root, "notes.mid", SearchOption.AllDirectories)
    .Select(Path.GetDirectoryName).OfType<string>()
    .Where(d => only is null || Path.GetFileName(d).Contains(only, StringComparison.OrdinalIgnoreCase))
    .OrderBy(d => Path.GetFileName(d), StringComparer.OrdinalIgnoreCase).ToList();

// --shard=1/8: every eighth song, so several runs can fill the cache at the same time.
if (args.FirstOrDefault(a => a.StartsWith("--shard="))?[8..].Split('/') is [var shard, var shards])
{
    songs = songs.Where((_, i) => i % int.Parse(shards, CultureInfo.InvariantCulture) == int.Parse(shard, CultureInfo.InvariantCulture) - 1).ToList();
}

if (args.FirstOrDefault(a => a.StartsWith("--writemix="))?[11..] is { } mixDir)
{
    // Each song's mix (what the player hears), for a separation model to split: DIR/<song>/mix.wav.
    foreach (var dir in songs)
    {
        var oggs = Directory.GetFiles(dir, "*.ogg").Where(f => !Path.GetFileName(f).StartsWith("preview", StringComparison.OrdinalIgnoreCase) && !Path.GetFileName(f).StartsWith("crowd", StringComparison.OrdinalIgnoreCase)).OrderBy(f => f).ToArray();
        try
        {
            var (mono, rate) = Mix(oggs);
            var outDir = Path.Combine(mixDir, Path.GetFileName(dir));
            Directory.CreateDirectory(outDir);
            WavFile.WritePcm16(Path.Combine(outDir, "mix.wav"), mono, rate);
        }
        catch (InvalidDataException err)
        {
            Console.Error.WriteLine($"skipped {Path.GetFileName(dir)}: {err.Message}");
        }
    }

    return 0;
}

if (args.Contains("--pitchlab"))
{
    // Pitch readers against the hand-made expert lanes; --stem=guitar reads the guitar alone.
    var tallies = PitchLab.Readers.Select(_ => new PitchLab.Tally()).ToArray();
    foreach (var dir in songs)
    {
        var reference = Midi.Read(Path.Combine(dir, "notes.mid"));
        if (!reference.Difficulties.TryGetValue("expert", out var ex)) continue;
        var oggs = Directory.GetFiles(dir, "*.ogg").Where(f => !Path.GetFileName(f).StartsWith("preview", StringComparison.OrdinalIgnoreCase) && !Path.GetFileName(f).StartsWith("crowd", StringComparison.OrdinalIgnoreCase))
            .Where(f => stems is null || Path.GetFileNameWithoutExtension(f).Equals(stems, StringComparison.OrdinalIgnoreCase)).OrderBy(f => f).ToArray();
        var (mono, rate) = Mix(oggs);
        var (onsets, spectra, midi) = PitchLab.Spectra(Resampler.Resample(mono, rate, ChartGenerator.SampleRate));
        var one = PitchLab.Readers.Select(_ => new PitchLab.Tally()).ToArray();
        PitchLab.Score(ex, onsets, spectra, midi, one);
        PitchLab.Score(ex, onsets, spectra, midi, tallies);
        Console.WriteLine($"   {Path.GetFileName(dir),-24} agree: {string.Join(" ", one.Select(t => t.Agree.ToString("0.00")))}");
    }

    PitchLab.Print(tallies);
    return 0;
}

var all = new List<Score>();
var against = new List<(string Diff, double Share)>();
var drumScores = new List<DrumScore>();
foreach (var dir in songs)
{
    string name = Path.GetFileName(dir);
    Midi.Chart reference;
    LearnAnalysis analysis;
    try
    {
        reference = Midi.Read(Path.Combine(dir, "notes.mid"));
        analysis = LoadOrAnalyze(dir, name);
        if (drumsFrom is not null)
        {
            analysis = WithDrumsFrom(analysis, dir, name, drumsFrom);
        }
    }
    catch (Exception err) when (err is InvalidDataException or IOException)
    {
        Console.Error.WriteLine($"skipped {name}: {err.Message}"); // stems at different sample rates, a broken file
        continue;
    }

    var chart = ChartGenerator.BuildChart(analysis, name, "", analysis.Duration, 0);

    if (stats)
    {
        RefStats(name, reference, chart);
    }

    if (pitchDiag && reference.Difficulties.TryGetValue("expert", out var ex))
    {
        PitchDiagnostic(ex, analysis);
    }

    Console.WriteLine();
    Console.WriteLine($"== {name}  ({analysis.Onsets.Length} onsets, {analysis.Onsets.Length / analysis.Duration:0.0}/s; ref {reference.Bpm:0.0} BPM, ours {chart.Bpm:0.0} BPM{BpmNote(reference.Bpm, chart.Bpm)})");
    Console.WriteLine($"   {"diff",-7}{"ref",6}{"ours",6}{"dens",6}{"P",6}{"R",6}{"F1",6}{"F1*",6}{"off ms",8}{"lane",6}{"contour",8}{"chord r/o",11}{"sus r/o",9}{"same r/o",10}{"riff r/o",10}");
    foreach (var (diff, _) in Midi.Difficulties)
    {
        if (onlyDiff is not null && diff != onlyDiff)
        {
            continue;
        }

        if (!(bassEval ? reference.Bass : reference.Difficulties).TryGetValue(diff, out var refNotes))
        {
            continue;
        }

        var ours = (bassEval ? chart.Bass : chart.Difficulties).TryGetValue(diff, out var o) ? o : new List<ChartJsonNote>();
        var s = Score.Compute(name, diff, refNotes, ours, 60 / reference.Bpm);
        all.Add(s);
        against.Add((diff, Against(ours, analysis)));
        Console.WriteLine($"   {diff,-7}{s.RefCount,6}{s.OurCount,6}{s.Density,6:0.00}{s.Precision,6:0.00}{s.Recall,6:0.00}{s.F1,6:0.00}{s.F1Loose,6:0.00}{s.MedianOffsetMs,8:0}{s.LaneExact,6:0.00}{s.Contour,8:0.00}{s.RefChords,6:0.00}/{s.OurChords,-4:0.00}{s.RefSustain,5:0.00}/{s.OurSustain,-4:0.00}{s.RefSame,5:0.00}/{s.OurSame,-4:0.00}{s.RefRiff,5:0.00}/{s.OurRiff,-4:0.00}");
        if (detail)
        {
            PrintDetail(refNotes, ours);
        }
    }

    if (drumsEval && reference.Drums.Count > 0)
    {
        Console.WriteLine($"   {"drums",-7}{"ref",6}{"ours",6}{"dens",6}{"P",6}{"R",6}{"F1",6}{"off ms",8}{"kick",6}{"snare",7}{"pads",6}{"kick r/o",10}");
        foreach (var (diff, _) in Midi.Difficulties)
        {
            if ((onlyDiff is not null && diff != onlyDiff) || !reference.Drums.TryGetValue(diff, out var refDrums))
            {
                continue;
            }

            var ourDrums = chart.Drums.TryGetValue(diff, out var od) ? od : new List<ChartJsonNote>();
            var d = DrumScore.Compute(diff, refDrums, ourDrums);
            drumScores.Add(d);
            if (snareDiag && diff == "expert")
            {
                SnareDiagnostic(refDrums, ourDrums, analysis.DrumHits);
            }
            Console.WriteLine($"   {diff,-7}{d.RefCount,6}{d.OurCount,6}{d.Density,6:0.00}{d.Precision,6:0.00}{d.Recall,6:0.00}{d.F1,6:0.00}{d.MedianOffsetMs,8:0}{d.KickF1,6:0.00}{d.SnareF1,7:0.00}{d.PadF1,6:0.00}{d.RefKick,5:0.00}/{d.OurKick,-4:0.00}");
        }
    }
}

if (snareWhy.Count > 0)
{
    var total = snareWhy.Values.Sum();
    Console.WriteLine();
    Console.WriteLine($"== Hand-made expert snares ({total}): what we did with each");
    foreach (var (why, n) in snareWhy.OrderByDescending(kv => kv.Value).Take(14))
    {
        Console.WriteLine($"   {n,7} {(double)n / total,6:P1}  {why}");
    }
}

if (drumScores.Count > 0)
{
    Console.WriteLine();
    Console.WriteLine($"== Drums, mean over {drumScores.Select(d => d.Difficulty).Count() / Math.Max(1, drumScores.Select(d => d.Difficulty).Distinct().Count())} songs");
    foreach (var g in drumScores.GroupBy(d => d.Difficulty))
    {
        Console.WriteLine($"   {g.Key,-7} dens {g.Average(d => d.Density):0.00}  P {g.Average(d => d.Precision):0.00}  R {g.Average(d => d.Recall):0.00}  F1 {g.Average(d => d.F1):0.00}  off {g.Average(d => d.MedianOffsetMs):0} ms  kick F1 {g.Average(d => d.KickF1):0.00}  snare F1 {g.Average(d => d.SnareF1):0.00} (P {g.Average(d => d.SnareP):0.00} R {g.Average(d => d.SnareR):0.00}, share {g.Average(d => d.RefSnare):0.00}/{g.Average(d => d.OurSnare):0.00})  pads F1 {g.Average(d => d.PadF1):0.00}  kick share {g.Average(d => d.RefKick):0.00}/{g.Average(d => d.OurKick):0.00}");
    }

    Console.WriteLine($"   overall drum F1 {drumScores.Average(d => d.F1):0.000}  kick {drumScores.Average(d => d.KickF1):0.000}  snare {drumScores.Average(d => d.SnareF1):0.000}");
    Console.WriteLine("   F1: hits (a moment with any drum) within ±60 ms. kick/snare: F1 of just the kick or the snare (red). pads: F1 of hits on any pad (not the kick). kick share: share of hits with a kick, ref/ours.");
}

if (all.Count > 0)
{
    Console.WriteLine();
    Console.WriteLine("== Mean over songs");
    foreach (var g in all.GroupBy(s => s.Difficulty))
    {
        Console.WriteLine($"   {g.Key,-7} dens {g.Average(s => s.Density):0.00}  P {g.Average(s => s.Precision):0.00}  R {g.Average(s => s.Recall):0.00}  F1 {g.Average(s => s.F1):0.00}  F1* {g.Average(s => s.F1Loose):0.00}  contour {g.Average(s => s.Contour):0.00}  moves {g.Average(s => s.MoveAgree):0.00}  lane {g.Average(s => s.LaneExact):0.00}  sus {g.Average(s => s.RefSustain):0.00}/{g.Average(s => s.OurSustain):0.00}  chord {g.Average(s => s.RefChords):0.00}/{g.Average(s => s.OurChords):0.00}  same {g.Average(s => s.RefSame):0.00}/{g.Average(s => s.OurSame):0.00}  riff {g.Average(s => s.RefRiff):0.00}/{g.Average(s => s.OurRiff):0.00}  against {against.Where(a => a.Diff == g.Key).Average(a => a.Share):0.00}  holdF1 {g.Average(s => s.HoldF1):0.00}");
    }

    Console.WriteLine($"   overall F1 {all.Average(s => s.F1):0.000}  F1* {all.Average(s => s.F1Loose):0.000}  contour {all.Average(s => s.Contour):0.000}  moves {all.Average(s => s.MoveAgree):0.000}  same {all.Average(s => s.OurSame):0.00} (ref {all.Average(s => s.RefSame):0.00})");
    Console.WriteLine();
    Console.WriteLine("   P/R/F1: notes within ±60 ms of a reference note. F1*: within ±120 ms. dens: ours/ref note count.");
    Console.WriteLine("   off: median (ours - ref) of matched notes. lane: same lane. contour: matched consecutive pairs moving the same way (up/down/same). moves: of those where both charts move, the share moving the same way (0.5 is chance).");
    Console.WriteLine("   holdF1: on matched notes, F1 of holding (over 0.2 s) the notes the hand-made chart holds.");
    Console.WriteLine("   against: our consecutive notes whose lanes move opposite to the pitch we heard (ours only; a riff going up should go up the frets).");
    Console.WriteLine("   sus/chord/same/riff are ref/ours. same: consecutive notes on the same lane. riff: when an 8-note rhythm repeats one heard before, the share whose frets repeat too.");
}

return 0;

LearnAnalysis WithDrumsFrom(LearnAnalysis a, string dir, string name, string from)
{
    float[] drums;
    int rate;
    if (from == "stems")
    {
        var files = Directory.GetFiles(dir, "drums*.ogg").OrderBy(f => f).ToArray();
        if (files.Length == 0) throw new IOException($"no drum stems in {name}");
        (drums, rate) = Mix(files);
    }
    else
    {
        var sep = Path.Combine(from, name, "drums.wav");
        if (!File.Exists(sep)) throw new IOException($"no {sep}");
        (drums, rate) = WavFile.ReadMono(sep);
    }

    var y = Resampler.Resample(drums, rate, ChartGenerator.SampleRate);
    var c = CachedAnalysis.From(a);
    c.DrumHits = DrumCharter.Detect(y, ChartGenerator.SampleRate).ToList();
    return c.ToAnalysis();
}

LearnAnalysis LoadOrAnalyze(string dir, string name)
{
    var oggs = Directory.GetFiles(dir, "*.ogg").Where(f => !Path.GetFileName(f).StartsWith("preview", StringComparison.OrdinalIgnoreCase) && !Path.GetFileName(f).StartsWith("crowd", StringComparison.OrdinalIgnoreCase))
        .Where(f => stems is null || Path.GetFileNameWithoutExtension(f).Equals(stems, StringComparison.OrdinalIgnoreCase)).OrderBy(f => f).ToArray();
    long stamp = oggs.Sum(f => new FileInfo(f).Length);
    string cache = Path.Combine(cacheDir, $"{string.Concat(name.Split(Path.GetInvalidFileNameChars()))}-{stems ?? "mix"}{(part is null ? "" : "+" + part)}{(partDir is null ? "" : "@" + Path.GetFileName(Path.TrimEndingDirectorySeparator(partDir)))}-{stamp}.json");
    if (!fresh && File.Exists(cache))
    {
        var c = JsonSerializer.Deserialize<CachedAnalysis>(File.ReadAllText(cache), JsonOpts)!;
        return c.ToAnalysis();
    }

    Console.Error.Write($"analyzing {name} ({string.Join(" + ", oggs.Select(Path.GetFileName))}{(part is null ? "" : $", part {part}")})... ");
    var started = DateTime.UtcNow;
    var (mono, rate) = Mix(oggs);
    var partFile = part is null || partDir is not null ? null : oggs.FirstOrDefault(f => Path.GetFileNameWithoutExtension(f).Equals(part, StringComparison.OrdinalIgnoreCase));
    LearnAnalysis a;
    if (partDir is not null && part is not null)
    {
        var sep = Path.Combine(partDir, name, part + ".wav");
        if (!File.Exists(sep)) throw new IOException($"no {sep}");
        var (sepMono, sepRate) = WavFile.ReadMono(sep);
        var resampled = sepRate == rate ? sepMono : Array.ConvertAll(Resampler.Resample(sepMono, sepRate, rate), x => (float)x);
        a = ChartGenerator.Analyze(mono, resampled.AsSpan(0, Math.Min(resampled.Length, mono.Length)), rate);
    }
    else if (partFile is null)
    {
        a = ChartGenerator.Analyze(mono, rate);
    }
    else
    {
        var (partMono, partRate) = Mix(new[] { partFile });
        if (partRate != rate) throw new InvalidDataException($"{partFile}: {partRate} Hz, mix is {rate} Hz");
        a = ChartGenerator.Analyze(mono, partMono, rate);
    }
    Console.Error.WriteLine($"{(DateTime.UtcNow - started).TotalSeconds:0.0}s");
    if (!experiment)
    {
        File.WriteAllText(cache, JsonSerializer.Serialize(CachedAnalysis.From(a), JsonOpts));
    }
    return a;
}

static (float[] Mono, int Rate) Mix(string[] files)
{
    float[]? mix = null;
    int rate = 0;
    foreach (var f in files)
    {
        using var r = new VorbisReader(f);
        if (rate == 0)
        {
            rate = r.SampleRate;
        }
        else if (r.SampleRate != rate)
        {
            throw new InvalidDataException($"{f}: {r.SampleRate} Hz, expected {rate} Hz like the other stems");
        }

        int ch = r.Channels;
        var buf = new float[rate * ch];
        var mono = new List<float>((int)Math.Min(int.MaxValue, r.TotalSamples));
        int n;
        while ((n = r.ReadSamples(buf, 0, buf.Length)) > 0)
        {
            for (int i = 0; i + ch <= n; i += ch)
            {
                float s = 0;
                for (int c = 0; c < ch; c++)
                {
                    s += buf[i + c];
                }

                mono.Add(s / ch);
            }
        }

        if (mix is null)
        {
            mix = mono.ToArray();
        }
        else
        {
            if (mono.Count > mix.Length)
            {
                Array.Resize(ref mix, mono.Count);
            }

            for (int i = 0; i < mono.Count; i++)
            {
                mix[i] += mono[i];
            }
        }
    }

    if (mix is null)
    {
        throw new InvalidDataException("no audio");
    }

    float peak = mix.Length == 0 ? 0 : mix.Max(MathF.Abs);
    if (peak > 1)
    {
        for (int i = 0; i < mix.Length; i++)
        {
            mix[i] /= peak;
        }
    }

    return (mix, rate);
}

// Of our consecutive notes (chords as their lowest lane) where both the lane and the analysis'
// pitch move, the share moving opposite ways: notes going down the frets while the riff goes up.
static double Against(List<ChartJsonNote> ours, LearnAnalysis a)
{
    var on = a.Onsets;
    double PitchAt(double t)
    {
        t += ChartRules.OnsetLatency;
        int j = Array.BinarySearch(on, t);
        if (j < 0) j = ~j;
        int best = -1; double bd = 0.08;
        foreach (int k in new[] { j - 1, j })
        {
            if (k >= 0 && k < on.Length && Math.Abs(on[k] - t) <= bd) { best = k; bd = Math.Abs(on[k] - t); }
        }
        return best < 0 ? double.NaN : a.Pitches[best];
    }
    var ev = ours.GroupBy(n => Math.Round(n.T * 100)).Select(g => (T: g.First().T, Lane: g.Min(n => n.Lane))).OrderBy(e => e.T).ToList();
    int moved = 0, wrong = 0;
    for (int i = 1; i < ev.Count; i++)
    {
        double p0 = PitchAt(ev[i - 1].T), p1 = PitchAt(ev[i].T);
        int dl = Math.Sign(ev[i].Lane - ev[i - 1].Lane);
        if (dl == 0 || double.IsNaN(p0) || double.IsNaN(p1) || Math.Abs(p1 - p0) < 0.5) continue;
        moved++;
        if (Math.Sign(p1 - p0) != dl) wrong++;
    }
    return moved == 0 ? 0 : (double)wrong / moved;
}

static string BpmNote(double reference, double ours)
{
    if (Math.Abs(ours - reference) / reference < 0.03)
    {
        return "";
    }

    foreach (var (k, label) in new[] { (2.0, "x2"), (0.5, "x1/2"), (1.5, "x3/2"), (2.0 / 3, "x2/3") })
    {
        if (Math.Abs(ours - reference * k) / (reference * k) < 0.03)
        {
            return $", {label} of ref";
        }
    }

    return ", off";
}

// Spacing of notes in beats (from the reference tempo), reference vs ours, and sustain share.
static void RefStats(string name, Midi.Chart reference, ChartJson chart)
{
    double beat = 60 / reference.Bpm;
    string Hist(IEnumerable<double> ts)
    {
        var t = ts.Distinct().OrderBy(x => x).ToArray();
        var gaps = t.Zip(t.Skip(1), (a, b) => (b - a) / beat).ToArray();
        if (gaps.Length == 0) return "-";
        double Share(double lo, double hi) => gaps.Count(g => g >= lo && g < hi) / (double)gaps.Length;
        double span = t[^1] - t[0];
        return $"nps {t.Length / span,4:0.0}  1/4:{Share(0, .37),4:0.00} 1/2:{Share(.37, .75),4:0.00} 1:{Share(.75, 1.5),4:0.00} 2:{Share(1.5, 3),4:0.00} 4+:{Share(3, 1e9),4:0.00}";
    }
    Console.WriteLine($"   stats {name}");
    foreach (var (d, _) in Midi.Difficulties)
    {
        if (!reference.Difficulties.TryGetValue(d, out var r)) continue;
        var o = chart.Difficulties.TryGetValue(d, out var oo) ? oo : new();
        Console.WriteLine($"     {d,-7} ref  {Hist(r.Select(n => Math.Round(n.T, 2)))}  sus {r.Count(n => n.Len > beat * 0.9) / (double)r.Count:0.00} lanes {string.Join("", Enumerable.Range(0, 5).Select(l => r.Count(n => n.Lane == l) * 9 / Math.Max(1, r.Count)))}");
        Console.WriteLine($"     {"",-7} ours {Hist(o.Select(n => Math.Round(n.T, 2)))}  sus {o.Count(n => n.Len > beat * 0.9) / (double)Math.Max(1, o.Count):0.00} lanes {string.Join("", Enumerable.Range(0, 5).Select(l => o.Count(n => n.Lane == l) * 9 / Math.Max(1, o.Count)))}");
    }
}

// Does the analysis' pitch move with the hand-made chart's lanes? For each reference note, take the
// pitch of the nearest onset (within 60 ms); then for consecutive reference notes that change lane,
// check whether that pitch moves the same direction. 0.5 = no information.
static void PitchDiagnostic(List<RefNote> refNotes, LearnAnalysis a)
{
    var on = a.Onsets;
    double? PitchAt(double t)
    {
        int j = Array.BinarySearch(on, t);
        if (j < 0) j = ~j;
        int best = -1; double bd = 0.06;
        foreach (int k in new[] { j - 1, j })
        {
            if (k >= 0 && k < on.Length && Math.Abs(on[k] - t) <= bd && !double.IsNaN(a.Pitches[k])) { best = k; bd = Math.Abs(on[k] - t); }
        }
        return best < 0 ? null : a.Pitches[best];
    }
    var singles = refNotes.GroupBy(n => Math.Round(n.T * 100)).Select(g => g.OrderBy(n => n.Lane).First()).ToList();
    int agree = 0, total = 0, havePitch = 0;
    // conf[ref direction + 1, pitch direction + 1] over every consecutive pair that has a pitch at both ends.
    var conf = new int[3, 3];
    for (int i = 1; i < singles.Count; i++)
    {
        var p0 = PitchAt(singles[i - 1].T); var p1 = PitchAt(singles[i].T);
        if (p1 is not null) havePitch++;
        int dl = Math.Sign(singles[i].Lane - singles[i - 1].Lane);
        if (p0 is null || p1 is null) continue;
        int dp = Math.Abs(p1.Value - p0.Value) < 0.5 ? 0 : Math.Sign(p1.Value - p0.Value);
        conf[dl + 1, dp + 1]++;
        if (dl == 0 || dp == 0) continue;
        total++;
        if (dp == dl) agree++;
    }
    int all3 = 0, diag = 0;
    for (int x = 0; x < 3; x++) for (int z = 0; z < 3; z++) { all3 += conf[x, z]; if (x == z) diag += conf[x, z]; }
    string Row(int x) => $"{conf[x, 0],4}{conf[x, 1],5}{conf[x, 2],5}";
    Console.WriteLine($"   pitch diag: {havePitch}/{singles.Count} ref notes have a pitched onset; direction agrees {agree}/{total} = {(total == 0 ? 0 : (double)agree / total):0.00}; up/same/down agree {diag}/{all3} = {(all3 == 0 ? 0 : (double)diag / all3):0.00}");
    Console.WriteLine($"     ref down: {Row(0)}   ref same: {Row(1)}   ref up: {Row(2)}   (pitch down/same/up)");
}

static void PrintDetail(List<RefNote> refNotes, List<ChartJsonNote> ours)
{
    // A timeline of the first 40 seconds: reference vs ours, lanes as GRYBO.
    const string L = "GRYBO";
    var events = refNotes.Where(n => n.T < 40).Select(n => (n.T, Who: "ref ", n.Lane, n.Len))
        .Concat(ours.Where(n => n.T < 40).Select(n => (n.T, Who: "ours", n.Lane, n.Len)))
        .OrderBy(e => e.T).ThenBy(e => e.Who);
    foreach (var e in events)
    {
        Console.WriteLine($"      {e.T,8:0.000}  {e.Who}  {(e.Who == "ref " ? "" : "            ")}{L[e.Lane]}{(e.Len > 0.05 ? $" ~{e.Len:0.00}" : "")}");
    }
}

/// <summary>How a generated chart compares to the hand-made one for one difficulty.</summary>
sealed record Score(
    string Song, string Difficulty, int RefCount, int OurCount, double Density,
    double Precision, double Recall, double F1, double F1Loose, double MedianOffsetMs,
    double LaneExact, double Contour, double RefChords, double OurChords, double RefSustain, double OurSustain,
    double RefSame, double OurSame, double RefRiff, double OurRiff, double HoldF1, double MoveAgree)
{
    public const double Window = 0.060;

    public static Score Compute(string song, string diff, List<RefNote> refAll, List<ChartJsonNote> oursAll, double beat)
    {
        // Compare chords as one event each (the time a strum happens), carrying their lowest lane.
        var r = Events(refAll.Select(n => (n.T, n.Lane, n.Len)));
        var o = Events(oursAll.Select(n => (n.T, n.Lane, n.Len)));
        var matches = Match(r, o, Window);
        var loose = Match(r, o, Window * 2);
        double p = o.Count == 0 ? 0 : (double)matches.Count / o.Count;
        double rc = r.Count == 0 ? 0 : (double)matches.Count / r.Count;
        double pl = o.Count == 0 ? 0 : (double)loose.Count / o.Count;
        double rl = r.Count == 0 ? 0 : (double)loose.Count / r.Count;
        var offsets = matches.Select(m => (o[m.O].T - r[m.R].T) * 1000).OrderBy(x => x).ToList();
        double lane = matches.Count == 0 ? 0 : matches.Count(m => o[m.O].Lane == r[m.R].Lane) / (double)matches.Count;

        // Contour: for consecutive matched pairs, does ours move the same direction as the reference?
        int same = 0, pairs = 0, moves = 0, movesAgree = 0;
        for (int k = 1; k < matches.Count; k++)
        {
            var (r0, o0) = (r[matches[k - 1].R], o[matches[k - 1].O]);
            var (r1, o1) = (r[matches[k].R], o[matches[k].O]);
            pairs++;
            if (r1.Lane != r0.Lane && o1.Lane != o0.Lane)
            {
                moves++;
                if (Math.Sign(r1.Lane - r0.Lane) == Math.Sign(o1.Lane - o0.Lane)) movesAgree++;
            }

            if (Math.Sign(r1.Lane - r0.Lane) == Math.Sign(o1.Lane - o0.Lane))
            {
                same++;
            }
        }

        return new Score(song, diff, r.Count, o.Count, r.Count == 0 ? 0 : (double)o.Count / r.Count,
            p, rc, F(p, rc), F(pl, rl), offsets.Count == 0 ? 0 : offsets[offsets.Count / 2],
            lane, pairs == 0 ? 0 : (double)same / pairs,
            r.Count == 0 ? 0 : r.Average(e => e.Size > 1 ? 1.0 : 0),
            o.Count == 0 ? 0 : o.Average(e => e.Size > 1 ? 1.0 : 0),
            r.Count == 0 ? 0 : r.Average(e => e.Len > 0.2 ? 1.0 : 0),
            o.Count == 0 ? 0 : o.Average(e => e.Len > 0.2 ? 1.0 : 0),
            Same(r), Same(o), Riff(r, beat), Riff(o, beat), HoldAgreement(r, o, matches), moves == 0 ? 0 : (double)movesAgree / moves);
    }

    /// <summary>F1 of "held" (over 0.2 s) on matched notes: do we hold the notes the hand-made chart holds?</summary>
    static double HoldAgreement(List<Ev> r, List<Ev> o, List<(int R, int O)> matches)
    {
        int both = matches.Count(m => r[m.R].Len > 0.2 && o[m.O].Len > 0.2);
        int refHeld = matches.Count(m => r[m.R].Len > 0.2), ourHeld = matches.Count(m => o[m.O].Len > 0.2);
        return refHeld + ourHeld == 0 ? 0 : 2.0 * both / (refHeld + ourHeld);
    }

    static double Same(List<Ev> e) => e.Count < 2 ? 0 : Enumerable.Range(1, e.Count - 1).Count(i => e[i].Lane == e[i - 1].Lane) / (double)(e.Count - 1);

    /// <summary>
    /// Pattern consistency. For every run of 8 notes whose rhythm (gaps in 16ths) matches a run
    /// heard earlier, do the frets match one of those earlier runs too? Hand-made charts play a
    /// repeated riff the same way; a lane picker that ignores repetition scores near 0.
    /// </summary>
    static double Riff(List<Ev> e, double beat, int len = 8)
    {
        var seen = new Dictionary<string, HashSet<string>>();
        int repeats = 0, same = 0;
        for (int i = 0; i + len <= e.Count; i++)
        {
            var rhythm = string.Join(",", Enumerable.Range(i + 1, len - 1).Select(k => Math.Round((e[k].T - e[k - 1].T) / beat * 4)));
            var frets = string.Join("", Enumerable.Range(i, len).Select(k => e[k].Lane * 10 + e[k].Size));
            if (seen.TryGetValue(rhythm, out var set))
            {
                repeats++;
                if (set.Contains(frets)) same++;
                set.Add(frets);
            }
            else
            {
                seen[rhythm] = new HashSet<string> { frets };
            }
        }

        return repeats == 0 ? 0 : (double)same / repeats;
    }

    static double F(double p, double r) => p + r == 0 ? 0 : 2 * p * r / (p + r);

    readonly record struct Ev(double T, int Lane, int Size, double Len);

    static List<Ev> Events(IEnumerable<(double T, int Lane, double Len)> notes)
    {
        var list = new List<Ev>();
        foreach (var g in notes.OrderBy(n => n.T).GroupBy(n => Math.Round(n.T * 100)))
        {
            list.Add(new Ev(g.First().T, g.Min(n => n.Lane), g.Count(), g.Max(n => n.Len)));
        }

        return list;
    }

    /// <summary>Greedy one-to-one matching by closest time within the window.</summary>
    static List<(int R, int O)> Match(List<Ev> r, List<Ev> o, double window)
    {
        var cands = new List<(double D, int R, int O)>();
        int j0 = 0;
        for (int i = 0; i < r.Count; i++)
        {
            while (j0 < o.Count && o[j0].T < r[i].T - window)
            {
                j0++;
            }

            for (int j = j0; j < o.Count && o[j].T <= r[i].T + window; j++)
            {
                cands.Add((Math.Abs(o[j].T - r[i].T), i, j));
            }
        }

        var usedR = new HashSet<int>();
        var usedO = new HashSet<int>();
        var result = new List<(int R, int O)>();
        foreach (var c in cands.OrderBy(c => c.D))
        {
            if (usedR.Add(c.R))
            {
                if (usedO.Add(c.O))
                {
                    result.Add((c.R, c.O));
                }
                else
                {
                    usedR.Remove(c.R);
                }
            }
        }

        result.Sort((a, b) => a.R.CompareTo(b.R));
        return result;
    }
}

/// <summary>The analysis, as stored in the cache.</summary>
sealed class CachedAnalysis
{
    public double Duration { get; set; }
    public double Bpm { get; set; }
    public double[] Beats { get; set; } = [];
    public double[] Onsets { get; set; } = [];
    public double[] Strengths { get; set; } = [];
    public double[] Pitches { get; set; } = [];
    public double[] Envelope { get; set; } = [];
    public double EnvelopeRate { get; set; }
    public List<DrumHit> DrumHits { get; set; } = [];
    public BassLine Bass { get; set; } = BassLine.None;
    public double[][] Chroma { get; set; } = [];
    public double[] Sustain { get; set; } = [];

    public static CachedAnalysis From(LearnAnalysis a) => new()
    {
        Duration = a.Duration, Bpm = a.Bpm, Beats = a.Beats, Onsets = a.Onsets, Strengths = a.Strengths,
        Pitches = a.Pitches, Envelope = a.Envelope, EnvelopeRate = a.EnvelopeRate, DrumHits = a.DrumHits.ToList(), Bass = a.Bass,
        Chroma = a.Chroma, Sustain = a.Sustain,
    };

    public LearnAnalysis ToAnalysis() => new()
    {
        Duration = Duration, Bpm = Bpm, Beats = Beats, Onsets = Onsets, Strengths = Strengths,
        Pitches = Pitches, Envelope = Envelope, EnvelopeRate = EnvelopeRate, DrumHits = DrumHits, Bass = Bass,
        Chroma = Chroma, Sustain = Sustain,
    };
}

/// <summary>How a drum part compares with the hand-made one: when the hits land, and whether kick and snare are where they belong.</summary>
sealed record DrumScore(string Difficulty, int RefCount, int OurCount, double Precision, double Recall, double MedianOffsetMs,
    double KickF1, double SnareF1, double PadF1, double RefKick, double OurKick, double SnareP = 0, double SnareR = 0, double RefSnare = 0, double OurSnare = 0)
{
    public const double Window = 0.06;

    public double Density => RefCount == 0 ? 0 : (double)OurCount / RefCount;

    public double F1 => Precision + Recall == 0 ? 0 : 2 * Precision * Recall / (Precision + Recall);

    public static DrumScore Compute(string diff, List<RefNote> reference, List<ChartJsonNote> ours)
    {
        // A hit is a moment: notes struck together (kick and cymbal, say) are one.
        static List<double> Moments(IEnumerable<double> times) => times.OrderBy(t => t).Aggregate(new List<double>(), (l, t) =>
        {
            if (l.Count == 0 || t - l[^1] > 0.005) l.Add(t);
            return l;
        });

        var refAll = Moments(reference.Select(n => n.T));
        var ourAll = Moments(ours.Select(n => n.T));
        var (p, r, offsets) = Match(refAll, ourAll);
        var kick = Fscore(Moments(reference.Where(n => n.Lane == 0).Select(n => n.T)), Moments(ours.Where(n => n.Lane == 0).Select(n => n.T)));
        var refSnares = Moments(reference.Where(n => n.Lane == 1).Select(n => n.T));
        var ourSnares = Moments(ours.Where(n => n.Lane == 1).Select(n => n.T));
        var snare = Fscore(refSnares, ourSnares);
        var (sp, sr, _) = Match(refSnares, ourSnares);
        var pads = Fscore(Moments(reference.Where(n => n.Lane > 0).Select(n => n.T)), Moments(ours.Where(n => n.Lane > 0).Select(n => n.T)));
        double KickShare(IEnumerable<double> kicks, List<double> all) => all.Count == 0 ? 0 : (double)Moments(kicks).Count / all.Count;
        offsets.Sort();
        return new DrumScore(diff, refAll.Count, ourAll.Count, p, r, offsets.Count == 0 ? 0 : offsets[offsets.Count / 2] * 1000,
            kick, snare, pads, KickShare(reference.Where(n => n.Lane == 0).Select(n => n.T), refAll), KickShare(ours.Where(n => n.Lane == 0).Select(n => n.T), ourAll),
            sp, sr, refAll.Count == 0 ? 0 : (double)refSnares.Count / refAll.Count, ourAll.Count == 0 ? 0 : (double)ourSnares.Count / ourAll.Count);
    }

    private static double Fscore(List<double> reference, List<double> ours)
    {
        var (p, r, _) = Match(reference, ours);
        return p + r == 0 ? 0 : 2 * p * r / (p + r);
    }

    /// <summary>Greedy one-to-one matching in time order within the window: precision, recall and the matched offsets (ours minus ref).</summary>
    private static (double P, double R, List<double> Offsets) Match(List<double> reference, List<double> ours)
    {
        var offsets = new List<double>();
        int i = 0, matched = 0;
        foreach (var t in ours)
        {
            while (i < reference.Count && reference[i] < t - Window) i++;
            if (i < reference.Count && Math.Abs(reference[i] - t) <= Window)
            {
                offsets.Add(t - reference[i]);
                matched++;
                i++;
            }
        }

        return (ours.Count == 0 ? 0 : (double)matched / ours.Count, reference.Count == 0 ? 0 : (double)matched / reference.Count, offsets);
    }
}
