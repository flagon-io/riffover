using System;
using System.Collections.Generic;
using System.Linq;

namespace Riffover.Charts;

/// <summary>One lesson of the tutorial: a named stretch of its song.</summary>
public sealed record TutorialLesson(string Id, double Start, double End);

/// <summary>
/// The tutorial's own song: its chart (guitar, or drums) and its audio, both written here in code, so learning to play
/// needs no download, no music app and nobody's license. One recording holds everything: a few bars for each lesson, then
/// a short song that uses all of it. The part being taught is a stem of its own, so a miss drops it like any other song.
/// The same every time. No Godot here: unit tested.
/// </summary>
public sealed class TutorialSong
{
    public const string Title = "Soundcheck";
    public const string Artist = "Riffover";
    public const int SampleRate = 32000;

    public const string FirstNotes = "first", LongNotes = "long", Chords = "chords", HammerOns = "hammer", Kick = "kick", TwoHands = "both", Surge = "surge", Song = "song";

    private const double Bpm = 100, Slot = 60 / Bpm / 2, Bar = Slot * 8;

    private const string Rest = ". . . . . . . .";

    /// <summary>
    /// The notes, a bar between each |, eighth notes in a bar: a letter per fret (G R Y) or drum (K kick, R red, Y yellow,
    /// B blue, G green), two together for a chord, ^ for a hammer-on, - to hold the note before, . for nothing.
    /// </summary>
    private static readonly (string Id, string Notes, int[] Surge, int[] Fills)[] GuitarScore =
    {
        (FirstNotes, "G . . . G . . . | R . . . R . . . | Y . . . Y . . . | G . . . R . . . | Y . . . R . . . | G . R . Y . . .", [], []),
        (LongNotes, "G - - - - - . . | R - - - - - . . | Y - - - - - . . | G - - . R - - . | Y - - - - - - - | - - - - . . . .", [], []),
        (Chords, "GR . . . GR . . . | RY . . . RY . . . | GR . . . RY . . . | GR - - . RY - - . | G . R . GR . . . | RY . . . GR . . .", [], []),
        (HammerOns, "G ^R . . . . . . | G ^R . . G ^R . . | R ^Y . . R ^Y . . | G ^R ^Y . . . . . | G ^R ^Y . G ^R ^Y . | G ^R ^Y . . . . .", [], []),
        (Surge, "G . R . Y . . . | G . R . Y . . . | R . Y . G . . . | R . Y . G . . . | G . G . R . R . | Y . Y . R . R . | G . R . Y . R . | GR - - - . . . .", [0, 1, 2, 3], []),
        (Song, Rest + "| G . . . R . . . | Y . . . R . . . | G . G . R . . . | Y - - - . . . ."
            + "| G . . . R . R . | Y . . . R . . . | G ^R . . G ^R . . | Y - - - . . . ."
            + "| GR - - . GR . . . | RY - - . RY . . . | GR . GR . RY . . . | R - - - . . . ."
            + "| GR - - . GR . GR . | RY - - . RY . RY . | G ^R ^Y . G ^R ^Y . | RY . . . GR . . . | GR - - - - - . . |" + Rest, [5, 6, 9, 10], []),
    };

    private static readonly (string Id, string Notes, int[] Surge, int[] Fills)[] DrumScore =
    {
        (FirstNotes, "R . . . R . . . | R . . . R . . . | Y . . . Y . . . | Y . Y . Y . . . | R . . . Y . . . | R . Y . R . . .", [], []),
        (Kick, "K . . . K . . . | K . . . K . . . | K . . . R . . . | K . . . R . . . | K . R . K . R . | K . R . K . . .", [], []),
        (TwoHands, "KY . . . KY . . . | RY . . . RY . . . | KY . . . RY . . . | KY . . . RY . . . | KY . Y . RY . Y . | KY . Y . RY . . .", [], []),
        (Surge, "K . R . K . R . | K . R . K . R . | K . R . K . R . | K . R . K . R . | K . R . B . G . | K . R . B . G . | K . R . B . G . | KG . . . . . . .", [0, 1, 2, 3], [4, 5, 6]),
        (Song, Rest + "| K . . . R . . . | K . . . R . . . | K . K . R . . . | K . . . R . . ."
            + "| K . . . R . . . | K . . . R . . . | K . K . R . . . | K . R . B . G ."
            + "| KY . Y . RY . Y . | KY . Y . RY . Y . | KY . Y . RY . Y . | K . R . B . G ."
            + "| KY . Y . RY . Y . | KY . Y . RY . Y . | KY . Y . RY . Y . | K . R . B . G . | KG . . . . . . . |" + Rest, [5, 6, 9, 10], [8, 12, 16]),
    };

    /// <summary>The roots under a lesson, a bar each, around and around; and under the song.</summary>
    private static readonly int[] LessonRoots = { 40, 40, 43, 45 };
    private static readonly int[] SongRoots = { 40, 40, 43, 45, 43, 40, 43, 45, 47, 48, 43, 50, 40, 48, 43, 50, 47, 40, 40 };

    private readonly record struct Hit(double T, int[] Lanes, double Len, bool Hopo, int Root);

    private readonly List<Hit> _hits = new();
    private readonly List<(int Bar, int Root, bool Song, bool Played)> _bars = new();

    public bool Drums { get; }

    public Chart Chart { get; }

    /// <summary>In order, the song last.</summary>
    public IReadOnlyList<TutorialLesson> Lessons { get; }

    public TutorialSong(bool drums)
    {
        Drums = drums;
        var lessons = new List<TutorialLesson>();
        var sections = new List<Section>();
        var surge = new List<Phrase>();
        var fills = new List<Phrase>();
        _bars.Add((0, 40, false, false)); // the run-up to the first lesson
        var bar = 1;
        foreach (var (id, score, phrases, fillBars) in drums ? DrumScore : GuitarScore)
        {
            var bars = score.Split('|');
            var start = bar * Bar;
            for (var i = 0; i < bars.Length; i++)
            {
                var root = id == Song ? SongRoots[i % SongRoots.Length] : i == bars.Length - 1 ? 40 : LessonRoots[i % LessonRoots.Length];
                ReadBar(bars[i], (bar + i) * Bar, root);
                _bars.Add((bar + i, root, id == Song, true));
            }

            surge.AddRange(phrases.Select(i => new Phrase { T = start + i * Bar, Len = Bar }));
            fills.AddRange(fillBars.Select(i => new Phrase { T = start + (i + 0.5) * Bar, Len = Slot * 2 }));
            var end = (bar + bars.Length) * Bar;
            lessons.Add(new TutorialLesson(id, start, end));
            sections.Add(new Section { T = start, Name = id == Song ? Title : $"Lesson {lessons.Count}" });
            bar += bars.Length;
            if (id != Song)
            {
                // A bar with nobody playing, so the next lesson's run-up doesn't open on the end of this one.
                sections.Add(new Section { T = end, Name = "Break" });
                _bars.Add((bar, 40, false, false));
                bar++;
            }
        }

        Lessons = lessons;
        var part = Chart.Key(drums ? Instrument.Drums : Instrument.Guitar);
        var easy = Chart.Key(Difficulty.Easy);
        Chart = new Chart
        {
            Title = Title,
            Artist = Artist,
            Bpm = Bpm,
            DurationSec = bar * Bar,
            Beats = Enumerable.Range(0, bar * 4 + 1).Select(i => i * Slot * 2).ToList(),
            HopoThreshold = 0, // only what the hammer-on lesson teaches is one
            Sections = sections,
            Parts = new() { [part] = new() { [easy] = _hits.SelectMany(NotesOf).ToList() } },
            Surge = new() { [part] = new() { [easy] = surge } },
            Fills = drums ? new() { [part] = new() { [easy] = fills } } : null,
            Drums = drums ? DrumKit.FourLane : null,
            Stems = new() { [part] = part },
        };
    }

    private static IEnumerable<Note> NotesOf(Hit h) => h.Lanes.Select(l => new Note { T = h.T, Lane = l, Len = h.Len, Hopo = h.Hopo, Strum = !h.Hopo });

    private void ReadBar(string bar, double at, int root)
    {
        var slots = bar.Split(' ', StringSplitOptions.RemoveEmptyEntries);
        if (slots.Length != 8)
        {
            throw new FormatException($"A bar of the tutorial has {slots.Length} eighths: {bar}");
        }

        for (var i = 0; i < 8; i++)
        {
            var s = slots[i];
            if (s == ".")
            {
                continue;
            }

            if (s == "-")
            {
                // Held through this slot too, letting go a little before the next one.
                var last = _hits[^1];
                _hits[^1] = last with { Len = Math.Round(at + (i + 1) * Slot - last.T - 0.12, 4) };
                continue;
            }

            var hopo = s[0] == '^';
            var lanes = s.TrimStart('^').Select(c => (Drums ? "KRYBG" : "GRYBO").IndexOf(c)).ToArray();
            _hits.Add(new Hit(Math.Round(at + i * Slot, 4), lanes, 0, hopo, root));
        }
    }

    // --- The audio -------------------------------------------------------------------

    /// <summary>The stems, interleaved stereo 16-bit at <see cref="SampleRate"/>: everyone else, and the part being taught.</summary>
    public (short[] Backing, short[] Part) Render()
    {
        var n = (int)(Chart.DurationSec * SampleRate) + 1;
        var backing = new Mix(n);
        var part = new Mix(n);
        foreach (var (bar, root, song, played) in _bars)
        {
            var at = bar * Bar;
            Bass(backing, at, root, song);
            if (Drums)
            {
                // The band waits for the drummer: sticks for time, and a guitar holding the chord.
                for (var i = 0; i < 4; i++)
                {
                    HiHat(backing, at + i * 2 * Slot, 0.10f);
                }

                Pluck(backing, at, 3.4 * Slot, new[] { root + 12, root + 19 }, 0.11f, bar);
                Pluck(backing, at + 4 * Slot, 3.4 * Slot, new[] { root + 12, root + 19, root + 24 }, 0.11f, bar + 1000);
                continue;
            }

            for (var i = 0; i < 8; i++)
            {
                HiHat(backing, at + i * Slot, i % 2 == 0 ? 0.15f : 0.08f);
            }

            KickDrum(backing, at, 0.75f);
            KickDrum(backing, at + 4 * Slot, 0.7f);
            if (played)
            {
                SnareDrum(backing, at + 2 * Slot, 0.42f, bar);
                SnareDrum(backing, at + 6 * Slot, 0.42f, bar + 1);
            }

            if (song && (bar - _bars.First(b => b.Song).Bar) is 1 or 5 or 9 or 13 or 17)
            {
                Crash(backing, at, 0.22f);
            }
        }

        for (var i = 0; i < _hits.Count; i++)
        {
            var h = _hits[i];
            if (Drums)
            {
                foreach (var lane in h.Lanes)
                {
                    switch (lane)
                    {
                        case 0: KickDrum(part, h.T, 0.85f); break;
                        case 1: SnareDrum(part, h.T, 0.55f, i); break;
                        case 2: HiHat(part, h.T, 0.24f); break;
                        case 3: Tom(part, h.T, 150, 0.6f); break;
                        default: Tom(part, h.T, 98, 0.7f); break;
                    }
                }

                if (h.Lanes is [0, 4])
                {
                    Crash(part, h.T, 0.24f); // the last hit
                }

                continue;
            }

            // One fret plays a line in E minor; two play a power chord on the bar's root, the higher pair an octave of it.
            var ring = h.Len > 0 ? h.Len : Math.Min(0.55, (i + 1 < _hits.Count ? _hits[i + 1].T : h.T + 1) - h.T);
            var pitches = h.Lanes.Length > 1
                ? h.Lanes.Contains(2) ? new[] { h.Root + 12, h.Root + 19, h.Root + 24 } : new[] { h.Root, h.Root + 7, h.Root + 12 }
                : new[] { new[] { 52, 55, 57, 59, 62 }[h.Lanes[0]] };
            Pluck(part, h.T, ring, pitches, h.Hopo ? 0.24f : 0.3f, i);
        }

        return (backing.ToPcm(), part.ToPcm());
    }

    private sealed class Mix(int frames)
    {
        private readonly float[] _l = new float[frames], _r = new float[frames];

        public void Add(int i, float l, float r)
        {
            if (i >= 0 && i < _l.Length)
            {
                _l[i] += l;
                _r[i] += r;
            }
        }

        public short[] ToPcm()
        {
            var pcm = new short[_l.Length * 2];
            for (var i = 0; i < _l.Length; i++)
            {
                pcm[i * 2] = (short)(MathF.Tanh(_l[i] * 1.25f) * 30000);
                pcm[i * 2 + 1] = (short)(MathF.Tanh(_r[i] * 1.25f) * 30000);
            }

            return pcm;
        }
    }

    private static float Hz(double midi) => (float)(440 * Math.Pow(2, (midi - 69) / 12));

    /// <summary>A driven electric guitar: a plucked string per pitch (Karplus-Strong) into a soft clip and a dark speaker, recorded twice, left and right.</summary>
    private static void Pluck(Mix mix, double at, double len, int[] pitches, float level, int seed)
    {
        const double release = 0.09;
        var start = (int)(at * SampleRate);
        var frames = (int)((len + release) * SampleRate);
        for (var side = 0; side < 2; side++)
        {
            var rng = new Random(seed * 2 + side);
            var strings = pitches.Select(p =>
            {
                var period = SampleRate / Hz(p + (side == 0 ? -0.04 : 0.04)) + 0.48f; // what the softening below takes off
                var line = new float[(int)period + 1];
                var soft = 0f;
                for (var i = 0; i < line.Length; i++)
                {
                    soft += 0.55f * ((float)(rng.NextDouble() * 2 - 1) - soft); // a pick, not a needle
                    line[i] = soft;
                }

                return (Line: line, Frac: period - (int)period);
            }).ToArray();
            var pos = new int[strings.Length];
            float cab1 = 0, cab2 = 0, low = 0;
            for (var i = 0; i < frames; i++)
            {
                var sum = 0f;
                for (var s = 0; s < strings.Length; s++)
                {
                    // The delay line is one longer than the period's whole part: reading between two samples keeps it in tune.
                    var (line, frac) = strings[s];
                    var p = pos[s];
                    var a = line[p];
                    var b = line[(p + 1) % line.Length];
                    var c = line[(p + 2) % line.Length];
                    var now = a * frac + b * (1 - frac);
                    var next = b * frac + c * (1 - frac);
                    line[p] = (now * 0.52f + next * 0.48f) * 0.9985f;
                    pos[s] = (p + 1) % line.Length;
                    sum += now;
                }

                var drive = MathF.Tanh(sum * 3.2f);
                cab1 += 0.42f * (drive - cab1);
                cab2 += 0.42f * (cab1 - cab2);
                low += 0.018f * (cab2 - low); // nothing under ~90 Hz: that's the bass's
                var env = Math.Min(1f, i / 60f) * Math.Clamp((float)((len + release - i / (double)SampleRate) / release), 0f, 1f);
                var x = (cab2 - low) * env * level;
                mix.Add(start + i, side == 0 ? x : x * 0.3f, side == 0 ? x * 0.3f : x);
            }
        }
    }

    /// <summary>Eighth notes on the root with enough edge to be heard on a laptop; the lessons play it simpler than the song.</summary>
    private static void Bass(Mix mix, double at, int root, bool song)
    {
        var f = Hz(root - 12 < 33 ? root : root - 12);
        for (var i = 0; i < 8; i += song ? 1 : 2)
        {
            var start = (int)((at + i * Slot) * SampleRate);
            var len = (song ? 0.9 : 1.7) * Slot;
            var frames = (int)(len * SampleRate);
            float phase = 0, lp = 0;
            for (var k = 0; k < frames; k++)
            {
                var t = k / (float)SampleRate;
                phase += f / SampleRate;
                phase -= MathF.Floor(phase);
                var bright = 0.05f + 0.12f * MathF.Exp(-t * 14);
                lp += bright * (phase * 2 - 1 - lp);
                var env = Math.Min(1f, k / 80f) * Math.Min(1f, (frames - k) / 500f) * (0.6f + 0.4f * MathF.Exp(-t * 6));
                var x = MathF.Tanh((lp + 0.5f * MathF.Sin(MathF.Tau * phase)) * 1.6f) * env * 0.26f;
                mix.Add(start + k, x, x);
            }
        }
    }

    private static void KickDrum(Mix mix, double at, float level) => Body(mix, at, 0.24, level, 48, 130, 0.028f, 11, 0.25f, 0.5f);

    private static void Tom(Mix mix, double at, float hz, float level) => Body(mix, at, 0.34, level, hz, hz * 0.55f, 0.04f, 9, 0.18f, hz > 120 ? 0.35f : 0.68f);

    /// <summary>A drum's skin: a tone falling onto its pitch, with a tap of noise at the front.</summary>
    private static void Body(Mix mix, double at, double len, float level, float hz, float fall, float fallSec, float decay, float tap, float pan)
    {
        var rng = new Random((int)hz);
        var start = (int)(at * SampleRate);
        var frames = (int)(len * SampleRate);
        float phase = 0, soft = 0;
        for (var i = 0; i < frames; i++)
        {
            var t = i / (float)SampleRate;
            phase += (hz + fall * MathF.Exp(-t / fallSec)) / SampleRate;
            soft += 0.35f * ((float)(rng.NextDouble() * 2 - 1) - soft);
            var x = (MathF.Sin(MathF.Tau * phase) * MathF.Exp(-t * decay) + soft * tap * MathF.Exp(-t * 180)) * Math.Min(1f, (frames - i) / 300f) * level;
            mix.Add(start + i, x * (1 - pan) * 1.4f, x * pan * 1.4f);
        }
    }

    private static void SnareDrum(Mix mix, double at, float level, int seed)
    {
        var rng = new Random(seed + 77);
        var start = (int)(at * SampleRate);
        var frames = (int)(0.2 * SampleRate);
        float lp = 0, prev = 0;
        for (var i = 0; i < frames; i++)
        {
            var t = i / (float)SampleRate;
            lp += 0.7f * ((float)(rng.NextDouble() * 2 - 1) - lp);
            var wires = lp - prev * 0.85f;
            prev = lp;
            var x = (wires * 0.9f * MathF.Exp(-t * 21) + MathF.Sin(MathF.Tau * (188 * t + 1.1f * (1 - MathF.Exp(-t * 60)))) * 0.7f * MathF.Exp(-t * 28)) * Math.Min(1f, (frames - i) / 300f) * level;
            mix.Add(start + i, x, x * 0.92f);
        }
    }

    private static void HiHat(Mix mix, double at, float level) => Metal(mix, at, 0.07, level, 62, 0.62f, 5);

    private static void Crash(Mix mix, double at, float level) => Metal(mix, at, 1.6, level, 2.6f, 0.42f, 9);

    /// <summary>Cymbals: the top of a noise, high-passed twice.</summary>
    private static void Metal(Mix mix, double at, double len, float level, float decay, float pan, int seed)
    {
        var rng = new Random(seed);
        var start = (int)(at * SampleRate);
        var frames = (int)(len * SampleRate);
        float x1 = 0, y1 = 0, y2 = 0;
        for (var i = 0; i < frames; i++)
        {
            var x = (float)(rng.NextDouble() * 2 - 1);
            var h1 = 0.45f * (y1 + x - x1);
            var h2 = 0.45f * (y2 + h1 - y1);
            x1 = x;
            y1 = h1;
            y2 = h2;
            var v = h2 * 2.2f * MathF.Exp(-i / (float)SampleRate * decay) * Math.Min(1f, (frames - i) / 200f) * level;
            mix.Add(start + i, v * (1 - pan) * 2, v * pan * 2);
        }
    }
}
