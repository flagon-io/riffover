namespace Riffover.Platform;

/// <summary>
/// What Steam friends see, and the link they join with. The link is an ordinary riffover://room link: Steam hands it to a
/// running game in a callback and puts it on the command line of one it starts, where <see cref="DeepLink.FindIn"/>
/// already looks.
/// </summary>
/// <param name="Status">"Playing a song": shown under the game's name.</param>
/// <param name="Connect">What JOIN GAME on the friends list carries; "" and Steam doesn't offer it.</param>
public readonly record struct SteamPresence(string Status, string Connect)
{
    /// <param name="activity">As friends on riffover.com are told it: "playing", "room" or "menu".</param>
    /// <param name="roomCode">The room's code, only while its host lets friends join and a place is free.</param>
    /// <param name="shown">SHOW FRIENDS I'M ONLINE. Off, Steam friends see no more than that the game is running.</param>
    public static SteamPresence For(string activity, string? roomCode, bool shown) => !shown ? new("", "") : activity switch
    {
        "playing" => new("Playing a song", ""),
        "room" => new("In a room", roomCode is { Length: > 0 } code ? LinkTo(code) : ""),
        _ => new("In the menus", ""),
    };

    public static string LinkTo(string roomCode) => new DeepLink(DeepLinkKind.Room, roomCode).ToString();

    /// <summary>
    /// The room in what a friend's invite or presence carried. Another player's PC wrote it, so nothing but a room link
    /// is taken: not a song's, and never one that adds a source.
    /// </summary>
    public static bool TryJoin(string? connect, out DeepLink link) =>
        DeepLink.TryParse(connect, out link) && link.Kind == DeepLinkKind.Room;
}
