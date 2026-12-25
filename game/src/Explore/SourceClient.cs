using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Net;
using System.Net.Http;
using System.Net.Sockets;
using System.Security.Cryptography;
using System.Text;
using System.Threading;
using System.Threading.Tasks;

namespace Riffover.Explore;

/// <summary>A source answered with an error status, or broke a rule (size, scheme, address).</summary>
public sealed class SourceException(string message, HttpStatusCode? status = null) : Exception(message)
{
    public HttpStatusCode? Status { get; } = status;

    /// <summary>A friend's share whose PC is away (503 share_offline): it's fine, just not on right now.</summary>
    public bool Offline { get; init; }

    /// <summary>For <see cref="Offline"/>: the share's name and when its PC was last online, if ever.</summary>
    public string? ShareName { get; init; }

    public DateTime? LastSeen { get; init; }
}

/// <summary>
/// Talks to sources (docs/search-protocol.md): GET only, JSON only, 5 s per request, HTTPS only (http only
/// for a source the player added as local), redirects followed by hand (at most 3, each re-checked), every
/// connection checked against what the host actually resolves to (no private addresses unless the source is
/// local), and every body read only up to its limit. Engine-free; tests pass their own handler.
/// </summary>
public sealed class SourceClient : IDisposable
{
    public static readonly TimeSpan Timeout = TimeSpan.FromSeconds(5);
    private const int MaxRedirects = 3;

    private readonly HttpClient _public;
    private readonly HttpClient _local;
    private readonly string _userAgent;

    /// <summary>
    /// Whether the system proxy may be a local address (Settings → EXPLORE SOURCES → LOCAL PROXY, off unless the player turns it
    /// on). Read on every connection, so changing the setting applies at once.
    /// </summary>
    public Func<bool> AllowLocalProxy { get; init; } = () => false;

    /// <summary>How long a request may take before the source counts as not answering.</summary>
    public TimeSpan RequestTimeout { get; init; } = Timeout;

    public SourceClient(string userAgent, HttpMessageHandler? handler = null)
    {
        _userAgent = userAgent;
        _public = new HttpClient(handler ?? Handler(allowPrivate: false), disposeHandler: handler == null) { Timeout = System.Threading.Timeout.InfiniteTimeSpan };
        _local = handler != null ? _public : new HttpClient(Handler(allowPrivate: true)) { Timeout = System.Threading.Timeout.InfiniteTimeSpan };
    }

    /// <summary>
    /// A handler that never follows redirects itself and refuses non-public addresses unless <paramref name="allowPrivate"/>,
    /// or the connection is to the system proxy and <see cref="AllowLocalProxy"/> says so.
    /// </summary>
    private SocketsHttpHandler Handler(bool allowPrivate) => new()
    {
        AllowAutoRedirect = false,
        AutomaticDecompression = DecompressionMethods.GZip | DecompressionMethods.Deflate | DecompressionMethods.Brotli,
        ConnectTimeout = Timeout,
        ConnectCallback = async (ctx, token) =>
        {
            var addresses = IPAddress.TryParse(ctx.DnsEndPoint.Host, out var literal)
                ? new[] { literal }
                : await Dns.GetHostAddressesAsync(ctx.DnsEndPoint.Host, token);
            var proxy = IsSystemProxy(ctx);
            var anyAddress = allowPrivate || (proxy && AllowLocalProxy());
            var usable = addresses.Where(a => anyAddress || SourceUrl.IsPublicAddress(a)).ToArray();
            if (usable.Length == 0)
            {
                throw new SourceException(proxy
                    ? "your network's proxy is on a local address (to use it, turn on Settings → SONGS & MUSIC → EXPLORE SOURCES → LOCAL PROXY)"
                    : $"{ctx.DnsEndPoint.Host} is a private or local address");
            }

            var socket = new Socket(SocketType.Stream, ProtocolType.Tcp) { NoDelay = true };
            try
            {
                await socket.ConnectAsync(usable, ctx.DnsEndPoint.Port, token);
                return new NetworkStream(socket, ownsSocket: true);
            }
            catch
            {
                socket.Dispose();
                throw;
            }
        },
    };

    /// <summary>Whether this connection is to the system proxy for the request (rather than to the source itself).</summary>
    private static bool IsSystemProxy(SocketsHttpConnectionContext ctx) =>
        ctx.InitialRequestMessage.RequestUri is { } target && IsProxyFor(HttpClient.DefaultProxy, target, ctx.DnsEndPoint.Host, ctx.DnsEndPoint.Port);

    /// <summary>Whether <paramref name="host"/>:<paramref name="port"/> is the proxy <paramref name="proxy"/> sends <paramref name="target"/> through.</summary>
    public static bool IsProxyFor(IWebProxy proxy, Uri target, string host, int port)
    {
        try
        {
            if (proxy.IsBypassed(target) || proxy.GetProxy(target) is not { } via || via == target)
            {
                return false;
            }

            return string.Equals(via.Host, host, StringComparison.OrdinalIgnoreCase) && via.Port == port;
        }
        catch (Exception)
        {
            return false;
        }
    }

    public Task<SourceManifest> ManifestAsync(SourceConfig src, CancellationToken token) =>
        GetAsync(src, SourceUrl.Endpoint(src.Url, ""), SourceProtocol.MaxManifestBytes, SourceProtocol.ParseManifest, token);

    public Task<SourcePage> SearchAsync(SourceConfig src, string query, string? delivers, CancellationToken token) =>
        GetAsync(src, SourceUrl.Endpoint(src.Url, "songs", ("q", query), ("delivers", delivers), ("limit", SourceProtocol.MaxResults.ToString())),
            SourceProtocol.MaxPageBytes, json => SourceProtocol.ParsePage(json, src.Local), token);

    public Task<SourcePage> NewestAsync(SourceConfig src, CancellationToken token) =>
        GetAsync(src, SourceUrl.Endpoint(src.Url, "songs", ("sort", "new"), ("limit", SourceProtocol.MaxResults.ToString())),
            SourceProtocol.MaxPageBytes, json => SourceProtocol.ParsePage(json, src.Local), token);

    public Task<SourcePage> MatchAsync(SourceConfig src, string artist, string title, double durationSec, string album, CancellationToken token) =>
        GetAsync(src, SourceUrl.Endpoint(src.Url, "match", ("artist", artist), ("title", title),
                ("duration_sec", durationSec > 0 ? durationSec.ToString("0.###", System.Globalization.CultureInfo.InvariantCulture) : null), ("album", album)),
            SourceProtocol.MaxPageBytes, json => SourceProtocol.ParsePage(json, src.Local), token);

    /// <summary>
    /// Just these songs (at most <see cref="SourceProtocol.MaxResults"/> ids), to check installed ones for updates. A source
    /// that ignores <c>ids</c> answers a plain search: the caller only looks at the ids it asked for.
    /// </summary>
    public Task<SourcePage> LookupAsync(SourceConfig src, IReadOnlyCollection<string> ids, CancellationToken token) =>
        GetAsync(src, SourceUrl.Endpoint(src.Url, "songs", ("ids", string.Join(",", ids.Take(SourceProtocol.MaxResults))), ("limit", SourceProtocol.MaxResults.ToString())),
            SourceProtocol.MaxPageBytes, json => SourceProtocol.ParsePage(json, src.Local), token);

    public Task<IReadOnlyList<string>> SuggestAsync(SourceConfig src, string query, CancellationToken token) =>
        GetAsync(src, SourceUrl.Endpoint(src.Url, "suggest", ("q", query)), SourceProtocol.MaxSuggestBytes, SourceProtocol.ParseSuggestions, token);

    public Task<IReadOnlyList<SourceRow>> BrowseAsync(SourceConfig src, CancellationToken token) =>
        GetAsync(src, SourceUrl.Endpoint(src.Url, "browse"), SourceProtocol.MaxBrowseBytes, json => SourceProtocol.ParseBrowse(json, src.Local), token);

    /// <summary>Fetches a source endpoint and parses it, within the timeout and the size limit.</summary>
    public async Task<T> GetAsync<T>(SourceConfig src, string url, int maxBytes, Func<string, T> parse, CancellationToken token)
    {
        using var cts = CancellationTokenSource.CreateLinkedTokenSource(token);
        cts.CancelAfter(RequestTimeout);
        try
        {
            using var response = await SendAsync(src.Local, url, cts.Token);
            if (!response.IsSuccessStatusCode)
            {
                // A share whose PC is away says so, with when it was last seen (docs/song-server.md).
                if (response.StatusCode == HttpStatusCode.ServiceUnavailable && SongShare.ParseOffline(await ReadErrorBody(response, cts.Token)) is { } off)
                {
                    throw new SourceException(off.LastSeen == null ? "it's offline and hasn't been on yet" : $"it's offline right now ({SongShare.Seen(off.LastSeen, DateTime.UtcNow).ToLowerInvariant()})", response.StatusCode)
                    {
                        Offline = true,
                        ShareName = off.Name,
                        LastSeen = off.LastSeen,
                    };
                }

                throw new SourceException($"it answered {(int)response.StatusCode}", response.StatusCode);
            }

            var bytes = await ReadLimitedAsync(response, maxBytes, cts.Token);
            return parse(Encoding.UTF8.GetString(bytes));
        }
        catch (OperationCanceledException) when (!token.IsCancellationRequested)
        {
            throw new SourceException($"it didn't answer within {Seconds(RequestTimeout)}");
        }
        catch (HttpRequestException ex)
        {
            throw new SourceException(ex.InnerException is SourceException inner ? inner.Message : $"it can't be reached ({ex.Message})");
        }
    }

    /// <summary>GET with redirects followed by hand, each target checked like the source's own URL.</summary>
    private async Task<HttpResponseMessage> SendAsync(bool local, string url, CancellationToken token)
    {
        var current = url;
        for (var hop = 0; ; hop++)
        {
            if (!SourceUrl.TryNormalizeTarget(current, local))
            {
                throw new SourceException(hop == 0 ? "its address isn't allowed" : "it redirected somewhere that isn't allowed");
            }

            using var request = new HttpRequestMessage(HttpMethod.Get, current);
            request.Headers.UserAgent.ParseAdd(_userAgent);
            request.Headers.Accept.ParseAdd("application/json");
            var response = await (local ? _local : _public).SendAsync(request, HttpCompletionOption.ResponseHeadersRead, token);
            if (request.RequestUri is { } asked && (asked.Host == "riffover.com" || asked.Host.EndsWith(".riffover.com", StringComparison.OrdinalIgnoreCase)))
            {
                Online.ServerSupport.Observe(response); // Riffover's own Explore: an old build hears it should update
            }
            if ((int)response.StatusCode is >= 300 and < 400 && response.Headers.Location is { } location)
            {
                response.Dispose();
                if (hop >= MaxRedirects)
                {
                    throw new SourceException("it redirected too many times");
                }

                current = new Uri(new Uri(current), location).ToString();
                continue;
            }

            return response;
        }
    }

    /// <summary>An error answer's body, up to 4 KB; empty when it can't be read.</summary>
    private static async Task<string> ReadErrorBody(HttpResponseMessage response, CancellationToken token)
    {
        try
        {
            return Encoding.UTF8.GetString(await ReadLimitedAsync(response, 4096, token));
        }
        catch (Exception ex) when (ex is SourceException or IOException or HttpRequestException)
        {
            return "";
        }
    }

    private static async Task<byte[]> ReadLimitedAsync(HttpResponseMessage response, long maxBytes, CancellationToken token)
    {
        if (response.Content.Headers.ContentLength is { } declared && declared > maxBytes)
        {
            throw new SourceException("its answer is too large");
        }

        await using var stream = await response.Content.ReadAsStreamAsync(token);
        using var buffer = new MemoryStream();
        var chunk = new byte[1 << 15];
        int n;
        while ((n = await stream.ReadAsync(chunk, token)) > 0)
        {
            if (buffer.Length + n > maxBytes)
            {
                throw new SourceException("its answer is too large");
            }

            buffer.Write(chunk, 0, n);
        }

        return buffer.ToArray();
    }

    /// <summary>
    /// Downloads one declared file to <paramref name="dest"/>: never more than its declared size, then checked
    /// against its sha256; on any failure nothing is left behind. No overall timeout (packages are big), but
    /// each read must make progress within 30 s.
    /// </summary>
    public async Task DownloadAsync(bool local, string url, long size, string sha256, string dest, Action<long>? progress, CancellationToken token)
    {
        var part = dest + ".part";
        try
        {
            using (var response = await SendAsync(local, url, token))
            {
                if (!response.IsSuccessStatusCode)
                {
                    throw new SourceException($"the download answered {(int)response.StatusCode}", response.StatusCode);
                }

                if (response.Content.Headers.ContentLength is { } declared && declared > size)
                {
                    throw new InvalidDataException("the file is larger than the source said");
                }

                await using var src = await response.Content.ReadAsStreamAsync(token);
                await using var dst = File.Create(part);
                var buffer = new byte[1 << 16];
                long read = 0;
                while (true)
                {
                    using var stall = CancellationTokenSource.CreateLinkedTokenSource(token);
                    stall.CancelAfter(TimeSpan.FromSeconds(30));
                    var n = await src.ReadAsync(buffer, stall.Token);
                    if (n == 0)
                    {
                        break;
                    }

                    read += n;
                    if (read > size)
                    {
                        throw new InvalidDataException("the file is larger than the source said");
                    }

                    await dst.WriteAsync(buffer.AsMemory(0, n), token);
                    progress?.Invoke(read);
                }

                if (read != size)
                {
                    throw new InvalidDataException("the file is smaller than the source said");
                }
            }

            string actual;
            await using (var check = File.OpenRead(part))
            {
                actual = Convert.ToHexString(await SHA256.HashDataAsync(check, token)).ToLowerInvariant();
            }

            if (!actual.Equals(sha256, StringComparison.OrdinalIgnoreCase))
            {
                throw new InvalidDataException("the file didn't match its checksum");
            }

            File.Move(part, dest, overwrite: true);
        }
        catch (HttpRequestException ex)
        {
            throw new SourceException(ex.InnerException is SourceException inner ? inner.Message : $"the download failed ({ex.Message})");
        }
        finally
        {
            if (File.Exists(part))
            {
                File.Delete(part);
            }
        }
    }

    public void Dispose()
    {
        _public.Dispose();
        if (!ReferenceEquals(_local, _public))
        {
            _local.Dispose();
        }
    }

    private static string Seconds(TimeSpan t) => t.TotalSeconds >= 1 && t.TotalSeconds % 1 == 0 ? $"{t.TotalSeconds:0} seconds" : $"{t.TotalSeconds:0.##} seconds";
}
