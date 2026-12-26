using System;

namespace Riffover.Game;

/// <summary>
/// A question in a dialog over the screen. Mostly asked before something that can't be undone (deleting a song, a version, a list; taking a chart off
/// Explore; throwing away unsaved work): a title, a line or two on what goes and what stays, and two buttons, CANCEL and
/// the action. CANCEL is selected first and comes first (on the left), so a double press, or a press meant for the menu
/// underneath, never does it. <see cref="Typing"/> makes one that asks for a line of text instead (a room code, a
/// username): a field to type in, the action selected first so Enter sends it, and a line under the field for what was
/// wrong with it. Main shows it as a dialog over the screen (Main.Confirm.cs, Hud.Confirm.cs). No Godot here: unit tested.
/// </summary>
public sealed class ConfirmQuestion
{
    public ConfirmQuestion(string title, string body, string action, string note = "", string eyebrow = "Are you sure?")
    {
        Title = title;
        Body = body;
        Action = action;
        Note = note;
        Eyebrow = eyebrow;
    }

    /// <summary>
    /// A dialog that asks for a line of text: up to <paramref name="maxLength"/> characters, each one passed through
    /// <paramref name="accept"/> (which may change it, or refuse it with null). <paramref name="isNote"/>: see <see cref="IsNote"/>. Not a warning, so not in danger red.
    /// </summary>
    public static ConfirmQuestion Typing(string title, string body, string action, string placeholder, int maxLength, Func<char, char?> accept, string eyebrow, bool isNote = false)
    {
        var q = new ConfirmQuestion(title, body, action, "", eyebrow)
        {
            IsTyping = true,
            IsNote = isNote,
            Danger = false,
            Placeholder = placeholder,
            MaxLength = maxLength,
            _accept = accept,
        };
        q.OnAction = true;
        return q;
    }

    private Func<char, char?> _accept = c => c;

    /// <summary>A warning, in danger red (the start); false for a question that isn't one (an invite, asking for text).</summary>
    public bool Danger { get; init; } = true;

    /// <summary>It asks for text (<see cref="Typing"/>).</summary>
    public bool IsTyping { get; private init; }

    /// <summary>The text is a note in the player's own words: a tall field, any characters, and it may be left empty.</summary>
    public bool IsNote { get; private init; }

    /// <summary>What's been typed.</summary>
    public string Text { get; private set; } = "";

    /// <summary>Shown in the empty field: "K7Q-2MX".</summary>
    public string Placeholder { get; private init; } = "";

    public int MaxLength { get; private init; }

    /// <summary>What was wrong with what was sent ("No player by that name."), cleared by typing; or "".</summary>
    public string Error { get; set; } = "";

    /// <summary>Sent and waiting for an answer: typing and sending again wait.</summary>
    public bool Busy { get; set; }

    /// <summary>Types one character. True when it went in.</summary>
    public bool Type(char c)
    {
        if (!IsTyping || Busy || Text.Length >= MaxLength || _accept(c) is not { } ok)
        {
            return false;
        }

        Text += ok;
        Error = "";
        return true;
    }

    /// <summary>Pastes text, keeping what <see cref="Type"/> would. True when anything went in.</summary>
    public bool Paste(string text)
    {
        var any = false;
        foreach (var c in text.Trim())
        {
            any |= Type(c);
        }

        return any;
    }

    /// <summary>Deletes the last character. True when there was one.</summary>
    public bool Erase()
    {
        if (!IsTyping || Busy || Text.Length == 0)
        {
            return false;
        }

        Text = Typed.Erase(Text);
        Error = "";
        return true;
    }

    /// <summary>"DELETE “UNHOLY”?"</summary>
    public string Title { get; }

    /// <summary>What happens and what's kept: "All 4 versions of its chart go from this PC (2.1 MB). Your scores stay."</summary>
    public string Body { get; }

    /// <summary>The action's button ("DELETE", "TAKE IT DOWN", "DISCARD").</summary>
    public string Action { get; }

    /// <summary>A last line set apart ("This can't be undone."), or "".</summary>
    public string Note { get; }

    /// <summary>The small line over the title.</summary>
    public string Eyebrow { get; }

    /// <summary>The action's button is selected; false (the start) means CANCEL is.</summary>
    public bool OnAction { get; private set; }

    /// <summary>
    /// Moves the selection: -1 toward CANCEL (left), +1 toward the action (right), 0 to the other one (a strum, ↑ ↓, Tab).
    /// True when the selection changed.
    /// </summary>
    public bool Move(int dir)
    {
        var to = dir switch
        {
            < 0 => false,
            > 0 => true,
            _ => !OnAction,
        };
        if (to == OnAction)
        {
            return false;
        }

        OnAction = to;
        return true;
    }

    /// <summary>Selects a button directly (the mouse pointing at it). True when the selection changed.</summary>
    public bool Select(bool action) => Move(action ? 1 : -1);

    /// <summary>Uppercases and shortens a name for a title: "“A VERY LONG SONG NAME T…”".</summary>
    public static string Quote(string name, int max = 34)
    {
        var n = name.Trim().ToUpperInvariant();
        if (n.Length > max)
        {
            n = n[..Math.Max(1, max - 1)].TrimEnd() + "…";
        }

        return $"“{n}”";
    }
}
