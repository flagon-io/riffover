using Godot;

namespace Riffover.UI;

/// <summary>
/// STUDIO: making charts for songs Riffover doesn't know yet. LEARN what's playing in the music app (the card on the
/// right shows it: only this screen does), or GET CHART when a source has one. The chart editor is coming.
/// </summary>
public partial class Hud
{
    private Control _studio = null!;
    private MenuView _studioList = null!;

    private void BuildStudio(Control root)
    {
        _studio = Group(root);
        Backdrop(_studio, 0.86f, 0.8f, 0.55f);
        Header(_studio, "Charts for songs Riffover doesn't know", "STUDIO", out _);
        _studioList = new MenuView(MenuView.Look.Big, 520, Margin);
        WireMenu(_studioList);
        Place(_studio, _studioList, Control.LayoutPreset.TopLeft, new Vector2(Margin, ContentTop + 4));

        // What's next for STUDIO, so the screen says where it's going.
        var (soon, soonCol) = Fixed(520, 150, 6);
        soonCol.AddChild(Brand.Eyebrow("Coming soon", Brand.Hot));
        soonCol.AddChild(Brand.Text("THE CHART EDITOR", Brand.Display, 30));
        soonCol.AddChild(Wrap(Brand.Text("Open any chart, fix notes with your mouse or your guitar, test it from any spot, and share it on DISCOVER.", Brand.Sans, 16, Brand.Dim), 520));
        Place(_studio, soon, Control.LayoutPreset.BottomLeft, new Vector2(Margin, -96), growUp: true);

        // What the music app is playing: a fixed column on the right. Only STUDIO shows it.
        var (np, npCol) = Fixed(ColumnWidth, 300, 4);
        _npEyebrow = Brand.Eyebrow("Now playing");
        npCol.AddChild(_npEyebrow);
        npCol.AddChild(Gap(2));
        _npTitle = new Marquee(Brand.Text("", Brand.Display, 48), ColumnWidth) { Active = true };
        Brand.Shadow(_npTitle.Label, 8);
        npCol.AddChild(_npTitle);
        _npArtist = Brand.Text("", Brand.Sans, 20, Brand.Dim);
        _npArtist.ClipText = true;
        _npArtist.TextOverrunBehavior = TextServer.OverrunBehavior.TrimEllipsis;
        npCol.AddChild(_npArtist);
        npCol.AddChild(Gap(10));
        npCol.AddChild(Hairline(ColumnWidth));
        npCol.AddChild(Gap(8));
        var status = Status();
        _npDot = status.Dot;
        _npStatus = status.Text;
        npCol.AddChild(status.Row);
        npCol.AddChild(Gap(4));
        _npHint = Lines(Brand.Text("", Brand.Sans, 15, Brand.Dim), ColumnWidth, 4);
        npCol.AddChild(_npHint);
        Place(_studio, np, Control.LayoutPreset.TopRight, new Vector2(-Margin + 8, ContentTop + 4), growLeft: true);
    }

    private void ApplyStudio()
    {
        var m = _m;
        _studioList.Apply(m.Menu, m.MenuIndex);
        var app = m.AppName.Length > 0 ? m.AppName : "your music app";
        var where = m.AppName.Length > 0 ? $" IN {m.AppName.ToUpperInvariant()}" : "";
        var red = new Color("ff8a95");
        if (m.PinnedMissing.Length > 0)
        {
            _npEyebrow.Text = "MUSIC APP";
            _npTitle.Text = $"{m.PinnedMissing} isn't open";
            _npArtist.Text = "Open it and play something.";
            SetStatus(_npDot, _npStatus, "PINNED APP NOT RUNNING", red);
            _npHint.Text = $"Or press Enter (USE ANY APP) to follow whatever's playing instead. Riffover only follows {m.PinnedMissing} because it's pinned in Settings → Music app.";
        }
        else if (m.HasTrack)
        {
            _npEyebrow.Text = (m.PlayerPlaying ? "NOW PLAYING" : "PAUSED") + where;
            _npTitle.Text = m.Title;
            _npArtist.Text = m.Artist;
            if (!m.TimelineOk)
            {
                SetStatus(_npDot, _npStatus, "NO SONG POSITION", red);
                _npHint.Text = $"{(m.AppName.Length > 0 ? m.AppName : "This app")} doesn't report song position, so Riffover can't line up notes. Try a desktop player (browser players are hit or miss).";
            }
            else if (m.Learned)
            {
                SetStatus(_npDot, _npStatus, m.BestLine.Length > 0 ? $"IN YOUR SETLIST  ·  {m.BestLine}" : "IN YOUR SETLIST  ·  NOT PLAYED YET", Brand.Green.Lightened(0.3f));
                _npHint.Text = "It's in your setlist: PLAY it from the main menu. RE-LEARN charts it again (your scores stay).";
            }
            else
            {
                SetStatus(_npDot, _npStatus, "NOT LEARNED YET", Brand.AmberHot);
                _npHint.Text = $"Choose LEARN: Riffover rewinds it and listens once, all the way through (only {app}'s audio), then builds the chart.";
            }
        }
        else
        {
            _npEyebrow.Text = "MUSIC APP";
            _npTitle.Text = "Nothing playing";
            _npArtist.Text = "Start any song in your music app.";
            SetStatus(_npDot, _npStatus, "WAITING FOR A SONG", Brand.Faint);
            _npHint.Text = "Play any song in your music app and it shows up here, ready to learn in one listen.";
        }

        // GET CHART selected: say what it would get instead.
        if (m.MenuIndex >= 0 && m.MenuIndex < m.Menu.Count && m.Menu[m.MenuIndex].Label == "GET CHART")
        {
            _npHint.Text = m.Menu[m.MenuIndex].Hint;
        }
    }
}
