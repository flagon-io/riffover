using System;
using System.Threading.Tasks;
using Godot;
using Riffover.Platform;
using Riffover.UI;

namespace Riffover;

/// <summary>
/// Usage counts in the game (<see cref="UsageCounts"/>): once a day when it's opened, and once when a song is played to its
/// end. On by default; Settings → PRIVACY → USAGE COUNTS turns them off. The main menu says so once, and nothing is sent
/// before it has. A ping that fails is dropped: the next launch, or the next song, tries again.
/// </summary>
public partial class Main
{
    private const double UsageNoticeSec = 10; // the notice is up for nine

    private static readonly System.Net.Http.HttpClient UsageHttp = new() { Timeout = TimeSpan.FromSeconds(5) };

    /// <summary>Where pings go; null in screenshots, CI's runs, demos and builds made by hand.</summary>
    private string? _usageUrl;

    private bool _usageOpened = true, _usagePlayed; // waiting to be sent
    private double _usageFrom;
    private (string Event, DateOnly Day, Task<bool> Task)? _usageSending;

    private void InitUsage() =>
        _usageUrl = ShotRequested || SmokeOn || SmokeCrash || DemoOn || DisplayServer.GetName() == "headless"
            ? null : UsageCounts.UrlFor(ThisBuild.IsDev, OS.GetEnvironment("RIFFOVER_USAGE"));

    /// <summary>A song was played to its end.</summary>
    private void UsageSongPlayed() => _usagePlayed = true;

    private void TickUsage()
    {
        if (_usageUrl is not { } url)
        {
            return;
        }

        if (_usageSending is { } sending)
        {
            if (!sending.Task.IsCompleted)
            {
                return;
            }

            _usageSending = null;
            if (sending.Task.Result)
            {
                if (sending.Event == UsageCounts.Opened)
                {
                    _settings.UsageOpenedDay = UsageCounts.Stamp(sending.Day);
                }
                else
                {
                    _settings.UsagePlayedDay = UsageCounts.Stamp(sending.Day);
                }

                _settings.Save();
            }
        }

        if (!_settings.UsageCounts)
        {
            _usagePlayed = false; // turned on later, it counts from then
            return;
        }

        if (!_settings.UsageNoticeShown)
        {
            if (_phase == Phase.Menu && !Loading && Asking == null && _notes == null && (_toast.Length == 0 || Now - _toastAt > 9))
            {
                Toast("Riffover counts how many people play", "Once a day, with nothing about you or your songs. Turn it off in Settings → PRIVACY → USAGE COUNTS.");
                _usageFrom = Now + UsageNoticeSec;
                _settings.UsageNoticeShown = true;
                _settings.Save();
            }

            return;
        }

        if (Now < _usageFrom || Loading)
        {
            return;
        }

        if (_usageOpened)
        {
            _usageOpened = false;
            SendUsage(url, UsageCounts.Opened, _settings.UsageOpenedDay);
        }
        else if (_usagePlayed)
        {
            _usagePlayed = false;
            SendUsage(url, UsageCounts.Played, _settings.UsagePlayedDay);
        }
    }

    private void SendUsage(string url, string ev, string last)
    {
        var today = DateOnly.FromDateTime(DateTime.UtcNow);
        var first = UsageCounts.FirstOf(last, today);
        if (first.Count == 0)
        {
            return; // counted already today
        }

        var os = OperatingSystem.IsWindows() ? "windows" : OperatingSystem.IsMacOS() ? "macos" : "linux";
        var body = UsageCounts.Body(ev, ThisBuild.Build, os, first);
        _usageSending = (ev, today, Task.Run(() => UsageCounts.SendAsync(UsageHttp, url, body)));
    }

    private MenuEntry UsageCountsEntry()
    {
        var on = _settings.UsageCounts;
        var hint = !ThisBuild.IsDev
            ? "Builds made by hand are never counted. Downloaded builds are, once a day, unless this is off."
            : on
                ? "Once a day, Riffover counts that it was opened and that a song was played: the build and your system, no ID. Never your account, files or songs."
                : "This copy isn't counted. Counts tell us people are playing, and on which systems.";
        return new MenuEntry("usagecounts", new MenuItem("USAGE COUNTS", on ? "ON" : "OFF", hint, Adjustable: true), Toggle, _ => Toggle());

        void Toggle()
        {
            _settings.UsageCounts = !_settings.UsageCounts;
            _settings.UsageNoticeShown = true; // they've found it
            _settings.Save();
        }
    }
}
