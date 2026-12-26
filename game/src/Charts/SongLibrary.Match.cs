using System;
using System.Collections.Generic;
using System.Linq;

namespace Riffover.Charts;

/// <summary>A song in the library (learned, downloaded or imported), as listed on the setlist screen.</summary>
public sealed record SongEntry(
    string TrackKey,
    string Title,
    string Artist,
    double Bpm,
    double DurationSec,
    int[] NoteCounts, // guitar, per Difficulty (0 where it has none)
    DateTime LearnedAt,
    string Path, // the song folder (or .sng file)
    bool OldChart, // charted by an older generator: re-learning it gives a better chart
    Provenance? Provenance, // null for charts made before charts recorded it
    IReadOnlyDictionary<Instrument, int[]> Parts) // note counts per Difficulty (0 where it has none), for each instrument it has
{
    public string Genre { get; init; } = "";

    /// <summary>The year it came out, or 0.</summary>
    public int Year { get; init; }

    /// <summary>Its place on the album, or 0.</summary>
    public int Track { get; init; }

    /// <summary>The parts with a solo long enough for FREESTYLE SOLOS.</summary>
    public IReadOnlyCollection<Instrument> Solos { get; init; } = Array.Empty<Instrument>();

    /// <summary>How long it is to a person: <see cref="DurationSec"/>, or where its last note ends when the song files don't say. Never used for matching.</summary>
    public double LengthSec { get => _lengthSec > 0 ? _lengthSec : DurationSec; init => _lengthSec = value; }

    private readonly double _lengthSec;

    public bool Has(Instrument instrument) => Parts.ContainsKey(instrument);

    public int[] NotesFor(Instrument instrument) => Parts.TryGetValue(instrument, out var counts) ? counts : new int[Chart.DifficultyCount];

    /// <summary>The difficulties a part has, easiest first.</summary>
    public List<Difficulty> Difficulties(Instrument instrument)
    {
        var counts = NotesFor(instrument);
        return Enum.GetValues<Difficulty>().Where(d => (int)d < counts.Length && counts[(int)d] > 0).ToList();
    }

    /// <summary>The pre-2026-12 key ("Artist — Title"), for migrating old scores.</summary>
    public string LegacyKey => TrackKeys.Legacy(Artist, Title);

    /// <summary>From the player's songs folders (<see cref="Provenance.ImportedFrom"/>): read in place, never changed or deleted.</summary>
    public bool Imported => Provenance?.ImportedFrom != null;
}

// The engine-free half of the library: matching songs and choosing between charts of the same song.
public static partial class SongLibrary
{
    /// <summary>
    /// How far an imported chart's length may be from the playing song's and still match. Looser
    /// than <see cref="TrackKeys.DurationToleranceSec"/>: song.ini's song_length is the length of
    /// the audio the charter used (often with a bit more or less silence at the end), not the
    /// version your music app plays. Only used when no chart matches within the strict tolerance.
    /// </summary>
    public const double ImportedToleranceSec = 10.0;

    /// <summary>
    /// The library entry for a song as an app reports it: same normalized artist and title, and
    /// a length within <see cref="TrackKeys.DurationToleranceSec"/> (apps often disagree by a
    /// second). Unknown lengths match on artist and title alone. Closest length wins. When nothing
    /// matches that closely, an imported chart within <see cref="ImportedToleranceSec"/> does.
    /// </summary>
    public static SongEntry? Find(IReadOnlyList<SongEntry> songs, string artist, string title, double durationSec)
    {
        var a = TrackKeys.NormalizeArtist(artist);
        var t = TrackKeys.NormalizeTitle(title);
        if (t.Length == 0)
        {
            return null;
        }

        SongEntry? best = null, loose = null;
        double bestGap = double.MaxValue, looseGap = double.MaxValue;
        foreach (var s in songs)
        {
            if (TrackKeys.NormalizeTitle(s.Title) != t || TrackKeys.NormalizeArtist(s.Artist) != a)
            {
                continue;
            }

            var gap = Gap(s.DurationSec, durationSec);
            if (gap <= TrackKeys.DurationToleranceSec && gap < bestGap)
            {
                best = s;
                bestGap = gap;
            }
            else if (s.Imported && gap <= ImportedToleranceSec && gap < looseGap)
            {
                loose = s;
                looseGap = gap;
            }
        }

        return best ?? loose;
    }

    /// <summary>Length difference; an unknown length (0) counts as just within the strict tolerance.</summary>
    private static double Gap(double a, double b) => a <= 0 || b <= 0 ? TrackKeys.DurationToleranceSec : Math.Abs(a - b);

    /// <summary>
    /// One chart per song for the setlist, newest first. Imported charts sit alongside the
    /// learned and downloaded ones; when an imported chart is the same song (same artist and
    /// title, length within <see cref="ImportedToleranceSec"/>) as another chart:
    ///
    /// - a downloaded (or otherwise hand-made) chart in the library wins: it comes with its music;
    /// - against a generated (learned) chart, the more recent one wins: importing a hand-made
    ///   chart replaces a song you learned before, and learning the song again after importing
    ///   puts the generated chart back in front. Neither file is deleted or overwritten;
    /// - between two imported copies of the same song, the more recently imported one wins.
    ///
    /// Hidden charts stay in <see cref="All"/>.
    /// </summary>
    public static IReadOnlyList<SongEntry> Dedupe(IReadOnlyList<SongEntry> songs)
    {
        var shown = songs.Where(s => !s.Imported).ToList();
        foreach (var imported in songs.Where(s => s.Imported).OrderByDescending(s => s.LearnedAt).ThenBy(s => s.Path, StringComparer.OrdinalIgnoreCase))
        {
            var same = shown.FirstOrDefault(s => SameSong(s, imported));
            if (same == null)
            {
                shown.Add(imported);
            }
            else if (!same.Imported && same.Provenance?.Origin != ChartOrigin.Authored && imported.LearnedAt >= same.LearnedAt)
            {
                shown[shown.IndexOf(same)] = imported;
            }
        }

        return shown.OrderByDescending(s => s.LearnedAt).ToList();
    }

    private static bool SameSong(SongEntry a, SongEntry b) =>
        TrackKeys.NormalizeTitle(a.Title) == TrackKeys.NormalizeTitle(b.Title)
        && TrackKeys.NormalizeArtist(a.Artist) == TrackKeys.NormalizeArtist(b.Artist)
        && Gap(a.DurationSec, b.DurationSec) <= ImportedToleranceSec;
}
