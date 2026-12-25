using Riffover.Game;

namespace Riffover.Tests;

/// <summary>One guitar seen as two devices plays as one, and two people's guitars never do for long.</summary>
public class DeviceTwinsTests
{
    private const int Green = 0, Red = 1, Down = 12;

    private readonly DeviceTwins _twins = new();
    private double _now = 10;

    /// <summary>A guitar that shows up as two devices: the press and release arrive from both. How many presses got through.</summary>
    private int Tap(int first, int second, int button, bool canLearn = true, double gap = 0.004)
    {
        _now += 0.5;
        var through = _twins.Repeats(first, button, true, _now, canLearn) ? 0 : 1;
        through += _twins.Repeats(second, button, true, _now + gap, canLearn) ? 0 : 1;
        _twins.Repeats(first, button, false, _now + 0.1, canLearn);
        _twins.Repeats(second, button, false, _now + 0.1 + gap, canLearn);
        return through;
    }

    private bool Alone(int device, int button, bool canLearn = true)
    {
        _now += 0.5;
        var through = !_twins.Repeats(device, button, true, _now, canLearn);
        _twins.Repeats(device, button, false, _now + 0.1, canLearn);
        return through;
    }

    [Theory]
    [InlineData(0, 64, 1, 65)] // Godot and Windows.Gaming.Input both read them
    [InlineData(64, 0, 65, 1)] // the other way round
    [InlineData(0, 1, 2, 3)]   // adapters that show up twice
    [InlineData(0, 65, 1, 64)] // the two readers number them differently
    public void Two_guitars_seen_twice_each_are_two_players(int a, int a2, int b, int b2)
    {
        var lobby = new Lobby();
        _twins.Found += (from, to) => lobby.Move(from, to);
        void Press(int device, double at)
        {
            if (_twins.Repeats(device, Green, true, at, true))
            {
                return;
            }

            if (lobby.CanJoin(device) && lobby.AccountDevice != InputDevices.Keyboard)
            {
                lobby.Join(device);
            }
            else
            {
                lobby.Used(device); // the first press opens the band
            }
        }

        // Each guitar presses Green a few times, its two devices taking turns to be first.
        for (var i = 0; i < 4; i++)
        {
            foreach (var (x, y) in new[] { (a, a2), (b, b2) })
            {
                _now += 0.5;
                var (first, second) = i % 2 == 0 ? (x, y) : (y, x);
                Press(first, _now);
                Press(second, _now + 0.005);
                _twins.Repeats(first, Green, false, _now + 0.1, true);
                _twins.Repeats(second, Green, false, _now + 0.105, true);
            }
        }

        Assert.Equal(2, lobby.Count);
        Assert.Equal(0, lobby.SeatOf(Math.Min(a, a2)));
        Assert.Equal(1, lobby.SeatOf(Math.Min(b, b2)));
    }

    [Fact]
    public void Every_press_counts_once_whichever_device_is_first()
    {
        Assert.Equal(1, Tap(0, 64, Green));
        Assert.True(_twins.Ignored(64));
        Assert.Equal(1, Tap(0, 64, Down));
        Assert.Equal(1, Tap(64, 0, Down));
        Assert.Equal(1, Tap(64, 0, Red, canLearn: false)); // and in a song with others
    }

    [Fact]
    public void Two_players_strumming_together_in_a_song_are_never_paired()
    {
        for (var i = 0; i < 50; i++)
        {
            Assert.Equal(2, Tap(0, 64, Down, canLearn: false));
        }

        Assert.False(_twins.Ignored(64));
    }

    [Fact]
    public void Presses_that_arent_together_are_two_controllers()
    {
        Assert.Equal(2, Tap(0, 64, Green, gap: DeviceTwins.Window + 0.01));
        Assert.False(_twins.Ignored(64));
    }

    [Fact]
    public void Pressing_together_but_letting_go_apart_isnt_a_pair()
    {
        _twins.Repeats(0, Green, true, 1, true);
        _twins.Repeats(1, Green, true, 1.01, true);
        _twins.Repeats(0, Green, false, 1.1, true);
        _twins.Repeats(1, Green, false, 1.2, true);
        Assert.False(_twins.Ignored(1));
    }

    [Fact]
    public void A_pair_made_by_accident_is_undone_once_the_other_plays_alone()
    {
        var undone = 0;
        _twins.Undone += (_, _) => undone++;
        Tap(0, 1, Green); // two people, by chance
        Assert.True(_twins.Ignored(1));
        Assert.False(Alone(1, Down));
        Assert.False(Alone(1, Down));
        Assert.True(Alone(1, Down, canLearn: false)); // even in a song
        Assert.Equal(1, undone);
        Assert.True(Alone(1, Green));
    }

    [Fact]
    public void One_late_press_doesnt_undo_a_pair()
    {
        Tap(0, 64, Green);
        Tap(0, 64, Green, gap: 0.09); // a hitch
        Tap(64, 0, Green);
        Tap(64, 0, Green, gap: 0.09);
        Tap(64, 0, Green);
        Assert.True(_twins.Ignored(64));
    }

    [Fact]
    public void Unplugging_either_one_forgets_the_pair()
    {
        Tap(0, 64, Green);
        _twins.Keep(new[] { 64 });
        Assert.False(_twins.Ignored(64));
        Assert.True(Alone(64, Green));
    }
}
