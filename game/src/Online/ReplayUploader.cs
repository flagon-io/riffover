using System;
using System.Collections.Generic;
using System.IO;
using System.IO.Compression;
using System.Linq;
using System.Net;
using System.Net.Http;
using System.Net.Http.Headers;
using System.Text;
using System.Text.Json;
using System.Threading;
using System.Threading.Tasks;

namespace Riffover.Online;

/// <summary>
/// Replays on this PC, in the user data folder: replays/pending (waiting to upload), replays/uploaded and
/// replays/rejected (the server refused it, with its reason beside it). Saved whether or not anyone is
/// signed in, so scores played offline (or before signing in) upload later. Engine-free.
/// </summary>
public sealed class ReplayQueue
{
    public ReplayQueue(string root)
    {
        Root = root;
    }

    public string Root { get; }
    public string PendingDir => Path.Combine(Root, "pending");
    public string UploadedDir => Path.Combine(Root, "uploaded");
    public string RejectedDir => Path.Combine(Root, "rejected");

    /// <summary>Written to a .part file first, then moved, so a crash never leaves half a replay to upload.</summary>
    public string Save(Replay replay)
    {
        Directory.CreateDirectory(PendingDir);
        var path = Path.Combine(PendingDir, $"{replay.Id}.json");
        var part = path + ".part";
        File.WriteAllText(part, replay.ToJson(), new UTF8Encoding(false));
        File.Move(part, path, overwrite: true);
        return path;
    }

    /// <summary>Oldest first.</summary>
    public List<string> Pending()
    {
        if (!Directory.Exists(PendingDir))
        {
            return new List<string>();
        }

        return Directory.GetFiles(PendingDir, "*.json").OrderBy(File.GetLastWriteTimeUtc).ThenBy(p => p, StringComparer.Ordinal).ToList();
    }

    public int PendingCount => Directory.Exists(PendingDir) ? Directory.GetFiles(PendingDir, "*.json").Length : 0;

    public void MarkUploaded(string path) => MoveTo(path, UploadedDir);

    public void MarkRejected(string path, string reason)
    {
        var target = MoveTo(path, RejectedDir);
        File.WriteAllText(Path.ChangeExtension(target, ".reason.txt"), reason);
    }

    private static string MoveTo(string path, string dir)
    {
        Directory.CreateDirectory(dir);
        var target = Path.Combine(dir, Path.GetFileName(path));
        File.Move(path, target, overwrite: true);
        return target;
    }
}

/// <summary>
/// Uploads pending replays in the background, one at a time, whenever someone is signed in and Riffover can
/// be reached. Nothing here ever blocks play: <see cref="TickAsync"/> runs off the main thread, failures are
/// silent apart from <see cref="Status"/>, and a network error backs off (30 s, doubling to 10 minutes).
/// The server re-judges each replay and keeps its own score (docs/accounts-and-scores.md).
/// </summary>
public sealed class ReplayUploader
{
    private static readonly TimeSpan FirstBackoff = TimeSpan.FromSeconds(30);
    private static readonly TimeSpan MaxBackoff = TimeSpan.FromMinutes(10);

    private readonly ReplayQueue _queue;
    private readonly AccountClient _account;
    private readonly Func<DateTime> _now;
    private TimeSpan _backoff = TimeSpan.Zero;
    private DateTime _nextTry = DateTime.MinValue;
    private int _running;

    public ReplayUploader(ReplayQueue queue, AccountClient account, Func<DateTime>? now = null)
    {
        _queue = queue;
        _account = account;
        _now = now ?? (() => DateTime.UtcNow);
        _account.SignedOutRemotely += () => SignedOutRemotely = true;
    }

    public bool Uploading { get; private set; }
    public bool Offline { get; private set; }

    /// <summary>Riffover answered, but with an error (5xx, 429): not the player's connection, so not "offline".</summary>
    public bool ServerTrouble { get; private set; }

    /// <summary>The website ended this device's session. Cleared when someone signs in again.</summary>
    public bool SignedOutRemotely { get; set; }

    /// <summary>The last upload's result, for the log: "uploaded 1234 pts", "refused: …".</summary>
    public string LastResult { get; private set; } = "";

    /// <summary>Plays the server said were personal bests or new board ranks since the game started.</summary>
    public int Uploaded { get; private set; }

    /// <summary>One short line for Settings → ACCOUNT and the results screen.</summary>
    public string Status
    {
        get
        {
            var waiting = _queue.PendingCount;
            if (SignedOutRemotely && !_account.SignedIn)
            {
                return waiting > 0 ? $"SIGNED OUT FROM RIFFOVER.COM · {waiting} WAITING" : "SIGNED OUT FROM RIFFOVER.COM";
            }

            if (!_account.SignedIn)
            {
                return waiting > 0 ? $"NOT SIGNED IN · {waiting} SAVED ON THIS PC" : "NOT SIGNED IN";
            }

            if (Uploading)
            {
                return $"SCORES: {waiting} WAITING · UPLOADING…";
            }

            if (Offline && ServerTrouble)
            {
                return waiting > 0 ? $"SCORES: RIFFOVER HAD A PROBLEM · {waiting} WAITING" : "SCORES: RIFFOVER HAD A PROBLEM";
            }

            if (Offline)
            {
                return waiting > 0 ? $"SCORES: OFFLINE · {waiting} WAITING" : "SCORES: OFFLINE";
            }

            return waiting > 0 ? $"SCORES: {waiting} WAITING" : "SCORES: UP TO DATE";
        }
    }

    /// <summary>True when a tick would do something now (signed in, something waiting, not backing off).</summary>
    public bool Due => _account.SignedIn && Volatile.Read(ref _running) == 0 && _now() >= _nextTry && _queue.PendingCount > 0;

    /// <summary>Try again straight away (after signing in, or a new replay).</summary>
    public void Wake()
    {
        _nextTry = DateTime.MinValue;
        _backoff = TimeSpan.Zero;
    }

    /// <summary>Upload what's waiting, oldest first, until done, signed out, or the network fails. Safe to call concurrently (extra calls return at once).</summary>
    public async Task TickAsync(CancellationToken ct)
    {
        if (Interlocked.Exchange(ref _running, 1) == 1)
        {
            return;
        }

        try
        {
            while (_account.SignedIn && _now() >= _nextTry && !ct.IsCancellationRequested)
            {
                var next = _queue.Pending().FirstOrDefault();
                if (next == null)
                {
                    return;
                }

                Uploading = true;
                var ok = await UploadOne(next, ct);
                Uploading = false;
                if (!ok)
                {
                    return;
                }
            }
        }
        finally
        {
            Uploading = false;
            Volatile.Write(ref _running, 0);
        }
    }

    /// <summary>False to stop for now (offline, signed out).</summary>
    private async Task<bool> UploadOne(string path, CancellationToken ct)
    {
        byte[] body;
        try
        {
            using var ms = new MemoryStream();
            using (var gz = new GZipStream(ms, CompressionLevel.Optimal, leaveOpen: true))
            {
                var bytes = File.ReadAllBytes(path);
                gz.Write(bytes, 0, bytes.Length);
            }

            body = ms.ToArray();
        }
        catch (IOException)
        {
            return false; // still being written, or gone: next tick
        }

        HttpResponseMessage? res;
        try
        {
            res = await _account.SendAuthorized(() =>
            {
                var content = new ByteArrayContent(body);
                content.Headers.ContentType = new MediaTypeHeaderValue("application/json");
                content.Headers.ContentEncoding.Add("gzip");
                return new HttpRequestMessage(HttpMethod.Post, _account.ApiBase + "/replays") { Content = content };
            }, ct);
        }
        catch (Exception e) when (e is HttpRequestException || (e is TaskCanceledException && !ct.IsCancellationRequested))
        {
            ServerTrouble = false;
            LastResult = $"couldn't reach Riffover: {e.Message}";
            BackOff();
            return false;
        }

        if (res == null)
        {
            // Signed out (the refresh was refused) or the refresh couldn't reach Riffover.
            if (_account.SignedIn)
            {
                BackOff();
            }

            return false;
        }

        using (res)
        {
            var text = await res.Content.ReadAsStringAsync(ct);
            var code = (int)res.StatusCode;
            if (res.IsSuccessStatusCode)
            {
                _queue.MarkUploaded(path);
                Offline = false;
                ServerTrouble = false;
                _backoff = TimeSpan.Zero;
                Uploaded++;
                LastResult = Summarize(text);
                return true;
            }

            if (code is 400 or 413 or 415 or 422)
            {
                // The server won't ever take this file: set it aside with the reason, keep going.
                _queue.MarkRejected(path, $"{code}: {text}");
                LastResult = $"refused ({code})";
                return true;
            }

            // 429, 5xx, anything else: try later.
            ServerTrouble = true;
            LastResult = $"Riffover answered {code}, trying again later";
            BackOff(res.Headers.RetryAfter?.Delta);
            return false;
        }
    }

    private void BackOff(TimeSpan? at = null)
    {
        Offline = true;
        _backoff = _backoff == TimeSpan.Zero ? FirstBackoff : TimeSpan.FromTicks(Math.Min(MaxBackoff.Ticks, _backoff.Ticks * 2));
        var wait = at is { } a && a > _backoff ? a : _backoff;
        _nextTry = _now() + wait;
    }

    /// <summary>When the next try is (for tests and the debug overlay).</summary>
    public DateTime NextTry => _nextTry;

    private static string Summarize(string json)
    {
        try
        {
            using var doc = JsonDocument.Parse(json);
            var r = doc.RootElement;
            var score = r.TryGetProperty("score", out var s) ? s.GetInt32() : 0;
            var rank = r.TryGetProperty("rank", out var k) && k.ValueKind == JsonValueKind.Number ? $", rank {k.GetInt32()}" : "";
            return $"uploaded {score} pts{rank}";
        }
        catch (JsonException)
        {
            return "uploaded";
        }
    }
}
