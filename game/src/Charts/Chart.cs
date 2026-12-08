using System;
using System.Collections.Generic;
using System.Linq;
using System.Text.Json;
using System.Text.Json.Serialization;

namespace Riffover.Charts;

/// <summary>
/// How hard a part is. Every part has some of these, never necessarily all: a chart lists the
/// ones it has (<see cref="Chart.Difficulties"/>). Saved as text ids, never numbers:
/// <c>easy</c>, <c>medium</c>, <c>hard</c>, <c>expert</c>, <c>expert_plus</c> (<see cref="Chart.Key(Difficulty)"/>).
/// Expert+ is drums only: Expert with the 2x kick (double-pedal) notes.
/// </summary>
public enum Difficulty
{
    Easy,
    Medium,
    Hard,
    Expert,
    ExpertPlus,
}

/// <summary>
/// A <see cref="Difficulty"/> in JSON (values and dictionary keys) as its id, <c>expert_plus</c>
/// included (<see cref="Chart.Key(Difficulty)"/>). List it before a general enum converter. An id
/// this build doesn't know reads as Medium (a setting falls back; scores set unknown ids aside themselves).
/// </summary>
public sealed class DifficultyJsonConverter : JsonConverter<Difficulty>
{
    public override Difficulty Read(ref Utf8JsonReader reader, Type typeToConvert, JsonSerializerOptions options) =>
        Chart.TryParseDifficulty(reader.GetString(), out var d) ? d : Difficulty.Medium;

    public override void Write(Utf8JsonWriter writer, Difficulty value, JsonSerializerOptions options) => writer.WriteStringValue(Chart.Key(value));

    public override Difficulty ReadAsPropertyName(ref Utf8JsonReader reader, Type typeToConvert, JsonSerializerOptions options) => Read(ref reader, typeToConvert, options);

    public override void WriteAsPropertyName(Utf8JsonWriter writer, Difficulty value, JsonSerializerOptions options) => writer.WritePropertyName(Chart.Key(value));
}

/// <summary>
/// The kit a drum part was charted for. Pro: four pads, yellow, blue and green each a tom or a
/// cymbal. Four-lane: four pads, no cymbals. Five-lane charts are converted to pro when they're
/// read (the community's conversion), so a chart in memory is only ever one of these two.
/// </summary>
public enum DrumKit
{
    FourLane,
    Pro,
}

/// <summary>
/// A lane marker: a stretch where fast notes are played loosely. Single: a drum roll on one pad,
/// or a guitar tremolo (one fret, picked fast). Double: a cymbal swell across two pads, or a
/// guitar trill (two frets, alternated).
/// </summary>
public enum LaneKind
{
    Single,
    Double,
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

    /// <summary>Explore listing id, once charts can be shared; null for local charts.</summary>
    public string? ListingId { get; set; }

    /// <summary>
    /// For a chart imported from the player's songs folder: the song folder or .sng file it was
    /// converted from (on this PC). Null for every other chart. Imported charts are never shared.
    /// </summary>
    public string? ImportedFrom { get; set; }
}

/// <summary>
/// One gem on the highway. Lane 0..4 = green, red, yellow, blue, orange.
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
    public bool Open { get; set; }

    /// <summary>A hammer-on / pull-off, whatever the spacing says (forced HOPO).</summary>
    public bool Hopo { get; set; }

    /// <summary>A strum note, whatever the spacing says (forced strum).</summary>
    public bool Strum { get; set; }

    /// <summary>A tap note: fretting it is enough, even straight after a miss.</summary>
    public bool Tap { get; set; }

    /// <summary>Drums: a cymbal (yellow, blue or green on a pro kit); otherwise a tom or the snare.</summary>
    public bool Cymbal { get; set; }

    /// <summary>Drums: an accent, a louder hit.</summary>
    public bool Accent { get; set; }

    /// <summary>Drums: a ghost note, a quieter hit.</summary>
    public bool Ghost { get; set; }

    /// <summary>Drums: a flam (two sticks, almost together).</summary>
    public bool Flam { get; set; }

    public Note Clone() => (Note)MemberwiseClone();
}

/// <summary>
/// One sung syllable: when, how long, which pitch, and its lyric as the chart writes it. The
/// lyric keeps the community's marks so a chart is written back as it came: a trailing
/// <c>-</c> joins the syllable to the next one in the same word, <c>=</c> is a hyphen to show,
/// <c>#</c> or <c>^</c> makes it spoken (not judged on pitch), and <c>+</c> alone continues the
/// previous syllable on a new pitch (a slide). See <see cref="Display"/> for the text to show.
/// </summary>
public sealed class VocalNote
{
    /// <summary>Song time in seconds.</summary>
    public double T { get; set; }

    /// <summary>Length in seconds.</summary>
    public double Len { get; set; }

    /// <summary>MIDI note number, 36 (C2) to 84 (C6). Kept for spoken notes, where it means little.</summary>
    public int Pitch { get; set; }

    /// <summary>The syllable as written in the chart, marks included.</summary>
    public string Lyric { get; set; } = "";

    /// <summary>Spoken or shouted: scored on being heard, not on pitch.</summary>
    public bool Spoken => Lyric.EndsWith('#') || Lyric.EndsWith('^') || Lyric.EndsWith("#$") || Lyric.EndsWith("^$");

    /// <summary>A slide: carries the previous syllable on to this note's pitch, with no new syllable.</summary>
    public bool Slide => Lyric.TrimEnd('$') == "+";

    /// <summary>Joins the next syllable with no space ("ev-" "er" shows "ever").</summary>
    public bool JoinsNext => Lyric.TrimEnd('#', '^', '$').EndsWith('-') || Lyric.TrimEnd('#', '^', '$').EndsWith('=');

    /// <summary>The syllable to show, marks removed: "" for a slide, a hyphen kept where the chart wrote <c>=</c>.</summary>
    public string Display => Slide ? "" : Lyric.TrimEnd('$').TrimEnd('#', '^').TrimEnd('-').Replace('=', '-').Replace("§", "‿").Trim();

    public VocalNote Clone() => (VocalNote)MemberwiseClone();
}

/// <summary>
/// A sung part: the lead vocal or one harmony line. Its notes, the phrases they're sung in (lyrics
/// show a phrase at a time and each phrase is scored), its Surge phrases, and percussion hits (a
/// tambourine or cowbell tapped on the microphone).
/// </summary>
public sealed class VocalPart
{
    public List<VocalNote> Notes { get; set; } = new();

    /// <summary>Lyric phrases, earliest first.</summary>
    public List<Phrase> Phrases { get; set; } = new();

    /// <summary>Surge (star power) phrases, earliest first.</summary>
    public List<Phrase> Surge { get; set; } = new();

    /// <summary>Song times of percussion hits shown to the singer.</summary>
    public List<double> Percussion { get; set; } = new();

    /// <summary>Song times of percussion hits that only play a sound (not shown, not scored).</summary>
    public List<double> HiddenPercussion { get; set; } = new();
}

/// <summary>A stretch of a part, in song time: a Surge (star power) phrase or a solo. Notes starting in [t, t + len) are in it.</summary>
public sealed class Phrase
{
    public double T { get; set; }
    public double Len { get; set; }

    public bool Contains(double t) => t >= T - 0.0005 && t < T + Len - 0.0005;
}

/// <summary>A lane marker (<see cref="LaneKind"/>) in song time: notes starting in [t, t + len) are in it.</summary>
public sealed class LaneMarker
{
    public double T { get; set; }
    public double Len { get; set; }
    public LaneKind Kind { get; set; }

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
/// A song's chart in memory: notes per instrument and difficulty, the beat grid, where it came
/// from, and what community charts carry (note flags, Surge phrases, solos, sections, time
/// signatures, the song offset, the HOPO threshold, each part's audio stem, song.ini values).
/// On disk every chart is a community song folder (song.ini + notes.mid or notes.chart, or a
/// .sng): read by <see cref="Import.ChartImporter"/>, written by <see cref="Export.SongFolder"/>.
/// See docs/chart-format.md.
/// </summary>
public sealed class Chart
{
    public string Title { get; set; } = "";
    public string Artist { get; set; } = "";
    public double DurationSec { get; set; }
    public double Bpm { get; set; } = 120;

    /// <summary>Song position the learn pass started recording at. Notes before it don't exist.</summary>
    public double ChartStartSec { get; set; }

    public List<double> Beats { get; set; } = new();

    /// <summary>Instrument ("guitar") → difficulty ("expert") → notes.</summary>
    public Dictionary<string, Dictionary<string, List<Note>>> Parts { get; set; } = new();

    public Provenance? Provenance { get; set; }

    /// <summary>The track key the song folder was saved under (song.ini's riffover_track_key), if it says.</summary>
    public string? TrackKey { get; set; }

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

    /// <summary>Lane markers (drum rolls and swells, guitar tremolos and trills), instrument → difficulty → markers.</summary>
    public Dictionary<string, Dictionary<string, List<LaneMarker>>>? Lanes { get; set; }

    /// <summary>
    /// Drum fills, instrument → difficulty → phrases: with Surge ready, hitting the last note of
    /// a fill turns it on (the community's star power activation phrases).
    /// </summary>
    public Dictionary<string, Dictionary<string, List<Phrase>>>? Fills { get; set; }

    /// <summary>
    /// Big rock endings, instrument → phrases: a free-for-all at the end of the song, scored by
    /// how much you play, paid out if you hit the note after it.
    /// </summary>
    public Dictionary<string, List<Phrase>>? BigRockEndings { get; set; }

    /// <summary>
    /// Disco flip stretches of a pro drum part, difficulty → phrases. The notes in memory are
    /// already flipped for pro play (red and yellow swapped back); the phrases are kept so the
    /// chart is written back as it came.
    /// </summary>
    public Dictionary<string, List<Phrase>>? DiscoFlips { get; set; }

    /// <summary>
    /// Sung parts: <see cref="LeadVocals"/> and the harmony lines <c>harm1</c> to <c>harm3</c>.
    /// Null when the chart has none. Not in <see cref="Parts"/>, since sung notes have a pitch
    /// and a lyric instead of a lane.
    /// </summary>
    public Dictionary<string, VocalPart>? Vocals { get; set; }

    /// <summary>The key of the lead vocal part in <see cref="Vocals"/>.</summary>
    public const string LeadVocals = "lead";

    /// <summary>The harmony keys in <see cref="Vocals"/>, in order.</summary>
    public static readonly string[] HarmonyVocals = { "harm1", "harm2", "harm3" };

    /// <summary>The lead vocal part, when the chart has one with notes.</summary>
    public VocalPart? LeadVocalPart => Vocals?.GetValueOrDefault(LeadVocals) is { Notes.Count: > 0 } v ? v : null;

    /// <summary>
    /// The lines a singer can pick: 0 the lead, then 1-3 for each harmony with notes (<c>harm1</c> is 1). Just the lead
    /// when there are no harmonies; empty with no lead.
    /// </summary>
    public List<int> VocalLines()
    {
        var lines = new List<int>();
        if (LeadVocalPart == null)
        {
            return lines;
        }

        lines.Add(0);
        for (var i = 0; i < HarmonyVocals.Length; i++)
        {
            if (Vocals?.GetValueOrDefault(HarmonyVocals[i]) is { Notes.Count: > 0 })
            {
                lines.Add(i + 1);
            }
        }

        return lines;
    }

    /// <summary>A line to sing (see <see cref="VocalLines"/>): the lead for 0, else that harmony; the lead when the harmony isn't there.</summary>
    public VocalPart? VocalLine(int line) =>
        line >= 1 && line <= HarmonyVocals.Length && Vocals?.GetValueOrDefault(HarmonyVocals[line - 1]) is { Notes.Count: > 0 } h ? h : LeadVocalPart;

    /// <summary>"LEAD", "HARMONY 2".</summary>
    public static string VocalLineName(int line) => line <= 0 ? "LEAD" : $"HARMONY {line}";

    /// <summary>The harmony lines that have notes, in order.</summary>
    public List<VocalPart> Harmonies => HarmonyVocals.Select(k => Vocals?.GetValueOrDefault(k)).OfType<VocalPart>().Where(v => v.Notes.Count > 0).ToList();

    /// <summary>The kit the drum part was charted for. Null when the chart has no drums.</summary>
    public DrumKit? Drums { get; set; }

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

    public List<LaneMarker>? LanesFor(Instrument instrument, Difficulty difficulty) => PhrasesFor(Lanes, instrument, difficulty);

    public List<Phrase>? FillsFor(Instrument instrument, Difficulty difficulty) => PhrasesFor(Fills, instrument, difficulty);

    public List<Phrase>? DiscoFlipsFor(Difficulty difficulty) =>
        DiscoFlips == null ? null : PhrasesFor(new Dictionary<string, Dictionary<string, List<Phrase>>> { [Key(Instrument.Drums)] = DiscoFlips }, Instrument.Drums, difficulty);

    public List<Phrase>? BigRockEndingsFor(Instrument instrument) => BigRockEndings?.GetValueOrDefault(Key(instrument));

    private static List<T>? PhrasesFor<T>(Dictionary<string, Dictionary<string, List<T>>>? all, Instrument instrument, Difficulty difficulty)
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
            .Select(d => byDifficulty[Key(d)]).FirstOrDefault() ?? new List<T>();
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

    /// <summary>A difficulty's id, as saved everywhere: <c>easy</c> … <c>expert</c>, <c>expert_plus</c>.</summary>
    public static string Key(Difficulty difficulty) => difficulty == Difficulty.ExpertPlus ? "expert_plus" : difficulty.ToString().ToLowerInvariant();

    /// <summary>A difficulty from its id (<see cref="Key(Difficulty)"/>; case, '_', '-' and '+' ignored, so "Expert+" works too).</summary>
    public static bool TryParseDifficulty(string? id, out Difficulty difficulty)
    {
        var plain = (id ?? "").Replace("_", "").Replace("-", "").Replace(" ", "").Replace("+", "plus").Trim();
        if (plain.Length > 0 && !char.IsDigit(plain[0]) && Enum.TryParse(plain, ignoreCase: true, out difficulty) && Enum.IsDefined(difficulty))
        {
            return true;
        }

        difficulty = default;
        return false;
    }

    /// <summary>A difficulty as players see it: "Easy" … "Expert", "Expert+".</summary>
    public static string DisplayName(Difficulty difficulty) => difficulty == Difficulty.ExpertPlus ? "Expert+" : difficulty.ToString();

    /// <summary>How many difficulties there are (the length of <see cref="NoteCounts"/>).</summary>
    public static readonly int DifficultyCount = Enum.GetValues<Difficulty>().Length;

    /// <summary>Notes per difficulty (indexed by <see cref="Difficulty"/>), 0 for a difficulty the part doesn't have.</summary>
    public int[] NoteCounts(Instrument instrument)
    {
        if (instrument == Instrument.Vocals)
        {
            // One line for every difficulty (what changes is how close to the note counts): Easy to Expert.
            var sung = LeadVocalPart?.Notes.Count ?? 0;
            return Enum.GetValues<Difficulty>().Select(d => d == Difficulty.ExpertPlus ? 0 : sung).ToArray();
        }

        var byDifficulty = Parts.GetValueOrDefault(Key(instrument));
        return Enum.GetValues<Difficulty>().Select(d => byDifficulty?.GetValueOrDefault(Key(d))?.Count ?? 0).ToArray();
    }

    /// <summary>The difficulties a part has notes for, easiest first. Exactly those: none filled in.</summary>
    public List<Difficulty> Difficulties(Instrument instrument) =>
        instrument == Instrument.Vocals
            ? LeadVocalPart == null ? new List<Difficulty>() : new List<Difficulty> { Difficulty.Easy, Difficulty.Medium, Difficulty.Hard, Difficulty.Expert }
            : Parts.TryGetValue(Key(instrument), out var byDifficulty)
            ? Enum.GetValues<Difficulty>().Where(d => byDifficulty.TryGetValue(Key(d), out var n) && n.Count > 0).ToList()
            : new List<Difficulty>();

    /// <summary>Whether the chart has any notes for an instrument.</summary>
    public bool Has(Instrument instrument) =>
        Parts.TryGetValue(Key(instrument), out var byDifficulty) && byDifficulty.Values.Any(v => v.Count > 0);

    /// <summary>Whether a player can play this part of the chart: notes for an instrument, a lead vocal line for vocals.</summary>
    public bool CanPlay(Instrument instrument) => instrument == Instrument.Vocals ? LeadVocalPart != null : Has(instrument);

    /// <summary>The instruments this chart can be played on.</summary>
    public IEnumerable<Instrument> Instruments => Enum.GetValues<Instrument>().Where(Has);

    /// <summary>
    /// The parts a player can pick, with notes per difficulty (<see cref="NoteCounts"/>): every instrument with
    /// notes, and vocals when the chart has a lead vocal line. What the setlist and part select know a song by.
    /// </summary>
    public Dictionary<Instrument, int[]> PartCounts()
    {
        var parts = Instruments.Where(i => i != Instrument.Vocals).ToDictionary(i => i, NoteCounts);
        if (LeadVocalPart != null)
        {
            parts[Instrument.Vocals] = NoteCounts(Instrument.Vocals);
        }

        return parts;
    }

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

    /// <summary>Guitar notes.</summary>
    public List<Note> NotesFor(Difficulty difficulty) => NotesFor(Instrument.Guitar, difficulty);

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
}
