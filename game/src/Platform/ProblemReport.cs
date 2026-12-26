using System;
using System.Collections.Generic;
using System.IO;
using System.Net.Http;
using System.Text;
using System.Text.Json;
using System.Threading;
using System.Threading.Tasks;

namespace Riffover.Platform;

/// <summary>A file sent along with a report: its name, and its text.</summary>
public sealed record ReportFile(string Name, string Text);

/// <summary>
/// A problem a player chose to report (Settings → HELP → REPORT A PROBLEM): what it's about, their own words, and files (this
/// session's log, their controllers and settings). It goes to Sentry's user feedback, where only Riffover's makers read it,
/// as one request that either arrives or doesn't, so the game can say which. It doesn't go through the crash reporter: that may be
/// off, and its setting is about reports nobody asked for. This one is sent only by pressing SEND. No Godot here: unit tested.
/// </summary>
public sealed record ProblemReport(string About, string Note, string Release, string Environment, IReadOnlyDictionary<string, string> Tags, IReadOnlyList<ReportFile> Files)
{
    /// <summary>The most of a file that's sent: its end, where the trouble is.</summary>
    public const int MaxFileChars = 200_000;

    public string Message => Note.Trim().Length > 0 ? $"[{About}] {Note.Trim()}" : $"[{About}] The player sent this without a note, so the attached log and details say what happened. Controller: {Tags.GetValueOrDefault("controller", "none")}.";

    /// <summary>The end of a long text, from a line's start, saying it was cut.</summary>
    public static string Tail(string text, int max = MaxFileChars)
    {
        if (text.Length <= max)
        {
            return text;
        }

        var from = text.Length - max;
        var line = text.IndexOf('\n', from);
        return "(start cut)\n" + text[(line >= 0 && line + 1 < text.Length ? line + 1 : from)..];
    }

    /// <summary>Swaps the player's own folders for a name, so a report doesn't say how their drives are laid out.</summary>
    public static string HideFolders(string text, IEnumerable<string> folders)
    {
        foreach (var f in folders)
        {
            var path = f.TrimEnd('/', '\\');
            if (path.Length < 3)
            {
                continue; // a whole drive: "C:" would match everywhere
            }

            text = text.Replace(path, "<songs folder>", StringComparison.OrdinalIgnoreCase)
                .Replace(path.Replace('\\', '/'), "<songs folder>", StringComparison.OrdinalIgnoreCase);
        }

        return text;
    }

    /// <summary>Where a DSN's envelopes go, and its public key; null when it isn't one.</summary>
    public static (Uri Url, string Key)? Endpoint(string dsn)
    {
        if (!Uri.TryCreate(dsn, UriKind.Absolute, out var u) || u.UserInfo.Length == 0 || u.AbsolutePath.Trim('/').Length == 0)
        {
            return null;
        }

        return (new Uri($"{u.Scheme}://{u.Authority}/api/{u.AbsolutePath.Trim('/')}/envelope/"), u.UserInfo.Split(':')[0]);
    }

    /// <summary>The request's body: Sentry's envelope format, a feedback event and its attachments.</summary>
    public byte[] Envelope(Guid id, DateTimeOffset at)
    {
        using var ms = new MemoryStream();
        void Line(object o)
        {
            ms.Write(JsonSerializer.SerializeToUtf8Bytes(o));
            ms.WriteByte((byte)'\n');
        }

        var tags = new Dictionary<string, string>(Tags) { ["about"] = About };
        var payload = JsonSerializer.SerializeToUtf8Bytes(new
        {
            event_id = id.ToString("N"),
            timestamp = at.ToUnixTimeSeconds(),
            platform = "csharp",
            level = "info",
            release = Release,
            environment = Environment,
            tags,
            contexts = new { feedback = new { message = Message, source = "game" } },
            sdk = new { name = "riffover.game", version = "1", settings = new { infer_ip = "never" } },
        });
        Line(new { event_id = id.ToString("N"), sent_at = at.UtcDateTime.ToString("yyyy-MM-ddTHH:mm:ssZ") });
        Line(new { type = "feedback", content_type = "application/json", length = payload.Length });
        ms.Write(payload);
        ms.WriteByte((byte)'\n');
        foreach (var f in Files)
        {
            var bytes = Encoding.UTF8.GetBytes(Tail(f.Text));
            Line(new { type = "attachment", length = bytes.Length, filename = f.Name, content_type = "text/plain" });
            ms.Write(bytes);
            ms.WriteByte((byte)'\n');
        }

        return ms.ToArray();
    }

    /// <summary>Sends it. Null when it arrived; else what to tell the player.</summary>
    public async Task<string?> SendAsync(HttpClient http, string dsn, CancellationToken cancel = default)
    {
        if (Endpoint(dsn) is not { } to)
        {
            return "This copy of Riffover has nowhere to send reports.";
        }

        try
        {
            using var request = new HttpRequestMessage(HttpMethod.Post, to.Url) { Content = new ByteArrayContent(Envelope(Guid.NewGuid(), DateTimeOffset.UtcNow)) };
            request.Content.Headers.TryAddWithoutValidation("Content-Type", "application/x-sentry-envelope");
            request.Headers.TryAddWithoutValidation("X-Sentry-Auth", $"Sentry sentry_version=7, sentry_client=riffover.game/1, sentry_key={to.Key}");
            using var response = await http.SendAsync(request, cancel).ConfigureAwait(false);
            return response.IsSuccessStatusCode ? null
                : (int)response.StatusCode == 429 ? "Lots of reports are coming in right now. Try again in a few minutes."
                : $"The report wasn't accepted (error {(int)response.StatusCode}). Try again in a moment.";
        }
        catch (Exception e) when (e is HttpRequestException or OperationCanceledException or IOException)
        {
            return "Couldn't send it: no answer from the internet. Your words are still here, so try SEND again when you're online.";
        }
    }
}
