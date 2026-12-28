using System.Net;
using System.Text;
using System.Text.Json;
using Riffover.Platform;

namespace Riffover.Tests;

/// <summary>Reports of engine crashes: cleaned on the PC before they're sent, and never lost to a missing network.</summary>
public sealed class CrashOutboxTests : IDisposable
{
    private const string Dsn = "https://abc123@o1.ingest.example.com/42";

    private readonly string _root = Path.Combine(Path.GetTempPath(), "riffover-outbox-" + Guid.NewGuid().ToString("N"));

    private string From => Path.Combine(_root, "external");

    private string Held => Path.Combine(_root, "crashes");

    public CrashOutboxTests() => Directory.CreateDirectory(From);

    public void Dispose() => Directory.Delete(_root, true);

    private static byte[] Envelope(object crash, bool lengths = true, bool dump = false)
    {
        var body = JsonSerializer.Serialize(crash);
        var s = new StringBuilder("{\"event_id\":\"0123\",\"dsn\":\"https://x@y/1\",\"cache_dir\":\"C:\\\\Users\\\\Jo Player\\\\x\"}\n");
        s.Append(lengths ? $"{{\"type\":\"event\",\"length\":{Encoding.UTF8.GetByteCount(body)}}}\n" : "{\"type\":\"event\"}\n").Append(body).Append('\n');
        if (dump)
        {
            s.Append("{\"type\":\"attachment\",\"length\":28,\"filename\":\"m.dmp\"}\nMDMP\nUSER=joplayer\nHOME=/x\n\n\n");
        }

        return Encoding.UTF8.GetBytes(s.ToString());
    }

    private static object Crash => new
    {
        level = "fatal",
        server_name = "JOS-PC",
        message = "très bad",
        exception = new { values = new[] { new { stacktrace = new { frames = new[] { new { instruction_addr = "0x7ff6", package = @"C:\Users\Jo Player\AppData\Local\Programs\Riffover\Riffover.exe" } } } } } },
        debug_meta = new { images = new[] { new { code_file = "/home/joplayer/Games/Riffover/libsentry.so", image_addr = "0x10", image_size = 4096 } } },
        breadcrumbs = new[] { new { message = "hello strummer99" } },
    };

    private static CrashScrub Scrub()
    {
        var s = new CrashScrub();
        s.SetPersonal(["strummer99"]);
        return s;
    }

    private sealed class Server(Func<HttpResponseMessage> answer) : HttpMessageHandler
    {
        public readonly List<string> Got = [];

        protected override async Task<HttpResponseMessage> SendAsync(HttpRequestMessage request, CancellationToken cancellationToken)
        {
            Got.Add(await request.Content!.ReadAsStringAsync(cancellationToken));
            return answer();
        }
    }

    [Theory]
    [InlineData(true)]
    [InlineData(false)]
    public void Folders_names_and_memory_are_taken_out_and_the_stack_stays(bool lengths)
    {
        var text = Encoding.UTF8.GetString(CrashOutbox.Clean(Envelope(Crash, lengths, dump: true), Scrub())!);
        foreach (var personal in new[] { "Jo Player", "joplayer", "strummer99", "JOS-PC", "MDMP", "USER=", "cache_dir" })
        {
            Assert.DoesNotContain(personal, text);
        }

        var lines = text.Split('\n');
        Assert.Equal("0123", JsonDocument.Parse(lines[0]).RootElement.GetProperty("event_id").GetString());
        Assert.Equal(Encoding.UTF8.GetByteCount(lines[2]), JsonDocument.Parse(lines[1]).RootElement.GetProperty("length").GetInt32());
        var e = JsonDocument.Parse(lines[2]).RootElement;
        Assert.Equal("très bad", e.GetProperty("message").GetString());
        var frame = e.GetProperty("exception").GetProperty("values")[0].GetProperty("stacktrace").GetProperty("frames")[0];
        Assert.Equal(@"~\AppData\Local\Programs\Riffover\Riffover.exe", frame.GetProperty("package").GetString());
        Assert.Equal("0x7ff6", frame.GetProperty("instruction_addr").GetString());
        Assert.Equal(4096, e.GetProperty("debug_meta").GetProperty("images")[0].GetProperty("image_size").GetInt32());
    }

    [Theory]
    [InlineData("")]
    [InlineData("not an envelope")]
    [InlineData("{\"event_id\":\"1\"}\n")]
    [InlineData("{\"event_id\":\"1\"}\n{\"type\":\"event\",\"length\":900}\n{\"a\":1}\n")]
    [InlineData("{\"event_id\":\"1\"}\n{\"type\":\"attachment\",\"length\":3}\nabc\n")]
    public void What_cant_be_read_is_never_passed_on(string text)
    {
        Assert.Null(CrashOutbox.Clean(Encoding.UTF8.GetBytes(text), Scrub()));
        File.WriteAllText(Path.Combine(From, "a.envelope"), text);
        Assert.Equal(0, new CrashOutbox(Held).Collect(From, Scrub()));
        Assert.Empty(Directory.GetFiles(From));
    }

    [Fact]
    public async Task A_crash_waits_for_the_network_then_goes_once()
    {
        File.WriteAllBytes(Path.Combine(From, "a.envelope"), Envelope(Crash));
        var outbox = new CrashOutbox(Held);
        Assert.Equal(1, outbox.Collect(From, Scrub()));
        Assert.Empty(Directory.GetFiles(From));

        Assert.Equal(0, await outbox.SendAsync(new HttpClient(new Server(() => throw new HttpRequestException("offline"))), Dsn));
        Assert.Equal(0, await outbox.SendAsync(new HttpClient(new Server(() => new(HttpStatusCode.TooManyRequests))), Dsn));
        Assert.Equal(1, outbox.Waiting);

        var server = new Server(() => new(HttpStatusCode.OK));
        Assert.Equal(1, await outbox.SendAsync(new HttpClient(server), Dsn));
        Assert.DoesNotContain("joplayer", Assert.Single(server.Got));
        Assert.Equal(0, outbox.Waiting);
    }

    [Fact]
    public void Turning_reports_off_deletes_them_and_only_the_newest_are_kept()
    {
        var outbox = new CrashOutbox(Held);
        for (var i = 0; i < CrashOutbox.MaxWaiting + 3; i++)
        {
            File.WriteAllBytes(Path.Combine(From, $"{i}.envelope"), Envelope(Crash));
        }

        outbox.Collect(From, Scrub());
        Assert.Equal(CrashOutbox.MaxWaiting, outbox.Waiting);
        File.WriteAllBytes(Path.Combine(From, "late.envelope"), Envelope(Crash));
        outbox.Discard(From);
        Assert.Equal(0, outbox.Waiting);
        Assert.Empty(Directory.GetFiles(From));
    }

    [Fact]
    public void On_macOS_reports_are_cleaned_where_Sentry_keeps_them()
    {
        var dir = Directory.CreateDirectory(Path.Combine(_root, "SentryCrash", "Riffover", "Reports")).FullName;
        var file = Path.Combine(dir, "Riffover-report-00ab.json");
        File.WriteAllText(file, """{"binary_images":[{"name":"\/Users\/joplayer\/Applications\/Riffover.app\/x"},{"name":"/Users/joplayer/y"}],"m":"strummer99","at":12}""");
        Assert.Equal(1, CrashOutbox.CleanInPlace(_root, Scrub()));
        var text = File.ReadAllText(file);
        Assert.DoesNotContain("joplayer", text);
        Assert.DoesNotContain("strummer99", text);
        Assert.Equal(12, JsonDocument.Parse(text).RootElement.GetProperty("at").GetInt32());
        Assert.Equal(0, CrashOutbox.CleanInPlace(Path.Combine(_root, "none"), Scrub()));
    }
}
