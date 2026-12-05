using System.Text.Json;
using Riffover.Charts;

namespace Riffover.Tests;

/// <summary>Difficulty ids: open-ended text keys, Expert+ included, the same in charts, scores and settings.</summary>
public class DifficultyTests
{
    [Theory]
    [InlineData(Difficulty.Easy, "easy")]
    [InlineData(Difficulty.Expert, "expert")]
    [InlineData(Difficulty.ExpertPlus, "expert_plus")]
    public void Ids_are_snake_case_text(Difficulty difficulty, string id)
    {
        Assert.Equal(id, Chart.Key(difficulty));
        Assert.True(Chart.TryParseDifficulty(id, out var back));
        Assert.Equal(difficulty, back);
    }

    [Theory]
    [InlineData("Expert+")]
    [InlineData("expertplus")]
    [InlineData("EXPERT_PLUS")]
    [InlineData("expert-plus")]
    public void Expert_plus_reads_however_it_is_written(string id)
    {
        Assert.True(Chart.TryParseDifficulty(id, out var d));
        Assert.Equal(Difficulty.ExpertPlus, d);
    }

    [Theory]
    [InlineData("legendary")]
    [InlineData("4")]
    [InlineData("")]
    public void Unknown_ids_are_not_difficulties(string id) => Assert.False(Chart.TryParseDifficulty(id, out _));

    [Fact]
    public void Json_keys_and_values_use_the_ids()
    {
        var options = new JsonSerializerOptions { Converters = { new DifficultyJsonConverter() } };
        var json = JsonSerializer.Serialize(new Dictionary<Difficulty, Difficulty> { [Difficulty.ExpertPlus] = Difficulty.Hard }, options);
        Assert.Equal("{\"expert_plus\":\"hard\"}", json);
        Assert.Equal(Difficulty.ExpertPlus, JsonSerializer.Deserialize<Dictionary<Difficulty, Difficulty>>(json, options)!.Keys.Single());
    }

    [Fact]
    public void A_part_lists_exactly_the_difficulties_it_has()
    {
        var note = new List<Note> { new() { T = 1 } };
        var chart = new Chart { Parts = { ["drums"] = new() { ["hard"] = note, ["expert_plus"] = note, ["expert"] = note }, ["guitar"] = new() { ["easy"] = note } } };
        Assert.Equal(new[] { Difficulty.Hard, Difficulty.Expert, Difficulty.ExpertPlus }, chart.Difficulties(Instrument.Drums));
        Assert.Equal(new[] { Difficulty.Easy }, chart.Difficulties(Instrument.Guitar));
        Assert.Equal(new[] { 0, 0, 1, 1, 1 }, chart.NoteCounts(Instrument.Drums));
        Assert.Same(note[0], Assert.Single(chart.NotesFor(Instrument.Guitar, Difficulty.ExpertPlus))); // plays the nearest it has
    }
}
