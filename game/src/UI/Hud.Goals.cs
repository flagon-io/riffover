using System.Collections.Generic;
using System.Linq;
using Godot;

namespace Riffover.UI;

/// <summary>A song's four goals (<see cref="Riffover.Game.SongGoals"/>): under the difficulties on part select, and over WHAT'S NEXT on one player's results.</summary>
public partial class Hud
{
    private const float GoalsWidth = 456;

    private Control _resGoals = null!;
    private Label _resGoalsLine = null!;
    private Drawn _resGoalMarks = null!;

    private static string GoalsMet(IReadOnlyList<GoalHud> goals) => $"{goals.Count(g => g.Met)} OF {goals.Count}";

    private void BuildResultGoals()
    {
        var col = Col(4);
        _resGoals = col;
        _resGoalsLine = Brand.Eyebrow("Goals");
        col.AddChild(_resGoalsLine);
        col.AddChild(Hairline(GoalsWidth, 0.14f));
        col.AddChild(Gap(4));
        _resGoalMarks = Paint(new Vector2(GoalsWidth, 64), d => DrawGoals(d, _shownResults?.Goals ?? new List<GoalHud>(), 2));
        col.AddChild(_resGoalMarks);
        Place(_results, col, Control.LayoutPreset.TopLeft, new Vector2(1280 - Margin - GoalsWidth, 52));
    }

    private void ApplyResultGoals()
    {
        var goals = _m.Results?.Goals;
        _resGoals.Visible = goals is { Count: > 0 } && _m.TourResult == null && _m.ResultSeats.Count == 0;
        if (_resGoals.Visible)
        {
            _resGoalsLine.Text = $"SONG GOALS  ·  {GoalsMet(goals!)}";
            _resGoalMarks.QueueRedraw();
        }
    }

    /// <summary>Goals in columns: a ticked box and bright words when met, an empty box when not. One this run met lands with a flash.</summary>
    private void DrawGoals(Drawn d, IReadOnlyList<GoalHud> goals, int columns)
    {
        var width = d.Size.X / columns;
        for (var i = 0; i < goals.Count; i++)
        {
            var g = goals[i];
            var at = new Vector2(i % columns * width, i / columns * 32 + 3);
            var land = g.New ? Mathf.Clamp((float)(_clock - _resultsAt - 1.0 - i * 0.15) / 0.25f, 0, 1) : 1; // after the score has counted up
            var met = g.Met && land > 0;
            var color = g.New ? Brand.AmberHot : Brand.Amber;
            var box = new Rect2(at, new Vector2(20, 20));
            if (met)
            {
                d.DrawRect(box.Grow((1 - land) * 7), new Color(color, land));
                d.DrawPolyline(new[] { at + new Vector2(4.5f, 10.5f), at + new Vector2(8.5f, 14.5f), at + new Vector2(15.5f, 6) }, Brand.Ink, 2.6f, true);
            }
            else
            {
                d.DrawRect(box.Grow(-1), new Color(1, 1, 1, 0.3f), false, 1.5f);
            }

            var font = Brand.SansBold;
            d.DrawString(font, at + new Vector2(30, 16), g.Text, HorizontalAlignment.Left, -1, 16, met ? Colors.White : Brand.Dim);
            if (met && g.New)
            {
                var x = font.GetStringSize(g.Text, HorizontalAlignment.Left, -1, 16).X;
                d.DrawString(Brand.Tracked, at + new Vector2(30 + x + 10, 15), "NEW", HorizontalAlignment.Left, -1, 13, new Color(Brand.AmberHot, land));
            }
        }
    }
}
