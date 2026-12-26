using Riffover.Game;
using Riffover.Stage;
using Xunit;

namespace Riffover.Tests;

public class GraphicsTests
{
    [Fact]
    public void DefaultsToAuto() => Assert.Equal(GraphicsPreset.Auto, new GraphicsConfig().Preset);

    [Fact]
    public void PresetsScaleTheCrowd()
    {
        Assert.Equal(CrowdTier.Low, GraphicsConfig.For(GraphicsPreset.Low).Crowd);
        Assert.False(GraphicsConfig.For(GraphicsPreset.Low).CrowdOutlines);
        Assert.False(GraphicsConfig.For(GraphicsPreset.Low).Beams);
        Assert.Equal(CrowdTier.Medium, GraphicsConfig.For(GraphicsPreset.Medium).Crowd);
        Assert.True(GraphicsConfig.For(GraphicsPreset.Medium).CrowdOutlines);
        Assert.Equal(CrowdTier.High, GraphicsConfig.For(GraphicsPreset.High).Crowd);
        Assert.True(GraphicsConfig.For(GraphicsPreset.High).LedDetail);
    }

    [Fact]
    public void ChangingASettingMakesItCustomAndPresetsKeepDisplaySettings()
    {
        var g = new GraphicsConfig { FpsCap = 30, VSync = false }.WithPreset(GraphicsPreset.High);
        Assert.Equal(30, g.FpsCap);
        Assert.False(g.VSync);
        var custom = (g with { Glow = false }).Changed();
        Assert.Equal(GraphicsPreset.Custom, custom.Preset);
        // Back to exactly a preset's settings: it reads as that preset again.
        Assert.Equal(GraphicsPreset.High, (custom with { Glow = true }).Changed().Preset);
        // Display settings never make it custom (they aren't quality settings).
        Assert.Equal(GraphicsPreset.High, (g with { FpsCap = 60 }).Changed().Preset);
    }

    [Theory]
    [InlineData(60, 59)]
    [InlineData(120, 116)]
    [InlineData(144, 138)]
    [InlineData(165, 157)]
    [InlineData(240, 224)]
    [InlineData(0, 59)] // unknown: as 60 Hz
    public void Variable_refresh_caps_just_under_the_screen(double hz, int cap) => Assert.Equal(cap, GraphicsConfig.VrrCap(hz));

    [Fact]
    public void Presets_keep_variable_refresh()
    {
        var g = new GraphicsConfig { VSync = true, Vrr = true }.WithPreset(GraphicsPreset.Low);
        Assert.True(g.Vrr);
        Assert.Equal(GraphicsPreset.Low, (g with { Vrr = false }).Changed().Preset); // a display setting, never CUSTOM
    }

    [Fact]
    public void SanitizeRepairsHandEditedValues()
    {
        var g = new GraphicsConfig { RenderScale = 63, FpsCap = 75, Resolution = "1x1" }.Sanitized();
        Assert.Equal(67, g.RenderScale);
        Assert.Equal(0, g.FpsCap);
        Assert.Equal("", g.Resolution);
    }

    [Theory]
    [InlineData(5.0, GraphicsPreset.High)]
    [InlineData(10.0, GraphicsPreset.Medium)]
    [InlineData(16.0, GraphicsPreset.Low)]
    public void AutoPicksFromMeasuredFrames(double gpuMs, GraphicsPreset expected)
    {
        var auto = new AutoGraphics();
        GraphicsPreset? pick = null;
        for (var i = 0; i < 400 && pick == null; i++)
        {
            pick = auto.Frame(gpuMs, 1 / 60.0);
        }

        Assert.Equal(expected, pick);
        Assert.True(auto.Settled);
    }

    [Fact]
    public void AutoIgnoresWarmupHitches()
    {
        var auto = new AutoGraphics();
        GraphicsPreset? pick = null;
        for (var i = 0; i < 400 && pick == null; i++)
        {
            pick = auto.Frame(i < 60 ? 80 : 6, 1 / 60.0); // shader compiles at first
        }

        Assert.Equal(GraphicsPreset.High, pick);
    }

    [Fact]
    public void AutoStepsDownOnlyAfterALongSlowStretchAndWaitsToBeTaken()
    {
        var auto = new AutoGraphics(GraphicsPreset.High, settled: true);
        for (var i = 0; i < 60 * 4; i++)
        {
            Assert.Null(auto.Frame(20, 1 / 60.0)); // a few slow seconds: nothing yet
        }

        Assert.Null(auto.Pending);
        for (var i = 0; i < 60 * 6; i++)
        {
            auto.Frame(20, 1 / 60.0);
        }

        Assert.Equal(GraphicsPreset.Medium, auto.Pending);
        Assert.Equal(GraphicsPreset.High, auto.Current); // not applied until the caller takes it (between songs)
        Assert.Equal(GraphicsPreset.Medium, auto.TakePending());
        Assert.Equal(GraphicsPreset.Medium, auto.Current);
    }

    [Fact]
    public void AutoNeverStepsUpOnceSettled()
    {
        var auto = new AutoGraphics(GraphicsPreset.Low, settled: true);
        for (var i = 0; i < 60 * 30; i++)
        {
            Assert.Null(auto.Frame(2, 1 / 60.0));
        }

        Assert.Null(auto.Pending);
    }

    [Fact]
    public void Presets_keep_the_screen_and_a_bad_monitor_is_repaired()
    {
        var g = new GraphicsConfig { WindowMode = WindowMode.Fullscreen, Monitor = 2 }.WithPreset(GraphicsPreset.Low);
        Assert.Equal((WindowMode.Fullscreen, 2), (g.WindowMode, g.Monitor));
        Assert.Equal((WindowMode.Windowed, 0), (new GraphicsConfig { WindowMode = (WindowMode)9, Monitor = -3 }.Sanitized() is var r ? (r.WindowMode, r.Monitor) : default));
    }

    [Theory]
    [InlineData(2, 1, 3, 1)] // dragged to monitor 1: stays there
    [InlineData(2, 2, 3, 2)]
    [InlineData(0, 2, 3, 0)] // never chose one
    [InlineData(3, 1, 2, 3)] // the chosen one is unplugged: kept for when it's back
    public void A_dragged_window_keeps_its_monitor(int chosen, int on, int count, int kept) => Assert.Equal(kept, GraphicsConfig.MonitorAfterMove(chosen, on, count));
}
