using System;

namespace Riffover.Game;

/// <summary>
/// A question asked before something that can't be undone (deleting a song, a version, a list; taking a chart off
/// Explore; throwing away unsaved work): a title, a line or two on what goes and what stays, and two buttons, CANCEL and
/// the action. CANCEL is selected first and comes first (on the left), so a double press, or a press meant for the menu
/// underneath, never does it. Main shows it as a dialog over the screen (Main.Confirm.cs, Hud.Confirm.cs). No Godot here:
/// unit tested.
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
