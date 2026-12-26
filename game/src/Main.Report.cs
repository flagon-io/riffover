using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Text;
using System.Threading.Tasks;
using Godot;
using Riffover.Game;
using Riffover.Platform;
using Riffover.UI;

namespace Riffover;

/// <summary>
/// Settings → HELP → REPORT A PROBLEM (F1 on the main menu): pick what it's about, say what happened (or, with only a guitar in hand,
/// don't), and SEND. It goes privately to Riffover's makers (<see cref="ProblemReport"/>) with the log of this session and the
/// one before (a crash is in that one), the controllers and the settings that matter. The page says so before anything is
/// sent, and sending says whether it arrived.
/// </summary>
public partial class Main
{
    private static readonly System.Net.Http.HttpClient ReportHttp = new() { Timeout = TimeSpan.FromSeconds(20) };

    private const string ReportWhatGoes =
        "Sent privately to the people who make Riffover: your words, the game's log from this time and last time (it names songs you played), your controllers and settings. Not your account, and none of your files.";

    private static readonly (string Id, string Label, string Ask)[] ReportKinds =
    {
        ("controller", "GUITAR OR CONTROLLER", "Which guitar and adapter is it, and what does it do?"),
        ("timing", "TIMING OR SOUND", "What feels off, and what are you playing through (TV, headphones, speakers)?"),
        ("screen", "SCREEN OR GRAPHICS", "What did you see, and on what screen or TV?"),
        ("songs", "A SONG OR CHART", "Which song, and what's wrong with it?"),
        ("crash", "IT CRASHED OR FROZE", "What were you doing when it happened?"),
        ("online", "PLAYING ONLINE", "What were you trying to do, and what happened?"),
        ("other", "SOMETHING ELSE", "What happened, and what did you expect?"),
    };

    private bool _reportFromMenu;

    private MenuEntry ReportEntry() => new("report", new MenuItem("REPORT A PROBLEM",
        Hint: "Something broken, confusing or just not right? Tell us, and we'll get what we need to look into it. F1 on the main menu opens this too."), () => EnterReport(fromMenu: false));

    private void EnterReport(bool fromMenu)
    {
        _reportFromMenu = fromMenu;
        _phase = Phase.Settings;
        _settingsPage = SettingsPage.Report;
        _menuSel.Remove(Phase.Settings);
    }

    private void ReportBack()
    {
        _crowd.MenuBack();
        _settingsPage = SettingsPage.Main;
        if (_reportFromMenu)
        {
            _reportFromMenu = false;
            _phase = Phase.Menu;
            return;
        }

        _settingsSection = "help";
        _menuSel[Phase.Settings] = "report";
    }

    private List<MenuEntry> ReportMenu()
    {
        var list = ReportKinds.Select(k => new MenuEntry(k.Id, new MenuItem(k.Label, Hint: ReportWhatGoes), () => AskReport(k.Label, k.Ask))).ToList();
        list.Add(new("back", new MenuItem("BACK"), ReportBack));
        return list;
    }

    private void AskReport(string about, string ask) =>
        AskText(ConfirmQuestion.Typing(about, $"{ask} No keyboard? Send it empty: the log alone helps. Want an answer? Add a way to reach you.", "SEND", "Type what happened", 500,
                c => c is '\n' or '\t' ? ' ' : char.IsControl(c) ? null : c, "Report a problem", isNote: true),
            note => SendReport(about, note),
            _ => { Toast("Sent. Thank you!", "It goes straight to the people who make Riffover."); ReportBack(); });

    private Task<string?> SendReport(string about, string note)
    {
        if (OS.GetEnvironment("RIFFOVER_SENTRY") == "0")
        {
            return Task.FromResult<string?>("Reports are switched off on this computer (RIFFOVER_SENTRY=0).");
        }

        // Printed as an error because only those reach the file at once: everything before this is then in it too.
        GD.PrintErr($"[report] {about}");
        var report = BuildReport(about, note);
        return Task.Run(async () =>
        {
            var problem = await report.SendAsync(ReportHttp, CrashReports.ActiveDsn);
            GD.Print($"[report] {problem ?? "sent"}");
            return problem;
        });
    }

    private ProblemReport BuildReport(string about, string note)
    {
        var files = new List<ReportFile> { new("details.txt", Clean(ReportDetails())) };
        var logs = ProjectSettings.GlobalizePath("user://logs");
        try
        {
            var all = new DirectoryInfo(logs).GetFiles("godot*.log").OrderByDescending(f => f.LastWriteTimeUtc).ToList();
            var now = all.FirstOrDefault(f => f.Name == "godot.log");
            foreach (var (file, name) in new[] { (now, "log.txt"), (all.FirstOrDefault(f => f != now && f.Name != "godot.log"), "log-last-time.txt") })
            {
                if (file != null)
                {
                    using var stream = new FileStream(file.FullName, FileMode.Open, System.IO.FileAccess.Read, FileShare.ReadWrite | FileShare.Delete);
                    stream.Seek(-Math.Min(stream.Length, ProblemReport.MaxFileChars * 2L), SeekOrigin.End);
                    files.Add(new(name, Clean(new StreamReader(stream, Encoding.UTF8).ReadToEnd())));
                }
            }
        }
        catch (Exception e) when (e is IOException or UnauthorizedAccessException)
        {
            files.Add(new("log.txt", $"couldn't be read: {e.GetType().Name}"));
        }

        var build = ThisBuild;
        return new ProblemReport(about, note, build.IsDev ? $"riffover-game@{build.Version}-dev.{build.Build}" : $"riffover-game@{build.Version}+local",
            build.IsDev ? build.Channel : "local",
            new Dictionary<string, string>
            {
                ["os.name"] = OS.GetName(),
                ["controller"] = _controllerNames.Count > 0 ? Clean(Short(_controllerNames[0], 60)) : "none",
                ["controllers"] = _controllerNames.Count.ToString(),
            },
            files);

        string Clean(string text) => CrashReports.Scrub.Scrub(ProblemReport.HideFolders(text, _settings.SongFolders)) ?? "";
    }

    /// <summary>What a problem usually turns on: the build, the PC, the controllers as the OS names them, and the settings that change play.</summary>
    private string ReportDetails()
    {
        var s = _settings;
        var g = s.Graphics;
        var b = new StringBuilder();
        b.AppendLine($"Riffover {ThisBuild.Label}").AppendLine($"{OS.GetName()} {OS.GetVersion()}, {OS.GetProcessorName()}, {RenderingServer.GetVideoAdapterName()}");
        for (var i = 0; i < DisplayServer.GetScreenCount(); i++)
        {
            b.AppendLine($"Monitor {i + 1}: {DisplayServer.ScreenGetSize(i)} at {DisplayServer.ScreenGetRefreshRate(i):0} Hz{(i == DisplayServer.WindowGetCurrentScreen() ? " (the game)" : "")}");
        }

        b.AppendLine($"Window: {g.WindowMode}, {DisplayServer.WindowGetSize()}, VSync {OnOff(g.VSync)}, VRR {OnOff(g.Vrr)}, cap {g.FpsCap}, preset {g.Preset} ({g.AutoPicked}), {Engine.GetFramesPerSecond():0} FPS");
        b.AppendLine($"Audio: {AudioServer.OutputDevice}, latency {AudioServer.GetOutputLatency() * 1000:0} ms, mix {AudioServer.GetMixRate():0} Hz");
        b.AppendLine($"Offsets: audio {s.AudioOffsetMs} ms, video {s.VideoOffsetMs} ms, calibrated {s.Calibrated}, window {s.Leniency}, feel {s.HitFeel.Code}, no fail {OnOff(NoFail)}, local players {OnOff(s.LocalPlayers)}");
        b.AppendLine().AppendLine("Controllers:");
        foreach (var id in Input.GetConnectedJoypads())
        {
            var info = Input.GetJoyInfo(id);
            string Hex(string key) => info.TryGetValue(key, out var v) ? $"{v.AsInt32():X4}" : "?";
            b.AppendLine($"  {id}: {Input.GetJoyName(id)} {Hex("vendor_id")}:{Hex("product_id")}{(_twins.Ignored(id) ? " (ignored: repeats another)" : "")}");
        }

        foreach (var name in _guitars.Connected.Concat(_midiInputs))
        {
            b.AppendLine($"  {name}");
        }

        b.AppendLine($"Frets: {string.Join(", ", s.Guitar.Frets)}; strum: {string.Join(", ", s.Guitar.Strum)}");
        return b.ToString();
    }
}
