using System.Runtime.CompilerServices;
using System.Text.Json;
using Riffover.Online;

namespace Riffover.Tests.Online;

/// <summary>
/// The sign-in QR code must scan on any phone, so the encoder is checked module for module against another
/// encoder (qr-golden.json, made with the qrcode npm package with the mask forced), plus the Reed-Solomon
/// worked example from the spec tutorials and the fixed patterns every reader looks for.
/// </summary>
public class QrCodeTests
{
    private static string GoldenPath([CallerFilePath] string here = "") => Path.Combine(Path.GetDirectoryName(here)!, "qr-golden.json");

    public static IEnumerable<object[]> Golden()
    {
        using var doc = JsonDocument.Parse(File.ReadAllText(GoldenPath()));
        var i = 0;
        foreach (var c in doc.RootElement.GetProperty("cases").EnumerateArray())
        {
            yield return new object[] { i++, c.GetProperty("text").GetString()!, c.GetProperty("mask").GetInt32(), c.GetProperty("version").GetInt32(), c.GetProperty("rows").EnumerateArray().Select(r => r.GetString()!).ToArray() };
        }
    }

    [Theory]
    [MemberData(nameof(Golden))]
    public void Matches_the_reference_encoder(int index, string text, int mask, int version, string[] rows)
    {
        var qr = QrCode.Encode(text, mask);
        Assert.True(index >= 0);
        Assert.Equal(version, qr.Version);
        Assert.Equal(rows.Length, qr.Size);
        for (var y = 0; y < qr.Size; y++)
        {
            var row = new string(Enumerable.Range(0, qr.Size).Select(x => qr[y, x] ? '1' : '0').ToArray());
            Assert.Equal(rows[y], row);
        }
    }

    [Fact]
    public void Reed_solomon_matches_the_worked_example()
    {
        // Version 1-M "HELLO WORLD": the classic tutorial vector.
        byte[] data = { 32, 91, 11, 120, 209, 114, 220, 77, 67, 64, 236, 17, 236, 17, 236, 17 };
        Assert.Equal(new byte[] { 196, 35, 39, 119, 235, 215, 231, 226, 93, 23 }, QrCode.ReedSolomon(data, 10));
    }

    [Fact]
    public void Format_bits_for_level_m()
    {
        Assert.Equal(0b101010000010010, QrCode.FormatBits(0));
        Assert.Equal(0b101000100100101, QrCode.FormatBits(1));
    }

    [Fact]
    public void Sign_in_link_has_finders_timing_and_the_dark_module()
    {
        var qr = QrCode.Encode("https://riffover.com/link?code=WDJB-MJHT");
        Assert.Equal(17 + 4 * qr.Version, qr.Size);
        Assert.InRange(qr.Mask, 0, 7);
        foreach (var (ox, oy) in new[] { (0, 0), (qr.Size - 7, 0), (0, qr.Size - 7) })
        {
            for (var i = 0; i < 7; i++)
            {
                Assert.True(qr[oy, ox + i]);
                Assert.True(qr[oy + 6, ox + i]);
                Assert.True(qr[oy + i, ox]);
                Assert.True(qr[oy + i, ox + 6]);
            }

            Assert.False(qr[oy + 1, ox + 1]);
            Assert.True(qr[oy + 3, ox + 3]);
        }

        for (var i = 8; i < qr.Size - 8; i++)
        {
            Assert.Equal(i % 2 == 0, qr[6, i]);
            Assert.Equal(i % 2 == 0, qr[i, 6]);
        }

        Assert.True(qr[qr.Size - 8, 8]);
    }

    [Fact]
    public void Too_long_for_version_10_throws()
    {
        Assert.Throws<ArgumentException>(() => QrCode.Encode(new string('x', 300)));
    }
}
