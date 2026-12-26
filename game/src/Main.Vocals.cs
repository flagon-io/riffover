using System.Collections.Generic;
using System.Linq;
using Godot;
using Riffover.Charts;
using Riffover.Game;
using Riffover.Game.Vocals;
using Riffover.UI;

namespace Riffover;

/// <summary>
/// Vocals on stage: one seat at a time sings (this PC has one voice), with the microphone or the
/// virtual singer (Settings → CONTROLLERS → MICROPHONE). The seat's <see cref="Seat.Vocal"/> judge is fed the
/// voice's pitch readings each frame, settles each phrase as it ends (the rating pops on the vocal
/// track, the crowd meter and streak follow), and fills Surge on Surge phrases; a ready Surge goes on
/// by singing out between phrases, or Select and tilt on the seat's own controller. The singer has
/// no highway: the vocal track across the top of the stage is theirs. Vocal runs keep scores on this
/// PC and never record a replay (the server judges notes struck, not sung).
/// </summary>
public partial class Main
{
    private IVoice? _voice;
    private VocalPart? _voicePart;
    private bool _voiceOn;

    /// <summary>Whether a seat is singing this song (RECORD and the editor are always notes).</summary>
    private bool Sings(SeatPlay p) => p.Seat.OnVocals && _edit == null && _rec == null;

    /// <summary>The seat singing on this PC, if any.</summary>
    private SeatPlay? Singer => _chart == null ? null : LocalOnStage.FirstOrDefault(Sings);

    /// <summary>Whether this PC has a voice to sing with: the virtual singer, or any microphone input.</summary>
    private bool VoiceAvailable => _settings.VoiceInput == "virtual" || AudioServer.GetInputDeviceList().Any(d => d != "Default");

    /// <summary>Another seat already picked vocals on part select (one voice, one singer).</summary>
    private SeatPlay? SingerPicked(SeatPlay except) =>
        _plays.FirstOrDefault(o => o != except && o.Lobby.Occupied && o.Step >= 1 && _partChoices.Count > 0
            && _partChoices[System.Math.Clamp(o.Instrument, 0, _partChoices.Count - 1)].Instrument == Instrument.Vocals);

    /// <summary>A vocal seat's part into its judge: the line it picked (the lead, or a harmony), scored as strictly as the difficulty says.</summary>
    private void LoadVocalSeat(SeatPlay p, Chart chart)
    {
        p.Judge.Load(System.Array.Empty<Note>(), 0); // nothing to strike
        p.Vocal.Load(chart.VocalLine(p.VocalLine) ?? new VocalPart(), p.Part.Difficulty, chart.BeatLengthAt);
        p.Vocal.Health = p.Health;
        p.Zones.Clear();
        p.InSolo = p.InEnding = false;
    }

    /// <summary>Each frame of a playing song: the singer's voice into their judge, and the song moved on for it.</summary>
    private void TickVocals(double now, double songTime, bool playing)
    {
        if (Singer is not { } p || p.Seat.Out || !playing)
        {
            StopVoice();
            return;
        }

        var part = _chart!.VocalLine(p.VocalLine);
        if (part == null || _shot != null)
        {
            return; // screenshots sing into the judge themselves, never on the microphone
        }

        if (_voice == null || !ReferenceEquals(_voicePart, part))
        {
            StopVoice();
            _voice = VoiceFor(part);
            _voicePart = part;
        }

        if (!_voiceOn)
        {
            _voice.Start();
            _voiceOn = true;
        }

        var judge = p.Vocal;
        _voice.Poll(now, SongTimeAt, judge.Sing);
        judge.Advance(songTime - _voice.LagSec * _clock.Rate); // a reading lands this late: settle a phrase only once its last readings are in
        if (p.Health.Empty && !NoFail && _edit == null)
        {
            SeatEmptied(p);
        }

        if (_settings.AutoSurge && judge.SurgeReady && judge.CurrentPhrase == null)
        {
            TryActivateSurge(p.Index);
        }
    }

    /// <summary>Off the stage (paused, results, menus): the microphone stops listening.</summary>
    private void StopVoice()
    {
        if (_voiceOn)
        {
            _voice?.Stop();
            _voiceOn = false;
        }
    }

    /// <summary>A seat's vocal judge calls out to the vocal track, the crowd and its banners.</summary>
    private void WireVocals(SeatPlay p)
    {
        var judge = p.Vocal;
        judge.PhraseSettled += r =>
        {
            if (_phase != Phase.Playing)
            {
                return;
            }

            var color = r.Rating switch
            {
                VocalRating.Perfect => Brand.AmberHot,
                VocalRating.Great or VocalRating.Good => Brand.Green,
                VocalRating.Okay => Colors.White,
                VocalRating.Messy => Brand.Dim,
                _ => Brand.Danger,
            };
            ShowJudgement(p, VocalJudge.Words(r.Rating), r.Points > 0 ? $"+{r.Points:N0}" : "", color);
            if (r.Rating == VocalRating.Perfect)
            {
                _crowd.Cheer(0.35f);
            }
        };
        judge.SurgePhraseCompleted += () =>
        {
            _crowd.Cheer();
            _stage.CrowdBurst(0.4f);
            Banner(p, judge.SurgeReady ? "SURGE READY! SING OUT" : "SURGE +25%");
        };
        judge.SurgeChanged += on =>
        {
            if (on)
            {
                _crowd.Roar();
                _stage.CrowdBurst(1f);
                Banner(p, "SURGE!");
            }
        };
        judge.StreakBroken += lost =>
        {
            if (lost >= 4)
            {
                _crowd.Groan();
            }
        };
    }

    /// <summary>What the HUD shows for the singer: the vocal track, and their meters and feedback on it.</summary>
    private void BuildVocalHud(HudModel m)
    {
        if (_phase is not (Phase.Intro or Phase.Playing or Phase.Paused) || (Singer ?? OnStage.FirstOrDefault(Sings)) is not { } singer
            || _chart?.VocalLine(singer.VocalLine) is not { } part)
        {
            m.Vocals = null;
            m.VocalSeat = null;
            return;
        }

        var s = StateOf(singer);
        // The song's other lines show faintly around the one being sung, and the band's other singers on theirs.
        var lines = _chart.VocalLines();
        var guides = lines.Count > 1 ? lines.Select(l => _chart.VocalLine(l) ?? new VocalPart()).ToList() : null;
        m.Vocals = VocalTrack.At(part, m.SongTime, singer.Remote ? null : singer.Vocal, guides);
        m.VocalGuideSingers.Clear();
        foreach (var other in OnStage.Where(o => o != singer && Sings(o) && o.VocalLine != singer.VocalLine))
        {
            var at = lines.IndexOf(other.VocalLine);
            if (guides != null && at >= 0)
            {
                m.VocalGuideSingers.TryAdd(at, (other.Index, other.Remote ? other.Lobby.Owner.Name.ToUpperInvariant() : other.Label));
            }
        }

        m.VocalSeat = new VocalSeatHud
        {
            Health = s.Health,
            SurgeMeter = s.SurgeMeter,
            SurgeActive = s.SurgeActive,
            Out = s.Out,
            JudgeText = singer.JudgeText,
            JudgeSub = singer.JudgeSub,
            JudgeColor = singer.JudgeColor,
            JudgeSerial = singer.JudgeSerial,
            BannerText = singer.BannerText,
            BannerSerial = singer.BannerSerial,
            Listening = _voice is MicVoice && _voiceOn ? _voice.LevelDb : null,
        };
    }

    // --- Harmonies: which line a singer sings ------------------------------------------------

    /// <summary>The vocal lines the song on part select has (Chart.VocalLines), read from its chart when part select opens.</summary>
    private List<int> _partLines = new();

    /// <summary>How many notes each of those lines has (a harmony can have far fewer than the lead).</summary>
    private Dictionary<int, int> _partLineNotes = new();

    /// <summary>A vocal part's note counts by difficulty as part select shows them: the picked line's, when the song has harmonies.</summary>
    private int[]? LineNoteCounts(SeatPlay p) =>
        PicksLine(p) && _partLineNotes.TryGetValue(p.VocalLine, out var n) ? Enumerable.Repeat(n, Chart.DifficultyCount).ToArray() : null;

    /// <summary>Part select opened on a song: which vocal lines it has, so a singer can pick one.</summary>
    private void LoadPartLines(SongEntry song)
    {
        _partLines = new List<int>();
        _partLineNotes = new Dictionary<int, int>();
        if (Instruments.StateOf(song, Instrument.Vocals) != PartState.Ready)
        {
            return;
        }

        if (ChartLibrary.TryLoad(song.Path, out _) is { } chart)
        {
            _partLines = chart.VocalLines();
            _partLineNotes = _partLines.ToDictionary(l => l, l => chart.VocalLine(l)?.Notes.Count ?? 0);
        }

        foreach (var p in _plays)
        {
            if (!_partLines.Contains(p.VocalLine))
            {
                p.VocalLine = 0;
            }
        }
    }

    /// <summary>Whether a seat on part select is choosing a vocal difficulty for a song with harmonies (◀ ▶ picks the line).</summary>
    private bool PicksLine(SeatPlay p) =>
        p.Step == 1 && _partLines.Count > 1 && _partChoices[System.Math.Clamp(p.Instrument, 0, _partChoices.Count - 1)].Instrument == Instrument.Vocals;

    /// <summary>◀ ▶ on part select: the vocal line while choosing a vocal difficulty on a song with harmonies; otherwise as up and down.</summary>
    private void PartSide(SeatPlay p, int dir)
    {
        if (!PicksLine(p))
        {
            PartNav(p, dir);
            return;
        }

        var i = System.Math.Clamp(_partLines.IndexOf(p.VocalLine) + System.Math.Sign(dir), 0, _partLines.Count - 1);
        if (_partLines[i] != p.VocalLine)
        {
            p.VocalLine = _partLines[i];
            _crowd.MenuMove();
        }
    }

    /// <summary>
    /// Whether a seat is down to sing the song on part select: one of this PC's that picked vocals, or a player elsewhere in
    /// the room whose PC says vocals (each PC has its own singer, so harmonies split across PCs).
    /// </summary>
    private bool SingsOnPart(SeatPlay o) =>
        o.Lobby.Occupied && (o.Remote ? o.Part.Instrument == Instrument.Vocals
            : o.Step >= 1 && _partChoices.Count > 0 && _partChoices[System.Math.Clamp(o.Instrument, 0, _partChoices.Count - 1)].Instrument == Instrument.Vocals);

    /// <summary>The lines the band's other singers have, on part select.</summary>
    private IEnumerable<int> LinesTaken(SeatPlay except) => _plays.Where(o => o != except && SingsOnPart(o)).Select(o => o.VocalLine);

    /// <summary>What a seat's panel says about its line: ◀ ▶ while it picks one, the line once it sings one, else nothing.</summary>
    private string PartLineOf(SeatPlay p) =>
        PicksLine(p) ? SingerLines.Picking(p.VocalLine, LinesTaken(p).Contains(p.VocalLine))
        : SingsOnPart(p) ? SingerLines.Label(p.VocalLine, _partLines.Count)
        : "";

    /// <summary>How many vocal lines the song last played has (the lead and its harmonies).</summary>
    private int _songVocalLines;

    /// <summary>A seat's part as the stage and results label it: with harmonies, which line a singer sang.</summary>
    private string PartLabelOf(SeatPlay p)
    {
        var line = p.Part.Instrument == Instrument.Vocals ? SingerLines.Label(p.VocalLine, _songVocalLines) : "";
        var difficulty = Chart.DisplayName(p.Part.Difficulty).ToUpperInvariant();
        return line == "" ? PartLabel(p.Part) : p.VocalLine <= 0 ? $"LEAD VOCALS {difficulty}" : $"{line} {difficulty}"; // short: "HARMONY 2 EXPERT"
    }

    /// <summary>Where a seat's bests live: the song's, or the song's for a harmony line, so a harmony never beats the lead's best.
    /// Modifiers have bests of their own too (<see cref="RunMods.Key"/>).</summary>
    private string ScoreKeyFor(SeatPlay p, string songKey, Instrument? part = null) =>
        (p.Seat.OnVocals && p.VocalLine > 0 ? $"{songKey}#harm{p.VocalLine}" : songKey) + ModsFor(part ?? p.Part.Instrument).Key;
}
