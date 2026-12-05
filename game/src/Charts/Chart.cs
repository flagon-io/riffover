using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Text.Json;
using System.Text.Json.Serialization;

namespace Riffover.Charts;

public enum Difficulty
{
    Easy,
    Medium,
    Hard,
    Expert,
}

/// <summary>
/// The parts of a song a player can take. A chart holds notes per instrument, then per
/// difficulty; Riffover's charter writes guitar and drums, and imported charts can bring bass,
/// rhythm and keys (all played like guitar, on five lanes). The order is the order they're
/// offered in. Saved as text keys ("bass"), never as numbers, so the order can change.
/// </summary>
public enum Instrument
{
    Guitar,
    Bass,
    Rhythm,
    Keys,
    Drums,
    Vocals,
}

/// <summary>Where a chart came from: generated on this PC, or made by a person (catalog and imported charts).</summary>
public enum ChartOrigin
{
    Generated,
    Authored,
}

/// <summary>The program that generated a chart: which charter, at which version, in which build of the game.</summary>
public sealed class GeneratorInfo
{
    /// <summary>Stable id of the charter, e.g. "riffover-learn-cs".</summary>
    public string Id { get; set; } = "";

    /// <summary>The charter's own version (semver). Bumped whenever its output changes.</summary>
    public string Version { get; set; } = "";

    /// <summary>The game version that ran it.</summary>
    public string Game { get; set; } = "";
}

/// <summary>The recording a chart follows: what played, in which app, and a link when known.</summary>
public sealed class SourceMedia
{
    public string Title { get; set; } = "";
    public string Artist { get; set; } = "";
    public string Album { get; set; } = "";
    public double DurationSec { get; set; }

    /// <summary>The music app it played in, as Windows names it.</summary>
    public string App { get; set; } = "";

    /// <summary>
    /// A link to the exact recording, so others can find what to play.
    /// The OS media controls don't expose one, so it's null for local charts until the player adds it.
    /// </summary>
    public string? Url { get; set; }
}

/// <summary>
/// Who made a chart and from what. Every chart carries one, so we always know which generator
/// version produced it (and can offer a re-learn when the charter improves), and so a shared
/// chart can say "generated from" a specific recording. See docs/chart-format.md.
/// </summary>
public sealed class Provenance
{
    public ChartOrigin Origin { get; set; } = ChartOrigin.Generated;

    /// <summary>Set for generated charts.</summary>
    public GeneratorInfo? Generator { get; set; }

    public SourceMedia Source { get; set; } = new();

    public DateTime CreatedAt { get; set; }

    /// <summary>Display name of whoever made or uploaded it; null for your own local charts.</summary>
    public string? Author { get; set; }

    /// <summary>Discover listing id, once charts can be shared; null for local charts.</summary>
    public string? ListingId { get; set; }

    /// <summary>
    /// For a chart imported from the player's songs folder: the song folder or .sng file it was
    /// converted from (on this PC). Null for every other chart. Imported charts are never shared.
    /// </summary>
    public string? ImportedFrom { get; set; }
}

/// <summary>
/// One gem on the highway. Lane 0..4 = green, red, yellow, blue, orange. Each flag is left out
/// of the JSON when false.
/// </summary>
public sealed class Note
{
    /// <summary>Song time in seconds (the music app's position, not time into the learn audio).</summary>
    public double T { get; set; }

    /// <summary>The fret (or drum pad). 0 for an open note, where it means nothing.</summary>
    public int Lane { get; set; }

    /// <summary>Sustain length in seconds; 0 for a plain note.</summary>
    public double Len { get; set; }

    /// <summary>An open note: a bar across every lane, strummed with no frets held.</summary>
    [JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingDefault)]
    public bool Open { get; set; }

    /// <summary>A hammer-on / pull-off, whatever the spacing says (forced HOPO).</summary>
    [JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingDefault)]
    public bool Hopo { get; set; }

    /// <summary>A strum note, whatever the spacing says (forced strum).</summary>
    [JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingDefault)]
    public bool Strum { get; set; }

    /// <summary>A tap note: fretting it is enough, even straight after a miss.</summary>
    [JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingDefault)]
    public bool Tap { get; set; }

    public Note Clone() => (Note)MemberwiseClone();
}

/// <summary>A stretch of a part, in song time: a Surge (star power) phrase or a solo. Notes starting in [t, t + len) are in it.</summary>
public sealed class Phrase
{
    public double T { get; set; }
    public double Len { get; set; }

    public bool Contains(double t) => t >= T - 0.0005 && t < T + Len - 0.0005;
}

/// <summary>A named practice section ("Verse 1") starting at a song time.</summary>
public sealed class Section
{
    public double T { get; set; }
    public string Name { get; set; } = "";
}

/// <summary>A time signature from a song time on: <see cref="Num"/> beats of 1/<see cref="Den"/> notes per bar.</summary>
public sealed class TimeSignature
{
    public double T { get; set; }
    public int Num { get; set; } = 4;
    public int Den { get; set; } = 4;

    /// <summary>Bar length in quarter notes (the beat grid's beats): 6/8 is 3.</summary>
    public double BarBeats => Num * 4.0 / Den;
}

/// <summary>
/// Onset-strength envelope of the recorded audio. Not used yet; stored so a later version can
/// cross-correlate live audio against it to lock sync without trusting SMTC timing.
/// </summary>
public sealed class Envelope
{
    public double Rate { get; set; }
    public double StartSec { get; set; }
    public List<int> Data { get; set; } = new();
}

/// <summary>
/// A chart: notes per instrument and difficulty, the beat grid, where it came from, and the
/// optional extras community charts carry (note flags, Surge phrases, solos, sections, time
/// signatures, the song offset, the HOPO threshold, each part's audio stem, song.ini values).
/// The C# charter's raw output (guitar only, under "difficulties") also loads. See
/// docs/chart-format.md.
/// </summary>
public sealed class Chart
{
    public static readonly JsonSerializerOptions JsonOptions = new()
    {
        PropertyNamingPolicy = JsonNamingPolicy.CamelCase,
        PropertyNameCaseInsensitive = true,
        WriteIndented = false,
        DefaultIgnoreCondition = JsonIgnoreCondition.WhenWritingNull,
        Converters = { new JsonStringEnumConverter(JsonNamingPolicy.CamelCase) },
    };

    public const int CurrentVersion = 2;

    public int Version { get; set; } = 1;
    public string Title { get; set; } = "";
    public string Artist { get; set; } = "";
    public double DurationSec { get; set; }
    public double Bpm { get; set; } = 120;

    /// <summary>Song position the learn pass started recording at. Notes before it don't exist.</summary>
    public double ChartStartSec { get; set; }

    public List<double> Beats { get; set; } = new();

    /// <summary>
    /// Instrument ("guitar") → difficulty ("expert") → notes. Version 2. Keyed by text, not the
    /// <see cref="Instrument"/> enum, so a chart from a newer build with a part this one doesn't
    /// know still loads (that part is just never offered) and nothing is lost.
    /// </summary>
    public Dictionary<string, Dictionary<string, List<Note>>> Parts { get; set; } = new();

    /// <summary>Version 1's guitar notes by difficulty. <see cref="Upgrade"/> copies them into <see cref="Parts"/>; never written.</summary>
    public Dictionary<string, List<Note>>? Difficulties { get; set; }

    public Envelope? Envelope { get; set; }

    /// <summary>Version 1's free-text generator name, kept for old files.</summary>
    public string? Generator { get; set; }

    /// <summary>Null on version 1 files (made before charts recorded where they came from).</summary>
    public Provenance? Provenance { get; set; }

    // --- Optional extras (left out of the JSON when unset) ----------------------

    /// <summary>
    /// The audio offset already applied to every time in the chart, in seconds (song.ini's
    /// delay, or the notes.chart Offset): notes sit this much later than at the chart's tick 0.
    /// Exporting takes it back out and writes it as song.ini's delay.
    /// </summary>
    public double OffsetSec { get; set; }

    /// <summary>
    /// How close (in beats) a single note must follow a different one to be a natural
    /// hammer-on. Null: Riffover's rule (<see cref="DefaultHopoThreshold"/>). 0: no natural
    /// HOPOs at all; only notes flagged <see cref="Note.Hopo"/> or <see cref="Note.Tap"/> are
    /// played without strumming (imported charts, whose HOPOs were worked out with their own
    /// format's rules when they were read).
    /// </summary>
    public double? HopoThreshold { get; set; }

    /// <summary>Time signatures, earliest first. None: 4/4 throughout.</summary>
    public List<TimeSignature>? TimeSignatures { get; set; }

    /// <summary>Named practice sections, earliest first.</summary>
    public List<Section>? Sections { get; set; }

    /// <summary>
    /// Surge phrases (the community's star power), instrument → difficulty → phrases. A part
    /// listed here uses exactly these (none, if the list is empty); a part that isn't gets
    /// Riffover's own generated phrases.
    /// </summary>
    public Dictionary<string, Dictionary<string, List<Phrase>>>? Surge { get; set; }

    /// <summary>Solos, instrument → difficulty → phrases.</summary>
    public Dictionary<string, Dictionary<string, List<Phrase>>>? Solos { get; set; }

    /// <summary>
    /// Which audio stem each part plays on, instrument → stem name ("guitar", "bass", "rhythm",
    /// "keys", "drums"), for songs played from their own audio files: missing a note drops that
    /// stem out. A part with no stem drops nothing.
    /// </summary>
    public Dictionary<string, string>? Stems { get; set; }

    /// <summary>
    /// The song.ini values the chart was imported with (keys as written), kept so exporting
    /// writes them back. Informational otherwise: what Riffover uses is in the fields above.
    /// </summary>
    public Dictionary<string, string>? Meta { get; set; }

    /// <summary>Riffover's natural HOPO threshold: 170/480 of a beat.</summary>
    public const double DefaultHopoThreshold = 170.0 / 480;

    /// <summary>The Surge phrases for a part at a difficulty: null when the chart doesn't list any for that part (generate them).</summary>
    public List<Phrase>? SurgeFor(Instrument instrument, Difficulty difficulty) => PhrasesFor(Surge, instrument, difficulty);

    public List<Phrase>? SolosFor(Instrument instrument, Difficulty difficulty) => PhrasesFor(Solos, instrument, difficulty);

    private static List<Phrase>? PhrasesFor(Dictionary<string, Dictionary<string, List<Phrase>>>? all, Instrument instrument, Difficulty difficulty)
    {
        if (all == null || !all.TryGetValue(Key(instrument), out var byDifficulty))
        {
            return null;
        }

        if (byDifficulty.TryGetValue(Key(difficulty), out var list))
        {
            return list;
        }

        // Same fallback as the notes: the nearest difficulty listed.
        return Enum.GetValues<Difficulty>().Where(d => byDifficulty.ContainsKey(Key(d)))
            .OrderBy(d => Math.Abs((int)d - (int)difficulty)).ThenBy(d => d)
            .Select(d => byDifficulty[Key(d)]).FirstOrDefault() ?? new List<Phrase>();
    }

    /// <summary>
    /// Song times of bar lines: from the time signatures (4/4 when there are none), counted along
    /// the beat grid, so a 3/4 waltz gets a line every three beats and 7/8 every three and a half.
    /// </summary>
    public List<double> BarLines()
    {
        var bars = new List<double>();
        if (Beats.Count < 2)
        {
            return bars;
        }

        // Segments of one bar length each: (start beat, bar length in beats).
        var segments = new List<(double Start, double Len)>();
        var sigs = (TimeSignatures ?? new List<TimeSignature>()).Where(s => s.Num > 0 && s.Den > 0).OrderBy(s => s.T).ToList();
        if (sigs.Count == 0 || BeatAt(sigs[0].T) > 1e-6)
        {
            segments.Add((0, 4));
        }

        segments.AddRange(sigs.Select(s => (Math.Max(0, BeatAt(s.T)), s.BarBeats)));
        var end = Beats.Count - 1.0;
        for (var i = 0; i < segments.Count; i++)
        {
            var (start, len) = segments[i];
            var stop = i + 1 < segments.Count ? segments[i + 1].Start - 1e-6 : end + 1e-6;
            for (var b = start; b < stop && bars.Count < 50000; b += len)
            {
                bars.Add(Math.Round(TimeAt(b), 4));
            }
        }

        return bars.Distinct().ToList();
    }

    /// <summary>Position on the beat grid (in beats from the first beat) of a song time, extrapolating past either end.</summary>
    public double BeatAt(double t)
    {
        if (Beats.Count < 2)
        {
            return (t - (Beats.Count > 0 ? Beats[0] : 0)) / (60.0 / Math.Clamp(Bpm, 40, 240));
        }

        var i = Beats.BinarySearch(t);
        if (i >= 0)
        {
            return i;
        }

        i = Math.Clamp(~i, 1, Beats.Count - 1);
        var len = Beats[i] - Beats[i - 1];
        return i - 1 + (t - Beats[i - 1]) / (len > 0 ? len : 0.5);
    }

    /// <summary>Song time of a (fractional) position on the beat grid.</summary>
    public double TimeAt(double beat)
    {
        if (Beats.Count < 2)
        {
            return (Beats.Count > 0 ? Beats[0] : 0) + beat * 60.0 / Math.Clamp(Bpm, 40, 240);
        }

        var i = Math.Clamp((int)Math.Floor(beat), 0, Beats.Count - 2);
        return Beats[i] + (beat - i) * (Beats[i + 1] - Beats[i]);
    }

    public static string Key(Instrument instrument) => instrument.ToString().ToLowerInvariant();

    public static string Key(Difficulty difficulty) => difficulty.ToString().ToLowerInvariant();

    /// <summary>Whether the chart has any notes for an instrument.</summary>
    public bool Has(Instrument instrument) =>
        Parts.TryGetValue(Key(instrument), out var byDifficulty) && byDifficulty.Values.Any(v => v.Count > 0);

    /// <summary>The instruments this chart can be played on.</summary>
    public IEnumerable<Instrument> Instruments => Enum.GetValues<Instrument>().Where(Has);

    public List<Note> NotesFor(Instrument instrument, Difficulty difficulty)
    {
        if (!Parts.TryGetValue(Key(instrument), out var byDifficulty))
        {
            return new List<Note>();
        }

        if (byDifficulty.TryGetValue(Key(difficulty), out var notes) && notes.Count > 0)
        {
            return notes.OrderBy(n => n.T).ToList();
        }

        // Fall back to the nearest difficulty the chart has, the easier one on a tie (hand-made
        // charts often skip Easy: that plays Medium, not Expert).
        var nearest = Enum.GetValues<Difficulty>()
            .Where(d => byDifficulty.TryGetValue(Key(d), out var n) && n.Count > 0)
            .OrderBy(d => Math.Abs((int)d - (int)difficulty)).ThenBy(d => d)
            .Select(d => byDifficulty[Key(d)])
            .FirstOrDefault()
            ?? byDifficulty.Values.OrderByDescending(v => v.Count).FirstOrDefault();
        return nearest?.OrderBy(n => n.T).ToList() ?? new List<Note>();
    }

    /// <summary>Guitar notes (what version 1 charts hold).</summary>
    public List<Note> NotesFor(Difficulty difficulty) => NotesFor(Instrument.Guitar, difficulty);

    /// <summary>Bring a version 1 chart up to version 2 in memory: guitar notes into <see cref="Parts"/>.</summary>
    public Chart Upgrade()
    {
        if (Difficulties is { Count: > 0 } && !Parts.ContainsKey(Key(Instrument.Guitar)))
        {
            Parts[Key(Instrument.Guitar)] = Difficulties;
        }

        return this;
    }

    /// <summary>Serialize as the current version (parts only; the version 1 field is left out).</summary>
    public string ToJson()
    {
        var legacy = Difficulties;
        Difficulties = null;
        Version = CurrentVersion;
        try
        {
            return JsonSerializer.Serialize(this, JsonOptions);
        }
        finally
        {
            Difficulties = legacy;
        }
    }

    /// <summary>Seconds per beat near a song time, from the beat grid (falls back to BPM).</summary>
    public double BeatLengthAt(double t)
    {
        var fallback = 60.0 / Math.Clamp(Bpm, 40, 240);
        if (Beats.Count < 2)
        {
            return fallback;
        }

        var i = Beats.BinarySearch(t);
        if (i < 0)
        {
            i = ~i;
        }

        i = Math.Clamp(i, 1, Beats.Count - 1);
        var len = Beats[i] - Beats[i - 1];
        return len is > 0.2 and < 1.5 ? len : fallback;
    }

    public static Chart Load(string path)
    {
        var json = File.ReadAllText(path);
        return Parse(json) ?? throw new InvalidDataException($"Empty chart: {path}");
    }

    public static Chart? Parse(string json) => JsonSerializer.Deserialize<Chart>(json, JsonOptions)?.Upgrade();
}
