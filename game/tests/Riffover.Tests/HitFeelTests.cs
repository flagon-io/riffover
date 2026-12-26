using System.Text.Json;
using Riffover.Charts;
using Riffover.Game;
using Xunit;

namespace Riffover.Tests;

/// <summary>HIT FEEL: its numbers, its share code, and what it does to judging.</summary>
public sealed class HitFeelTests
{
    private static readonly bool[] None = new bool[5];
    private static readonly bool[] Green = { true, false, false, false, false };

    private static Judge Load(HitFeel feel, Leniency leniency = Leniency.Standard, double len = 0)
    {
        var judge = new Judge();
        judge.SetLeniency(leniency, Difficulty.Expert, feel: feel);
        judge.Load(new[] { new Note { T = 1, Lane = 0, Len = len }, new Note { T = 3, Lane = 1 } }, playableFrom: 0);
        return judge;
    }

    [Fact]
    public void Codes_come_back_as_the_same_feel()
    {
        foreach (var (_, feel, _) in HitFeel.Presets)
        {
            Assert.Equal(feel, HitFeel.Parse(feel.Code));
            Assert.Equal(feel, feel.Clean());
        }

        Assert.Equal("FEEL-110-100-180-120", HitFeel.Presets[1].Feel.Code);
        Assert.Equal(HitFeel.Presets[1].Feel, HitFeel.Parse("try this one: feel-110-100-180-120, it's great"));
    }

    [Theory]
    [InlineData(null)]
    [InlineData("")]
    [InlineData("FEEL-1-2-3")]
    [InlineData("FEEL-1-2-3-4444")]
    [InlineData("FEEL--1-2-3-4")]
    public void Anything_else_isnt_a_code(string? text) => Assert.Null(HitFeel.Parse(text));

    [Fact]
    public void Numbers_out_of_range_are_brought_in() =>
        Assert.Equal(new HitFeel { HitMs = 150, StrumMs = 150, ReleaseMs = 300, BounceMs = 200 }, HitFeel.Parse("FEEL-999-999-999-999"));

    [Fact]
    public void The_hit_window_steps_from_the_standard_one_and_back_to_it()
    {
        var f = HitFeel.Standard.StepHit(1, 70);
        Assert.Equal(75, f.HitMs);
        Assert.Equal(65, HitFeel.Standard.StepHit(-1, 70).HitMs);
        for (var i = 0; i < 40; i++)
        {
            f = f.StepHit(-1, 70);
            if (f.HitMs == 0)
            {
                break;
            }
        }

        Assert.True(f.IsStandard);
    }

    [Fact]
    public void The_hit_window_is_the_players()
    {
        var wide = Load(new HitFeel { HitMs = 120 });
        wide.Strum(1.11, Green);
        Assert.Equal(1, wide.Hits);

        var standard = Load(HitFeel.Standard);
        standard.Strum(1.11, Green);
        Assert.Equal(0, standard.Hits);
        Assert.Equal(standard.PerfectWindow, wide.PerfectWindow); // more hits, not easier Perfects
    }

    [Fact]
    public void Late_frets_and_double_strums_follow_the_feel()
    {
        int Late(int strumMs)
        {
            var judge = Load(new HitFeel { StrumMs = strumMs });
            judge.Strum(1, None);
            judge.Update(1.09, 0.09, None);
            judge.FretsChanged(1.09, Green);
            return judge.Hits;
        }

        Assert.Equal(0, Late(70));
        Assert.Equal(1, Late(120));

        int Doubled(int bounceMs)
        {
            var judge = Load(new HitFeel { BounceMs = bounceMs });
            judge.Strum(1, Green);
            judge.Strum(1.12, Green);
            return judge.StrayStrums;
        }

        Assert.Equal(1, Doubled(100));
        Assert.Equal(0, Doubled(150));
    }

    [Fact]
    public void A_run_with_its_own_feel_is_kept_apart_where_it_matters()
    {
        var mods = RunMods.None with { Feel = new HitFeel { StrumMs = 100 } };
        Assert.True(mods.For(Instrument.Guitar).Any);
        Assert.Equal("#feel-0-100-90-100", mods.For(Instrument.Guitar).Key);
        Assert.Equal("YOUR OWN FEEL", mods.Label);
        Assert.False(mods.For(Instrument.Drums).Any); // only the hit window means anything on drums
        Assert.False((mods with { Feel = mods.Feel with { HitMs = 100 } }).For(Instrument.Vocals).Any);
        Assert.True((mods with { Feel = mods.Feel with { HitMs = 100 } }).For(Instrument.Drums).Any);
        Assert.False((RunMods.None with { Feel = new HitFeel() }).Any);
    }

    [Fact]
    public void It_survives_the_settings_file()
    {
        var feel = HitFeel.Presets[3].Feel;
        Assert.Equal(feel, JsonSerializer.Deserialize<HitFeel>(JsonSerializer.Serialize(feel)));
    }
}
