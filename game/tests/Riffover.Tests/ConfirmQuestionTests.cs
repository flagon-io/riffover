using Riffover.Game;
using Xunit;

namespace Riffover.Tests;

/// <summary>The confirmation dialog's choice: CANCEL first, so a double press never does the destructive thing.</summary>
public sealed class ConfirmQuestionTests
{
    private static ConfirmQuestion Ask() => new("DELETE “X”?", "It goes.", "DELETE");

    [Fact]
    public void Cancel_is_selected_first()
    {
        Assert.False(Ask().OnAction);
    }

    [Fact]
    public void Left_stays_on_cancel_and_right_goes_to_the_action()
    {
        var q = Ask();
        Assert.False(q.Move(-1));
        Assert.True(q.Move(1));
        Assert.True(q.OnAction);
        Assert.False(q.Move(1));
        Assert.True(q.Move(-1));
        Assert.False(q.OnAction);
    }

    [Fact]
    public void A_strum_toggles()
    {
        var q = Ask();
        q.Move(0);
        Assert.True(q.OnAction);
        q.Move(0);
        Assert.False(q.OnAction);
    }

    [Fact]
    public void Pointing_selects_and_says_whether_it_changed()
    {
        var q = Ask();
        Assert.False(q.Select(action: false));
        Assert.True(q.Select(action: true));
        Assert.True(q.OnAction);
    }

    [Fact]
    public void Names_are_quoted_in_caps_and_cut_to_fit()
    {
        Assert.Equal("“UNHOLY”", ConfirmQuestion.Quote(" Unholy "));
        var quoted = ConfirmQuestion.Quote(new string('a', 60), 20);
        Assert.Equal(22, quoted.Length);
        Assert.EndsWith("…”", quoted);
    }
}
