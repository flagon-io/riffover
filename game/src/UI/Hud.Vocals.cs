using System;
using System.Collections.Generic;
using Godot;
using Riffover.Game;
using Riffover.Game.Vocals;

namespace Riffover.UI;

/// <summary>
/// The vocal track, across the top of the stage: notes as bars at their pitch scrolling right to
/// left to the "now" line, the singer's pitch as a cursor with a short trail, the live meter of the
/// line being sung at the right, and the lyric line under it with sung syllables lit (the next
/// line fainter below). It draws <see cref="HudModel.Vocals"/> (<see cref="VocalTrack"/> lays it out).
/// </summary>
public partial class Hud
{
    private const float VocalSideMargin = 300;
    private const float VocalTop = 16;
    private const float VocalHeight = 150;
    private const float VocalNoteThick = 12;

    private Control _vocals = null!;
    private Drawn _vocalStrip = null!;
    private RichTextLabel _vocalLine = null!;
    private Label _vocalNext = null!;
    private readonly List<(double T, float Y, float OnPitch)> _vocalTrail = new();

    private static readonly Color VocalHit = new("3ddc84");
    private static readonly Color VocalNear = new("ffd23f");
    private static readonly Color VocalOff = new("ff2e88");

    private void BuildVocals(Control root)
    {
        _vocals = Group(root);
        _vocals.Visible = false;
        _vocalStrip = Paint(Vector2.Zero, DrawVocalStrip);
        _vocalStrip.SetAnchorsPreset(Control.LayoutPreset.TopWide);
        _vocalStrip.OffsetLeft = VocalSideMargin;
        _vocalStrip.OffsetRight = -VocalSideMargin;
        _vocalStrip.OffsetTop = VocalTop;
        _vocalStrip.OffsetBottom = VocalTop + VocalHeight;
        _vocals.AddChild(_vocalStrip);

        _vocalLine = new RichTextLabel
        {
            BbcodeEnabled = true,
            FitContent = true,
            ScrollActive = false,
            AutowrapMode = TextServer.AutowrapMode.Off,
            MouseFilter = Control.MouseFilterEnum.Ignore,
            HorizontalAlignment = HorizontalAlignment.Center,
        };
        _vocalLine.AddThemeFontOverride("normal_font", Brand.SansBold);
        _vocalLine.AddThemeFontSizeOverride("normal_font_size", 28);
        _vocalLine.AddThemeColorOverride("font_shadow_color", new Color(0, 0, 0, 0.8f));
        _vocalLine.AddThemeConstantOverride("shadow_offset_y", 2);
        _vocalLine.SetAnchorsPreset(Control.LayoutPreset.TopWide);
        _vocalLine.OffsetLeft = VocalSideMargin;
        _vocalLine.OffsetRight = -VocalSideMargin;
        _vocalLine.OffsetTop = VocalTop + VocalHeight + 8;
        _vocals.AddChild(_vocalLine);

        _vocalNext = Brand.Text("", Brand.Sans, 18, Brand.Dim, HorizontalAlignment.Center);
        Brand.Shadow(_vocalNext, 6);
        _vocalNext.SetAnchorsPreset(Control.LayoutPreset.TopWide);
        _vocalNext.OffsetLeft = VocalSideMargin;
        _vocalNext.OffsetRight = -VocalSideMargin;
        _vocalNext.OffsetTop = VocalTop + VocalHeight + 48;
        _vocals.AddChild(_vocalNext);
    }

    private void ApplyVocals()
    {
        var v = _m.Vocals;
        _vocals.Visible = v != null && _m.Screen is Screen.Playing or Screen.Paused;
        if (v == null)
        {
            _vocalTrail.Clear();
            return;
        }

        // The trail: where the cursor has been, drifting left with the notes.
        var now = _m.SongTime;
        if (_vocalTrail.Count > 0 && _vocalTrail[^1].T > now)
        {
            _vocalTrail.Clear(); // a seek or a restart
        }

        if (v.CursorY is { } y && (_vocalTrail.Count == 0 || now - _vocalTrail[^1].T > 0.008))
        {
            _vocalTrail.Add((now, (float)y, (float)(v.CursorOnPitch ?? 0.5)));
        }

        _vocalTrail.RemoveAll(p => now - p.T > VocalTrack.Behind);

        var sb = new System.Text.StringBuilder();
        foreach (var s in v.Line)
        {
            var color = s.State switch
            {
                VocalSyllableState.Sung => "#ffb627",
                VocalSyllableState.Singing => "#ffffff",
                _ => "#ffffff8c",
            };
            sb.Append("[color=").Append(color).Append(']').Append(EscapeBbcode(s.Text)).Append("[/color]");
            if (!s.JoinsNext)
            {
                sb.Append(' ');
            }
        }

        // A long line shrinks to fit the strip's width (28 down to 18 pt) rather than run under the score.
        var plain = string.Join(" ", v.Line.ConvertAll(s => s.Text));
        var room = _vocalStrip.Size.X - 16;
        var size = 28;
        while (size > 18 && Brand.SansBold.GetStringSize(plain, HorizontalAlignment.Left, -1, size).X > room)
        {
            size -= 2;
        }

        _vocalLine.AddThemeFontSizeOverride("normal_font_size", size);
        _vocalLine.Text = "[center]" + sb.ToString().TrimEnd() + "[/center]";
        _vocalNext.Text = v.NextLine;
        _vocalStrip.QueueRedraw();
    }

    private static string EscapeBbcode(string text) => text.Replace("[", "[lb]");

    private void DrawVocalStrip(Drawn d)
    {
        if (_m.Vocals is not { } v)
        {
            return;
        }

        var w = d.Size.X;
        var h = d.Size.Y;
        const float pad = 14;
        float X(double x) => (float)(x * w);
        float Y(double y) => (float)(h - pad - y * (h - 2 * pad));

        d.DrawRect(new Rect2(0, 0, w, h), new Color(0.03f, 0.02f, 0.05f, 0.72f));
        d.DrawRect(new Rect2(0, 0, w, h), new Color(1, 1, 1, 0.08f), false, 1);

        // A faint line every semitone, stronger on each C.
        for (var p = (int)Math.Ceiling(v.Low); p <= v.High; p++)
        {
            var y = Y((p - v.Low) / (v.High - v.Low));
            d.DrawLine(new Vector2(0, y), new Vector2(w, y), new Color(1, 1, 1, p % 12 == 0 ? 0.08f : 0.025f), 1);
        }

        foreach (var end in v.PhraseEnds)
        {
            d.DrawLine(new Vector2(X(end), 6), new Vector2(X(end), h - 6), new Color(1, 1, 1, 0.12f), 1);
        }

        var nowX = X(v.NowX);
        foreach (var n in v.Notes)
        {
            var x0 = Math.Max(0, X(n.X0));
            var x1 = Math.Min(w, X(n.X1));
            if (x1 <= x0)
            {
                continue;
            }

            var past = n.X1 < v.NowX;
            var baseColor = n.Mark == NoteMark.Hit ? VocalHit : past ? new Color(1, 1, 1, 0.22f) : new Color(1, 1, 1, 0.85f);
            if (n.Spoken)
            {
                // Spoken: an outlined pill across the middle, scored on being heard.
                var r = new Rect2(x0, Y(0.5) - VocalNoteThick, x1 - x0, VocalNoteThick * 2);
                d.DrawRect(r, new Color(baseColor, 0.15f));
                d.DrawRect(r, baseColor, false, 2);
                continue;
            }

            var y0 = Y(n.FromY);
            var y1 = Y(n.Y);
            var half = VocalNoteThick / 2;
            var body = new[] { new Vector2(x0, y0 - half), new Vector2(x1, y1 - half), new Vector2(x1, y1 + half), new Vector2(x0, y0 + half) };
            d.DrawColoredPolygon(body, n.Slide ? new Color(baseColor, baseColor.A * 0.6f) : baseColor);

            // Sung so far: green from the note's start, as far as it's been earned.
            if (n.Fill > 0 && n.Mark != NoteMark.Hit)
            {
                var fx = x0 + (float)Math.Min(1, n.Fill) * (x1 - x0);
                var fy = y0 + (y1 - y0) * ((fx - x0) / Math.Max(1, x1 - x0));
                d.DrawColoredPolygon(new[] { new Vector2(x0, y0 - half), new Vector2(fx, fy - half), new Vector2(fx, fy + half), new Vector2(x0, y0 + half) }, VocalHit);
            }
        }

        // Now: the line notes are sung at.
        d.DrawLine(new Vector2(nowX, 4), new Vector2(nowX, h - 4), new Color(Brand.Amber, 0.9f), 2);

        // The trail and the cursor.
        var span = VocalTrack.Ahead + VocalTrack.Behind;
        for (var i = 1; i < _vocalTrail.Count; i++)
        {
            var a = _vocalTrail[i - 1];
            var b = _vocalTrail[i];
            if (b.T - a.T > 0.1)
            {
                continue; // a breath: don't join across it
            }

            var ax = nowX - (float)((_m.SongTime - a.T) / span * w);
            var bx = nowX - (float)((_m.SongTime - b.T) / span * w);
            var fade = 1 - (float)((_m.SongTime - b.T) / VocalTrack.Behind);
            d.DrawLine(new Vector2(ax, Y(a.Y)), new Vector2(bx, Y(b.Y)), new Color(PitchColor(b.OnPitch), 0.7f * fade), 3, true);
        }

        if (v.CursorY is { } cy)
        {
            var c = PitchColor((float)(v.CursorOnPitch ?? 0.5));
            d.DrawCircle(new Vector2(nowX, Y(cy)), 11, new Color(c, 0.25f));
            d.DrawCircle(new Vector2(nowX, Y(cy)), 7, c);
        }

        // The line's live meter: a bar up the right edge.
        if (v.PhraseFill is { } fill)
        {
            var bar = new Rect2(w - 10, 8, 4, h - 16);
            d.DrawRect(bar, new Color(1, 1, 1, 0.1f));
            var filled = (float)Math.Clamp(fill, 0, 1) * bar.Size.Y;
            d.DrawRect(new Rect2(bar.Position.X, bar.End.Y - filled, bar.Size.X, filled), fill >= VocalJudge.KeepsStreak ? VocalHit : Brand.Amber);
        }
    }

    /// <summary>The cursor's color for how close to the note it is: green on it, amber near, pink off.</summary>
    private static Color PitchColor(float onPitch) => onPitch >= 0.999f ? VocalHit : onPitch > 0 ? VocalNear.Lerp(VocalHit, onPitch) : VocalOff;
}
