using System;
using System.Collections.Generic;
using System.IO;
using System.Text;

namespace Riffover.Charts.Import;

/// <summary>
/// The single-file .sng song container (the open "SngFileFormat" spec): a song folder packed into
/// one file. Little-endian throughout:
///
/// <code>
/// "SNGPKG"            6 bytes
/// version             uint32
/// xorMask             16 bytes
/// metadataLen         uint64   (bytes after this field, including the count)
/// metadataCount       uint64
///   keyLen int32, key UTF-8, valueLen int32, value UTF-8   (× count; the song.ini keys)
/// fileMetaLen         uint64
/// fileCount           uint64
///   nameLen byte, name (relative path, '/' between folders), contentsLen uint64,
///   contentsIndex uint64 (offset from the start of the .sng file)   (× count)
/// fileDataLen         uint64
/// file data           each byte masked: data[i] ^ (xorMask[i % 16] ^ (byte)i), i from the file's start
/// </code>
///
/// Only the metadata and the file index are read up front; a file's bytes are read (and
/// unmasked) only when asked for: the chart when importing, the audio only when the song is
/// played from its own audio (in memory, never written anywhere).
/// </summary>
public sealed class SngPackage
{
    public static readonly byte[] Magic = "SNGPKG"u8.ToArray();

    /// <summary>Largest chart file read out of a package; real ones are well under a megabyte.</summary>
    public const long MaxChartBytes = 64L * 1024 * 1024;

    public sealed record Entry(string Name, long Size, long Offset);

    private readonly string? _path;
    private readonly byte[]? _bytes;

    private SngPackage(string? path, byte[]? bytes)
    {
        _path = path;
        _bytes = bytes;
    }

    public uint Version { get; private set; }
    public byte[] XorMask { get; private set; } = new byte[16];
    public List<KeyValuePair<string, string>> Metadata { get; } = new();
    public List<Entry> Files { get; } = new();

    /// <summary>The metadata as a song.ini.</summary>
    public SongIni Ini => SongIni.FromPairs(Metadata);

    public static SngPackage Open(string path)
    {
        using var stream = File.OpenRead(path);
        var package = new SngPackage(path, null);
        package.ReadHeader(stream);
        return package;
    }

    public static SngPackage Open(byte[] bytes)
    {
        using var stream = new MemoryStream(bytes, writable: false);
        var package = new SngPackage(null, bytes);
        package.ReadHeader(stream);
        return package;
    }

    /// <summary>The entry with this file name (case-insensitive, at the package's top level or in any folder).</summary>
    public Entry? Find(string name)
    {
        Entry? nested = null;
        foreach (var e in Files)
        {
            if (e.Name.Equals(name, StringComparison.OrdinalIgnoreCase))
            {
                return e;
            }

            var slash = e.Name.LastIndexOf('/');
            if (nested == null && slash >= 0 && e.Name[(slash + 1)..].Equals(name, StringComparison.OrdinalIgnoreCase))
            {
                nested = e;
            }
        }

        return nested;
    }

    /// <summary>A chart file's contents, unmasked (at most <see cref="MaxChartBytes"/>).</summary>
    public byte[] Read(Entry entry) => Read(entry, MaxChartBytes);

    /// <summary>A file's contents, unmasked, if it's at most <paramref name="maxBytes"/> (audio stems allow more than charts).</summary>
    public byte[] Read(Entry entry, long maxBytes)
    {
        if (entry.Size > maxBytes)
        {
            throw new InvalidDataException(maxBytes == MaxChartBytes ? $"{entry.Name} is too big to be a chart" : $"{entry.Name} is too big to read");
        }

        var data = new byte[entry.Size];
        if (_bytes != null)
        {
            if (entry.Offset + entry.Size > _bytes.Length)
            {
                throw new InvalidDataException($"{entry.Name} runs past the end of the package");
            }

            Array.Copy(_bytes, entry.Offset, data, 0, entry.Size);
        }
        else
        {
            using var stream = File.OpenRead(_path!);
            if (entry.Offset + entry.Size > stream.Length)
            {
                throw new InvalidDataException($"{entry.Name} runs past the end of the package");
            }

            stream.Position = entry.Offset;
            stream.ReadExactly(data);
        }

        Unmask(data, XorMask);
        return data;
    }

    /// <summary>XOR masking is its own inverse: the same call masks and unmasks.</summary>
    public static void Unmask(byte[] data, byte[] mask)
    {
        for (var i = 0; i < data.Length; i++)
        {
            data[i] ^= (byte)(mask[i & 15] ^ (byte)i);
        }
    }

    private void ReadHeader(Stream s)
    {
        try
        {
            using var r = new BinaryReader(s, Encoding.UTF8, leaveOpen: true);
            var magic = r.ReadBytes(6);
            if (!magic.AsSpan().SequenceEqual(Magic))
            {
                throw new InvalidDataException("not a .sng file");
            }

            Version = r.ReadUInt32();
            XorMask = r.ReadBytes(16);
            if (XorMask.Length != 16)
            {
                throw new EndOfStreamException();
            }

            var metadataLen = r.ReadUInt64();
            var metadataEnd = s.Position + (long)Math.Min(metadataLen, (ulong)s.Length);
            var count = r.ReadUInt64();
            for (ulong k = 0; k < count && s.Position < metadataEnd; k++)
            {
                var key = ReadString(r, r.ReadInt32(), s);
                var value = ReadString(r, r.ReadInt32(), s);
                Metadata.Add(new KeyValuePair<string, string>(key, value));
            }

            s.Position = metadataEnd;
            var fileMetaLen = r.ReadUInt64();
            var fileMetaEnd = s.Position + (long)Math.Min(fileMetaLen, (ulong)s.Length);
            var files = r.ReadUInt64();
            for (ulong k = 0; k < files && s.Position < fileMetaEnd; k++)
            {
                var name = ReadString(r, r.ReadByte(), s);
                var size = r.ReadUInt64();
                var offset = r.ReadUInt64();
                if (size > (ulong)s.Length || offset > (ulong)s.Length)
                {
                    throw new InvalidDataException($"{name}: size or offset is past the end of the package");
                }

                Files.Add(new Entry(name, (long)size, (long)offset));
            }
        }
        catch (EndOfStreamException)
        {
            throw new InvalidDataException(".sng file is truncated");
        }
    }

    private static string ReadString(BinaryReader r, int length, Stream s)
    {
        if (length < 0 || length > s.Length - s.Position)
        {
            throw new InvalidDataException(".sng file has a bad string length");
        }

        return Encoding.UTF8.GetString(r.ReadBytes(length));
    }

    /// <summary>Pack files into a .sng (chart export, and test fixtures). <paramref name="metadata"/> is song.ini's values.</summary>
    public static byte[] Write(IEnumerable<KeyValuePair<string, string>> metadata, IReadOnlyList<(string Name, byte[] Data)> files, byte[] xorMask, uint version = 1)
    {
        var meta = new MemoryStream();
        var mw = new BinaryWriter(meta);
        var pairs = new List<KeyValuePair<string, string>>(metadata);
        mw.Write((ulong)pairs.Count);
        foreach (var (k, v) in pairs)
        {
            var kb = Encoding.UTF8.GetBytes(k);
            var vb = Encoding.UTF8.GetBytes(v);
            mw.Write(kb.Length);
            mw.Write(kb);
            mw.Write(vb.Length);
            mw.Write(vb);
        }

        var nameBytes = new List<byte[]>();
        long indexLen = 8;
        foreach (var (name, _) in files)
        {
            var nb = Encoding.UTF8.GetBytes(name);
            nameBytes.Add(nb);
            indexLen += 1 + nb.Length + 8 + 8;
        }

        var dataStart = 6 + 4 + 16 + 8 + meta.Length + 8 + indexLen + 8;
        var output = new MemoryStream();
        var w = new BinaryWriter(output);
        w.Write(Magic);
        w.Write(version);
        w.Write(xorMask);
        w.Write((ulong)meta.Length);
        w.Write(meta.ToArray());
        w.Write((ulong)indexLen);
        w.Write((ulong)files.Count);
        var offset = dataStart;
        for (var k = 0; k < files.Count; k++)
        {
            w.Write((byte)nameBytes[k].Length);
            w.Write(nameBytes[k]);
            w.Write((ulong)files[k].Data.Length);
            w.Write((ulong)offset);
            offset += files[k].Data.Length;
        }

        long total = 0;
        foreach (var f in files)
        {
            total += f.Data.Length;
        }

        w.Write((ulong)total);
        foreach (var f in files)
        {
            var masked = (byte[])f.Data.Clone();
            Unmask(masked, xorMask);
            w.Write(masked);
        }

        w.Flush();
        return output.ToArray();
    }
}
