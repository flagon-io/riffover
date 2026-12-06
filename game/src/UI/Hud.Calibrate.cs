using Godot;

namespace Riffover.UI;

/// <summary>SETTINGS → CALIBRATE: the step on the left (what to do, the tap count, then the result and its choices),
/// and in the video step a single lane on the right with a gem falling to the strike line.</summary>
public partial class Hud
{
    private Control _cal = null!;
    private Label _calStep = null!, _calTitle = null!, _calLede = null!, _calStatus = null!;
    private MenuView _calMenu = null!;
    private Label _calHint = null!;
    private Drawn _calLane = null!;

    private const float CalLaneHeight = 470;
    private const float CalLineY = 400;
    private const float CalGemSpeed = 260; // px per second

    private void BuildCalibrate(Control root)
    {
        _cal = Group(root);
        Backdrop(_cal, 0.86f, 0.82f, 0.62f);
        Header(_cal, "Settings", "CALIBRATE", out var eyebrowRow);
        _calStep = Brand.Text("", Brand.Tracked, 13, Brand.Dim);
        eyebrowRow.AddChild(_calStep);

        var col = Col(14);
        _calTitle = Wrap(Brand.Text("", Brand.Display, 48), 640);
        Brand.Shadow(_calTitle, 8);
        col.AddChild(_calTitle);
        _calLede = Wrap(Brand.Text("", Brand.Sans, 19, Brand.Dim), 620);
        col.AddChild(_calLede);
        _calStatus = Brand.Text("", Brand.Tracked, 16, Brand.Amber);
        col.AddChild(_calStatus);
        col.AddChild(Gap(10));
        _calMenu = new MenuView(MenuView.Look.Compact, 600);
        WireMenu(_calMenu);
        col.AddChild(_calMenu);
        _calHint = Wrap(Brand.Text("", Brand.Sans, 15, Brand.Faint), 600);
        col.AddChild(_calHint);
        Place(_cal, col, Control.LayoutPreset.TopLeft, new Vector2(Margin, ContentTop));

        _calLane = Paint(new Vector2(200, CalLaneHeight), d =>
        {
            var w = d.Size.X;
            d.DrawRect(new Rect2(w / 2 - 50, 0, 100, CalLaneHeight), new Color(1, 1, 1, 0.05f));
            d.DrawRect(new Rect2(w / 2 - 70, CalLineY - 2, 140, 4), new Color(1, 1, 1, 0.85f));
            foreach (var until in _m.CalGems)
            {
                var y = CalLineY - until * CalGemSpeed;
                var c = new Color("3ddc84");
                d.DrawCircle(new Vector2(w / 2, y), 26, c.Darkened(0.35f));
                d.DrawCircle(new Vector2(w / 2, y), 20, c);
            }
        });
        Place(_cal, _calLane, Control.LayoutPreset.TopRight, new Vector2(-Margin - 160, ContentTop + 10), growLeft: true);
    }

    private void ApplyCalibrate()
    {
        var m = _m;
        _calStep.Text = "·  " + m.CalStep;
        _calTitle.Text = m.CalTitle;
        _calLede.Text = m.CalLede;
        _calStatus.Text = m.CalStatus;
        _calStatus.Visible = m.CalStatus.Length > 0;
        _calMenu.Visible = !m.CalRunning;
        if (!m.CalRunning)
        {
            _calMenu.Apply(m.Menu, m.MenuIndex);
        }

        _calHint.Visible = !m.CalRunning;
        _calHint.Text = !m.CalRunning && m.MenuIndex >= 0 && m.MenuIndex < m.Menu.Count ? m.Menu[m.MenuIndex].Hint : "";

        _calLane.Visible = m.CalVideo;
        _calLane.QueueRedraw();
    }
}
