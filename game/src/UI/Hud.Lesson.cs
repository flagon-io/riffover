using System;
using System.Collections.Generic;
using System.Linq;
using Godot;

namespace Riffover.UI;

/// <summary>A note in the lesson's picture. Lane 0 on drums is the kick, a bar across.</summary>
public readonly record struct LessonNote(double T, int Lane, double Len, bool Hopo, bool Surge);

/// <summary>What a lesson's page shows being played, over and over: its first bars, and what each lane is pressed with.</summary>
/// <param name="Keys">Under each lane, the key that plays it ("A"), or empty on a guitar or kit, where the color says it.</param>
/// <param name="Strums">Show the strum too: a guitar, or a keyboard that strums.</param>
public sealed record LessonDemo(IReadOnlyList<LessonNote> Notes, double Length, string[] Keys, bool Strums, bool Drums);

/// <summary>
/// The picture beside a lesson of LEARN TO PLAY: its first notes coming down five flat lanes, with the hands shown under
/// the line. A fret lights while it's held, and the strum bar flashes on each strum, so how a hammer-on or a long note is
/// played can be seen before it's tried.
/// </summary>
public partial class Hud
{
    private Drawn _lesson = null!;

    private const float LessonLane = 74, LessonTop = 0, LessonLine = 330, LessonSpeed = 190; // px, px a second
    private const double LessonFretEarly = 0.3; // a fret goes down this long before its note

    private static readonly Color LessonSurge = new("7fe9ff");

    private void BuildLesson()
    {
        _lesson = Paint(new Vector2(LessonLane * 5, 470), DrawLesson);
        Place(_cal, _lesson, Control.LayoutPreset.TopRight, new Vector2(-Margin - 10, ContentTop + 10), growLeft: true);
    }

    private void ApplyLesson()
    {
        _lesson.Visible = _m.CalLesson != null;
        _lesson.QueueRedraw();
    }

    private void DrawLesson(Drawn d)
    {
        if (_m.CalLesson is not { } lesson)
        {
            return;
        }

        var now = (_clock - _screenAt) % lesson.Length;
        var colors = lesson.Drums ? Stage.StageScene.DrumColors : Stage.StageScene.LaneColors;
        var lanes = lesson.Drums ? 4 : 5;
        var left = (d.Size.X - lanes * LessonLane) / 2;
        var width = lanes * LessonLane;
        float X(int lane) => left + (lane + 0.5f) * LessonLane;
        float Y(double t) => LessonLine - (float)(t - now) * LessonSpeed;

        d.DrawRect(new Rect2(left, LessonTop, width, LessonLine + 34), new Color(0.05f, 0.045f, 0.08f, 0.9f));
        for (var i = 0; i <= lanes; i++)
        {
            d.DrawLine(new Vector2(left + i * LessonLane, LessonTop), new Vector2(left + i * LessonLane, LessonLine + 34), new Color(1, 1, 1, 0.08f), 1);
        }

        d.DrawRect(new Rect2(left, LessonLine - 1.5f, width, 3), new Color(1, 1, 1, 0.85f));

        // Each note comes round again after the loop, so draw it this time and the next.
        var strum = 0f;
        var down = new bool[6];
        foreach (var n in lesson.Notes)
        {
            foreach (var t in new[] { n.T, n.T + lesson.Length })
            {
                var end = t + n.Len;
                var kick = lesson.Drums && n.Lane == 0;
                var color = n.Surge ? LessonSurge : colors[Math.Clamp(n.Lane, 0, 4)];
                if (now > t - (lesson.Drums ? 0.04 : LessonFretEarly) * (n.Hopo ? 0.1 : 1) && now < Math.Max(end, t + (lesson.Drums ? 0.12 : lesson.Strums ? 0.34 : 0.2)))
                {
                    down[n.Lane] = true;
                }

                if (!n.Hopo && now >= t && now < t + 0.22)
                {
                    strum = Math.Max(strum, 1 - (float)(now - t) / 0.22f);
                }

                var lane = lesson.Drums ? n.Lane - 1 : n.Lane;
                if (n.Len > 0 && now < end)
                {
                    var from = Math.Min(LessonLine, Y(t));
                    var to = Math.Max(LessonTop, Y(end));
                    if (to < from)
                    {
                        d.DrawRect(new Rect2(X(lane) - 6, to, 12, from - to), new Color(color, 0.75f));
                    }
                }

                var y = Y(t);
                if (now >= t || y < LessonTop + 14)
                {
                    continue; // played (its fret and the strum show it), or still above
                }

                if (kick)
                {
                    d.DrawRect(new Rect2(left + 4, y - 5, width - 8, 10), color);
                    continue;
                }

                Gem(d, new Vector2(X(lane), y), color, n.Hopo);
            }
        }

        // The hands: each fret (or pad) under its lane, then the strum bar or the pedal.
        for (var i = 0; i < lanes; i++)
        {
            var c = colors[lesson.Drums ? i + 1 : i];
            var held = down[lesson.Drums ? i + 1 : i];
            var r = new Rect2(X(i) - 25, LessonLine + 52, 50, 38);
            d.DrawRect(r, held ? c : new Color(c, 0.16f));
            d.DrawRect(r, new Color(c, held ? 1 : 0.55f), filled: false, width: 2);
            if (lesson.Keys.Length > i && lesson.Keys[i].Length > 0)
            {
                d.DrawString(Brand.SansBold, new Vector2(r.Position.X, r.Position.Y + 26), lesson.Keys[i], HorizontalAlignment.Center, r.Size.X, 19, held ? Brand.Ink : Brand.Paper);
            }
        }

        if (!lesson.Strums && !lesson.Drums)
        {
            return;
        }

        var bar = new Rect2(left + width / 2 - 100, LessonLine + 104, 200, 30);
        var lit = lesson.Drums ? down[0] ? 1f : 0f : strum;
        var barColor = lesson.Drums ? colors[0] : Brand.Paper;
        d.DrawRect(bar, new Color(barColor, 0.1f + 0.9f * lit));
        d.DrawRect(bar, new Color(barColor, 0.5f), filled: false, width: 2);
        d.DrawString(Brand.Tracked, new Vector2(bar.Position.X, bar.Position.Y + 20), lesson.Drums ? "KICK" : "STRUM", HorizontalAlignment.Center, bar.Size.X, 16, lit > 0.5f ? Brand.Ink : Brand.Paper);
    }

    /// <summary>The stage's gem from the front: a colored ring round a white cap, all cap for a hammer-on.</summary>
    private static void Gem(Drawn d, Vector2 at, Color color, bool hopo)
    {
        d.DrawSetTransform(at, 0, new Vector2(1, 0.5f));
        d.DrawCircle(new Vector2(0, 8), 29, new Color(0, 0, 0, 0.6f));
        d.DrawCircle(Vector2.Zero, 28, color);
        d.DrawCircle(new Vector2(0, -3), hopo ? 23 : 13, hopo ? Colors.White : new Color(1, 1, 1, 0.9f));
        d.DrawSetTransform(Vector2.Zero);
    }
}
