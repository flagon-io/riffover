using Riffover.Game;
using Xunit;

namespace Riffover.Tests;

/// <summary>The confirmation dialog's choice: CANCEL first, so a double press never does the destructive thing.</summary>
public sealed class ConfirmQuestionTests
{
    private static ConfirmQuestion Ask() => new("DELETE “X”?", "It goes.", "DELETE");

    [Theory]
    [InlineData("ab", "a")]
    [InlineData("a\U0001F3B8", "a")]
    [InlineData("", "")]
    public void Erasing_takes_a_whole_character(string text, string left) => Assert.Equal(left, Typed.Erase(text));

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

    [Fact]
    public void A_typing_question_starts_on_its_action_and_keeps_what_it_accepts()
    {
        var q = ConfirmQuestion.Typing("JOIN A ROOM", "", "JOIN", "K7Q-2MX", 7, c => char.IsLetterOrDigit(c) || c == '-' ? char.ToUpperInvariant(c) : null, "Play online");
        Assert.True(q.IsTyping);
        Assert.True(q.OnAction);
        Assert.False(q.Type(' '));
        Assert.True(q.Type('k'));
        Assert.True(q.Paste(" 7q-2mx99 "));
        Assert.Equal("K7Q-2MX", q.Text); // cut at seven
        q.Error = "No such room.";
        Assert.True(q.Erase());
        Assert.Equal("", q.Error); // typing clears what was wrong
        q.Busy = true;
        Assert.False(q.Type('X')); // waiting for an answer
        Assert.Equal("K7Q-2M", q.Text);
    }

    [Fact]
    public void A_warning_never_types()
    {
        var q = Ask();
        Assert.False(q.IsTyping);
        Assert.False(q.Type('a'));
        Assert.False(q.Erase());
    }

    [Fact]
    public void A_note_takes_any_words()
    {
        var q = ConfirmQuestion.Typing("TIMING", "", "SEND", "Type what happened", 500, c => c == '\n' ? ' ' : char.IsControl(c) ? null : c, "Report a problem", isNote: true);
        Assert.True(q.IsNote);
        Assert.True(q.Paste("Très tard\nsur la télé"));
        Assert.Equal("Très tard sur la télé", q.Text);
    }
}
