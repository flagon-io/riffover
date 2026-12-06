using System;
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
/// (outside the panel cancels).
/// </summary>
public partial class Main
{
    private sealed record Ask(ConfirmQuestion Question, Phase Phase, Action OnConfirm, Action? OnCancel);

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

    private void AskChoose() => CloseAsk(_ask?.Question.OnAction == true);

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
        }

        // Frets and strums (a guitar, or a pad's A B and d-pad ↑ ↓) are queued by Controls and read in AskPad.
        if (e is InputEventJoypadButton or InputEventJoypadMotion)
        {
            _controls.Handle(e, now);
        }

        return true;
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

        var q = ask.Question;
        m.Confirm = new ConfirmView(q.Eyebrow, q.Title, q.Body, q.Note, q.Action, q.OnAction);
        var press = q.OnAction ? q.Action[0] + q.Action[1..].ToLowerInvariant() : "Cancel";
        m.Prompts = guitar
            ? new[] { new Prompt("strum", "Choose"), new Prompt("green", press), new Prompt("red", "Cancel") }
            : new[] { new Prompt("◀▶", "Choose"), new Prompt("Enter", press), new Prompt("Esc", "Cancel") };
        m.Help = guitar ? $"Strum, Yellow or Blue choose · Green {press.ToLowerInvariant()} · Red cancel" : $"◀ ▶ choose · Enter {press.ToLowerInvariant()} · Esc cancel";
    }
}
