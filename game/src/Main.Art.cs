using System;
using System.Collections.Concurrent;
using System.Collections.Generic;
using System.Linq;
using System.Threading.Tasks;
using Godot;
using Riffover.Charts;
using Riffover.Charts.Import;

namespace Riffover;

/// <summary>
/// The pictures that come with imported songs (<see cref="SongArt"/>): the cover beside the song on the setlist, and the
/// cover or a background on the stage's big screens (Settings → YOUR SHOW → BIG SCREENS). Read and decoded off the main
/// thread and kept for the last few songs. Nothing's fetched: a song without a picture has none.
/// </summary>
public partial class Main
{
    private const int ArtKept = 12;

    /// <summary>How long the setlist rests on a song before its cover is read, so scrolling past doesn't read them all.</summary>
    private const double ArtRestSec = 0.12;

    private readonly ConcurrentDictionary<string, SongArt> _artIn = new(StringComparer.OrdinalIgnoreCase);
    private readonly Dictionary<string, (Texture2D? Picture, long Used)> _art = new(StringComparer.OrdinalIgnoreCase);
    private readonly HashSet<string> _artAsked = new(StringComparer.OrdinalIgnoreCase);
    private readonly ConcurrentQueue<(string Key, Image? Image)> _artRead = new();
    private long _artUses;
    private string _artRests = "";
    private double _artRestsAt;

    /// <summary>What pictures the library's songs have, looked up in the background as the songs come in, so scrolling never waits for the disk.</summary>
    private void FindArt()
    {
        var folders = _library.Where(s => s.Imported).Select(s => s.Provenance?.ImportedFrom ?? "").Where(f => f.Length > 0 && !_artIn.ContainsKey(f)).Distinct(StringComparer.OrdinalIgnoreCase).ToList();
        if (folders.Count == 0 || _artFinding is { IsCompleted: false })
        {
            return;
        }

        _artFinding = Task.Run(() =>
        {
            foreach (var folder in folders)
            {
                _artIn.TryAdd(folder, SongArt.In(folder));
            }
        });
    }

    private Task? _artFinding;

    private SongArt ArtOf(SongEntry? song)
    {
        if (song is not { Imported: true } || song.Provenance?.ImportedFrom is not { Length: > 0 } source)
        {
            return SongArt.None;
        }

        if (!_artIn.TryGetValue(source, out var art))
        {
            _artIn[source] = art = SongArt.In(source);
        }

        return art;
    }

    /// <summary>A picture of the song's once it's here; the first time asks for it.</summary>
    private Texture2D? Picture(SongEntry song, string name, bool now)
    {
        while (_artRead.TryDequeue(out var r))
        {
            _artAsked.Remove(r.Key);
            _art[r.Key] = (r.Image is { } image ? ImageTexture.CreateFromImage(image) : null, ++_artUses);
            if (_art.Count > ArtKept)
            {
                _art.Remove(_art.MinBy(a => a.Value.Used).Key);
            }
        }

        var source = song.Provenance!.ImportedFrom!;
        var key = $"{source}|{name}";
        if (_art.TryGetValue(key, out var have))
        {
            _art[key] = have with { Used = ++_artUses };
            return have.Picture;
        }

        if (!now)
        {
            if (_artRests != key)
            {
                (_artRests, _artRestsAt) = (key, Now);
            }

            if (Now - _artRestsAt < ArtRestSec)
            {
                return null;
            }
        }

        if (_artAsked.Add(key))
        {
            _ = Task.Run(() => _artRead.Enqueue((key, DecodePicture(SongArt.Read(source, name)))));
        }

        return null;
    }

    private static Image? DecodePicture(byte[]? bytes)
    {
        const int most = 768; // as big as it's ever drawn
        if (bytes == null)
        {
            return null;
        }

        var image = new Image();
        var read = SongArt.KindOf(bytes) switch
        {
            SongArt.PictureKind.Png => image.LoadPngFromBuffer(bytes),
            SongArt.PictureKind.Jpeg => image.LoadJpgFromBuffer(bytes),
            _ => image.LoadWebpFromBuffer(bytes),
        };
        if (read != Error.Ok || image.GetWidth() < 1 || image.GetHeight() < 1)
        {
            return null;
        }

        var scale = most / (float)Math.Max(image.GetWidth(), image.GetHeight());
        if (scale < 1)
        {
            image.Resize(Math.Max(1, (int)(image.GetWidth() * scale)), Math.Max(1, (int)(image.GetHeight() * scale)), Image.Interpolation.Lanczos);
        }

        image.GenerateMipmaps();
        return image;
    }

    /// <summary>The big screens show the song on stage: its background where it has one, or its cover.</summary>
    private void ShowArtOnStage()
    {
        var on = _settings.ArtOnScreens && _phase is Phase.Intro or Phase.Playing or Phase.Paused or Phase.Results && _rec == null && _songKey.Length > 0;
        var song = on ? SongByKey(_songKey) : null;
        var art = ArtOf(song);
        var cover = art.Cover is { } c ? Picture(song!, c, now: true) : null;
        var background = art.Background is { } b ? Picture(song!, b, now: true) : null;
        _stage.ShowArt(_settings.ArtOnScreens ? cover : null, _settings.ArtOnScreens ? background : null);
    }
}
