using System;
using System.Collections.Generic;
using System.Globalization;
using System.Net.Http;
using System.Text;
using System.Text.Json;
using System.Text.Json.Nodes;
using System.Threading;
using System.Threading.Tasks;
using Riffover.Game;

namespace Riffover.Online;

public enum SyncOutcome
{
    Ok,
    SignedOut,

    /// <summary>Riffover couldn't be reached, or answered with an error: try again later.</summary>
    Offline,

    /// <summary>Riffover refused the request itself (422 and the like): retrying the same thing won't help.</summary>
    Refused,
}

/// <summary>
/// Favorites and songlists with the account: POST /me/songlists/sync sends what changed here since the last sync and
/// answers everything that changed on the server since (docs/api.md). <see cref="Songlists"/> does the merging; this is
/// the wire. The game snapshots <see cref="Songlists.Pending"/> on its own thread, sends it here off it, and applies the
/// answer back on its thread. No Godot: unit tested.
/// </summary>
public static class SonglistSync
{
    public static string Url(AccountClient account) => $"{account.ApiBase.TrimEnd('/')}/me/songlists/sync";

    public static async Task<(SyncOutcome Outcome, SyncBatch? Answer)> SendAsync(AccountClient account, SyncBatch batch, CancellationToken ct)
    {
        var body = Encode(batch);
        try
        {
            using var res = await account.SendAuthorized(
                () => new HttpRequestMessage(HttpMethod.Post, Url(account)) { Content = new StringContent(body, Encoding.UTF8, "application/json") }, ct);
            if (res == null)
            {
                return (account.SignedIn ? SyncOutcome.Offline : SyncOutcome.SignedOut, null);
            }

            var code = (int)res.StatusCode;
            if (res.IsSuccessStatusCode)
            {
                return (SyncOutcome.Ok, Decode(await res.Content.ReadAsStringAsync(ct)));
            }

            return code is 400 or 403 or 413 or 422 ? (SyncOutcome.Refused, null) : (SyncOutcome.Offline, null);
        }
        catch (Exception e) when (e is HttpRequestException || (e is TaskCanceledException && !ct.IsCancellationRequested))
        {
            return (SyncOutcome.Offline, null);
        }
        catch (Exception e) when (e is JsonException or FormatException or InvalidOperationException)
        {
            return (SyncOutcome.Refused, null);
        }
    }

    public static string Time(DateTime t) => t.ToUniversalTime().ToString("yyyy-MM-dd'T'HH:mm:ss.fff'Z'", CultureInfo.InvariantCulture);

    private static DateTime ParseTime(JsonNode? n) =>
        DateTime.Parse(n!.GetValue<string>(), CultureInfo.InvariantCulture, DateTimeStyles.AdjustToUniversal | DateTimeStyles.AssumeUniversal);

    public static string Encode(SyncBatch b)
    {
        var lists = new JsonArray();
        foreach (var l in b.Lists)
        {
            lists.Add(new JsonObject { ["id"] = l.Id, ["name"] = l.Name, ["updated_at"] = Time(l.UpdatedAt), ["deleted"] = l.Deleted });
        }

        var items = new JsonArray();
        foreach (var i in b.Items)
        {
            items.Add(new JsonObject
            {
                ["list"] = i.List, ["key"] = i.Key, ["title"] = i.Title, ["artist"] = i.Artist,
                ["added_at"] = Time(i.AddedAt), ["updated_at"] = Time(i.UpdatedAt), ["deleted"] = i.Deleted,
            });
        }

        return new JsonObject { ["since"] = b.Rev, ["lists"] = lists, ["items"] = items }.ToJsonString();
    }

    public static SyncBatch Decode(string json)
    {
        var root = JsonNode.Parse(json)!.AsObject();
        var lists = new List<ListChange>();
        foreach (var n in root["lists"]?.AsArray() ?? new JsonArray())
        {
            lists.Add(new ListChange(n!["id"]!.GetValue<string>(), n["name"]?.GetValue<string>() ?? "", ParseTime(n["updated_at"]), n["deleted"]?.GetValue<bool>() ?? false));
        }

        var items = new List<ItemChange>();
        foreach (var n in root["items"]?.AsArray() ?? new JsonArray())
        {
            items.Add(new ItemChange(
                n!["list"]!.GetValue<string>(), n["key"]!.GetValue<string>(), n["title"]?.GetValue<string>() ?? "", n["artist"]?.GetValue<string>() ?? "",
                ParseTime(n["added_at"]), ParseTime(n["updated_at"]), n["deleted"]?.GetValue<bool>() ?? false));
        }

        return new SyncBatch(root["rev"]?.GetValue<long>() ?? 0, lists, items);
    }
}
