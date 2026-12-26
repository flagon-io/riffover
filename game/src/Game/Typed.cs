namespace Riffover.Game;

/// <summary>Text being typed in the game's own fields (search, codes, names).</summary>
public static class Typed
{
    /// <summary>The text without its last character. An emoji is two chars: half of one left behind isn't text, and comparing it throws.</summary>
    public static string Erase(string text) =>
        text.Length >= 2 && char.IsSurrogatePair(text[^2], text[^1]) ? text[..^2] : text.Length > 0 ? text[..^1] : text;
}
