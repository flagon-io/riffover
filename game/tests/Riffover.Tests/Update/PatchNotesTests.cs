using System;
using System.IO;
using System.Linq;
using System.Text.Json;
using Riffover.Update;
using Xunit;

namespace Riffover.Tests.Update;

public class PatchNotesTests
{
    [Fact]
    public void The_notes_we_ship_are_complete_and_fit_the_screen()
    {
        var notes = PatchNotes.Read(File.ReadAllText(Path.Combine(AppContext.BaseDirectory, "patch_notes.json")), 0, "");
        Assert.NotEmpty(notes);
        Assert.All(notes.Skip(1), n => Assert.True(n.Build > 0 && n.ShortDate.Length > 0, $"\"{n.Title}\" needs its build and date: only the top entry may wait for them"));
        Assert.Equal(notes.Skip(1).OrderByDescending(n => n.Build), notes.Skip(1));
        Assert.Equal(notes.Count, notes.Select(n => n.Build).Distinct().Count());
        Assert.All(notes, n =>
        {
            Assert.NotEmpty(n.Title);
            Assert.NotEmpty(n.Summary);
            Assert.InRange(n.Groups.Count, 1, 9); // with UPDATE, EARLIER BUILDS and DONE, the twelve rows the page shows
            Assert.All(n.Groups, g =>
            {
                Assert.InRange(g.Area.Length, 1, 24);
                Assert.InRange(g.Items.Count, 1, PatchNotes.MaxItems);
                Assert.True(g.Items.Sum(i => i.Length) <= PatchNotes.MaxChars, $"{n.Title} / {g.Area} is too long for the page: split it");
            });
        });
    }

    [Fact]
    public void The_top_entry_takes_the_number_of_the_build_that_carries_it()
    {
        const string json = """[{"title":"New"},{"build":28,"date":"2026-12-25","title":"Old"}]""";
        var published = PatchNotes.Read(json, 31, "2026-12-30T10:00:00Z");
        Assert.Equal(new[] { 31, 28 }, published.Select(n => n.Build));
        Assert.Equal("DEC 30", published[0].ShortDate);
        Assert.Equal(new[] { 0, 28 }, PatchNotes.Read(json, 0, "").Select(n => n.Build));
    }

    [Fact]
    public void A_newer_build_brings_only_what_this_one_lacks()
    {
        var m = JsonSerializer.Deserialize<UpdateManifest>(
            """{"build":33,"whatsNew":[{"build":33,"title":"C"},{"build":31,"title":"B","groups":[{"area":"X","items":["y"]}]},{"build":28,"title":"A"}]}""")!;
        Assert.Equal(new[] { 33, 31 }, PatchNotes.Coming(m, 28).Select(n => n.Build));
    }

    [Theory]
    [InlineData("""{"build":33,"notes":"Faster."}""", 1)]
    [InlineData("""{"build":33,"notes":null,"whatsNew":null}""", 0)]
    [InlineData("""{"build":33,"notes":"Faster.","whatsNew":[null,{"build":30,"title":null,"groups":[null,{"area":null,"items":null}]}]}""", 1)]
    public void A_manifest_with_gaps_still_says_what_it_can(string json, int groups)
    {
        var coming = PatchNotes.Coming(JsonSerializer.Deserialize<UpdateManifest>(json)!, 28);
        Assert.Equal(33, coming[0].Build);
        Assert.Equal(groups, coming[0].Groups.Count);
    }
}
