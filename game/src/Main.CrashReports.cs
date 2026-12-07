using Riffover.Platform;
using Riffover.UI;

namespace Riffover;

/// <summary>
/// Crash reports in the game (<see cref="CrashReports"/>): Settings → PRIVACY → CRASH REPORTS, the screen each report is
/// tagged with, and the signed-in username kept out of them.
/// </summary>
public partial class Main
{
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
            CrashReports.Apply(_settings.CrashReports, ThisBuild, ShotRequested);
        }
    }
}
