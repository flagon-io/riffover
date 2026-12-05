using System;
using System.Globalization;
using System.Text;
using System.Text.RegularExpressions;

namespace Riffover.Charts;

/// <summary>
/// Song identity for charts and scores: normalized artist + title + length rounded to the
/// second, e.g. "queen|bohemian rhapsody|355". Nothing about the app that played it, so a song
/// learned from one app plays from another.
///
/// Apps disagree on small things, so normalization folds case, Unicode forms, curly quotes,
/// dashes and runs of whitespace, and writes featured-artist credits one way ("ft.",
/// "featuring", "[feat. X]" all become "(feat. X)" in titles, "feat." in artists). Titles also
/// lose remaster tags (" - Remastered 2011", "(2011 Remaster)"), which apps attach
/// inconsistently to the same recording. Live, acoustic, demo, edit and version tags are kept:
/// those are different recordings. Lookups (<see cref="SongLibrary.Find"/>) also require a
/// length within <see cref="DurationToleranceSec"/>, which guards against two different
/// recordings that normalize to the same title.
/// </summary>
public static partial class TrackKeys
{
    public const double DurationToleranceSec = 2.0;

    public static string Make(string artist, string title, double durationSec) =>
        $"{NormalizeArtist(artist)}|{NormalizeTitle(title)}|{Seconds(durationSec)}";

    public static string NormalizeArtist(string artist) => Feat(Normalize(artist));

    public static string NormalizeTitle(string title)
    {
        var t = Feat(Normalize(title));
        t = RemasterInBrackets().Replace(t, "");
        t = RemasterAfterDash().Replace(t, "");
        // "[feat. x]" and "(feat. x)" are the same credit.
        t = FeatInSquareBrackets().Replace(t, "(feat. $1)");
        return Whitespace().Replace(t, " ").Trim();
    }

    /// <summary>"ft", "ft.", "feat", "featuring" → "feat.".</summary>
    private static string Feat(string s) => FeatWord().Replace(s, "feat.");

    public static int Seconds(double durationSec) =>
        durationSec > 0 ? (int)Math.Round(durationSec, MidpointRounding.AwayFromZero) : 0;

    /// <summary>"Artist — Title", the key format before 2026-12 (charts and scores used it).</summary>
    public static string Legacy(string artist, string title) => $"{artist.Trim()} — {title.Trim()}";

    public static string Normalize(string s)
    {
        if (string.IsNullOrWhiteSpace(s))
        {
            return "";
        }

        var sb = new StringBuilder(s.Length);
        foreach (var ch in s.Normalize(NormalizationForm.FormKC))
        {
            sb.Append(ch switch
            {
                '\u2018' or '\u2019' or '\u201B' or '\u2032' or '`' => '\'',
                '\u201C' or '\u201D' or '\u201F' or '\u2033' => '"',
                '\u2010' or '\u2011' or '\u2012' or '\u2013' or '\u2014' or '\u2015' or '\u2212' => '-',
                '|' => '/',
                _ => char.ToLower(ch, CultureInfo.InvariantCulture),
            });
        }

        return Whitespace().Replace(sb.ToString(), " ").Trim();
    }

    [GeneratedRegex(@"\s+")]
    private static partial Regex Whitespace();

    [GeneratedRegex(@"(?<![\w.])(?:featuring|feat|ft)\b\.?")]
    private static partial Regex FeatWord();

    // What a remaster tag says: "remastered", "2011 remaster", "remastered 2011", "digital
    // remaster", "2009 remastered version", "re-mastered". Nothing else may share the tag.
    private const string RemasterTag =
        @"(?:\d{4}\s+)?(?:digital(?:ly)?\s+)?re-?master(?:ed)?(?:\s+\d{4})?(?:\s+version)?";

    [GeneratedRegex(@"\s*[(\[]\s*" + RemasterTag + @"\s*[)\]]")]
    private static partial Regex RemasterInBrackets();

    // " - Remastered 2011", only as a whole dash-separated segment (at the end or before another).
    [GeneratedRegex(@"\s+-\s+" + RemasterTag + @"(?=\s+-\s|\s*$)")]
    private static partial Regex RemasterAfterDash();

    [GeneratedRegex(@"\[\s*feat\.\s*([^\]]*?)\s*\]")]
    private static partial Regex FeatInSquareBrackets();
}
