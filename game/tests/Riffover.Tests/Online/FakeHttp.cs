using System.Net;
using System.Text;

namespace Riffover.Tests.Online;

/// <summary>An HttpMessageHandler that answers from a script and remembers every request (with its body read eagerly).</summary>
public sealed class FakeHttp : HttpMessageHandler
{
    public sealed record Seen(HttpMethod Method, string Path, string? Bearer, byte[] Body, IReadOnlyList<string> ContentEncoding);

    private readonly Func<Seen, HttpResponseMessage> _answer;

    public FakeHttp(Func<Seen, HttpResponseMessage> answer)
    {
        _answer = answer;
    }

    public List<Seen> Requests { get; } = new();

    public static HttpResponseMessage Json(HttpStatusCode code, string json) => new(code) { Content = new StringContent(json, Encoding.UTF8, "application/json") };

    public static HttpResponseMessage Error(HttpStatusCode code, string error) => Json(code, $$"""{"message":"{{error}}","error":"{{error}}"}""");

    public static HttpResponseMessage Tokens(string access, string refresh) =>
        Json(HttpStatusCode.OK, $$"""{"access_token":"{{access}}","refresh_token":"{{refresh}}","token_type":"Bearer","expires_in":3600,"scope":"scores"}""");

    protected override async Task<HttpResponseMessage> SendAsync(HttpRequestMessage request, CancellationToken ct)
    {
        var body = request.Content == null ? Array.Empty<byte>() : await request.Content.ReadAsByteArrayAsync(ct);
        var seen = new Seen(request.Method, request.RequestUri!.AbsolutePath, request.Headers.Authorization?.Parameter, body,
            request.Content?.Headers.ContentEncoding.ToList() ?? new List<string>());
        Requests.Add(seen);
        return _answer(seen);
    }
}
