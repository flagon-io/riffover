using System.Linq;
using Godot;
using Riffover.Charts;
using Riffover.Game;
using Riffover.Game.Vocals;
using Riffover.UI;

namespace Riffover;

/// <summary>
/// Vocals on stage: one seat at a time sings (this PC has one voice), with the microphone or the
/// virtual singer (Settings → MICROPHONE). The seat's <see cref="Seat.Vocal"/> judge is fed the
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

    /// <summary>A vocal seat's part into its judge: the chart's lead vocal line, scored as strictly as the difficulty says.</summary>
    private void LoadVocalSeat(SeatPlay p, Chart chart)
    {
        p.Judge.Load(System.Array.Empty<Note>(), 0); // nothing to strike
        p.Vocal.Load(chart.LeadVocalPart ?? new VocalPart(), p.Part.Difficulty, chart.BeatLengthAt);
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

        var part = _chart!.LeadVocalPart;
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
        judge.Advance(songTime - _voice.LagSec); // a reading lands this late: settle a phrase only once its last readings are in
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
            || _chart?.LeadVocalPart is not { } part)
        {
            m.Vocals = null;
            m.VocalSeat = null;
            return;
        }

        var s = StateOf(singer);
        m.Vocals = VocalTrack.At(part, m.SongTime, singer.Remote ? null : singer.Vocal);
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
}
