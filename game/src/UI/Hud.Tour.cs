using System;
using System.Collections.Generic;
using Godot;
using Riffover.Game;

namespace Riffover.UI;

/// <summary>The tour's page around its cards.</summary>
/// <param name="Stop">Gigs behind the band (0 to 7), 8 for a finished tour, -1 for none on.</param>
/// <param name="Chances">Misses left; 0 with no tour on.</param>
/// <param name="Progress">How far to the next rank, 0 to 1.</param>
public sealed record TourHud(string Eyebrow, string Title, int Stop, int Chances, string Fans, string Rank, float Progress, string Next, string Boosts);

/// <summary>How a gig's song went, on the results.</summary>
public sealed record TourResultHud(bool Met, string Title, string Goal, string Then);

/// <summary>
/// TOUR: the road across the top (eight stops, the ones behind lit), the band's fans and rank on the right, and three cards
/// under them, the ones the empty setlist uses: gigs, boosts, or the set being played.
/// </summary>
public partial class Hud
{
    private Control _tourPage = null!;
    private Label _tourEyebrow = null!, _tourTitle = null!, _tourFans = null!, _tourRank = null!, _tourNext = null!, _tourChances = null!, _tourBoosts = null!;
    private Drawn _tourRoad = null!, _tourPicks = null!, _tourBar = null!;
    private readonly List<EmptyCard> _tourCards = new();
    private readonly List<(Label Name, VenueSize Size)> _tourStops = new();
    private Control _tourRes = null!;
    private Label _tourResTitle = null!, _tourResGoal = null!, _tourResThen = null!;

    private const float TourWidth = 1280 - Margin * 2, RoadY = 216;

    private void BuildTour(Control root)
    {
        _tourPage = new Control { MouseFilter = Control.MouseFilterEnum.Ignore, Visible = false };
        _tourPage.SetAnchorsPreset(Control.LayoutPreset.FullRect);
        root.AddChild(_tourPage);

        var head = Col(0);
        _tourEyebrow = Brand.Eyebrow("", Brand.Amber);
        head.AddChild(_tourEyebrow);
        _tourTitle = Ellipsis(Brand.Text("", Brand.Display, 64), 720);
        Brand.Shadow(_tourTitle, 8);
        head.AddChild(_tourTitle);
        Place(_tourPage, head, Control.LayoutPreset.TopLeft, new Vector2(Margin, 40));

        _tourPicks = Paint(new Vector2(5 * 34, 34), d =>
        {
            for (var i = 0; i < (_m.Tour?.Chances ?? 0); i++)
            {
                DrawPick(d, new Vector2(17 + i * 34, 17), 13, Brand.Amber);
            }
        });
        var chances = Row(8);
        chances.AddChild(_tourPicks);
        _tourChances = Brand.Text("", Brand.Tracked, 14, Brand.Dim);
        _tourChances.SizeFlagsVertical = Control.SizeFlags.ShrinkCenter;
        chances.AddChild(_tourChances);
        Place(_tourPage, chances, Control.LayoutPreset.TopLeft, new Vector2(Margin - 4, 138));

        // Fans and rank, right-aligned.
        const float side = 500;
        var right = Col(2);
        right.CustomMinimumSize = new Vector2(side, 0);
        _tourRank = Brand.Text("", Brand.Tracked, 15, Brand.Amber, HorizontalAlignment.Right);
        right.AddChild(_tourRank);
        _tourFans = Brand.Text("", Brand.Display, 44, Colors.White, HorizontalAlignment.Right);
        Brand.Shadow(_tourFans, 8);
        right.AddChild(_tourFans);
        _tourBar = Paint(new Vector2(side, 6), d =>
        {
            d.DrawRect(new Rect2(0, 0, d.Size), new Color(1, 1, 1, 0.14f));
            d.DrawRect(new Rect2(0, 0, d.Size.X * Math.Clamp(_m.Tour?.Progress ?? 0, 0, 1), d.Size.Y), Brand.Amber);
        });
        right.AddChild(_tourBar);
        right.AddChild(Gap(4));
        _tourNext = Lines(Brand.Text("", Brand.Sans, 15, Brand.Dim, HorizontalAlignment.Right), side, 2);
        right.AddChild(_tourNext);
        Place(_tourPage, right, Control.LayoutPreset.TopLeft, new Vector2(1280 - Margin - side, 40));

        _tourRoad = Paint(new Vector2(TourWidth, 40), DrawRoad);
        Place(_tourPage, _tourRoad, Control.LayoutPreset.TopLeft, new Vector2(Margin, RoadY - 20));
        foreach (var size in Enum.GetValues<VenueSize>())
        {
            var name = Brand.Text(Tour.SizeName(size), Brand.Tracked, 13, Brand.Faint, HorizontalAlignment.Center);
            name.CustomMinimumSize = new Vector2(200, 0);
            var (first, last) = StopsOf(size);
            Place(_tourPage, name, Control.LayoutPreset.TopLeft, new Vector2(Margin + (StopX(first) + StopX(last)) / 2 - 100, RoadY + 18));
            name.Position = new Vector2(Math.Min(name.Position.X, 1280 - Margin - 200 + (first == Tour.Stops - 1 ? 70 : 0)), name.Position.Y);
            _tourStops.Add((name, size));
        }

        var cards = Row((int)EmptyCardGap);
        for (var i = 0; i < 3; i++)
        {
            cards.AddChild(MakeEmptyCard(i, _tourCards));
        }

        Place(_tourPage, cards, Control.LayoutPreset.TopLeft, new Vector2(Margin, 280));
        _tourBoosts = Ellipsis(Brand.Text("", Brand.Tracked, 14, Brand.Dim), TourWidth);
        Place(_tourPage, _tourBoosts, Control.LayoutPreset.TopLeft, new Vector2(Margin, 636));
        _groups[Screen.Tour] = _tourPage;

        // On the results, over WHAT'S NEXT.
        var res = Col(2);
        _tourRes = res;
        res.AddChild(Brand.Eyebrow("On tour"));
        _tourResTitle = Brand.Text("", Brand.Display, 48);
        Brand.Shadow(_tourResTitle, 8);
        res.AddChild(_tourResTitle);
        _tourResGoal = Ellipsis(Brand.Text("", Brand.Sans, 17, Brand.Dim), 456);
        res.AddChild(_tourResGoal);
        _tourResThen = Ellipsis(Brand.Text("", Brand.Tracked, 15), 456);
        res.AddChild(_tourResThen);
        Place(_results, res, Control.LayoutPreset.TopLeft, new Vector2(760, 44));
    }

    private static float StopX(int stop) => 14 + stop * (TourWidth - 28) / (Tour.Stops - 1);

    private static (int First, int Last) StopsOf(VenueSize size)
    {
        var (first, last) = (-1, -1);
        for (var i = 0; i < Tour.Stops; i++)
        {
            if (Tour.SizeOf(i) == size)
            {
                (first, last) = (first < 0 ? i : first, i);
            }
        }

        return (first, last);
    }

    /// <summary>The road: a line between the stops, bigger rooms with bigger marks; behind the band it's lit.</summary>
    private void DrawRoad(Drawn d)
    {
        var at = _m.Tour?.Stop ?? -1;
        var y = d.Size.Y / 2;
        for (var i = 1; i < Tour.Stops; i++)
        {
            d.DrawLine(new Vector2(StopX(i - 1), y), new Vector2(StopX(i), y), i <= at ? Brand.Amber : new Color(1, 1, 1, 0.2f), 3);
        }

        for (var i = 0; i < Tour.Stops; i++)
        {
            var p = new Vector2(StopX(i), y);
            var r = 7f + (int)Tour.SizeOf(i) * 1.6f;
            d.DrawCircle(p, r + 5, new Color(0.03f, 0.02f, 0.05f));
            if (i < at)
            {
                d.DrawCircle(p, r, Brand.Amber, true, -1, true);
            }
            else if (i == at)
            {
                var beat = 0.5f + 0.5f * MathF.Sin((float)_clock * 3f);
                d.DrawCircle(p, r + 3 + beat * 2, new Color(Brand.Amber, 0.25f), true, -1, true);
                d.DrawCircle(p, r, Colors.White, true, -1, true);
            }
            else
            {
                d.DrawCircle(p, r, new Color(1, 1, 1, 0.3f), false, 2, true);
            }
        }
    }

    /// <summary>A guitar pick, point down.</summary>
    private static void DrawPick(Control d, Vector2 at, float r, Color color)
    {
        const int n = 28;
        var points = new Vector2[n];
        for (var i = 0; i < n; i++)
        {
            var a = i / (float)n * MathF.Tau;
            var (x, y) = (MathF.Sin(a), -MathF.Cos(a));
            points[i] = at + new Vector2(x * (y > 0 ? 1 - y * 0.42f : 1), y * (y > 0 ? 1.12f : 0.82f)) * r;
        }

        d.DrawColoredPolygon(points, color);
    }

    private void ApplyTour()
    {
        if (_m.Tour is not { } t)
        {
            return;
        }

        _tourEyebrow.Text = t.Eyebrow;
        _tourTitle.Text = t.Title;
        _tourRank.Text = t.Rank;
        _tourPicks.CustomMinimumSize = new Vector2(t.Chances * 34, 34);
        _tourChances.Text = t.Chances == 0 ? "" : t.Chances == 1 ? "LAST CHANCE" : $"{t.Chances} CHANCES";
        _tourFans.Text = $"{t.Fans} FANS";
        _tourNext.Text = t.Next;
        _tourBoosts.Text = t.Boosts.Length > 0 ? $"BOOSTS  ·  {t.Boosts}" : "";
        foreach (var (name, size) in _tourStops)
        {
            var (first, last) = StopsOf(size);
            name.AddThemeColorOverride("font_color", t.Stop >= first && t.Stop <= last ? Colors.White : t.Stop > last ? Brand.Amber : Brand.Faint);
        }

        ApplyEmptyCards(_m, _tourCards);
        _tourRoad.QueueRedraw();
        _tourPicks.QueueRedraw();
        _tourBar.QueueRedraw();
    }

    private void ApplyTourResult()
    {
        _tourRes.Visible = _m.TourResult != null;
        if (_m.TourResult is { } r)
        {
            _tourResTitle.Text = r.Title;
            _tourResTitle.AddThemeColorOverride("font_color", r.Met ? Brand.Green : new Color("ff8a94"));
            _tourResGoal.Text = r.Goal;
            _tourResThen.Text = r.Then;
        }
    }
}
