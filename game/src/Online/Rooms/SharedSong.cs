using System;
using System.Collections.Generic;
using System.IO;
using System.IO.Compression;
using System.Linq;

namespace Riffover.Online.Rooms;

/// <summary>
/// A song folder (or .sng file) sent from one PC to another in a room: packed into a zip on the host, unpacked on the
/// guest into a folder of its own. What arrives comes from another PC, so unpacking is strict: only song files (charts,
/// song.ini, audio, art, video), no paths outside the folder, and size and count limits. No Godot.
/// </summary>
public static class SharedSong
{
    public const long MaxBytes = 400L * 1024 * 1024;
    public const int MaxFiles = 300;

    private static readonly HashSet<string> Kept = new(StringComparer.OrdinalIgnoreCase)
    {
        ".ini", ".chart", ".mid", ".midi", ".sng", ".txt", ".json",
        ".ogg", ".opus", ".mp3", ".wav", ".flac", ".m4a", ".aac",
        ".png", ".jpg", ".jpeg", ".webp", ".bmp",
        ".mp4", ".webm", ".m4v",
    };

    /// <summary>Whether a file belongs in a shared song (by its extension).</summary>
    public static bool IsSongFile(string name) => Kept.Contains(Path.GetExtension(name));

    /// <summary>About how many bytes a song folder or .sng file sends (its song files), or 0 when it isn't there.</summary>
    public static long SizeOf(string source)
    {
        if (File.Exists(source))
        {
            return new FileInfo(source).Length;
        }

        return Directory.Exists(source) ? Files(source).Sum(f => f.Length) : 0;
    }

    /// <summary>The song folder (its song files, in their subfolders) or the .sng file, zipped. Throws when it's too big.</summary>
    public static byte[] Pack(string source)
    {
        using var mem = new MemoryStream();
        using (var zip = new ZipArchive(mem, ZipArchiveMode.Create, leaveOpen: true))
        {
            if (File.Exists(source))
            {
                zip.CreateEntryFromFile(source, Path.GetFileName(source), CompressionLevel.NoCompression);
            }
            else
            {
                var files = Files(source).ToList();
                if (files.Count > MaxFiles || files.Sum(f => f.Length) > MaxBytes)
                {
                    throw new InvalidDataException("the song is too big to send");
                }

                foreach (var f in files)
                {
                    var name = Path.GetRelativePath(source, f.FullName).Replace('\\', '/');
                    // Audio and video are compressed already; charts and text shrink.
                    var level = f.Extension.ToLowerInvariant() is ".chart" or ".mid" or ".midi" or ".ini" or ".txt" or ".json" ? CompressionLevel.Optimal : CompressionLevel.NoCompression;
                    zip.CreateEntryFromFile(f.FullName, name, level);
                }
            }
        }

        return mem.ToArray();
    }

    /// <summary>
    /// Unpacks a song sent by another PC into a new folder under <paramref name="intoDir"/>, named from <paramref name="name"/>.
    /// Returns the folder. Throws <see cref="InvalidDataException"/> when there's nothing to play in it or it breaks a limit.
    /// </summary>
    public static string Unpack(byte[] bytes, string intoDir, string name)
    {
        using var zip = new ZipArchive(new MemoryStream(bytes), ZipArchiveMode.Read);
        var entries = zip.Entries.Where(e => e.Name.Length > 0 && IsSongFile(e.Name)).ToList();
        if (entries.Count == 0 || !entries.Any(e => Path.GetExtension(e.Name).ToLowerInvariant() is ".chart" or ".mid" or ".midi" or ".sng"))
        {
            throw new InvalidDataException("there's no chart in it");
        }

        if (entries.Count > MaxFiles || entries.Sum(e => e.Length) > MaxBytes)
        {
            throw new InvalidDataException("it's too big");
        }

        Directory.CreateDirectory(intoDir);
        var folder = UniqueFolder(intoDir, SafeName(name));
        var root = Path.GetFullPath(folder) + Path.DirectorySeparatorChar;
        Directory.CreateDirectory(folder);
        try
        {
            foreach (var entry in entries)
            {
                var path = Path.GetFullPath(Path.Combine(folder, entry.FullName.Replace('\\', '/')));
                if (!path.StartsWith(root, StringComparison.OrdinalIgnoreCase))
                {
                    throw new InvalidDataException("a file in it points outside its folder");
                }

                Directory.CreateDirectory(Path.GetDirectoryName(path)!);
                using var input = entry.Open();
                using var output = File.Create(path);
                CopyAtMost(input, output, entry.Length);
            }
        }
        catch
        {
            Directory.Delete(folder, recursive: true);
            throw;
        }

        return folder;
    }

    /// <summary>"Artist - Title" as a folder name: letters, digits, spaces and a few marks, at most 80 characters.</summary>
    public static string SafeName(string name)
    {
        var clean = new string(name.Select(c => char.IsLetterOrDigit(c) || c is ' ' or '-' or '_' or '(' or ')' or '\'' or ',' ? c : '_').ToArray()).Trim(' ', '.', '_');
        clean = clean.Length > 80 ? clean[..80].TrimEnd() : clean;
        return clean.Length == 0 ? "song" : clean;
    }

    private static string UniqueFolder(string dir, string name)
    {
        var folder = Path.Combine(dir, name);
        for (var i = 2; Directory.Exists(folder) || File.Exists(folder); i++)
        {
            folder = Path.Combine(dir, $"{name} ({i})");
        }

        return folder;
    }

    private static IEnumerable<FileInfo> Files(string dir) =>
        new DirectoryInfo(dir).EnumerateFiles("*", SearchOption.AllDirectories).Where(f => IsSongFile(f.Name) && (f.Attributes & FileAttributes.ReparsePoint) == 0);

    /// <summary>Copies no more than the entry said it holds (a zip can lie about its sizes).</summary>
    private static void CopyAtMost(Stream input, Stream output, long limit)
    {
        var buffer = new byte[81920];
        long total = 0;
        int read;
        while ((read = input.Read(buffer, 0, buffer.Length)) > 0)
        {
            total += read;
            if (total > limit || total > MaxBytes)
            {
                throw new InvalidDataException("a file in it is bigger than it says");
            }

            output.Write(buffer, 0, read);
        }
    }
}
