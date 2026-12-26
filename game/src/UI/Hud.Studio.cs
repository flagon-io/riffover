using Godot;

namespace Riffover.UI;

/// <summary>
/// STUDIO: making charts for songs Riffover doesn't know yet. LEARN what's playing in the music app (the card on the
/// right shows it: only this screen does), or GET CHART when a source has one; RECORD, the chart editor and the rest show as coming soon, each opening a page of its planned steps.
/// </summary>
public partial class Hud
{
    private Control _studio = null!;
    private MenuView _studioList = null!;
    private Label _studioTitle = null!, _studioEyebrow = null!;

    private void BuildStudio(Control root)
    {
        _studio = Group(root);
        Backdrop(_studio, 0.86f, 0.8f, 0.55f);
        _studioTitle = Header(_studio, StudioEyebrow, "STUDIO", out var eyebrowRow);
        _studioEyebrow = (Label)eyebrowRow.GetChild(0);
        _studioList = new MenuView(MenuView.Look.Big, 520, Margin);
        // 48px rows from ContentTop to the footer bar (at 672): ten fit; YOUR CHARTS' longer lists scroll.
        _studioList.MaxRows = 10;
        WireMenu(_studioList);
        Place(_studio, _studioList, Control.LayoutPreset.TopLeft, new Vector2(Margin, ContentTop + 4));

        // What the music app is playing: a fixed column on the right. Only STUDIO shows it.
        var (np, npCol) = Fixed(ColumnWidth, 390, 4);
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
        _npHint = Lines(Brand.Text("", Brand.Sans, 17, Brand.Dim), ColumnWidth, 7);
        npCol.AddChild(_npHint);
        Place(_studio, np, Control.LayoutPreset.TopRight, new Vector2(-Margin + 8, ContentTop + 4), growLeft: true);
        _npBox = np;
        BuildLobby(_studio); // in an online room, the lobby takes the card's place (Hud.Room.cs)
    }

    private const string StudioEyebrow = "CHARTS FOR SONGS RIFFOVER DOESN'T KNOW";

    /// <summary>STUDIO's eyebrow where the music app can't be followed yet: what it does there.</summary>
    private const string StudioEyebrowOwnAudio = "RECORD, EDIT AND PUBLISH YOUR OWN CHARTS";

    private void ApplyStudio()
    {
        var m = _m;
        _studioList.Apply(m.Menu, m.MenuIndex);
        var page = m.StudioPage;
        _studioTitle.Text = page.Length > 0 ? page : "STUDIO";
        _studioEyebrow.Text = m.StudioEyebrow.Length > 0 ? m.StudioEyebrow : m.StudioCard != null ? "STUDIO  ·  YOUR CHARTS" : m.StudioMade ? "STUDIO  ·  CREATE  ·  READY"
            : m.StudioLearn ? "STUDIO" : Riffover.Platform.Capabilities.MusicApp ? StudioEyebrow : StudioEyebrowOwnAudio;
        var selected = m.MenuIndex >= 0 && m.MenuIndex < m.Menu.Count ? m.Menu[m.MenuIndex] : null;
        _npBox.Visible = m.RoomLobby == null;
        _lobbyBox.Visible = m.RoomLobby != null;
        if (m.RoomLobby is { } lobby)
        {
            ApplyLobby(lobby, selected?.Hint ?? "");
            return;
        }

        if (m.StudioCard is { } card)
        {
            // YOUR CHARTS' pages: the card as Main spelled it out; the selected row's hint when it has one.
            _npEyebrow.Text = card.Eyebrow;
            _npTitle.Text = card.Title;
            _npArtist.Text = card.Sub;
            SetStatus(_npDot, _npStatus, card.Status, card.Good ? Brand.Green.Lightened(0.3f) : Brand.AmberHot);
            _npHint.Text = selected?.Hint.Length > 0 ? selected.Hint : card.Hint;
        }
        else if (selected != null && Riffover.Platform.Capabilities.IsSoonBadge(selected.Badge))
        {
            // Needs the music app, which this OS can't follow yet (macOS, Linux): the card says so.
            _npEyebrow.Text = selected.Badge;
            _npTitle.Text = selected.Label;
            _npArtist.Text = "Needs your music app";
            SetStatus(_npDot, _npStatus, "IN THE WORKS", Brand.Hot);
            _npHint.Text = selected.Hint;
        }
        else if (selected?.Badge == MenuItem.ComingSoon)
        {
            // A coming-soon tool or step: the card shows its plan.
            _npEyebrow.Text = "COMING SOON";
            _npTitle.Text = selected.Label;
            _npArtist.Text = m.StudioMade ? "What's next for this chart" : m.StudioLearn ? "Part of CREATE" : "Being built for STUDIO";
            SetStatus(_npDot, _npStatus, "IN THE WORKS", Brand.Hot);
            _npHint.Text = selected.Hint;
        }
        else if (m.StudioMade)
        {
            // A chart was just made: it's in the setlist; the card says so and what the selected choice does.
            _npEyebrow.Text = "CHARTED";
            _npTitle.Text = page;
            _npArtist.Text = "In your setlist on all four difficulties";
            SetStatus(_npDot, _npStatus, "READY TO PLAY", Brand.Green.Lightened(0.3f));
            _npHint.Text = selected?.Hint.Length > 0 ? selected.Hint : "Back to CREATE.";
        }
        else if (m.StudioLearn)
        {
            // LEARN's page: what the music app is playing (only here), and what START will do.
            ApplyNowPlaying();
            if (selected?.Label is "GET CHART" or "RECORD" && selected.Hint.Length > 0)
            {
                _npHint.Text = selected.Hint;
            }
        }
        else if (!Riffover.Platform.Capabilities.MusicApp)
        {
            // STUDIO's own menu where CREATE is coming soon: what works here, and the selected row's hint.
            var os = Riffover.Platform.Capabilities.OsName;
            _npEyebrow.Text = "STUDIO";
            _npTitle.Text = "YOUR CHARTS";
            _npArtist.Text = "Record and edit songs with their own audio";
            SetStatus(_npDot, _npStatus, $"WORKS ON {os.ToUpperInvariant()}", Brand.Green.Lightened(0.3f));
            _npHint.Text = selected?.Hint.Length > 0 ? selected.Hint
                : $"RECORD over a song with its own audio, EDIT its chart, keep versions and PUBLISH them. Charting songs from your music app is coming to {os}.";
        }
        else
        {
            // STUDIO's own menu: what CREATE does. What's playing stays on CREATE's page.
            _npEyebrow.Text = "STUDIO";
            _npTitle.Text = "CREATE";
            _npArtist.Text = "Chart any song in one listen";
            SetStatus(_npDot, _npStatus, "LISTENS ONLY WHEN YOU CHOOSE", Brand.Green.Lightened(0.3f));
            _npHint.Text = Riffover.Main.LearnOverview;
        }
    }

    /// <summary>The side card as the music app's now playing, with what START (or RE-LEARN) will do.</summary>
    private void ApplyNowPlaying()
    {
        var m = _m;
        var app = m.AppName.Length > 0 ? m.AppName : "your music app";
        var where = m.AppName.Length > 0 ? $" IN {m.AppName.ToUpperInvariant()}" : "";
        var red = new Color("ff8a95");
        if (m.PinnedMissing.Length > 0)
        {
            _npEyebrow.Text = "MUSIC APP";
            _npTitle.Text = $"{m.PinnedMissing} isn't open";
            _npArtist.Text = "Open it and play something.";
            SetStatus(_npDot, _npStatus, "PINNED APP NOT RUNNING", red);
            _npHint.Text = $"Or press Enter (USE ANY APP) to follow whatever's playing instead. Riffover only follows {m.PinnedMissing} because it's pinned in Settings → SONGS & MUSIC → MUSIC APP.";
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
                _npHint.Text = "It's in your setlist: PLAY it from the main menu. AUTO CHART AGAIN charts it once more (your scores stay).";
            }
            else
            {
                SetStatus(_npDot, _npStatus, "NOT LEARNED YET", Brand.AmberHot);
                _npHint.Text = $"Choose AUTO CHART: Riffover rewinds it and listens once, all the way through (only {app}'s audio), then builds the chart.";
            }
        }
        else
        {
            _npEyebrow.Text = "MUSIC APP";
            _npTitle.Text = "Nothing playing";
            _npArtist.Text = "Start any song in your music app.";
            SetStatus(_npDot, _npStatus, "WAITING FOR A SONG", Brand.Faint);
            _npHint.Text = "Play any song in your music app and it shows up here. Choose AUTO CHART when you're ready.";
        }
    }
}
