using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Net.Http;
using System.Text;
using System.Text.Json;
using System.Text.Json.Nodes;
using System.Threading;
using System.Threading.Tasks;

namespace Riffover.Platform;

/// <summary>
/// Reports of engine crashes, between the crash and the next start. When the engine itself crashes the game can't clean
/// anything up: Sentry's helper process writes the report, with the full path of every library the game had loaded, which on
/// Windows runs through the player's user folder. So the helper only leaves the report on disk (<see cref="CrashReports"/>
/// sets that up), and the next start goes through it here: every text in it is scrubbed like any other report's, anything
/// that isn't text we can read (a memory dump) is dropped, and only then is it sent. With crash reports off by then, it's
/// deleted. Without a network it waits for a later start. No Godot here: unit tested.
/// </summary>
public sealed class CrashOutbox
{
    /// <summary>The most reports kept waiting; older ones go first.</summary>
    public const int MaxWaiting = 10;

    private const string Pattern = "*.envelope";
    private readonly string _dir;

    /// <param name="dir">Where cleaned reports wait to be sent.</param>
    public CrashOutbox(string dir)
    {
        _dir = dir;
    }

    public int Waiting => Files(_dir).Count;

    /// <summary>
    /// Takes in what the helper left (<paramref name="from"/>), cleaned. Runs before Sentry starts, which deletes reports there
    /// that are over an hour old. The original goes whatever happens: one that can't be read is never sent as it is.
    /// </summary>
    public int Collect(string from, CrashScrub scrub)
    {
        var taken = 0;
        foreach (var file in Files(from))
        {
            try
            {
                if (Clean(File.ReadAllBytes(file), scrub) is { } clean)
                {
                    Directory.CreateDirectory(_dir);
                    File.WriteAllBytes(Path.Combine(_dir, Path.GetFileName(file)), clean);
                    taken++;
                }
            }
            catch (Exception e) when (e is IOException or UnauthorizedAccessException)
            {
                // Left out; the original still goes, below.
            }

            Delete(file);
        }

        foreach (var old in Files(_dir).SkipLast(MaxWaiting))
        {
            Delete(old);
        }

        return taken;
    }

    /// <summary>
    /// macOS: Sentry keeps an engine crash there itself, as JSON, and sends it at the next start. Takes the player's folder and
    /// names out of the files where they are, before Sentry starts. One that can't be cleaned is deleted.
    /// </summary>
    public static int CleanInPlace(string root, CrashScrub scrub)
    {
        var cleaned = 0;
        if (!Directory.Exists(root))
        {
            return 0;
        }

        foreach (var file in Directory.GetFiles(root, "*-report-*.json", SearchOption.AllDirectories))
        {
            try
            {
                File.WriteAllText(file, scrub.Scrub(File.ReadAllText(file).Replace("\\/", "/"))); // JSON may write / as \/
                cleaned++;
            }
            catch (Exception e) when (e is IOException or UnauthorizedAccessException)
            {
                Delete(file);
            }
        }

        return cleaned;
    }

    /// <summary>Deletes every report, waiting or just left by the helper: crash reports are off.</summary>
    public void Discard(string from)
    {
        foreach (var file in Files(from).Concat(Files(_dir)))
        {
            Delete(file);
        }
    }

    /// <summary>Sends what's waiting, and deletes each once it arrived (or was refused for good). Returns how many arrived.</summary>
    public async Task<int> SendAsync(HttpClient http, string dsn, CancellationToken cancel = default)
    {
        if (ProblemReport.Endpoint(dsn) is not { } to)
        {
            return 0;
        }

        var sent = 0;
        foreach (var file in Files(_dir))
        {
            try
            {
                using var request = new HttpRequestMessage(HttpMethod.Post, to.Url) { Content = new ByteArrayContent(await File.ReadAllBytesAsync(file, cancel).ConfigureAwait(false)) };
                request.Content.Headers.TryAddWithoutValidation("Content-Type", "application/x-sentry-envelope");
                request.Headers.TryAddWithoutValidation("X-Sentry-Auth", $"Sentry sentry_version=7, sentry_client=riffover.game/1, sentry_key={to.Key}");
                using var response = await http.SendAsync(request, cancel).ConfigureAwait(false);
                if ((int)response.StatusCode is 408 or 429 or >= 500)
                {
                    break; // busy: the rest would get the same answer
                }

                sent += response.IsSuccessStatusCode ? 1 : 0;
                Delete(file);
            }
            catch (Exception e) when (e is HttpRequestException or OperationCanceledException or IOException or UnauthorizedAccessException)
            {
                break; // offline: a later start sends it
            }
        }

        return sent;
    }

    /// <summary>
    /// A report with every text in it scrubbed, or null when there's no event to send. The format is Sentry's envelope: a
    /// line of JSON, then for each item a line of JSON (its type, and maybe its length) and its content. Only events and
    /// sessions are kept: an attachment (a memory dump) can hold anything.
    /// </summary>
    public static byte[]? Clean(byte[] envelope, CrashScrub scrub)
    {
        try
        {
            var at = 0;
            if (JsonNode.Parse(Line(envelope.AsSpan(), ref at)) is not JsonObject header)
            {
                return null;
            }

            using var ms = new MemoryStream();
            Write(ms, new JsonObject
            {
                ["event_id"] = header["event_id"]?.DeepClone(),
                ["sent_at"] = DateTime.UtcNow.ToString("yyyy-MM-ddTHH:mm:ssZ"),
            });
            var events = 0;
            while (at < envelope.Length)
            {
                var line = Line(envelope.AsSpan(), ref at);
                if (line.IsEmpty)
                {
                    continue;
                }

                if (JsonNode.Parse(line) is not JsonObject item)
                {
                    return null;
                }

                ReadOnlySpan<byte> body;
                if (item["length"] is { } length)
                {
                    body = envelope.AsSpan(at, (int)length);
                    at += body.Length;
                }
                else
                {
                    body = Line(envelope.AsSpan(), ref at);
                }

                var type = (string?)item["type"];
                if (type is not ("event" or "session") || JsonNode.Parse(body) is not JsonObject content)
                {
                    continue;
                }

                if (type == "event")
                {
                    content.Remove("server_name"); // the PC's name
                    events++;
                }

                var clean = Encoding.UTF8.GetBytes(Scrubbed(content, scrub)!.ToJsonString());
                Write(ms, new JsonObject { ["type"] = type, ["length"] = clean.Length });
                ms.Write(clean);
                ms.WriteByte((byte)'\n');
            }

            return events > 0 ? ms.ToArray() : null;
        }
        catch (Exception e) when (e is JsonException or InvalidOperationException or FormatException or ArgumentException or OverflowException)
        {
            return null; // cut short or not an envelope
        }
    }

    private static JsonNode? Scrubbed(JsonNode? node, CrashScrub scrub)
    {
        switch (node)
        {
            case JsonObject o:
                var into = new JsonObject();
                foreach (var (key, value) in o)
                {
                    into[scrub.Scrub(key)!] = Scrubbed(value, scrub);
                }

                return into;
            case JsonArray a:
                return new JsonArray(a.Select(v => Scrubbed(v, scrub)).ToArray());
            case JsonValue v when v.TryGetValue<string>(out var text):
                return JsonValue.Create(scrub.Scrub(text));
            default:
                return node?.DeepClone();
        }
    }

    private static ReadOnlySpan<byte> Line(ReadOnlySpan<byte> all, scoped ref int at)
    {
        var rest = all[at..];
        var end = rest.IndexOf((byte)'\n');
        var line = end < 0 ? rest : rest[..end];
        at += line.Length + (end < 0 ? 0 : 1);
        return line;
    }

    private static void Write(Stream to, JsonObject line)
    {
        to.Write(Encoding.UTF8.GetBytes(line.ToJsonString()));
        to.WriteByte((byte)'\n');
    }

    /// <summary>The reports in a folder, oldest first.</summary>
    private static List<string> Files(string dir)
    {
        try
        {
            return Directory.Exists(dir) ? Directory.GetFiles(dir, Pattern).OrderBy(File.GetLastWriteTimeUtc).ToList() : [];
        }
        catch (Exception e) when (e is IOException or UnauthorizedAccessException)
        {
            return [];
        }
    }

    private static void Delete(string file)
    {
        try
        {
            File.Delete(file);
        }
        catch (Exception e) when (e is IOException or UnauthorizedAccessException)
        {
            // In use or read-only: the next start tries again.
        }
    }
}
