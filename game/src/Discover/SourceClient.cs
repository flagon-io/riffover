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

namespace Riffover.Discover;

/// <summary>A source answered with an error status, or broke a rule (size, scheme, address).</summary>
public sealed class SourceException(string message, HttpStatusCode? status = null) : Exception(message)
{
    public HttpStatusCode? Status { get; } = status;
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

    /// <summary>How long a request may take before the source counts as not answering.</summary>
    public TimeSpan RequestTimeout { get; init; } = Timeout;

    public SourceClient(string userAgent, HttpMessageHandler? handler = null)
    {
        _userAgent = userAgent;
        _public = new HttpClient(handler ?? Handler(allowPrivate: false), disposeHandler: handler == null) { Timeout = System.Threading.Timeout.InfiniteTimeSpan };
        _local = handler != null ? _public : new HttpClient(Handler(allowPrivate: true)) { Timeout = System.Threading.Timeout.InfiniteTimeSpan };
    }

    /// <summary>A handler that never follows redirects itself and refuses non-public addresses unless <paramref name="allowPrivate"/>.</summary>
    private static SocketsHttpHandler Handler(bool allowPrivate) => new()
    {
        AllowAutoRedirect = false,
        AutomaticDecompression = DecompressionMethods.GZip | DecompressionMethods.Deflate | DecompressionMethods.Brotli,
        ConnectTimeout = Timeout,
        ConnectCallback = async (ctx, token) =>
        {
            var addresses = IPAddress.TryParse(ctx.DnsEndPoint.Host, out var literal)
                ? new[] { literal }
                : await Dns.GetHostAddressesAsync(ctx.DnsEndPoint.Host, token);
            var usable = addresses.Where(a => allowPrivate || SourceUrl.IsPublicAddress(a)).ToArray();
            if (usable.Length == 0)
            {
                throw new SourceException($"{ctx.DnsEndPoint.Host} is a private or local address");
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
