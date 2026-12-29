using Riffover.Online;

namespace Riffover.Tests.Online;

public sealed class OnlinePaceTests
{
    [Theory]
    [InlineData(0, false, false, false)]
    [InlineData(599, false, false, false)]
    [InlineData(600, false, false, true)]
    [InlineData(36_000, false, false, true)]
    [InlineData(36_000, true, false, false)] // a long song without a press isn't being away
    [InlineData(36_000, false, true, false)] // neither is waiting in a room: friends may be on their way
    public void Away_after_ten_quiet_minutes_in_the_menus(double sinceInput, bool inSong, bool inRoom, bool away) =>
        Assert.Equal(away, OnlinePace.Away(sinceInput, inSong, inRoom));

    [Theory]
    [InlineData(false, false, true)] // the lists aren't in yet: ask as if there were friends
    [InlineData(true, true, true)]
    [InlineData(true, false, false)]
    public void Friends_need_someone_followed(bool loaded, bool follows, bool possible) =>
        Assert.Equal(possible, OnlinePace.FriendsPossible(loaded, follows));

    [Theory]
    [InlineData(true, true, false, 20)] // FRIENDS is open: always fresh
    [InlineData(true, true, true, 20)]
    [InlineData(false, false, false, 120)]
    [InlineData(false, true, true, 120)]
    [InlineData(false, true, false, 1800)]
    public void Reads_the_lists_less_with_nobody_followed(bool open, bool loaded, bool follows, double every) =>
        Assert.Equal(every, OnlinePace.PeopleEverySec(open, loaded, follows));
}
