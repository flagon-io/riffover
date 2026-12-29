using System.Linq;
using Godot;
using Riffover.Online;
using Riffover.Platform;
using Riffover.UI;

namespace Riffover;

/// <summary>
/// Crash reports in the game (<see cref="CrashReports"/>): Settings → PRIVACY → CRASH REPORTS, the screen each report is
/// tagged with, and the signed-in username kept out of them.
/// </summary>
public partial class Main
{
    /// <summary>
    /// <c>--smoke-crash</c>: CI checks what a crash report says before publishing a build (tools/crash-check). Throws and catches
    /// an exception the runtime raises from a signal (which must not count as a crash), has the engine log an error with a path in the home folder,
    /// then crashes the engine: from its own loop, or with <c>--smoke-crash=thread</c> on a background thread running C#.
    /// </summary>
    private static readonly bool SmokeCrash = OS.GetCmdlineUserArgs().Any(a => a is "--smoke-crash" or "--smoke-crash=thread");
    private static readonly bool SmokeCrashThread = OS.GetCmdlineUserArgs().Contains("--smoke-crash=thread");

    private double _smokeCrashAt;

    private void TickSmokeCrash()
    {
        if (!SmokeCrash)
        {
            return;
        }

        if (_smokeCrashAt == 0)
        {
            _smokeCrashAt = Now + 3;
            try
            {
                string? none = OS.GetCmdlineUserArgs().FirstOrDefault(a => a.Length == 0);
                GD.Print(none!.Length);
            }
            catch (System.NullReferenceException)
            {
                GD.Print("[smoke] survived a null reference");
            }

            ResourceLoader.Load($"{System.Environment.GetFolderPath(System.Environment.SpecialFolder.UserProfile)}/Music/smoke-song.tres");
        }
        else if (Now > _smokeCrashAt)
        {
            _smokeCrashAt = double.MaxValue;
            if (SmokeCrashThread)
            {
                new System.Threading.Thread(() => OS.Crash("[smoke] crashing on purpose")).Start();
                return;
            }

            // From the engine's own loop, not from here: under a C# call on Windows, .NET ends the process itself and no
            // crash reporter hears of it.
            OS.Singleton.CallDeferred(OS.MethodName.Crash, "[smoke] crashing on purpose");
        }
    }

    private Phase? _crashPhase;
    private string _crashUser = "";

    private void TickCrashReports()
    {
        if (_crashPhase != _phase)
        {
            _crashPhase = _phase;
            CrashReports.SetScreen(_phase.ToString().ToLowerInvariant());
        }

        var user = _account?.Username ?? "";
        if (user != _crashUser)
        {
            _crashUser = user;
            CrashReports.SetPersonal(user, _account?.DisplayName ?? "");
        }
    }

    /// <summary>The saved sign-in's names, read before the account is set up: a report from last time may quote them.</summary>
    private static string[] SignedInNames() =>
        TokenStores.Create(ProjectSettings.GlobalizePath("user://account.bin")).Load() is { } t ? [t.Username, t.DisplayName] : [];

    private MenuEntry CrashReportsEntry()
    {
        var on = _settings.CrashReports;
        var hint = !CrashReports.Allowed(ThisBuild, ShotRequested)
            ? "Builds made by hand never send reports. Downloaded builds send one when the game crashes or hits an error, unless this is off."
            : on
                ? "When the game crashes or hits an error, it sends a report: the error, this build, your system and screen. Never your account, files or songs."
                : "Nothing is sent when the game crashes. Reports help us fix what broke for you.";
        return new MenuEntry("crashreports", new MenuItem("CRASH REPORTS", on ? "ON" : "OFF", hint, Adjustable: true), Toggle, _ => Toggle());

        void Toggle()
        {
            _settings.CrashReports = !_settings.CrashReports;
            _settings.Save();
            CrashReports.Apply(_settings.CrashReports, ThisBuild, ShotRequested, SignedInNames);
        }
    }
}
