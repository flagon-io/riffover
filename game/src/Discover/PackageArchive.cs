using System;
using System.Collections.Generic;
using System.IO;
using System.IO.Compression;
using System.Linq;

namespace Riffover.Discover;

/// <summary>
/// Unpacking community song packages from sources (docs/search-protocol.md, "Community song folders and
/// packages") into a folder the community importer reads. The archive is untrusted:
///  - at most 64 files and 300 MB unpacked (counted as bytes are written, not as the archive claims);
///  - the song folder sits at the root or inside one top-level folder, and nothing deeper;
///  - absolute paths, "..", drive letters, links and duplicate names reject the whole archive;
///  - only known types are extracted (.ini, .chart, .mid, .sng, audio, images, .txt); anything executable
///    rejects the whole archive, and other files are skipped;
///  - it must hold a chart (notes.chart, notes.mid or a .sng).
/// Everything lands in a temporary folder first and moves into place only when the whole archive passed.
/// </summary>
public static class PackageArchive
{
    public const int MaxFiles = 64;
    public const long MaxUnpackedBytes = 300L * 1024 * 1024;

    private static readonly Dictionary<string, long> Allowed = new(StringComparer.OrdinalIgnoreCase)
    {
        [".ini"] = 256 * 1024,
        [".txt"] = 256 * 1024,
        [".chart"] = SourceProtocol.MaxChartBytes,
        [".mid"] = SourceProtocol.MaxChartBytes,
        [".midi"] = SourceProtocol.MaxChartBytes,
        [".sng"] = SourceProtocol.MaxPackageBytes,
        [".ogg"] = 100L * 1024 * 1024,
        [".opus"] = 100L * 1024 * 1024,
        [".mp3"] = 100L * 1024 * 1024,
        [".wav"] = 200L * 1024 * 1024,
        [".flac"] = 200L * 1024 * 1024,
        [".png"] = SourceProtocol.MaxImageBytes,
        [".jpg"] = SourceProtocol.MaxImageBytes,
        [".jpeg"] = SourceProtocol.MaxImageBytes,
    };

    private static readonly HashSet<string> Executable = new(StringComparer.OrdinalIgnoreCase)
    {
        ".exe", ".dll", ".com", ".bat", ".cmd", ".ps1", ".psm1", ".vbs", ".vbe", ".js", ".jse", ".wsf", ".wsh", ".msi", ".msp",
        ".scr", ".pif", ".lnk", ".url", ".hta", ".cpl", ".jar", ".sh", ".reg", ".appx", ".msix", ".so", ".dylib",
    };

    /// <summary>The ".sng" magic: SNGPKG.</summary>
    public static bool IsSng(Stream s)
    {
        Span<byte> head = stackalloc byte[6];
        return s.Read(head) == 6 && head.SequenceEqual("SNGPKG"u8);
    }

    /// <summary>Unpacks <paramref name="zipPath"/> into <paramref name="destDir"/> (which must not exist yet). Throws <see cref="InvalidDataException"/> with the reason.</summary>
    public static IReadOnlyList<string> ExtractZip(string zipPath, string destDir)
    {
        if (Directory.Exists(destDir))
        {
            throw new IOException("the package's folder already exists");
        }

        using var zip = OpenZip(zipPath);
        var plan = Plan(zip.Entries);
        var temp = destDir + ".unpacking";
        if (Directory.Exists(temp))
        {
            Directory.Delete(temp, recursive: true);
        }

        Directory.CreateDirectory(temp);
        try
        {
            long total = 0;
            var buffer = new byte[1 << 16];
            foreach (var (entry, name) in plan)
            {
                var limit = Allowed[Path.GetExtension(name)];
                var target = Path.GetFullPath(Path.Combine(temp, name));
                if (!target.StartsWith(Path.GetFullPath(temp) + Path.DirectorySeparatorChar, StringComparison.OrdinalIgnoreCase))
                {
                    throw new InvalidDataException("a file tries to leave the package's folder");
                }

                using var src = entry.Open();
                using var dst = File.Create(target);
                long written = 0;
                int n;
                while ((n = src.Read(buffer)) > 0)
                {
                    written += n;
                    total += n;
                    if (written > limit || written > entry.Length || total > MaxUnpackedBytes)
                    {
                        throw new InvalidDataException(total > MaxUnpackedBytes ? "it unpacks to more than 300 MB" : $"{name} is larger than allowed");
                    }

                    dst.Write(buffer, 0, n);
                }
            }

            Directory.Move(temp, destDir);
            return plan.Select(p => p.Name).ToList();
        }
        catch
        {
            try
            {
                Directory.Delete(temp, recursive: true);
            }
            catch
            {
                // best effort
            }

            throw;
        }
    }

    private static ZipArchive OpenZip(string path)
    {
        try
        {
            return ZipFile.OpenRead(path);
        }
        catch (InvalidDataException)
        {
            throw new InvalidDataException("it isn't a valid zip file");
        }
    }

    /// <summary>Checks every entry and decides each file's name in the folder, before anything is written.</summary>
    public static List<(ZipArchiveEntry Entry, string Name)> Plan(IReadOnlyCollection<ZipArchiveEntry> entries)
    {
        var files = new List<(ZipArchiveEntry Entry, string[] Parts)>();
        foreach (var e in entries)
        {
            var path = e.FullName.Replace('\\', '/');
            if (path.EndsWith('/'))
            {
                continue; // a folder entry
            }

            if (path.StartsWith('/') || (path.Length > 1 && path[1] == ':') || path.Contains('\0'))
            {
                throw new InvalidDataException("a file has an absolute path");
            }

            var parts = path.Split('/');
            if (parts.Any(p => p is "" or "." or ".."))
            {
                throw new InvalidDataException("a file tries to leave the package's folder");
            }

            // Unix links are flagged in the upper bits of the external attributes (S_IFLNK).
            if (((e.ExternalAttributes >> 16) & 0xF000) == 0xA000)
            {
                throw new InvalidDataException("the package contains a link");
            }

            if (Executable.Contains(Path.GetExtension(path)))
            {
                throw new InvalidDataException($"the package contains a program ({Path.GetFileName(path)})");
            }

            files.Add((e, parts));
        }

        if (files.Count > MaxFiles)
        {
            throw new InvalidDataException($"it has more than {MaxFiles} files");
        }

        if (files.Sum(f => Math.Max(0, f.Entry.Length)) > MaxUnpackedBytes)
        {
            throw new InvalidDataException("it unpacks to more than 300 MB");
        }

        // The song folder at the root, or inside one top-level folder.
        var tops = files.Select(f => f.Parts.Length > 1 ? f.Parts[0] : "").Distinct(StringComparer.OrdinalIgnoreCase).ToList();
        var strip = tops.Count == 1 && tops[0].Length > 0 ? 1 : 0;
        var plan = new List<(ZipArchiveEntry, string)>();
        var names = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
        foreach (var (entry, parts) in files)
        {
            if (parts.Length - strip != 1)
            {
                throw new InvalidDataException("its files aren't in one song folder");
            }

            var name = parts[^1];
            if (!Allowed.ContainsKey(Path.GetExtension(name)) || name.StartsWith('.'))
            {
                continue; // not a type the game uses: left in the archive
            }

            if (name.IndexOfAny(Path.GetInvalidFileNameChars()) >= 0 || name.Length > 100)
            {
                throw new InvalidDataException("a file has a name Windows can't use");
            }

            if (!names.Add(name))
            {
                throw new InvalidDataException($"the package has two files named {name}");
            }

            plan.Add((entry, name));
        }

        if (!plan.Any(p => p.Item2.Equals("notes.chart", StringComparison.OrdinalIgnoreCase) || p.Item2.Equals("notes.mid", StringComparison.OrdinalIgnoreCase)
                || p.Item2.EndsWith(".sng", StringComparison.OrdinalIgnoreCase)))
        {
            throw new InvalidDataException("it has no chart (notes.chart or notes.mid)");
        }

        return plan;
    }
}
