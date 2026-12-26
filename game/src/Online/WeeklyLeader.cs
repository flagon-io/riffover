using System;
using System.Net.Http;
using System.Text.Json;
using System.Threading;
using System.Threading.Tasks;

namespace Riffover.Online;

/// <summary>
/// Who leads this week's song (GET /leaderboards/week), for its row on the PLAY page. Null when nobody has played it yet, the
/// site's list has moved on to another song, or Riffover can't be reached: the row just doesn't say.
/// </summary>
public static class WeeklyLeader
{
    private static readonly HttpClient Http = new() { Timeout = TimeSpan.FromSeconds(10) };

    public static async Task<(string Name, int Score, string Instrument, string Difficulty)?> GetAsync(string apiBase, string songRef, CancellationToken ct)
    {
        try
        {
            return Parse(await Http.GetStringAsync($"{apiBase.TrimEnd('/')}/leaderboards/week", ct), songRef);
        }
        catch (Exception e) when (e is HttpRequestException or TaskCanceledException)
        {
            return null;
        }
    }

    public static (string Name, int Score, string Instrument, string Difficulty)? Parse(string json, string songRef)
    {
        try
        {
            using var doc = JsonDocument.Parse(json);
            var root = doc.RootElement;
            if (root.GetProperty("song").GetProperty("ref").GetString() != songRef || root.GetProperty("items").GetArrayLength() == 0)
            {
                return null;
            }

            var top = root.GetProperty("items")[0];
            var chart = top.GetProperty("chart");
            var name = top.GetProperty("player").GetProperty("display_name").GetString();
            return string.IsNullOrWhiteSpace(name) ? null
                : (name, top.GetProperty("score").GetInt32(), chart.GetProperty("instrument").GetString() ?? "", chart.GetProperty("difficulty").GetString() ?? "");
        }
        catch (Exception e) when (e is JsonException or System.Collections.Generic.KeyNotFoundException or InvalidOperationException or FormatException)
        {
            return null;
        }
    }
}
