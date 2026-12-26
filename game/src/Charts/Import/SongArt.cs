using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;

namespace Riffover.Charts.Import;

/// <summary>
/// The pictures a song folder (or .sng) comes with: its cover (<c>album.png</c>, as community songs name it) and a
/// background, which some have. Engine-free: it finds the file and reads it; <c>Main.Art.cs</c> draws it.
/// </summary>
/// <param name="Cover">The cover's file name, or null.</param>
/// <param name="Background">The background's file name, or null.</param>
public sealed record SongArt(string? Cover, string? Background)
{
    public static readonly SongArt None = new(null, null);

    /// <summary>Bigger than any cover should be. Reading one is quick, but it still has to be decoded.</summary>
    public const long MaxBytes = 16L * 1024 * 1024;

    private static readonly string[] Extensions = { ".png", ".jpg", ".jpeg", ".webp" };
    private static readonly string[] Covers = { "album", "cover", "folder" };
    private static readonly string[] Backgrounds = { "background", "bg" };

    public bool Any => Cover != null || Background != null;

    /// <summary>What's there, going by file names only.</summary>
    public static SongArt In(string importedFrom)
    {
        try
        {
            return Of(IsPackage(importedFrom) ? SngPackage.Open(importedFrom).Files.Select(f => f.Name) : ChartImporter.ListFiles(importedFrom));
        }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException or InvalidDataException)
        {
            return None;
        }
    }

    public static SongArt Of(IEnumerable<string> names)
    {
        var pictures = names.Where(n => Array.IndexOf(Extensions, Path.GetExtension(n).ToLowerInvariant()) >= 0).OrderBy(n => n, StringComparer.OrdinalIgnoreCase).ToList();
        string? First(string[] wanted) => wanted.Select(w => pictures.Find(p => Path.GetFileNameWithoutExtension(p).Equals(w, StringComparison.OrdinalIgnoreCase))).FirstOrDefault(p => p != null);
        return new SongArt(First(Covers), First(Backgrounds));
    }

    /// <summary>A picture's bytes, or null when it's gone, too big, or not a picture the game can read.</summary>
    public static byte[]? Read(string importedFrom, string name)
    {
        try
        {
            byte[] bytes;
            if (IsPackage(importedFrom))
            {
                var package = SngPackage.Open(importedFrom);
                if (package.Find(name) is not { } entry || entry.Size > MaxBytes)
                {
                    return null;
                }

                bytes = package.Read(entry, MaxBytes);
            }
            else
            {
                var file = new FileInfo(Path.Combine(importedFrom, name));
                if (!file.Exists || file.Length > MaxBytes)
                {
                    return null;
                }

                bytes = File.ReadAllBytes(file.FullName);
            }

            return KindOf(bytes) == PictureKind.None ? null : bytes;
        }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException or InvalidDataException)
        {
            return null;
        }
    }

    public enum PictureKind
    {
        None,
        Png,
        Jpeg,
        Webp,
    }

    /// <summary>What a file really is: plenty of album.png files are JPEGs. One that says it's enormous, or doesn't say how big it is, isn't decoded at all: a small file can hold gigabytes of picture.</summary>
    public static PictureKind KindOf(ReadOnlySpan<byte> b)
    {
        if (b.Length > 24 && b[..8].SequenceEqual(new byte[] { 0x89, 0x50, 0x4E, 0x47, 0x0D, 0x0A, 0x1A, 0x0A }))
        {
            int Size(ReadOnlySpan<byte> x) => x[0] << 24 | x[1] << 16 | x[2] << 8 | x[3];
            return Fits((Size(b[16..20]), Size(b[20..24]))) ? PictureKind.Png : PictureKind.None;
        }

        if (b.Length > 4 && b[0] == 0xFF && b[1] == 0xD8 && b[2] == 0xFF)
        {
            return Fits(JpegSize(b)) ? PictureKind.Jpeg : PictureKind.None;
        }

        return b.Length > 30 && b[..4].SequenceEqual("RIFF"u8) && b[8..12].SequenceEqual("WEBP"u8) && Fits(WebpSize(b)) ? PictureKind.Webp : PictureKind.None;
    }

    private const int MostPixels = 8192; // a side

    private static bool Fits((int Width, int Height) size) => size is { Width: > 0 and <= MostPixels, Height: > 0 and <= MostPixels };

    /// <summary>From the frame header, stepping over what comes before it (a camera's notes can hold a small JPEG of their own).</summary>
    private static (int Width, int Height) JpegSize(ReadOnlySpan<byte> b)
    {
        for (var at = 2; at + 9 < b.Length;)
        {
            if (b[at] != 0xFF)
            {
                return default;
            }

            var marker = b[at + 1];
            if (marker == 0xFF)
            {
                at++; // padding
                continue;
            }

            if (marker is >= 0xC0 and <= 0xCF and not (0xC4 or 0xC8 or 0xCC))
            {
                return (b[at + 7] << 8 | b[at + 8], b[at + 5] << 8 | b[at + 6]);
            }

            var length = b[at + 2] << 8 | b[at + 3];
            if (marker is 0xDA or 0xD9 || length < 2)
            {
                return default; // the picture itself, with no size before it
            }

            at += 2 + length;
        }

        return default;
    }

    private static (int Width, int Height) WebpSize(ReadOnlySpan<byte> b)
    {
        var kind = b[12..16];
        if (kind.SequenceEqual("VP8 "u8))
        {
            return ((b[26] | b[27] << 8) & 0x3FFF, (b[28] | b[29] << 8) & 0x3FFF);
        }

        if (kind.SequenceEqual("VP8L"u8))
        {
            var bits = (uint)(b[21] | b[22] << 8 | b[23] << 16 | b[24] << 24);
            return ((int)(bits & 0x3FFF) + 1, (int)(bits >> 14 & 0x3FFF) + 1);
        }

        return kind.SequenceEqual("VP8X"u8) ? ((b[24] | b[25] << 8 | b[26] << 16) + 1, (b[27] | b[28] << 8 | b[29] << 16) + 1) : default;
    }

    private static bool IsPackage(string path) => path.EndsWith(".sng", StringComparison.OrdinalIgnoreCase);
}
