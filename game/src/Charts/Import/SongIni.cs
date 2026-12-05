using System;
using System.Collections.Generic;
using System.Globalization;
using System.IO;
using System.Linq;
using System.Text;
using System.Text.RegularExpressions;

namespace Riffover.Charts.Import;

/// <summary>
/// The song.ini that sits next to a community chart (or the metadata block of a .sng file):
/// <c>key = value</c> lines under a <c>[song]</c> header. Keys are case-insensitive. Files in the
/// wild come in UTF-8 (with or without a BOM), UTF-16 and old ANSI code pages, with comments,
/// blank lines and the odd line of junk; anything that isn't a key/value pair is skipped. Values
/// can carry rich-text tags (<c>&lt;color=#FF0000&gt;</c>), which <see cref="Text"/> strips.
/// </summary>
public sealed partial class SongIni
{
    private readonly Dictionary<string, string> _values = new(StringComparer.OrdinalIgnoreCase);

    /// <summary>Every key/value read, keys as written (lookups ignore case).</summary>
    public IReadOnlyDictionary<string, string> Values => _values;

    public string Name => Text("name");
    public string Artist => Text("artist");
    public string Album => Text("album");

    /// <summary>Who charted it: <c>charter</c>, or the older <c>frets</c> when there's no charter.</summary>
    public string Charter => Text("charter") is { Length: > 0 } c ? c : Text("frets");

    /// <summary>Length of the chart's own audio, in seconds; 0 when unknown.</summary>
    public double SongLengthSec => Number("song_length") is > 0 and var ms ? ms / 1000.0 : 0;

    /// <summary>Delays the chart's notes relative to its audio, in seconds (higher = later notes).</summary>
    public double DelaySec => (Number("delay") ?? 0) / 1000.0;

    public bool HasDelay => Number("delay") is { } d && d != 0;

    /// <summary>Where a song preview starts, in seconds; null when not set.</summary>
    public double? PreviewStartSec => Number("preview_start_time") is >= 0 and var ms ? ms / 1000.0 : null;

    /// <summary>A part's difficulty rating (<c>diff_guitar</c>, <c>diff_drums</c>…); -1 (no part) when not set.</summary>
    public int Difficulty(string part) => Number("diff_" + part) is { } d ? (int)d : -1;

    public string Raw(string key) => _values.TryGetValue(key, out var v) ? v : "";

    /// <summary>A value with rich-text tags removed and whitespace trimmed.</summary>
    public string Text(string key) => StripTags(Raw(key));

    public double? Number(string key) =>
        double.TryParse(Raw(key).Trim(), NumberStyles.Float, CultureInfo.InvariantCulture, out var v) && double.IsFinite(v) ? v : null;

    public static SongIni Parse(byte[] bytes) => Parse(Decode(bytes));

    public static SongIni Parse(string text)
    {
        var ini = new SongIni();
        var inSong = true; // tolerate files with no header at all
        var sawHeader = false;
        foreach (var raw in text.Split('\n'))
        {
            var line = raw.Trim().Trim('﻿', '\0');
            if (line.Length == 0 || line[0] is ';' or '#')
            {
                continue;
            }

            if (line[0] == '[')
            {
                var name = line.Trim('[', ']', ' ');
                // [song] is the section that matters; once a file has headers, keys under other
                // sections are someone else's.
                inSong = name.Equals("song", StringComparison.OrdinalIgnoreCase);
                sawHeader = true;
                continue;
            }

            var eq = line.IndexOf('=');
            if (eq <= 0 || (sawHeader && !inSong))
            {
                continue;
            }

            var key = line[..eq].Trim();
            var value = line[(eq + 1)..].Trim();
            if (key.Length == 0 || key.Any(char.IsWhiteSpace))
            {
                continue;
            }

            ini._values.TryAdd(key, value); // first one wins, like most readers
        }

        return ini;
    }

    public static SongIni FromPairs(IEnumerable<KeyValuePair<string, string>> pairs)
    {
        var ini = new SongIni();
        foreach (var (k, v) in pairs)
        {
            ini._values.TryAdd(k.Trim(), v.Trim());
        }

        return ini;
    }

    /// <summary>UTF-16 (by BOM, or by the zero bytes of ASCII text), UTF-8, else Latin-1.</summary>
    public static string Decode(byte[] b)
    {
        if (b.Length >= 2 && b[0] == 0xFF && b[1] == 0xFE)
        {
            return Encoding.Unicode.GetString(b, 2, b.Length - 2);
        }

        if (b.Length >= 2 && b[0] == 0xFE && b[1] == 0xFF)
        {
            return Encoding.BigEndianUnicode.GetString(b, 2, b.Length - 2);
        }

        if (b.Length >= 3 && b[0] == 0xEF && b[1] == 0xBB && b[2] == 0xBF)
        {
            return Encoding.UTF8.GetString(b, 3, b.Length - 3);
        }

        if (b.Length >= 4 && b[1] == 0 && b[3] == 0 && b[0] != 0)
        {
            return Encoding.Unicode.GetString(b);
        }

        if (b.Length >= 4 && b[0] == 0 && b[2] == 0 && b[1] != 0)
        {
            return Encoding.BigEndianUnicode.GetString(b);
        }

        try
        {
            return new UTF8Encoding(false, throwOnInvalidBytes: true).GetString(b);
        }
        catch (DecoderFallbackException)
        {
            return Encoding.Latin1.GetString(b);
        }
    }

    public static string StripTags(string s) => Whitespace().Replace(RichTextTag().Replace(s, ""), " ").Trim();

    [GeneratedRegex(@"<\s*/?\s*[a-zA-Z][a-zA-Z\-]*(\s*=\s*[^>]*)?\s*>")]
    private static partial Regex RichTextTag();

    [GeneratedRegex(@"\s+")]
    private static partial Regex Whitespace();
}
