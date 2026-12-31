using System;
using System.IO;
using System.Linq;
using System.Threading.Tasks;
using Godot;
using Riffover.Update;
using Sentry;
using Sentry.Godot;
using Sentry.Protocol;

namespace Riffover.Platform;

/// <summary>
/// Crash reports, sent to Sentry (sentry.io) through its SDK for Godot (addons/sentry): engine crashes, C# exceptions
/// (including the ones Godot catches inside a callback and the game carries on from), and engine errors. On by default
/// for builds from CI, with Settings → PRIVACY → CRASH REPORTS to turn them off, which takes effect at once.
///
/// A report says what broke and where: the error, its stack, the build, the OS, CPU and GPU, the screen the game was
/// on, and the last warnings and errors before it. It never carries the account, the player's files, songs or charts,
/// or the game's log (which quotes song names and folders): <see cref="SentryGodotOptions.AttachLog"/> stays off,
/// <c>SendDefaultPii</c> stays off, and every message, stack path and breadcrumb goes through <see cref="CrashScrub"/>,
/// which takes the home folder out of paths and blanks the signed-in username.
///
/// An engine crash never sends a memory dump: one holds whatever was in memory, down to the PC's environment variables
/// and the player's name in them. Sentry's helper process (sentry-crash) reads the stacks on the PC instead. It would
/// upload them itself, past the scrubbing, so it's told to hand its report to another program: itself, which only says how
/// it's used and exits. The report stays on disk, and the next start cleans and sends it (<see cref="CrashOutbox"/>).
/// On macOS Sentry keeps the report until the next start by itself, and it's cleaned there first.
/// tools/crash-check crashes each build on purpose before it's published, and reads what was sent.
///
/// Builds made by hand (the editor, a local export) send nothing unless RIFFOVER_SENTRY=1 is set, so development
/// doesn't fill the project; screenshots (--shot) never send, and RIFFOVER_SENTRY=0 turns any build off (CI's smoke
/// play of each build, --smoke-play). With the network gone, nothing waits on it
/// (docs/works-without-riffover.md): reports queue on disk and go later.
/// </summary>
public static class CrashReports
{
    /// <summary>flagon-io/riffover-game. A DSN only lets a client send events, so it ships in the game, as Sentry intends.</summary>
    private const string Dsn = "https://bccedc80a8960006cdbf1a84831eec52@o4511770525696000.ingest.us.sentry.io/4512562945785856";

    /// <summary>Where reports go: ours, or SENTRY_DSN's.</summary>
    public static string ActiveDsn => OS.GetEnvironment("SENTRY_DSN") is { Length: > 0 } dsn ? dsn : Dsn;

    public static readonly CrashScrub Scrub = new();

    private static readonly System.Net.Http.HttpClient Http = new() { Timeout = TimeSpan.FromSeconds(20) };

    private static string _screen = "";

    /// <summary>Sentry is running and reports go out.</summary>
    public static bool Running { get; private set; }

    /// <summary>Whether this build sends at all (CI builds, or RIFFOVER_SENTRY=1; never with RIFFOVER_SENTRY=0), before the player's setting.</summary>
    public static bool Allowed(BuildInfo build, bool shot) =>
        !shot && OS.GetEnvironment("RIFFOVER_SENTRY") != "0" && (build.IsDev || OS.GetEnvironment("RIFFOVER_SENTRY") == "1");

    /// <summary>Starts or stops reporting to match the setting. Safe to call again whenever the setting changes.</summary>
    /// <param name="personal">The signed-in player's names, asked for only when a crash from last time is waiting.</param>
    public static void Apply(bool enabled, BuildInfo build, bool shot, Func<string[]> personal)
    {
        var want = enabled && Allowed(build, shot);
        if (want == Running)
        {
            return;
        }

        try
        {
            if (want)
            {
                TakeLastCrash(personal); // before Sentry starts: it clears old reports out
                Start(build);
            }
            else
            {
                Outbox.Discard(LeftByHelper);
                SentrySdk.Close();
                Running = false;
                GD.Print("[crash] crash reports off");
            }
        }
        catch (Exception ex)
        {
            // The native library missing (a build that couldn't download it) or anything else: the game plays on.
            Running = false;
            GD.PrintErr($"[crash] crash reports unavailable: {ex.Message}");
        }
    }

    /// <summary>Where Sentry's helper leaves the report of an engine crash (Sentry's own folder, under the user folder).</summary>
    private static string LeftByHelper => Path.Combine(OS.GetUserDataDir(), "sentry", "external");

    private static CrashOutbox Outbox => new(Path.Combine(OS.GetUserDataDir(), "crashes"));

    /// <summary>The helper beside an exported game; null in the editor, on macOS, or when it isn't there.</summary>
    private static string? Helper
    {
        get
        {
            var path = Path.Combine(Path.GetDirectoryName(OS.GetExecutablePath()) ?? "", System.OperatingSystem.IsWindows() ? "sentry-crash.exe" : "sentry-crash");
            return !System.OperatingSystem.IsMacOS() && File.Exists(path) ? path : null;
        }
    }

    /// <summary>Cleans the reports of engine crashes since last time, and sends them in the background.</summary>
    private static void TakeLastCrash(Func<string[]> personal)
    {
        if (System.OperatingSystem.IsMacOS())
        {
            // Sentry's own store there (its SentryCrash.m); it sends these itself once it starts.
            var store = Path.Combine(System.Environment.GetFolderPath(System.Environment.SpecialFolder.UserProfile), "Library", "Caches", "SentryCrash");
            SetPersonal(personal());
            if (CrashOutbox.CleanInPlace(store, Scrub) is > 0 and var n)
            {
                GD.Print($"[crash] {n} crash report(s) from last time");
            }

            return;
        }

        var outbox = Outbox;
        if (Directory.Exists(LeftByHelper) && Directory.EnumerateFiles(LeftByHelper).Any())
        {
            SetPersonal(personal());
            GD.Print($"[crash] {outbox.Collect(LeftByHelper, Scrub)} crash report(s) from last time");
        }

        if (outbox.Waiting > 0)
        {
            Task.Run(async () => GD.Print($"[crash] {await outbox.SendAsync(Http, ActiveDsn)} crash report(s) sent"));
        }
    }

    private static void Start(BuildInfo build)
    {
        var env = OS.GetEnvironment("SENTRY_ENVIRONMENT");
        var signals = RuntimeSignals.Save();
        SentrySdk.Init(o =>
        {
            o.Dsn = ActiveDsn;
            o.Release = build.IsDev ? $"riffover-game@{build.Version}-dev.{build.Build}" : $"riffover-game@{build.Version}+local";
            o.Distribution = build.IsDev ? build.Build.ToString() : null;
            o.Environment = env.Length > 0 ? env : build.IsDev ? build.Channel : "local";
            o.SendDefaultPii = false;
            o.AttachLog = false;
            o.AttachScreenshot = false;
            o.AttachSceneTree = true; // node names and types, no text
            o.TracesSampleRate = 0; // only what broke: no performance traces,
            o.AutoSessionTracking = false; // and no word that the game was opened (UsageCounts is for that, with a switch of its own)
            o.GodotLogger.BreadcrumbMask = GodotLoggerEventMask.Error | GodotLoggerEventMask.Warning;
            o.GodotLogger.LogMask = GodotLoggerEventMask.None; // the native half sends these as they are; errors and breadcrumbs say the same
            o.Native.CrashReportingMode = SentryCrashReportingMode.Native; // stacks, read on the PC; never a memory dump
            o.EnableAppHangTracking = false; // macOS: goes out as a crash does, past every hook, with each library's full path
            if (Helper is { } helper)
            {
                o.CrashReporter.Enabled = true; // the report is left on disk for the next start to clean
                o.CrashReporter.Path = helper;
            }

            o.Native.SetBeforeSend(Resend); // the engine's own errors
            o.SetBeforeSend((e, _) => Clean(e));
            o.SetBeforeBreadcrumb((b, _) => Clean(b));
            o.SetBeforeSendLog(l => Clean(l));
        });
        signals.Restore();
        Running = true;
        SentrySdk.ConfigureScope(s =>
        {
            s.SetTag("channel", build.Channel);
            s.SetTag("music_app", Capabilities.MusicApp ? "yes" : "no");
            if (_screen.Length > 0)
            {
                s.SetTag("screen", _screen);
            }
        });
        GD.Print($"[crash] crash reports on ({build.Label})");
    }

    /// <summary>Tags reports with the screen the game is on, and leaves a breadcrumb when it changes.</summary>
    public static void SetScreen(string screen)
    {
        if (screen == _screen)
        {
            return;
        }

        _screen = screen;
        if (!Running)
        {
            return;
        }

        SentrySdk.ConfigureScope(s => s.SetTag("screen", screen));
        SentrySdk.AddBreadcrumb(screen, "screen");
    }

    /// <summary>The username to keep out of reports (signed in), or none.</summary>
    public static void SetPersonal(params string[] words) => Scrub.SetPersonal(words.Where(w => !string.IsNullOrWhiteSpace(w)));

    private static SentryEvent Clean(SentryEvent e)
    {
        if (e.Message is { } m)
        {
            m.Message = Scrub.Scrub(m.Message);
            m.Formatted = Scrub.Scrub(m.Formatted);
        }

        foreach (var x in e.SentryExceptions ?? Enumerable.Empty<SentryException>())
        {
            x.Value = Scrub.Scrub(x.Value);
            foreach (var f in x.Stacktrace?.Frames ?? Enumerable.Empty<SentryStackFrame>())
            {
                f.AbsolutePath = Scrub.Scrub(f.AbsolutePath);
                f.FileName = Scrub.Scrub(f.FileName);
                f.Package = Scrub.Scrub(f.Package);
            }
        }

        foreach (var image in e.DebugImages ?? Enumerable.Empty<DebugImage>())
        {
            image.CodeFile = Scrub.Scrub(image.CodeFile);
            image.DebugFile = Scrub.Scrub(image.DebugFile);
        }

        e.ServerName = null; // the PC's name
        return e;
    }

    /// <summary>
    /// An engine error, sent from here instead of by Sentry's native half: that one lists every loaded library with its full
    /// path, which nothing can take out of its event. The error's text is the same, and the C# stack that led to it is ours
    /// to clean. Returns null, so the native one is dropped.
    /// </summary>
    private static SentryNativeEvent? Resend(SentryNativeEvent e)
    {
        var text = e.ExceptionCount > 0 ? e.GetExceptionValue(0) : e.Message;
        if (!string.IsNullOrEmpty(text))
        {
            SentrySdk.CaptureEvent(new SentryEvent { Message = text, Level = e.Level, Logger = e.Logger });
        }

        return null;
    }

    private static Breadcrumb Clean(Breadcrumb b) =>
        new(Scrub.Scrub(b.Message) ?? "", b.Type ?? "default", b.Data?.ToDictionary(kv => kv.Key, kv => Scrub.Scrub(kv.Value) ?? ""), b.Category, b.Level);

    /// <summary>A log line is read-only, so one that quotes a home folder or the username is dropped instead.</summary>
    private static SentryLog? Clean(SentryLog log) => Scrub.Scrub(log.Message) == log.Message ? log : null;
}
