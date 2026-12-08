using System;
using System.Collections.Concurrent;
using System.Collections.Generic;
using System.Net.Http;
using System.Threading.Tasks;
using Godot;

namespace Riffover.Online;

/// <summary>
/// Players' pictures from riffover.com, for the room lobby: <see cref="Get"/> answers a picture by its id (32 hex digits,
/// the only thing a PC in the room sends about it) once it's here, and fetches it the first time. Only ever from the
/// website beside the game's API (<see cref="AccountClient.PictureUrl"/>), never an address another PC chose. Pictures are
/// addressed by a hash of the image, so a copy kept in user://pictures never goes stale. A picture that can't be fetched
/// is null: the lobby draws the player's pattern instead (docs/works-without-riffover.md).
/// </summary>
public sealed class PictureCache
{
    private const int Size = 128;
    private const string Dir = "user://pictures";

    private static readonly System.Net.Http.HttpClient Http = new() { Timeout = TimeSpan.FromSeconds(15) };

    private readonly Dictionary<string, Texture2D?> _done = new();
    private readonly HashSet<string> _asked = new();
    private readonly ConcurrentQueue<(string Id, byte[]? Bytes)> _arrived = new();

    /// <summary>The picture, or null (none, or not here yet). Call from the main thread.</summary>
    public Texture2D? Get(string id, AccountClient account)
    {
        if (id.Length != 32)
        {
            return null;
        }

        while (_arrived.TryDequeue(out var a))
        {
            _done[a.Id] = Decode(a.Bytes);
            if (a.Bytes != null && _done[a.Id] != null)
            {
                Keep(a.Id, a.Bytes);
            }
        }

        if (_done.TryGetValue(id, out var have))
        {
            return have;
        }

        if (_asked.Add(id))
        {
            var kept = $"{Dir}/{id}.webp";
            if (FileAccess.FileExists(kept))
            {
                _done[id] = Decode(FileAccess.GetFileAsBytes(kept));
                if (_done[id] != null)
                {
                    return _done[id];
                }
            }

            var url = account.PictureUrl(id, Size);
            _ = Task.Run(async () =>
            {
                try
                {
                    _arrived.Enqueue((id, await Http.GetByteArrayAsync(url)));
                }
                catch (Exception e) when (e is HttpRequestException or TaskCanceledException)
                {
                    _arrived.Enqueue((id, null));
                }
            });
        }

        return null;
    }

    private static Texture2D? Decode(byte[]? bytes)
    {
        if (bytes is not { Length: > 0 })
        {
            return null;
        }

        var img = new Image();
        var err = img.LoadWebpFromBuffer(bytes);
        if (err != Error.Ok)
        {
            err = img.LoadPngFromBuffer(bytes);
        }

        return err == Error.Ok ? ImageTexture.CreateFromImage(img) : null;
    }

    private static void Keep(string id, byte[] bytes)
    {
        DirAccess.MakeDirRecursiveAbsolute(Dir);
        using var f = FileAccess.Open($"{Dir}/{id}.webp", FileAccess.ModeFlags.Write);
        f?.StoreBuffer(bytes);
    }
}
