using System;
using System.Collections.Generic;
using System.Globalization;
using System.Net.Http;
using System.Text;
using System.Text.Json;
using System.Threading.Tasks;

namespace Riffover.Platform;

/// <summary>
/// Usage counts: how many copies of the game are opened and play a song, without knowing whose. Each is one small POST a
/// day at most (services/usage): what happened, the build, the OS, and whether it's this PC's first of the day, week
/// and month. The PC remembers that itself, so the counts add up with no ID for the player or the PC. Never the account,
/// songs, files or hardware. With the network gone nothing waits, nothing is queued and nothing is said.
/// </summary>
public static class UsageCounts
{
    public const string DefaultUrl = "https://counts.riffover.com/";
    public const string Opened = "opened";
    public const string Played = "played";

    /// <summary>Where pings go, or null for nowhere: published builds only, unless RIFFOVER_USAGE has an address ("0" stops any build).</summary>
    public static string? UrlFor(bool published, string setting) =>
        setting == "0" ? null : setting.Length > 0 ? setting : published ? DefaultUrl : null;

    /// <summary>
    /// What a ping today is the first of ("day", "week", "month"), given the day of the last one that arrived ("" for never).
    /// Empty when today is counted already. Days are UTC and weeks start on Monday, as the counts are added up.
    /// </summary>
    public static IReadOnlyList<string> FirstOf(string last, DateOnly today)
    {
        if (!DateOnly.TryParseExact(last, "yyyy-MM-dd", CultureInfo.InvariantCulture, DateTimeStyles.None, out var before))
        {
            return ["day", "week", "month"];
        }

        // Compared for being different, not later: a clock that was once set ahead must not stop the counts until then.
        var first = new List<string>();
        if (before != today)
        {
            first.Add("day");
            if (Monday(before) != Monday(today))
            {
                first.Add("week");
            }

            if ((before.Year, before.Month) != (today.Year, today.Month))
            {
                first.Add("month");
            }
        }

        return first;
    }

    public static string Stamp(DateOnly day) => day.ToString("yyyy-MM-dd", CultureInfo.InvariantCulture);

    /// <summary>Everything that's sent. docs/getting-started.md shows it to players: change both together.</summary>
    public static string Body(string ev, int build, string os, IReadOnlyList<string> first) =>
        JsonSerializer.Serialize(new { @event = ev, build, os, first });

    /// <summary>Sends one ping. Whether it was counted; never throws.</summary>
    public static async Task<bool> SendAsync(HttpClient http, string url, string body)
    {
        try
        {
            using var content = new StringContent(body, Encoding.UTF8, "application/json");
            using var response = await http.PostAsync(url, content).ConfigureAwait(false);
            return response.IsSuccessStatusCode;
        }
        catch (Exception)
        {
            return false; // offline, or the counter is down or gone: it doesn't matter
        }
    }

    private static int Monday(DateOnly d) => d.DayNumber - ((int)d.DayOfWeek + 6) % 7;
}
