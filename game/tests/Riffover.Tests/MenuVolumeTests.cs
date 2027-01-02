using Riffover.Game;
using Xunit;

namespace Riffover.Tests;

public class MenuVolumeTests
{
    [Fact]
    public void Volume_steps_through_its_levels()
    {
        Assert.Equal(-10, MenuVolume.Db(50), 3);
        Assert.Equal(0, MenuVolume.Db(100), 3);
        Assert.Equal(75, MenuVolume.Step(50, 1));
        Assert.Equal(100, MenuVolume.Step(100, 1));
        Assert.Equal(25, MenuVolume.Step(40, -1));
    }
}
