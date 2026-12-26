using System.Collections.Generic;
using System.Linq;
using Riffover.Game;

namespace Riffover;

/// <summary>Shots of the tour: tour (before one), tour-gigs, tour-boosts, tour-set (mid-set in the stadium), tour-over and results-tour.</summary>
public partial class Main
{
    private static readonly (string Title, string Artist)[] TourShotTitles =
    {
        ("Metal Madness", "Sectoid"), ("Paper Lanterns", "The Night Buses"), ("Four Miles Out", "Coastal Radio"), ("Hold the Line Steady", "Marigold"),
        ("A Very Long Song Title That Goes On and On", "An Equally Long Winded Band Name"), ("Static", "Null Island"), ("Ember", "Foxglove"), ("Rooftops", "Tin Parade"), ("Last Train", "Halogen"),
    };

    private void TourShot(string shot)
    {
        _shotTourSongs = TourShotTitles.Select((s, i) => new TourSong($"t{i}", s.Title, s.Artist, 170 + i * 31, 2 + i)).ToList();
        _tour = new Tour { Fans = shot == "tour" ? 1_240 : 14_600, Tours = 1 };
        if (shot != "tour")
        {
            _tour.Start(11, "", _shotTourSongs);
            var run = _tour.Run!;
            (run.Stop, run.Fans) = (shot == "tour-set" ? 7 : 2, 2_340);
            run.Boosts = new List<TourBoost> { TourBoost.HotStart, TourBoost.WordOfMouth };
            _tour.DrawGigs(_shotTourSongs);
            if (shot != "tour-gigs")
            {
                _tour.Play(1);
            }

            var perfect = new[] { new TourSeat(400, 410, 410, 300, 300, 1, Charts.Difficulty.Medium) };
            if (shot is "tour-boosts" or "tour-set" or "results-tour")
            {
                _tourOutcome = _tour.SongEnded(perfect, true, _shotTourSongs);
            }
            else if (shot == "tour-over")
            {
                run.Chances = 1;
                _tour.SongEnded(System.Array.Empty<TourSeat>(), false, _shotTourSongs);
            }

            if (shot == "results-tour")
            {
                return;
            }
        }

        EnterTour();
        _tourGo = _tour.Run != null;
    }
}
