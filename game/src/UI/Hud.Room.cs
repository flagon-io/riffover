using System.Linq;
using Godot;
using Riffover.Online.Rooms;

namespace Riffover.UI;

/// <summary>
/// An online room's lobby, in place of STUDIO's side card on the PLAY ONLINE screen: what the host is up to (the song
/// they're looking at, so nobody stares at an empty room), then the room's four places, each with the player's avatar,
/// name, tag and what they're doing or their part. Open places show the code to join with; under them, who's watching.
/// </summary>
public partial class Hud
{
    private const int LobbyRows = 4;
    private const float AvatarSize = 52;

    private Control _npBox = null!, _lobbyBox = null!;
    private Label _lobbyHead = null!, _lobbyDetail = null!, _lobbyHint = null!, _lobbyWatching = null!;
    private readonly Label[] _lobbyName = new Label[LobbyRows], _lobbyTag = new Label[LobbyRows], _lobbyLine = new Label[LobbyRows];
    private readonly Drawn[] _lobbyAvatar = new Drawn[LobbyRows], _lobbyDot = new Drawn[LobbyRows];
    private readonly string[] _lobbySeed = new string[LobbyRows];
    private readonly (float Hue, bool[] Cells)[] _lobbyLook = new (float, bool[])[LobbyRows];
    private readonly bool[] _lobbyOpen = new bool[LobbyRows], _lobbyAway = new bool[LobbyRows];
    private readonly Texture2D?[] _lobbyPicture = new Texture2D?[LobbyRows];

    private void BuildLobby(Control group)
    {
        var (box, col) = Fixed(ColumnWidth, 520, 4);
        _lobbyBox = box;
        col.AddChild(Brand.Eyebrow("Happening now"));
        col.AddChild(Gap(2));
        _lobbyHead = Brand.Text("", Brand.Display, 30);
        Wrap(_lobbyHead, ColumnWidth);
        _lobbyHead.MaxLinesVisible = 2; // one line mostly; a long name wraps to a second
        Brand.Shadow(_lobbyHead, 8);
        col.AddChild(_lobbyHead);
        _lobbyDetail = Brand.Text("", Brand.Sans, 17, Brand.Dim);
        _lobbyDetail.ClipText = true;
        _lobbyDetail.TextOverrunBehavior = TextServer.OverrunBehavior.TrimEllipsis;
        _lobbyDetail.CustomMinimumSize = new Vector2(ColumnWidth, 0);
        col.AddChild(_lobbyDetail);
        col.AddChild(Gap(8));
        col.AddChild(Hairline(ColumnWidth));
        col.AddChild(Gap(6));
        for (var i = 0; i < LobbyRows; i++)
        {
            var slot = i;
            var row = Row(14);
            row.CustomMinimumSize = new Vector2(ColumnWidth, AvatarSize + 10);
            _lobbyAvatar[i] = Paint(new Vector2(AvatarSize, AvatarSize), d => DrawAvatar(d, slot));
            _lobbyAvatar[i].SizeFlagsVertical = Control.SizeFlags.ShrinkCenter;
            row.AddChild(_lobbyAvatar[i]);

            var text = Col(2);
            text.SizeFlagsVertical = Control.SizeFlags.ShrinkCenter;
            var top = Row(10);
            _lobbyName[i] = Brand.Text("", Brand.SansBold, 20); // names are 24 characters at most: they fit beside the tag
            top.AddChild(_lobbyName[i]);
            _lobbyTag[i] = Brand.Text("", Brand.Tracked, 11, Brand.Amber);
            _lobbyTag[i].SizeFlagsVertical = Control.SizeFlags.ShrinkCenter;
            top.AddChild(_lobbyTag[i]);
            text.AddChild(top);
            var status = Status(11);
            _lobbyDot[i] = status.Dot;
            _lobbyLine[i] = status.Text;
            text.AddChild(status.Row);
            row.AddChild(text);
            col.AddChild(row);
        }

        _lobbyWatching = Lines(Brand.Text("", Brand.Tracked, 11, Brand.Dim), ColumnWidth, 2);
        col.AddChild(_lobbyWatching);
        col.AddChild(Gap(6));
        _lobbyHint = Lines(Brand.Text("", Brand.Sans, 14, Brand.Faint), ColumnWidth, 4);
        col.AddChild(_lobbyHint);
        box.Visible = false;
        Place(group, box, Control.LayoutPreset.TopRight, new Vector2(-Margin + 8, ContentTop + 4), growLeft: true);
    }

    private void ApplyLobby(RoomLobby lobby, string selectedHint)
    {
        _lobbyHead.Text = lobby.Headline;
        _lobbyDetail.Text = lobby.Detail;
        _lobbyHint.Text = lobby.Notice.Length > 0 ? lobby.Notice : selectedHint.Length > 0 ? selectedHint : lobby.Hint;
        _lobbyHint.AddThemeColorOverride("font_color", lobby.Notice.Length > 0 ? Brand.AmberHot : Brand.Faint);
        _lobbyWatching.Text = lobby.Watching;
        _lobbyWatching.Visible = lobby.Watching.Length > 0;
        for (var i = 0; i < LobbyRows; i++)
        {
            var s = i < lobby.Seats.Count ? lobby.Seats[i] : new RoomPlace("OPEN", "", "", "", false, true, false);
            _lobbyName[i].Text = s.Name;
            _lobbyName[i].AddThemeColorOverride("font_color", s.Open ? Brand.Faint : s.Away ? Brand.Dim : Brand.Paper);
            _lobbyTag[i].Text = s.Tag;
            var color = s.Open ? Brand.Faint : s.Away ? Brand.Danger : s.Ready ? Brand.Green.Lightened(0.3f) : Brand.AmberHot;
            SetStatus(_lobbyDot[i], _lobbyLine[i], s.Line, color);
            if (_lobbySeed[i] != s.Avatar || _lobbyOpen[i] != s.Open || _lobbyAway[i] != s.Away || _lobbyPicture[i] != s.Picture)
            {
                _lobbySeed[i] = s.Avatar;
                _lobbyPicture[i] = s.Open ? null : s.Picture;
                _lobbyOpen[i] = s.Open;
                _lobbyAway[i] = s.Away;
                _lobbyLook[i] = s.Open ? (0, System.Array.Empty<bool>()) : RoomAvatar.Pattern(s.Avatar);
                _lobbyAvatar[i].QueueRedraw();
            }
        }
    }

    /// <summary>A player's avatar: their riffover.com picture, else their pattern in their color on a dark tile; an open place is an outline with a plus.</summary>
    private void DrawAvatar(Drawn d, int slot)
    {
        var size = d.Size;
        if (_lobbyOpen[slot])
        {
            var faint = new Color(1, 1, 1, 0.16f);
            d.DrawRect(new Rect2(Vector2.One, size - Vector2.One * 2), faint, filled: false, width: 2);
            var c = size / 2;
            d.DrawLine(c - new Vector2(9, 0), c + new Vector2(9, 0), faint, 2);
            d.DrawLine(c - new Vector2(0, 9), c + new Vector2(0, 9), faint, 2);
            return;
        }

        var (hue, cells) = _lobbyLook[slot];
        var alpha = _lobbyAway[slot] ? 0.35f : 1f;
        if (_lobbyPicture[slot] is { } picture)
        {
            d.DrawTextureRect(picture, new Rect2(Vector2.Zero, size), false, new Color(1, 1, 1, alpha));
            d.DrawRect(new Rect2(Vector2.Zero, size), new Color(1, 1, 1, 0.1f * alpha), filled: false, width: 1);
            return;
        }

        d.DrawRect(new Rect2(Vector2.Zero, size), Color.FromHsv(hue, 0.55f, 0.24f, alpha));
        const float pad = 6;
        var cell = (size.X - pad * 2) / RoomAvatar.Size;
        var ink = Color.FromHsv(hue, 0.62f, 0.98f, alpha);
        for (var i = 0; i < cells.Length; i++)
        {
            if (cells[i])
            {
                d.DrawRect(new Rect2(pad + i % RoomAvatar.Size * cell, pad + i / RoomAvatar.Size * cell, cell, cell), ink);
            }
        }

        d.DrawRect(new Rect2(Vector2.Zero, size), new Color(1, 1, 1, 0.1f * alpha), filled: false, width: 1);
    }
}
