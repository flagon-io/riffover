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
/// difficulty; only guitar is generated today. The order is the order they're offered in.
/// </summary>
public enum Instrument
{
    Guitar,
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

    /// <summary>Marketplace listing id, once charts can be shared; null for local charts.</summary>
    public string? ListingId { get; set; }

    /// <summary>
    /// For a chart imported from the player's songs folder: the song folder or .sng file it was
    /// converted from (on this PC). Null for every other chart. Imported charts are never shared.
    /// </summary>
    public string? ImportedFrom { get; set; }
}

/// <summary>One gem on the highway. Lane 0..4 = green, red, yellow, blue, orange.</summary>
public sealed class Note
{
    /// <summary>Song time in seconds (the music app's position, not time into the learn audio).</summary>
    public double T { get; set; }

    public int Lane { get; set; }

    /// <summary>Sustain length in seconds; 0 for a plain note.</summary>
    public double Len { get; set; }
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
/// A chart: notes per instrument and difficulty, the beat grid, and where it came from. Version 2
/// (the game writes this); version 1 files from the retired Python prototype, and the C# charter's raw
/// output, have guitar only under "difficulties" and no provenance, and still load. See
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

    /// <summary>Serialize as version 2 (parts only; the version 1 field is left out).</summary>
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
