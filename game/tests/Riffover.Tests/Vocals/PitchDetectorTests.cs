using Riffover.Game.Vocals;

namespace Riffover.Tests.Vocals;

/// <summary>The voice pitch reader against tones whose pitch is known exactly.</summary>
public class PitchDetectorTests
{
    private const int Rate = 44100;

    /// <summary>A tone following <paramref name="midiAt"/> (MIDI note by time), with harmonics at the given amplitudes (1 = only the fundamental).</summary>
    private static float[] Tone(double seconds, Func<double, double> midiAt, double amplitude = 0.4, double[]? harmonics = null, int rate = Rate)
    {
        harmonics ??= new[] { 1.0 };
        var n = (int)(seconds * rate);
        var outp = new float[n];
        double phase = 0;
        for (var i = 0; i < n; i++)
        {
            var t = i / (double)rate;
            phase += 2 * Math.PI * PitchDetector.HzOf(midiAt(t)) / rate;
            double s = 0;
            for (var h = 0; h < harmonics.Length; h++)
            {
                s += harmonics[h] * Math.Sin((h + 1) * phase);
            }

            outp[i] = (float)(amplitude * s / harmonics.Sum());
        }

        return outp;
    }

    private static float[] Noise(int n, double amplitude, int seed = 7)
    {
        var rng = new Random(seed);
        return Enumerable.Range(0, n).Select(_ => (float)(amplitude * (rng.NextDouble() * 2 - 1))).ToArray();
    }

    private static List<PitchReading> Track(float[] samples, int rate = Rate)
    {
        var tracker = new PitchTracker(rate);
        var readings = new List<PitchReading>();
        tracker.Push(samples, readings.Add);
        return readings;
    }

    private static double Cents(double midiA, double midiB) => Math.Abs(midiA - midiB) * 100;

    [Theory]
    [InlineData(40)] // E2, a low male voice
    [InlineData(48)]
    [InlineData(57)] // A3
    [InlineData(60)] // middle C
    [InlineData(69)] // A4
    [InlineData(76)]
    [InlineData(84)] // C6, the top of what charts sing
    public void A_pure_tone_reads_within_five_cents(int note)
    {
        var detector = new PitchDetector(Rate);
        var reading = detector.Read(Tone(0.2, _ => note));

        Assert.True(reading.Voiced);
        Assert.True(Cents(reading.Midi, note) < 5, $"read {reading.Midi:0.000} for {note}");
        Assert.True(reading.Clarity > 0.9);
    }

    [Fact]
    public void A_voice_like_tone_with_strong_overtones_reads_its_fundamental_not_an_octave_up()
    {
        // Overtones louder than the fundamental, as in a sung vowel: the pitch is still the fundamental.
        var vowel = new[] { 0.5, 1.0, 0.8, 0.6, 0.4, 0.25, 0.15 };
        foreach (var note in new[] { 45, 52, 60, 67 })
        {
            var reading = new PitchDetector(Rate).Read(Tone(0.2, _ => note, harmonics: vowel));
            Assert.True(reading.Voiced);
            Assert.True(Cents(reading.Midi, note) < 10, $"read {reading.Midi:0.000} for {note}");
        }
    }

    [Fact]
    public void Octaves_apart_read_twelve_semitones_apart()
    {
        var low = new PitchDetector(Rate).Read(Tone(0.2, _ => 57));
        var high = new PitchDetector(Rate).Read(Tone(0.2, _ => 69));

        Assert.Equal(12, high.Midi - low.Midi, 1);
    }

    [Fact]
    public void Silence_is_unvoiced()
    {
        var reading = new PitchDetector(Rate).Read(new float[Rate / 5]);

        Assert.False(reading.Voiced);
        Assert.True(reading.Level < -100);
    }

    [Fact]
    public void Noise_is_unvoiced()
    {
        var readings = Track(Noise(Rate, 0.3));

        Assert.NotEmpty(readings);
        Assert.True(readings.Count(r => r.Voiced) < readings.Count / 20, $"{readings.Count(r => r.Voiced)} of {readings.Count} noise windows read as sung");
    }

    [Fact]
    public void A_tone_under_noise_still_reads()
    {
        var tone = Tone(1, _ => 62, amplitude: 0.4);
        var noise = Noise(tone.Length, 0.08); // about 15 dB under the tone
        var mixed = tone.Zip(noise, (a, b) => a + b).ToArray();

        var readings = Track(mixed);
        var voiced = readings.Where(r => r.Voiced).ToList();

        Assert.True(voiced.Count > readings.Count * 0.9);
        Assert.True(voiced.Average(r => Cents(r.Midi, 62)) < 15);
    }

    [Fact]
    public void A_quiet_tone_under_the_silence_gate_is_unvoiced()
    {
        var reading = new PitchDetector(Rate).Read(Tone(0.2, _ => 60, amplitude: 0.002)); // about -57 dBFS

        Assert.False(reading.Voiced);
    }

    [Fact]
    public void Vibrato_is_followed()
    {
        // Half a semitone either way, six times a second, around A3.
        double Pitch(double t) => 57 + 0.5 * Math.Sin(2 * Math.PI * 6 * t);
        var readings = Track(Tone(1, Pitch));

        Assert.All(readings, r => Assert.True(r.Voiced));
        // The window smooths a little, so allow 15 cents against the pitch at the window's middle.
        Assert.True(readings.Average(r => Cents(r.Midi, Pitch(r.T))) < 15);
        Assert.True(readings.Max(r => r.Midi) - readings.Min(r => r.Midi) > 0.7, "the swing is seen");
    }

    [Fact]
    public void A_slide_is_followed_note_by_note()
    {
        // C4 up to G4 over a second.
        double Pitch(double t) => 60 + 7 * Math.Clamp(t, 0, 1);
        var readings = Track(Tone(1, Pitch));

        Assert.All(readings, r => Assert.True(r.Voiced));
        Assert.True(readings.Average(r => Cents(r.Midi, Pitch(r.T))) < 15);
        Assert.True(readings.Zip(readings.Skip(1), (a, b) => b.Midi - a.Midi).All(d => d > -0.1), "it only climbs");
    }

    [Fact]
    public void A_stream_pushed_in_odd_chunks_reads_the_same_as_in_one_go()
    {
        var tone = Tone(0.5, t => 55 + 5 * t);
        var whole = Track(tone);

        var tracker = new PitchTracker(Rate);
        var chunked = new List<PitchReading>();
        for (var i = 0; i < tone.Length; i += 333)
        {
            tracker.Push(tone.AsSpan(i, Math.Min(333, tone.Length - i)), chunked.Add);
        }

        Assert.Equal(whole.Select(r => (r.T, r.Midi)), chunked.Select(r => (r.T, r.Midi)));
        // Readings come every 10 ms, stamped with the middle of their window.
        Assert.Equal(0.01, whole[1].T - whole[0].T, 3);
        Assert.Equal(tracker.Detector.WindowSize / 2.0 / Rate, whole[0].T, 6);
    }

    [Theory]
    [InlineData(16000)]
    [InlineData(48000)]
    public void Other_sample_rates_read_the_same_pitch(int rate)
    {
        var reading = new PitchDetector(rate).Read(Tone(0.2, _ => 64, rate: rate));

        Assert.True(Cents(reading.Midi, 64) < 5);
    }

    [Fact]
    public void Pitch_and_frequency_convert_both_ways()
    {
        Assert.Equal(440, PitchDetector.HzOf(69), 9);
        Assert.Equal(60, PitchDetector.MidiOf(261.6256), 3);
        Assert.Equal(55.5, PitchDetector.MidiOf(PitchDetector.HzOf(55.5)), 9);
    }
}
