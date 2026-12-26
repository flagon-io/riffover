using System.Collections.Generic;
using Godot;

namespace Riffover.UI;

/// <summary>The controller test: which of the five frets (or drum lanes) and the strum have been heard, and which are down right now.</summary>
public sealed record PadLights(bool[] Seen, bool[] Held, bool Drums);

/// <summary>
/// The guided pages: calibration, and the first-time setup. On the left the step: its title, what to do as numbered points
/// to read before anything starts, how a run is going (taps heard, how far along), then the choices. On the right what goes
/// with it: the lane with a gem falling to the strike line, or a guitar neck whose frets light up as they're pressed.
/// </summary>
public partial class Hud
{
    private Control _cal = null!;
    private Label _calEyebrow = null!, _calHeader = null!, _calStep = null!, _calTitle = null!, _calLede = null!, _calStatus = null!;
    private VBoxContainer _calPoints = null!;
    private readonly List<(Control Row, Label Text)> _calPointRows = new();
    private Drawn _calDots = null!, _calBar = null!;
    private MenuView _calMenu = null!;
    private Label _calHint = null!;
    private Drawn _calLane = null!, _calPads = null!;

    private const float CalWidth = 640;
    private const float CalLaneHeight = 470;
    private const float CalLineY = 400;
    private const float CalGemSpeed = 560; // px per second
    private const float CalGemHalf = 4; // half the gem bar's height: 7 ms either side of its middle at this speed
    private const float CalFlashSec = 0.12f;
    private const float CalDotGap = 34;

    private static readonly Color CalGreen = new("3ddc84");

    private void BuildCalibrate(Control root)
    {
        _cal = Group(root);
        Backdrop(_cal, 0.86f, 0.82f, 0.62f);
        _calHeader = Header(_cal, "Settings", "CALIBRATE", out var eyebrowRow);
        _calEyebrow = (Label)eyebrowRow.GetChild(0);
        _calStep = Brand.Text("", Brand.Tracked, 15, Brand.Dim);
        eyebrowRow.AddChild(_calStep);

        var col = Col(12);
        _calTitle = Wrap(Brand.Text("", Brand.Display, 44), CalWidth);
        Brand.Shadow(_calTitle, 8);
        col.AddChild(_calTitle);
        _calLede = Wrap(Brand.Text("", Brand.Sans, 19, Brand.Dim), CalWidth);
        col.AddChild(_calLede);

        _calPoints = Col(8);
        _calPoints.AddChild(Gap(2));
        for (var i = 0; i < 3; i++)
        {
            var row = Row(14);
            var number = Brand.Text($"{i + 1}", Brand.Display, 24, Brand.Amber);
            number.CustomMinimumSize = new Vector2(18, 0);
            number.SizeFlagsVertical = Control.SizeFlags.ShrinkBegin;
            row.AddChild(number);
            var text = Wrap(Brand.Text("", Brand.Sans, 19, Brand.Paper), CalWidth - 32);
            text.SizeFlagsVertical = Control.SizeFlags.ShrinkCenter;
            row.AddChild(text);
            _calPoints.AddChild(row);
            _calPointRows.Add((row, text));
        }

        col.AddChild(_calPoints);
        _calStatus = Brand.Text("", Brand.Display, 30, Brand.Amber);
        col.AddChild(_calStatus);

        // A dot per beat that counts, lit as taps arrive: proof it hears you. They follow the taps, never the beat, so
        // there's nothing in the sound step to play along to by eye.
        _calDots = Paint(new Vector2(CalWidth, 30), d =>
        {
            for (var i = 0; i < _m.CalDots; i++)
            {
                var at = new Vector2(12 + i * CalDotGap, 15);
                if (i < _m.CalTaps)
                {
                    var pop = i == _m.CalTaps - 1 ? Mathf.Max(0, 1 - (float)_m.CalTapAge / 0.18f) : 0;
                    d.DrawCircle(at, 9 + 5 * pop, CalGreen);
                }
                else
                {
                    d.DrawArc(at, 8, 0, Mathf.Tau, 24, new Color(1, 1, 1, 0.3f), 2, true);
                }
            }
        });
        col.AddChild(_calDots);
        _calBar = Paint(new Vector2(CalWidth, 6), d =>
        {
            d.DrawRect(new Rect2(0, 0, d.Size.X, 4), new Color(1, 1, 1, 0.1f));
            d.DrawRect(new Rect2(0, 0, d.Size.X * Mathf.Max(0, _m.CalProgress), 4), Brand.Amber);
        });
        col.AddChild(_calBar);

        col.AddChild(Gap(2));
        _calMenu = new MenuView(MenuView.Look.Compact, 600);
        WireMenu(_calMenu);
        col.AddChild(_calMenu);
        _calHint = Wrap(Brand.Text("", Brand.Sans, 17, Brand.Faint), 600);
        col.AddChild(_calHint);
        Place(_cal, col, Control.LayoutPreset.TopLeft, new Vector2(Margin, ContentTop));

        // The gem is a thin bar, fast: the moment it meets the line is unmistakable. A round gem read as "hit" when its
        // edge touched the line, a radius (100 ms at the old speed) before its middle did, so taps came early and the
        // video offset came out negative on screens that are really late.
        _calLane = Paint(new Vector2(200, CalLaneHeight), DrawCalLane);
        Place(_cal, _calLane, Control.LayoutPreset.TopRight, new Vector2(-Margin - 160, ContentTop + 10), growLeft: true);
        _calPads = Paint(new Vector2(420, 300), DrawPads);
        Place(_cal, _calPads, Control.LayoutPreset.TopRight, new Vector2(-Margin, ContentTop + 60), growLeft: true);
        BuildLesson(); // Hud.Lesson.cs
    }

    private void DrawCalLane(Drawn d)
    {
        var w = d.Size.X;
        var gray = new Color(0.62f, 0.62f, 0.68f);
        d.DrawRect(new Rect2(w / 2 - 50, 0, 100, CalLaneHeight), new Color(1, 1, 1, 0.05f));
        var flash = 0f;
        var lit = CalGreen;
        foreach (var (until, watch) in _m.CalGems)
        {
            if (until is <= 0 and > -CalFlashSec)
            {
                flash = Mathf.Max(flash, 1 + until / CalFlashSec);
                lit = watch ? gray : CalGreen;
            }
        }

        d.DrawRect(new Rect2(w / 2 - 70, CalLineY - 2, 140, 4), new Color(1, 1, 1, 0.85f).Lerp(lit, flash));
        if (flash > 0)
        {
            d.DrawRect(new Rect2(w / 2 - 70, CalLineY - 10, 140, 20), new Color(lit, 0.35f * flash));
        }

        foreach (var (until, watch) in _m.CalGems)
        {
            var y = CalLineY - until * CalGemSpeed;
            if (until <= 0 || y < CalGemHalf)
            {
                continue; // past the line (the flash marks it), or still above the lane
            }

            var c = watch ? gray : CalGreen;
            d.DrawRect(new Rect2(w / 2 - 46, y - CalGemHalf - 2, 92, CalGemHalf * 2 + 4), c.Darkened(0.4f));
            d.DrawRect(new Rect2(w / 2 - 44, y - CalGemHalf, 88, CalGemHalf * 2), c);
        }
    }

    /// <summary>The five frets in a row in their colors, and the strum bar under them: an outline until it's heard, filled after, bright while it's down.</summary>
    private void DrawPads(Drawn d)
    {
        if (_m.CalPads is not { } p)
        {
            return;
        }

        var colors = p.Drums ? Stage.StageScene.DrumColors : Stage.StageScene.LaneColors;
        const float size = 64, gap = 22;
        var x = (d.Size.X - (5 * size + 4 * gap)) / 2;
        for (var i = 0; i < 5; i++)
        {
            Light(new Rect2(x + i * (size + gap), 40, size, size), colors[i], p.Seen[i], p.Held[i]);
        }

        if (!p.Drums)
        {
            Light(new Rect2(x + size + gap, 160, 3 * size + 2 * gap, 34), Brand.Paper, p.Seen[5], p.Held[5]);
            d.DrawString(Brand.Tracked, new Vector2(x + size + gap, 224), "STRUM", HorizontalAlignment.Center, 3 * size + 2 * gap, 16, p.Seen[5] ? Brand.Paper : Brand.Faint);
        }

        void Light(Rect2 r, Color c, bool seen, bool held)
        {
            if (held)
            {
                d.DrawRect(r.Grow(7), new Color(c, 0.35f));
            }

            d.DrawRect(r, seen ? held ? c.Lightened(0.35f) : c : new Color(1, 1, 1, 0.05f));
            if (!seen)
            {
                d.DrawRect(r, new Color(c, 0.5f), filled: false, width: 2);
            }
        }
    }

    private void ApplyCalibrate()
    {
        var m = _m;
        _calEyebrow.Text = m.CalEyebrow;
        _calHeader.Text = m.CalHeader;
        _calStep.Text = m.CalStep.Length > 0 ? "·  " + m.CalStep : "";
        _calTitle.Text = m.CalTitle;
        _calLede.Text = m.CalLede;
        _calPoints.Visible = m.CalPoints.Count > 0;
        for (var i = 0; i < _calPointRows.Count; i++)
        {
            _calPointRows[i].Row.Visible = i < m.CalPoints.Count;
            _calPointRows[i].Text.Text = i < m.CalPoints.Count ? m.CalPoints[i] : "";
        }

        _calStatus.Text = m.CalStatus;
        _calStatus.Visible = m.CalStatus.Length > 0;
        _calDots.Visible = m.CalDots > 0;
        _calDots.QueueRedraw();
        _calBar.Visible = m.CalProgress >= 0;
        _calBar.QueueRedraw();
        _calMenu.Visible = !m.CalRunning;
        if (!m.CalRunning)
        {
            _calMenu.Apply(m.Menu, m.MenuIndex);
        }

        _calHint.Visible = !m.CalRunning;
        _calHint.Text = !m.CalRunning && m.MenuIndex >= 0 && m.MenuIndex < m.Menu.Count ? m.Menu[m.MenuIndex].Hint : "";

        _calLane.Visible = m.CalVideo;
        _calLane.QueueRedraw();
        _calPads.Visible = m.CalPads != null;
        _calPads.QueueRedraw();
        ApplyLesson();
    }
}
