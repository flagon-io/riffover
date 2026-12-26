using System;
using System.Collections.Generic;
using System.Linq;
using Riffover.Game;
using Riffover.UI;

namespace Riffover;

/// <summary>Settings → YOUR SHOW: the venue songs are played in. Kinds of rooms open up as tours reach them (Main.Tour.cs).</summary>
public partial class Main
{
    private const string ShowSection = "show";

    /// <summary>The room for this song when it's a different one each time.</summary>
    private VenueSize _venueDrawn = VenueSize.Arena;

    private string _venueDrawnFor = "";

    /// <summary>On tour, the venue the gig is in (and the next one, on its page); otherwise the player's pick.</summary>
    private VenueSize VenueNow
    {
        get
        {
            if (_shotVenue is { } shot)
            {
                return shot;
            }

            if (_tour.Run is { } run && (_onTour || (_phase == Phase.Tour && _tourGo)))
            {
                return Tour.SizeOf(run.Stop);
            }

            if (_roomTour is { } theirs)
            {
                return Tour.SizeOf(theirs.Stop); // the host's gig
            }

            if (_phase == Phase.Results && (_tourOutcome != null || _tourSettleAt > 0))
            {
                return _stage.Venue; // the results are read in the room they were earned in
            }

            var open = _tour.Rooms();
            if (_settings.Venue is { } pick)
            {
                return open.Contains(pick) ? pick : VenueSize.Arena;
            }

            if (_venueDrawnFor != _songKey)
            {
                _venueDrawnFor = _songKey;
                var others = open.Where(v => v != _venueDrawn).ToList();
                _venueDrawn = others.Count == 0 ? VenueSize.Arena : others[Random.Shared.Next(others.Count)];
            }

            return _venueDrawn;
        }
    }

    /// <summary>YOUR SHOW is open: the stage behind it is what's being changed.</summary>
    private bool ShowPreview => _phase == Phase.Settings && _settingsPage == SettingsPage.Main && _settingsSection == ShowSection;

    private static string RoomName(VenueSize v) => v.ToString().ToUpperInvariant();

    private IEnumerable<MenuEntry> ShowEntries()
    {
        var open = _tour.Rooms();
        var picks = open.Select(v => (VenueSize?)v).Append(null).ToList();
        var next = Enum.GetValues<VenueSize>().Where(v => !open.Contains(v)).ToList();
        var at = Math.Max(0, picks.IndexOf(_settings.Venue is { } s && !open.Contains(s) ? VenueSize.Arena : _settings.Venue));
        void Step(int d)
        {
            _settings.Venue = picks[(at + Math.Sign(d) + picks.Count) % picks.Count];
            _settings.Save();
        }

        yield return new MenuEntry("venue", new MenuItem("VENUE", picks[at] is { } v ? RoomName(v) : "SURPRISE ME",
            (picks[at] == null ? "A different one of your venues for every song. " : "Where your songs are played. A tour plays in its own. ")
            + (next.Count == 0 ? "" : $"Next to open on tour: {RoomName(next[0])}."),
            Adjustable: true), () => Step(1), Step);

        void Screens()
        {
            _settings.ArtOnScreens = !_settings.ArtOnScreens;
            _settings.Save();
        }

        yield return new MenuEntry("screens", new MenuItem("BIG SCREENS", _settings.ArtOnScreens ? "SONG ART" : "LIGHTS",
            "The screens in the arena and the stadium show the song's cover, or its background if it has one. Imported songs often come with them.",
            Adjustable: true), Screens, _ => Screens());
    }
}
