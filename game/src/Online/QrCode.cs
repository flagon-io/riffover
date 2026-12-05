using System;
using System.Collections.Generic;
using System.Text;

namespace Riffover.Online;

/// <summary>
/// A small QR code encoder (ISO/IEC 18004): byte mode, error correction level M, versions 1 to 10 (up to
/// 213 bytes, far more than the sign-in link needs). Enough to put riffover.com/link?code=… on screen so a
/// phone can approve the game's sign-in. Engine-free; the HUD draws <see cref="Modules"/> as squares.
/// Follows the structure of Project Nayuki's reference encoder (MIT).
/// </summary>
public sealed class QrCode
{
    // Level M, versions 1-10: EC codewords per block, and the blocks as (count, data codewords).
    private static readonly int[] EcPerBlock = { 0, 10, 16, 26, 18, 24, 16, 18, 22, 22, 26 };
    private static readonly (int Count, int Data)[][] Blocks =
    {
        Array.Empty<(int, int)>(),
        new[] { (1, 16) },
        new[] { (1, 28) },
        new[] { (1, 44) },
        new[] { (2, 32) },
        new[] { (2, 43) },
        new[] { (4, 27) },
        new[] { (4, 31) },
        new[] { (2, 38), (2, 39) },
        new[] { (3, 36), (2, 37) },
        new[] { (4, 43), (1, 44) },
    };

    private static readonly int[][] Alignment =
    {
        Array.Empty<int>(), Array.Empty<int>(),
        new[] { 6, 18 }, new[] { 6, 22 }, new[] { 6, 26 }, new[] { 6, 30 }, new[] { 6, 34 },
        new[] { 6, 22, 38 }, new[] { 6, 24, 42 }, new[] { 6, 26, 46 }, new[] { 6, 28, 50 },
    };

    private const int MaxVersion = 10;

    /// <summary>Level M's two format bits.</summary>
    private const int EclBits = 0;

    private readonly bool[,] _modules;
    private readonly bool[,] _function;

    public int Version { get; }
    public int Size { get; }
    public int Mask { get; private set; }

    /// <summary>True for a dark module, [row, column].</summary>
    public bool this[int y, int x] => _modules[y, x];

    public bool[,] Modules => (bool[,])_modules.Clone();

    private QrCode(int version)
    {
        Version = version;
        Size = 17 + 4 * version;
        _modules = new bool[Size, Size];
        _function = new bool[Size, Size];
    }

    /// <summary>Encode as UTF-8 bytes. <paramref name="mask"/> forces one of the eight masks (tests compare against another encoder); by default the best one is chosen.</summary>
    public static QrCode Encode(string text, int mask = -1) => Encode(Encoding.UTF8.GetBytes(text), mask);

    public static QrCode Encode(byte[] data, int mask = -1)
    {
        var version = 1;
        while (version <= MaxVersion && DataCapacity(version) * 8 < 4 + (version < 10 ? 8 : 16) + data.Length * 8)
        {
            version++;
        }

        if (version > MaxVersion)
        {
            throw new ArgumentException("Too long for a version 10 QR code.", nameof(data));
        }

        // Mode (byte), length, data, terminator, pad to bytes, then the pad codewords.
        var bits = new List<bool>();
        void Append(int value, int count)
        {
            for (var i = count - 1; i >= 0; i--)
            {
                bits.Add(((value >> i) & 1) != 0);
            }
        }

        Append(0b0100, 4);
        Append(data.Length, version < 10 ? 8 : 16);
        foreach (var b in data)
        {
            Append(b, 8);
        }

        var capacity = DataCapacity(version) * 8;
        Append(0, Math.Min(4, capacity - bits.Count));
        Append(0, (8 - bits.Count % 8) % 8);
        for (var pad = 0xEC; bits.Count < capacity; pad ^= 0xEC ^ 0x11)
        {
            Append(pad, 8);
        }

        var codewords = new byte[bits.Count / 8];
        for (var i = 0; i < bits.Count; i++)
        {
            if (bits[i])
            {
                codewords[i >> 3] |= (byte)(1 << (7 - (i & 7)));
            }
        }

        var qr = new QrCode(version);
        qr.DrawFunctionPatterns();
        qr.DrawCodewords(qr.Interleave(codewords));
        qr.ChooseMask(mask);
        return qr;
    }

    public static int DataCapacity(int version)
    {
        var n = 0;
        foreach (var (count, data) in Blocks[version])
        {
            n += count * data;
        }

        return n;
    }

    private void Set(int x, int y, bool dark)
    {
        _modules[y, x] = dark;
        _function[y, x] = true;
    }

    private void DrawFunctionPatterns()
    {
        for (var i = 0; i < Size; i++)
        {
            Set(6, i, i % 2 == 0);
            Set(i, 6, i % 2 == 0);
        }

        DrawFinder(3, 3);
        DrawFinder(Size - 4, 3);
        DrawFinder(3, Size - 4);
        var align = Alignment[Version];
        for (var i = 0; i < align.Length; i++)
        {
            for (var j = 0; j < align.Length; j++)
            {
                var corner = (i == 0 && j == 0) || (i == 0 && j == align.Length - 1) || (i == align.Length - 1 && j == 0);
                if (!corner)
                {
                    for (var dy = -2; dy <= 2; dy++)
                    {
                        for (var dx = -2; dx <= 2; dx++)
                        {
                            Set(align[i] + dx, align[j] + dy, Math.Max(Math.Abs(dx), Math.Abs(dy)) != 1);
                        }
                    }
                }
            }
        }

        DrawFormatBits(0); // reserve; drawn for real once the mask is chosen
        DrawVersion();
    }

    private void DrawFinder(int x, int y)
    {
        for (var dy = -4; dy <= 4; dy++)
        {
            for (var dx = -4; dx <= 4; dx++)
            {
                var dist = Math.Max(Math.Abs(dx), Math.Abs(dy));
                int xx = x + dx, yy = y + dy;
                if (xx >= 0 && xx < Size && yy >= 0 && yy < Size)
                {
                    Set(xx, yy, dist != 2 && dist != 4);
                }
            }
        }
    }

    /// <summary>The 15 format bits (level and mask, BCH-protected), for tests too.</summary>
    public static int FormatBits(int mask)
    {
        var data = (EclBits << 3) | mask;
        var rem = data;
        for (var i = 0; i < 10; i++)
        {
            rem = (rem << 1) ^ ((rem >> 9) * 0x537);
        }

        return ((data << 10) | rem) ^ 0x5412;
    }

    private void DrawFormatBits(int mask)
    {
        var bits = FormatBits(mask);
        bool Bit(int i) => ((bits >> i) & 1) != 0;
        for (var i = 0; i <= 5; i++)
        {
            Set(8, i, Bit(i));
        }

        Set(8, 7, Bit(6));
        Set(8, 8, Bit(7));
        Set(7, 8, Bit(8));
        for (var i = 9; i < 15; i++)
        {
            Set(14 - i, 8, Bit(i));
        }

        for (var i = 0; i < 8; i++)
        {
            Set(Size - 1 - i, 8, Bit(i));
        }

        for (var i = 8; i < 15; i++)
        {
            Set(8, Size - 15 + i, Bit(i));
        }

        Set(8, Size - 8, true); // the dark module
    }

    private void DrawVersion()
    {
        if (Version < 7)
        {
            return;
        }

        var rem = Version;
        for (var i = 0; i < 12; i++)
        {
            rem = (rem << 1) ^ ((rem >> 11) * 0x1F25);
        }

        var bits = (Version << 12) | rem;
        for (var i = 0; i < 18; i++)
        {
            var bit = ((bits >> i) & 1) != 0;
            int a = Size - 11 + i % 3, b = i / 3;
            Set(a, b, bit);
            Set(b, a, bit);
        }
    }

    /// <summary>Split into blocks, add each block's Reed-Solomon codewords, interleave.</summary>
    private byte[] Interleave(byte[] data)
    {
        var ec = EcPerBlock[Version];
        var blocks = new List<(byte[] Data, byte[] Ec)>();
        var at = 0;
        foreach (var (count, len) in Blocks[Version])
        {
            for (var i = 0; i < count; i++)
            {
                var d = data.AsSpan(at, len).ToArray();
                at += len;
                blocks.Add((d, ReedSolomon(d, ec)));
            }
        }

        var result = new List<byte>();
        var maxData = 0;
        foreach (var b in blocks)
        {
            maxData = Math.Max(maxData, b.Data.Length);
        }

        for (var i = 0; i < maxData; i++)
        {
            foreach (var b in blocks)
            {
                if (i < b.Data.Length)
                {
                    result.Add(b.Data[i]);
                }
            }
        }

        for (var i = 0; i < ec; i++)
        {
            foreach (var b in blocks)
            {
                result.Add(b.Ec[i]);
            }
        }

        return result.ToArray();
    }

    private static readonly byte[] Exp = new byte[512];
    private static readonly byte[] Log = new byte[256];

    static QrCode()
    {
        var x = 1;
        for (var i = 0; i < 255; i++)
        {
            Exp[i] = (byte)x;
            Log[x] = (byte)i;
            x <<= 1;
            if (x >= 0x100)
            {
                x ^= 0x11D;
            }
        }

        for (var i = 255; i < 512; i++)
        {
            Exp[i] = Exp[i - 255];
        }
    }

    private static byte Mul(byte a, byte b) => a == 0 || b == 0 ? (byte)0 : Exp[Log[a] + Log[b]];

    /// <summary>The <paramref name="degree"/> error-correction codewords for one block (public for the test vectors).</summary>
    public static byte[] ReedSolomon(byte[] data, int degree)
    {
        // Generator: the product of (x - α^i) for i in 0..degree-1, highest power first.
        var gen = new byte[] { 1 };
        for (var i = 0; i < degree; i++)
        {
            var next = new byte[gen.Length + 1];
            for (var j = 0; j < gen.Length; j++)
            {
                next[j] ^= gen[j];
                next[j + 1] ^= Mul(gen[j], Exp[i]);
            }

            gen = next;
        }

        var rem = new byte[degree];
        foreach (var b in data)
        {
            var factor = (byte)(b ^ rem[0]);
            Array.Copy(rem, 1, rem, 0, degree - 1);
            rem[degree - 1] = 0;
            for (var i = 0; i < degree; i++)
            {
                rem[i] ^= Mul(gen[i + 1], factor);
            }
        }

        return rem;
    }

    private void DrawCodewords(byte[] data)
    {
        var i = 0;
        for (var right = Size - 1; right >= 1; right -= 2)
        {
            if (right == 6)
            {
                right = 5;
            }

            for (var vert = 0; vert < Size; vert++)
            {
                for (var j = 0; j < 2; j++)
                {
                    var x = right - j;
                    var upward = ((right + 1) & 2) == 0;
                    var y = upward ? Size - 1 - vert : vert;
                    if (!_function[y, x] && i < data.Length * 8)
                    {
                        _modules[y, x] = ((data[i >> 3] >> (7 - (i & 7))) & 1) != 0;
                        i++;
                    }
                }
            }
        }
    }

    private static bool MaskBit(int mask, int x, int y) => mask switch
    {
        0 => (x + y) % 2 == 0,
        1 => y % 2 == 0,
        2 => x % 3 == 0,
        3 => (x + y) % 3 == 0,
        4 => (x / 3 + y / 2) % 2 == 0,
        5 => x * y % 2 + x * y % 3 == 0,
        6 => (x * y % 2 + x * y % 3) % 2 == 0,
        _ => ((x + y) % 2 + x * y % 3) % 2 == 0,
    };

    private void ApplyMask(int mask)
    {
        for (var y = 0; y < Size; y++)
        {
            for (var x = 0; x < Size; x++)
            {
                if (!_function[y, x] && MaskBit(mask, x, y))
                {
                    _modules[y, x] = !_modules[y, x];
                }
            }
        }
    }

    /// <summary>Try all eight masks, keep the one with the lowest penalty (the standard's four rules).</summary>
    private void ChooseMask(int forced)
    {
        var best = forced is >= 0 and < 8 ? forced : 0;
        var bestPenalty = int.MaxValue;
        for (var m = 0; m < 8 && forced is < 0 or >= 8; m++)
        {
            ApplyMask(m);
            DrawFormatBits(m);
            var p = Penalty();
            if (p < bestPenalty)
            {
                best = m;
                bestPenalty = p;
            }

            ApplyMask(m); // XOR again: undone
        }

        Mask = best;
        ApplyMask(best);
        DrawFormatBits(best);
    }

    private int Penalty()
    {
        var penalty = 0;
        for (var pass = 0; pass < 2; pass++)
        {
            for (var a = 0; a < Size; a++)
            {
                var run = 1;
                for (var b = 1; b < Size; b++)
                {
                    bool cur = pass == 0 ? _modules[a, b] : _modules[b, a], prev = pass == 0 ? _modules[a, b - 1] : _modules[b - 1, a];
                    if (cur == prev)
                    {
                        run++;
                        if (run == 5)
                        {
                            penalty += 3;
                        }
                        else if (run > 5)
                        {
                            penalty++;
                        }
                    }
                    else
                    {
                        run = 1;
                    }
                }

                // Finder-like 1:1:3:1:1 with four light modules on one side.
                for (var b = 0; b + 10 < Size; b++)
                {
                    bool M(int k) => pass == 0 ? _modules[a, b + k] : _modules[b + k, a];
                    var core = M(4) && !M(5) && M(6) && M(7) && M(8) && !M(9) && M(10);
                    var core2 = M(0) && !M(1) && M(2) && M(3) && M(4) && !M(5) && M(6);
                    if ((core && !M(0) && !M(1) && !M(2) && !M(3)) || (core2 && !M(7) && !M(8) && !M(9) && !M(10)))
                    {
                        penalty += 40;
                    }
                }
            }
        }

        var dark = 0;
        for (var y = 0; y < Size; y++)
        {
            for (var x = 0; x < Size; x++)
            {
                if (_modules[y, x])
                {
                    dark++;
                }

                if (y + 1 < Size && x + 1 < Size && _modules[y, x] == _modules[y, x + 1] && _modules[y, x] == _modules[y + 1, x] && _modules[y, x] == _modules[y + 1, x + 1])
                {
                    penalty += 3;
                }
            }
        }

        var total = Size * Size;
        penalty += Math.Abs(dark * 20 - total * 10) / total * 10;
        return penalty;
    }
}
