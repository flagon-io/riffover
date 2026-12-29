namespace Riffover.Online;

/// <summary>
/// How often the game asks riffover.com for things while nobody is waiting for an answer. The website's database goes
/// to sleep after five quiet minutes and is paid for by the hour it's awake, so one signed-in game asking every 15
/// seconds keeps it up around the clock. These rules stop the questions nobody would notice missing: when the player
/// has been away from the menus for a while, and when they follow nobody (a friend is someone both follow, so there is
/// nobody to see them online or invite them until they follow someone).
/// </summary>
public static class OnlinePace
{
    /// <summary>In the menus with nothing pressed for this long, the player is away.</summary>
    public const double AwayAfterSec = 600;

    /// <summary>Between songlist syncs with nothing changed here (a change is still sent within seconds).</summary>
    public const double SonglistsEverySec = 1800;

    /// <summary>Away: nothing pressed for ten minutes, and not in a song or an online room.</summary>
    public static bool Away(double sinceInputSec, bool inSong, bool inRoom) => !inSong && !inRoom && sinceInputSec >= AwayAfterSec;

    /// <summary>Whether friends' things (invites, showing online) are worth sending: until the lists are in, assume so.</summary>
    public static bool FriendsPossible(bool peopleLoaded, bool followsAnyone) => !peopleLoaded || followsAnyone;

    /// <summary>
    /// Seconds between reads of the friends lists: 20 with FRIENDS open, two minutes normally, half an hour when the
    /// player follows nobody (following someone in the game reads them again right away).
    /// </summary>
    public static double PeopleEverySec(bool friendsOpen, bool peopleLoaded, bool followsAnyone) =>
        friendsOpen ? 20 : FriendsPossible(peopleLoaded, followsAnyone) ? 120 : 1800;
}
