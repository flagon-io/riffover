using System;

namespace Riffover.Platform;

/// <summary>The operating systems Riffover ships for (and anything else it happens to start on).</summary>
public enum OsKind
{
    Windows,
    MacOS,
    Linux,
    Other,
}

/// <summary>What one OS can do, feature by feature. See <see cref="Capabilities.For"/>.</summary>
/// <param name="MusicApp">Follow and control the music app: what's playing, its position, play/pause/seek (STUDIO's CREATE, cue screens, START DELAY, MUSIC APP, playing a song through your music app).</param>
/// <param name="SystemAudio">Capture what the music app plays, for AUTO CHART's one listen.</param>
/// <param name="XboxOneGuitars">Read Xbox One and Series guitars that the OS doesn't hand to Godot as joypads.</param>
/// <param name="GuitarExtras">Read those guitars' tilt and whammy, which only their raw reports carry.</param>
public readonly record struct OsFeatures(bool MusicApp, bool SystemAudio, bool XboxOneGuitars, bool GuitarExtras);

/// <summary>
/// The one place that says what this OS can do. Everything else (the menus, the factories that pick a media bridge, a
/// recorder or a guitar reader) asks here instead of checking the OS itself, so turning a feature on for an OS is one
/// line in <see cref="For"/> plus its implementation behind the same interface:
///   music app       Windows: the system media controls (WindowsMediaBridge). Linux: MPRIS over D-Bus
///                   (MprisMediaBridge). macOS: Apple events to any scriptable player (MacMediaBridge).
///   system audio    Windows: WASAPI process loopback (AudioRecorder). Linux: libpulse, on PulseAudio or PipeWire,
///                   recording the player's own stream (PulseRecorder). macOS: a ScreenCaptureKit helper in the app
///                   (MacAudioRecorder, macOS 13+; older macOS says so when AUTO CHART starts).
///   Xbox guitars    Windows: Windows.Gaming.Input and GameInput. Linux's xone driver and macOS show them to Godot
///                   as ordinary joypads, if at all; their extras would need the raw report there too.
/// A feature is on only when this OS supports it and this build has the code for it (the Windows parts are compiled
/// only into the Windows build, which defines WINDOWS; the macOS and Linux ones are managed code in every build).
///
/// Engine-free, so tests can check the table. Debug runs can pretend to be another OS (--pretend-os=macos) to see the
/// game the way players there do; exported builds never do.
/// </summary>
public static class Capabilities
{
    private static OsKind? _pretend;

    /// <summary>The OS the game runs on, or the one it's pretending to be.</summary>
    public static OsKind Os => _pretend ?? Actual;

    /// <summary>The OS the game really runs on.</summary>
    public static OsKind Actual { get; } = Detect();

    /// <summary>True while pretending to be another OS (debug runs only).</summary>
    public static bool Pretending => _pretend != null && _pretend != Actual;

    public static OsKind Detect() =>
        OperatingSystem.IsWindows() ? OsKind.Windows
        : OperatingSystem.IsMacOS() ? OsKind.MacOS
        : OperatingSystem.IsLinux() ? OsKind.Linux
        : OsKind.Other;

    /// <summary>What each OS supports today. Flip a feature on here once its implementation lands.</summary>
    public static OsFeatures For(OsKind os) => os switch
    {
        OsKind.Windows => new OsFeatures(MusicApp: true, SystemAudio: true, XboxOneGuitars: true, GuitarExtras: true),
        OsKind.Linux => new OsFeatures(MusicApp: true, SystemAudio: true, XboxOneGuitars: false, GuitarExtras: false),
        OsKind.MacOS => new OsFeatures(MusicApp: true, SystemAudio: true, XboxOneGuitars: false, GuitarExtras: false),
        _ => default,
    };

    /// <summary>What this build has code for. Only the Windows build carries the Windows implementations; every build has the macOS and Linux ones.</summary>
    public static OsFeatures Built =>
#if WINDOWS
        new(MusicApp: true, SystemAudio: true, XboxOneGuitars: true, GuitarExtras: true);
#else
        new(MusicApp: true, SystemAudio: true, XboxOneGuitars: false, GuitarExtras: false);
#endif

    /// <summary>What <paramref name="os"/> supports and a build with <paramref name="built"/> can do: both have to agree.</summary>
    public static OsFeatures Effective(OsKind os, OsFeatures built)
    {
        var f = For(os);
        return new OsFeatures(f.MusicApp && built.MusicApp, f.SystemAudio && built.SystemAudio,
            f.XboxOneGuitars && built.XboxOneGuitars, f.GuitarExtras && built.GuitarExtras);
    }

    private static OsFeatures Now => Effective(Os, Built);

    /// <summary>Follows and controls the music app (now playing, cueing, START DELAY, playing along with it).</summary>
    public static bool MusicApp => Now.MusicApp;

    /// <summary>Captures the music app's audio, which AUTO CHART on a song from the music app needs.</summary>
    public static bool SystemAudio => Now.SystemAudio;

    /// <summary>Learns songs from the music app: follows it and hears it.</summary>
    public static bool LearnsFromMusicApp => MusicApp && SystemAudio;

    public static bool XboxOneGuitars => Now.XboxOneGuitars;

    public static bool GuitarExtras => Now.GuitarExtras;

    /// <summary>
    /// Debug runs only: behave like <paramref name="os"/> (its features; the Windows-only parts are left out). Call before
    /// anything asks, at startup. Null goes back to the real OS.
    /// </summary>
    public static void Pretend(OsKind? os) => _pretend = os;

    /// <summary>"macos", "mac", "linux", "windows" → the OS; null for anything else.</summary>
    public static OsKind? Parse(string? name) => name?.Trim().ToLowerInvariant() switch
    {
        "macos" or "mac" or "osx" => OsKind.MacOS,
        "linux" => OsKind.Linux,
        "windows" or "win" => OsKind.Windows,
        _ => null,
    };

    /// <summary>The OS's name in a sentence: "macOS", "Linux", "Windows".</summary>
    public static string Name(OsKind os) => os switch
    {
        OsKind.Windows => "Windows",
        OsKind.MacOS => "macOS",
        OsKind.Linux => "Linux",
        _ => "this system",
    };

    public static string OsName => Name(Os);

    /// <summary>The badge on a row this OS can't do yet: "COMING SOON ON MACOS".</summary>
    public static string SoonBadge(OsKind os) => os is OsKind.MacOS or OsKind.Linux ? $"COMING SOON ON {Name(os).ToUpperInvariant()}" : "COMING SOON";

    public static string Soon => SoonBadge(Os);

    /// <summary>True for a badge made by <see cref="SoonBadge"/>.</summary>
    public static bool IsSoonBadge(string badge) => badge.StartsWith("COMING SOON ON ", StringComparison.Ordinal);

    /// <summary>The line every music-app row shows where it isn't built yet.</summary>
    public static string MusicAppSoonHint(OsKind os) =>
        $"Learning songs from your music app is Windows-only for now; it's coming to {Name(os)}. RECORD and EDIT work on songs with their own audio.";

    public static string MusicAppSoon => MusicAppSoonHint(Os);
}

/// <summary>
/// Hardware that's built but nobody on the team has played with yet: drum kits and microphones.
/// It works in tests and with the virtual inputs, and the game says plainly that it's untested,
/// wherever it's offered, until someone tries it with the real thing.
/// </summary>
public static class Untested
{
    /// <summary>The badge on a menu item for untested hardware.</summary>
    public const string Badge = "UNTESTED";

    public const string DrumKits = "Drum kits are untested with Riffover so far: tell us how yours plays.";

    public const string Microphones = "Microphones are untested with Riffover so far: tell us how yours sings.";

    /// <summary>A toast's second line for newly connected untested hardware.</summary>
    public static string Connected(string name) => $"{name} · untested";
}
