namespace Riffover.Game;

/// <summary>
/// What a run may keep. Only the account seat's score uploads, with its replay; every other seat on
/// this PC is saved here only, and a remote seat's score belongs to its own PC. A run where anyone
/// changed difficulty mid-song (pause → DIFFICULTY) is unranked: no upload, no replay (the server
/// judges a replay at one difficulty), and no local best, since a mixed-difficulty score would
/// mislead in a difficulty's bests. Practice is unranked the same way. A run with modifiers (<see cref="RunMods"/>) is
/// saved here among that combination's own bests, but never uploaded.
/// </summary>
public sealed class RunRules
{
    public const string NotSavedLine = "DIFFICULTY CHANGED · NOT SAVED";
    public const string PracticeLine = "PRACTICE · NOT SAVED";
    public const string WatchedLine = "A RUN PLAYED BACK · NOTHING SAVED";
    public const string SavedHereLine = "SAVED ON THIS PC";

    public bool DifficultyChanged { get; private set; }

    public bool Practicing { get; private set; }

    /// <summary>Played with modifiers.</summary>
    public bool Modified { get; private set; }

    /// <summary>A replay on stage, not a run.</summary>
    public bool Watching { get; private set; }

    public bool Ranked => !DifficultyChanged && !Practicing && !Watching;

    /// <summary>Why an unranked run isn't saved, for the results screen.</summary>
    public string NotSaved => Watching ? WatchedLine : Practicing ? PracticeLine : NotSavedLine;

    /// <summary>A new run (start, restart, play again).</summary>
    public void Begin(bool modified = false)
    {
        Modified = modified;
        DifficultyChanged = false;
        Practicing = false;
        Watching = false;
    }

    /// <summary>The run on stage is a replay.</summary>
    public void Watch() => Watching = true;

    /// <summary>A practice run: a section, maybe looped or slowed down.</summary>
    public void Practice() => Practicing = true;

    /// <summary>Someone switched difficulty mid-song: the rest of the run is unranked.</summary>
    public void ChangeDifficulty() => DifficultyChanged = true;

    /// <summary>Whether this seat's run is recorded as a replay and uploaded: the account seat's, on a ranked run.</summary>
    public bool Uploads(Lobby lobby, int seat) => Ranked && !Modified && lobby.IsAccountSeat(seat) && lobby.Seats[seat].Owner.IsLocal;

    /// <summary>Whether this seat's score may go in this PC's bests: a ranked run, played here, finished.</summary>
    public bool SavesBest(Lobby lobby, int seat, bool finished) => Ranked && finished && lobby.Seats[seat].Owner.IsLocal;
}
