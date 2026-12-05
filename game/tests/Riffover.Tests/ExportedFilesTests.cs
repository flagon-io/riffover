using System.Text.RegularExpressions;

namespace Riffover.Tests;

/// <summary>
/// Files the game reads as raw text at runtime (FileAccess.GetFileAsString on res:// paths) must ship as files.
/// Godot imports an SVG as a texture and exports only that, so reading the SVG in a build gets an empty string
/// (build 3's title had no wordmark). Each one needs importer="keep" in its .import file.
/// </summary>
public class ExportedFilesTests
{
    private static string GameDir()
    {
        for (var dir = new DirectoryInfo(AppContext.BaseDirectory); dir != null; dir = dir.Parent)
        {
            if (File.Exists(Path.Combine(dir.FullName, "game", "project.godot"))) return Path.Combine(dir.FullName, "game");
        }

        throw new InvalidOperationException("game/project.godot not found above the test output folder.");
    }

    [Fact]
    public void Svgs_read_as_text_are_kept_as_files()
    {
        var game = GameDir();
        var read = Directory.EnumerateFiles(Path.Combine(game, "src"), "*.cs", SearchOption.AllDirectories)
            .SelectMany(f => Regex.Matches(File.ReadAllText(f), "SvgTexture\\(\"res://([^\"]+)\"").Select(m => m.Groups[1].Value))
            .Distinct()
            .ToList();
        Assert.NotEmpty(read);
        foreach (var path in read)
        {
            var import = Path.Combine(game, path + ".import");
            Assert.True(File.Exists(import), $"{path} has no .import file");
            Assert.Contains("importer=\"keep\"", File.ReadAllText(import));
        }
    }
}
