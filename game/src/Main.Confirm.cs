using System;
using System.Threading.Tasks;
using Godot;
using Riffover.Game;
using Riffover.UI;

namespace Riffover;

/// <summary>
/// The confirmation dialog: every destructive action in the game (deleting a song, a version or a list, forgetting a
/// song, taking a chart off Explore, removing a source or a songs folder, discarding unsaved takes or edits) asks with
/// <see cref="AskFirst"/> instead of doing it. A panel over the dimmed screen (Hud.Confirm.cs) says what goes and what
/// stays, with CANCEL (selected first) and the action. It's modal: while it's open, nothing reaches the menu underneath.
/// Keyboard ◀ ▶ ↑ ↓ Tab choose, Enter or Space presses, Esc or Backspace cancels; a guitar strums or uses Yellow/Blue to
/// choose, Green presses, Red (or Select) cancels; a pad's d-pad, A and B do the same; the mouse points and clicks
/// (outside the panel cancels). <see cref="AskText"/> asks for a line of text the same way (a room code, a username):
/// letters type, Backspace deletes, Ctrl+V pastes, Enter sends, Esc cancels; what's wrong with it shows under the field.
/// </summary>
public partial class Main
{
    private sealed record Ask(ConfirmQuestion Question, Phase Phase, Action OnConfirm, Action? OnCancel)
    {
        /// <summary>Asking for text: checks what was typed, answering what's wrong with it (null: it's good).</summary>
        public Func<string, Task<string?>>? Check { get; init; }

        /// <summary>Asking for text: what to do with it once it's good, back on the main thread.</summary>
        public Action<string>? OnText { get; init; }
    }

    /// <summary>A sent text being checked (a username asked of riffover.com), with the question it belongs to.</summary>
    private (Ask Ask, string Text, Task<string?> Task)? _askCheck;

    /// <summary>The question being asked, or null.</summary>
    private Ask? _ask;

    private bool _askPointerWired;

    /// <summary>Asks before doing something that can't be undone; <paramref name="onConfirm"/> runs only when the player picks the action.</summary>
    private void AskFirst(ConfirmQuestion question, Action onConfirm, Action? onCancel = null)
    {
        if (!_askPointerWired)
        {
            _askPointerWired = true;
            _hud.ConfirmPointer += OnAskPointer;
        }

        _ask = new Ask(question, _phase, onConfirm, onCancel);
        _crowd.MenuBack();
    }

    /// <summary>
    /// Asks for a line of text in the dialog (<see cref="ConfirmQuestion.Typing"/>). <paramref name="check"/> says what's
    /// wrong with it (null: nothing), and may ask a server; the dialog stays open, saying why, until it's good, and then
    /// <paramref name="onText"/> gets it.
    /// </summary>
    private void AskText(ConfirmQuestion question, Func<string, Task<string?>> check, Action<string> onText)
    {
        AskFirst(question, () => { });
        _ask = _ask! with { Check = check, OnText = onText };
    }

    private void AskSend()
    {
        if (_ask is not { Check: { } check } ask || ask.Question.Busy)
        {
            return;
        }

        var text = ask.Question.Text.Trim();
        if (text.Length == 0 && !ask.Question.IsNote)
        {
            ask.Question.Error = "Type it first.";
            _crowd.MenuBack();
            return;
        }

        Task<string?> task;
        try
        {
            task = check(text);
        }
        catch (Exception e)
        {
            task = Task.FromException<string?>(e);
        }

        ask.Question.Busy = true;
        _askCheck = (ask, text, task);
        TickAskCheck();
    }

    /// <summary>A sent text's answer, once it's in: close and use it, or say what's wrong.</summary>
    private void TickAskCheck()
    {
        if (_askCheck is not { Task.IsCompleted: true } check)
        {
            return;
        }

        var (ask, text, task) = check;
        _askCheck = null;
        ask.Question.Busy = false;
        var error = task.IsCompletedSuccessfully ? task.Result : "Couldn't reach riffover.com. Try again in a moment.";
        if (_ask != ask)
        {
            return; // closed meanwhile
        }

        if (error != null)
        {
            ask.Question.Error = error;
            _crowd.MenuBack();
            return;
        }

        _ask = null;
        _crowd.MenuConfirm();
        ask.OnText?.Invoke(text);
    }

    private void AskFirst(string title, string body, string action, Action onConfirm, string note = SongDelete.CantUndo) =>
        AskFirst(new ConfirmQuestion(title, body, action, note), onConfirm);

    /// <summary>The question being asked on this screen, or null (one left behind by a change of screen is dropped).</summary>
    private Ask? Asking
    {
        get
        {
            if (_ask != null && (_ask.Phase != _phase || !IsMenuPhase))
            {
                _ask = null;
            }

            return _ask;
        }
    }

    private void CloseAsk(bool confirmed)
    {
        var ask = _ask;
        _ask = null;
        if (ask == null)
        {
            return;
        }

        if (confirmed)
        {
            ask.OnConfirm();
        }
        else
        {
            _crowd.MenuBack();
            ask.OnCancel?.Invoke();
        }
    }

    private void AskChoose()
    {
        if (_ask is { Question.IsTyping: true, Question.OnAction: true })
        {
            AskSend();
            return;
        }

        CloseAsk(_ask?.Question.OnAction == true);
    }

    private void AskMove(int dir)
    {
        if (_ask?.Question.Move(dir) == true)
        {
            _crowd.MenuMove();
        }
    }

    /// <summary>Godot's input while asking. True when it was the dialog's (everything but the mouse, which goes to the dialog's own controls).</summary>
    private bool HandleAskInput(InputEvent e, double now)
    {
        if (Asking == null || e is InputEventMouse)
        {
            return false;
        }

        switch (e)
        {
            case InputEventKey { Pressed: true } key when Asking!.Question.IsTyping && HandleAskTyping(key):
                return true;
            case InputEventKey { Pressed: true } key:
                switch (key.PhysicalKeycode)
                {
                    case Key.Left:
                        AskMove(-1);
                        break;
                    case Key.Right:
                        AskMove(1);
                        break;
                    case Key.Up or Key.Down or Key.Tab when !key.Echo:
                        AskMove(0);
                        break;
                    case Key.Enter or Key.KpEnter or Key.Space when !key.Echo:
                        AskChoose();
                        break;
                    case Key.Escape or Key.Backspace when !key.Echo:
                        CloseAsk(false);
                        break;
                    default:
                        HandleGlobalKey(key); // fullscreen, the debug line: never the menu underneath
                        break;
                }

                return true;
            case InputEventJoypadButton { Pressed: true, ButtonIndex: JoyButton.Back }:
                CloseAsk(false); // Select asked (forget, delete): pressing it again backs out, never confirms
                return true;
            case InputEventJoypadButton { Pressed: true, ButtonIndex: JoyButton.Start }:
                return true;
            case InputEventJoypadButton { Pressed: true, ButtonIndex: JoyButton.DpadLeft or JoyButton.DpadRight } pad when !FretOrStrumButton(pad.ButtonIndex):
                AskMove(pad.ButtonIndex == JoyButton.DpadLeft ? -1 : 1);
                return true;
            case InputEventJoypadButton { Pressed: true, ButtonIndex: JoyButton.DpadUp or JoyButton.DpadDown } pad when !FretOrStrumButton(pad.ButtonIndex) && !IsDrumDevice(pad.Device):
                AskMove(0); // the wizard bound the strum elsewhere
                return true;
        }

        // Frets and strums (a guitar, or a pad's A B and d-pad ↑ ↓) are queued by Controls and read in AskPad.
        if (e is InputEventJoypadButton or InputEventJoypadMotion)
        {
            _controls.Handle(e, now);
        }

        return true;
    }

    /// <summary>Keys that type while asking for text. True when the key was the field's.</summary>
    private bool HandleAskTyping(InputEventKey key)
    {
        var q = Asking!.Question;
        switch (key.PhysicalKeycode)
        {
            case Key.Enter or Key.KpEnter when !key.Echo:
                AskSend(); // Enter sends, whichever button is selected
                return true;
            case Key.Backspace:
                q.Erase();
                return true;
            case Key.V when key.CtrlPressed || key.MetaPressed:
                q.Paste(DisplayServer.ClipboardGet());
                return true;
        }

        if ((key.Unicode is >= 32 and < 127 || (q.IsNote && key.Unicode is > 160 and <= char.MaxValue)) && !key.CtrlPressed && !key.AltPressed && !key.MetaPressed)
        {
            q.Type((char)key.Unicode);
            return true;
        }

        return false;
    }

    /// <summary>A guitar's (or pad's) queued input while asking: strum toggles, Yellow/Blue choose, Green presses, Red cancels.</summary>
    private void AskPad(PlayInput input)
    {
        if (!input.FromGuitar)
        {
            return;
        }

        switch (input.Kind)
        {
            case PlayInputKind.Strum:
                AskMove(0);
                break;
            case PlayInputKind.FretDown when input.Lane == 0:
                AskChoose();
                break;
            case PlayInputKind.FretDown when input.Lane == 1:
                CloseAsk(false);
                break;
            case PlayInputKind.FretDown when input.Lane is 2 or 3:
                AskMove(input.Lane == 2 ? -1 : 1);
                break;
        }
    }

    /// <summary>The mouse on the dialog (see <see cref="Hud.ConfirmPointer"/>).</summary>
    private void OnAskPointer(ConfirmPointerKind kind)
    {
        if (Asking is not { } ask)
        {
            return;
        }

        switch (kind)
        {
            case ConfirmPointerKind.HoverCancel or ConfirmPointerKind.HoverAction:
                if (ask.Question.Select(kind == ConfirmPointerKind.HoverAction))
                {
                    _crowd.MenuMove();
                }

                break;
            case ConfirmPointerKind.Action:
                CloseAsk(true);
                break;
            default:
                CloseAsk(false);
                break;
        }
    }

    /// <summary>The dialog in the HUD, and the prompts while it's open (they say what Green / Enter does now).</summary>
    private void ApplyAskToHud(HudModel m, bool guitar)
    {
        if (Asking is not { } ask)
        {
            m.Confirm = null;
            return;
        }

        TickAskCheck();
        var q = ask.Question;
        if (q.IsTyping)
        {
            var send = q.Action[0] + q.Action[1..].ToLowerInvariant();
            m.Confirm = new ConfirmView(q.Eyebrow, q.Title, q.Body, q.Note, q.Action, q.OnAction, q.Text, q.Placeholder, q.Error, q.Busy, Danger: false, Tall: q.IsNote);
            m.Prompts = guitar
                ? new[] { new Prompt("strum", "Choose"), new Prompt("green", q.OnAction ? send : "Cancel"), new Prompt("red", "Cancel") }
                : new[] { new Prompt("Enter", send), new Prompt("Ctrl+V", "Paste"), new Prompt("Esc", "Cancel") };
            m.Help = guitar ? "Type it on the keyboard · Green presses · Red cancels" : $"Type it · Enter {send.ToLowerInvariant()} · Ctrl+V paste · Esc cancel";
            return;
        }

        m.Confirm = new ConfirmView(q.Eyebrow, q.Title, q.Body, q.Note, q.Action, q.OnAction, Danger: q.Danger);
        var press = q.OnAction ? q.Action[0] + q.Action[1..].ToLowerInvariant() : "Cancel";
        m.Prompts = guitar
            ? new[] { new Prompt("strum", "Choose"), new Prompt("green", press), new Prompt("red", "Cancel") }
            : new[] { new Prompt("◀▶", "Choose"), new Prompt("Enter", press), new Prompt("Esc", "Cancel") };
        m.Help = guitar ? $"Strum, Yellow or Blue choose · Green {press.ToLowerInvariant()} · Red cancel" : $"◀ ▶ choose · Enter {press.ToLowerInvariant()} · Esc cancel";
    }
}
