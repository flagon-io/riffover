using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Threading.Tasks;
using Godot;
using Riffover.Audio;
using Riffover.Catalog;
using Riffover.Charts;
using Riffover.Charts.Import;
using Riffover.Charts.Learn;
using Riffover.Game;
using Riffover.UI;

namespace Riffover;

/// <summary>
/// FREESTYLE SOLOS on stage (the rules are in <see cref="Freestyle"/> and <see cref="FreestyleRun"/>): the song's own
/// part drops out for the solo, the player's presses sound instead, in the key the song is in there, and the highway shows
/// its lanes lit with nothing on them. Needs the song's own audio, to take the part out of.
/// </summary>
public partial class Main
{
    private const int UnknownRoot = 4; // E, where most guitar songs live

    private LeadPlayer _lead = null!;

    /// <summary>The root of the scale for each solo, by its start, found in the background while the song starts. One set per
    /// player: their solos may be at different times. Two on the same solos share the work.</summary>
    private readonly Dictionary<int, (string For, Task<Dictionary<double, int>> Found)> _soloRoots = new();

    private bool FreestyleOn(Instrument instrument) => ModsFor(instrument).FreeSolos && PlayingLocal && _practice == null && _tutorial == null && _rec == null && _edit == null;

    private void InitFreestyle()
    {
        _lead = new LeadPlayer { Name = "Lead" };
        AddChild(_lead);
    }

    /// <summary>A seat's solos into its judge, right after its notes are loaded. Returns them, for the highway.</summary>
    private List<Phrase> LoadFreestyle(SeatPlay p, Chart chart)
    {
        p.Freestyling = false;
        if (!FreestyleOn(p.Part.Instrument))
        {
            return new();
        }

        var solos = Freestyle.SolosOf(chart, p.Part.Instrument, p.Part.Difficulty);
        if (solos.Count == 0)
        {
            return solos;
        }

        p.Judge.UseFreestyle(solos, BeatAt(chart));
        _lead.Prepare(p.Part.Instrument);
        if (p.Part.Instrument != Instrument.Drums)
        {
            FindRoots(p.Index, solos);
        }

        GD.Print($"[freestyle] player {p.Index + 1}: {solos.Count} solo{(solos.Count == 1 ? "" : "s")}, {string.Join(", ", solos.Select(s => $"{FormatTime(s.T)} for {s.Len:0} s"))}");
        return solos;
    }

    /// <summary>Song time to position in beats, carrying the first and last beats' tempo past the ends.</summary>
    private static Func<double, double> BeatAt(Chart chart)
    {
        var beats = chart.Beats;
        if (beats.Count < 2)
        {
            return t => t * 2;
        }

        return t =>
        {
            var i = beats.BinarySearch(t);
            i = Math.Clamp(i < 0 ? ~i - 1 : i, 0, beats.Count - 2);
            return i + (t - beats[i]) / Math.Max(1e-3, beats[i + 1] - beats[i]);
        };
    }

    private void FindRoots(int player, List<Phrase> solos)
    {
        var song = $"{_localImported}|{_localSong?.Id}|{string.Join(',', solos.Select(s => s.T))}";
        if (_soloRoots.Values.FirstOrDefault(r => r.For == song) is { Found: not null } same)
        {
            _soloRoots[player] = same;
            return;
        }

        _soloRoots.Remove(player);
        List<Func<(byte[] Bytes, string Extension)>> files;
        if (_localSong is { } catalog)
        {
            files = new[] { _catalog.FileOf(catalog, CatalogSong.SongFile), _catalog.FileOf(catalog, CatalogSong.GuitarFile) }.Where(f => f.Length > 0)
                .Select(f => (Func<(byte[], string)>)(() => (File.ReadAllBytes(f), Path.GetExtension(f).ToLowerInvariant()))).ToList();
        }
        else if (_localImported is { } source)
        {
            // What the band plays under the solo and the solo itself; drums and a crowd have no key.
            files = SongAudio.Locate(source).Where(s => s.Stem is not ("crowd" or "vocals") && !s.Stem.StartsWith("drums", StringComparison.Ordinal))
                .Select(s => (Func<(byte[], string)>)(() => (SongAudio.Read(s), s.Extension))).ToList();
        }
        else
        {
            return;
        }

        var roots = Task.Run(() =>
        {
            var chroma = solos.ToDictionary(s => s.T, _ => new double[12]);
            foreach (var file in files)
            {
                try
                {
                    var (bytes, extension) = file();
                    var (clips, rate) = StemClip.Read(bytes, extension, solos.Select(s => (s.T, Math.Min(s.Len, 40))).ToList());
                    foreach (var (solo, clip) in solos.Zip(clips).Where(c => c.Second.Length > 0))
                    {
                        var level = Math.Sqrt(clip.Sum(x => (double)x * x) / clip.Length); // a quiet stem counts for less
                        var heard = ScaleFinder.Chroma(clip, rate);
                        for (var i = 0; i < 12; i++)
                        {
                            chroma[solo.T][i] += heard[i] * level;
                        }
                    }
                }
                catch (Exception ex) when (ex is not OutOfMemoryException)
                {
                    // A stem that can't be read has no say in the key.
                }
            }

            return chroma.ToDictionary(c => c.Key, c => ScaleFinder.Root(c.Value) ?? UnknownRoot);
        });
        _soloRoots[player] = (song, roots);
        roots.ContinueWith(done => GD.Print(done.IsCompletedSuccessfully
            ? $"[freestyle] minor pentatonic roots: {string.Join(", ", done.Result.Select(r => $"{FormatTime(r.Key)} {"C C# D D# E F F# G G# A A# B".Split(' ')[r.Value]}"))}"
            : $"[freestyle] no key found: {done.Exception?.GetBaseException().Message}"));
    }

    private int RootAt(int player, double t)
    {
        if (!_soloRoots.TryGetValue(player, out var mine) || mine.Found is not { IsCompletedSuccessfully: true } found || found.Result.Count == 0)
        {
            return UnknownRoot;
        }

        return found.Result.Where(r => r.Key <= t + 1).OrderByDescending(r => r.Key).Append(found.Result.First()).First().Value;
    }

    private void WireFreestyle(SeatPlay p)
    {
        p.Judge.FreestylePlayed += played =>
        {
            if (played is not { } note)
            {
                _lead.Stop(p.Index);
                return;
            }

            var instrument = p.Part.Instrument;
            if (instrument == Instrument.Drums)
            {
                var lane = System.Numerics.BitOperations.Log2((uint)Math.Max(1, note.Mask));
                _lead.Play(p.Index, instrument, lane, false);
                p.Highway.Hit(lane);
            }
            else
            {
                _lead.Play(p.Index, instrument, Freestyle.Pitch(note.Mask, RootAt(p.Index, note.T), instrument, note.High), note.Legato);
                if (note.Mask == 0)
                {
                    p.Highway.HitOpen();
                }
                else
                {
                    p.Highway.Hit(System.Numerics.BitOperations.Log2((uint)note.Mask));
                }
            }

            if (note is { InTime: true, Points: > 0 })
            {
                p.Health.Hit(p.Judge.SurgeActive); // the crowd is with you; nothing here can lose them
                ShowJudgement(p, "IN TIME", "", Brand.AmberHot);
            }
        };
        p.Judge.FreestyleEnded += result =>
        {
            if (result.Rating >= 0.4)
            {
                _crowd.Cheer((float)Math.Min(1, result.Rating));
                _stage.CrowdBurst((float)result.Rating);
            }

            if (result.Notes > 0)
            {
                Banner(p, $"{result.Call}  +{result.Bonus:N0}");
            }
        };
    }

    /// <summary>Each frame of a song: the part's stem out for the solo and back after it, the whammy, and quiet when the song isn't playing.</summary>
    private void TickFreestyle(double t)
    {
        if (_phase != Phase.Playing)
        {
            _lead.StopAll();
            return;
        }

        foreach (var p in LocalOnStage.Where(p => !Sings(p)))
        {
            var on = p.Judge.InFreestyle(t) && !p.Seat.Out;
            if (on)
            {
                _lead.Whammy(p.Index, p.Judge.Whammy);
                if (PlayingLocal && DuckStem(p.Part) is { } part)
                {
                    _switch.Local.DuckStem(part, true); // every frame: a pause, or a late hit on the note before, brings it back
                }
            }

            if (on == p.Freestyling)
            {
                continue;
            }

            p.Freestyling = on;
            if (on)
            {
                Banner(p, Multi ? "FREESTYLE!" : "FREESTYLE! PLAY ANYTHING");
            }
            else if (PlayingLocal && DuckStem(p.Part) is { } stem)
            {
                _switch.Local.DuckStem(stem, false);
            }
        }
    }

    /// <summary>The part player 1 is looking at on part select.</summary>
    private Instrument PartUnderCursor => _partChoices.Count > 0 ? _partChoices[Math.Clamp(P1.Instrument, 0, _partChoices.Count - 1)].Instrument : MyPart.Instrument;

    /// <summary>The MODIFIERS row. The listing says which parts have solos, so nobody turns it on for a song without any.</summary>
    private MenuEntry FreestyleEntry(bool ownAudio)
    {
        var instrument = PartUnderCursor;
        var has = _partSong?.Solos.Contains(instrument) == true;
        var name = Instruments.Info(instrument).Name.ToLowerInvariant();
        return new("modfree", new MenuItem("FREESTYLE SOLOS", ownAudio ? OnOff(_mods.FreeSolos) : "OFF",
                !ownAudio ? "Only for songs with their own audio."
                : !has ? $"This song has no solo marked on {name}, so there's nothing to change here."
                : "Play anything in the solos: it always fits the song, and you can't miss. Playing in time and mixing it up pays best.",
                Enabled: ownAudio && has, Adjustable: true),
            () => _mods = _mods with { FreeSolos = !_mods.FreeSolos }, _ => _mods = _mods with { FreeSolos = !_mods.FreeSolos });
    }
}
