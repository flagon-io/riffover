using System;
using System.Collections.Generic;
using System.Linq;
using System.Threading.Tasks;
using Godot;
using Riffover.Game;
using Riffover.Online;
using Riffover.Online.Rooms;
using Riffover.UI;

namespace Riffover;

/// <summary>
/// Room invites between friends (docs/api.md, invites). In a room with a free place, a friend's page offers INVITE TO MY
/// ROOM (the room's page has INVITE A FRIEND, which opens FRIENDS). The invited friend's game asks every 15 s while
/// signed in, with someone at it who follows someone (OnlinePace), and, back in the menus, asks "JOIN SAM'S ROOM?"; live
/// invites also head their FRIENDS page. Joining or NOT NOW dismisses it. An invite carries a room code to that one
/// friend only, and lasts 10 minutes.
/// </summary>
public partial class Main
{
    private const double InvitesEverySec = 15;

    private Task<IReadOnlyList<RoomInvite>?>? _invitesTask;
    private double _invitesAt = double.NegativeInfinity;
    private IReadOnlyList<RoomInvite> _invites = Array.Empty<RoomInvite>();

    /// <summary>Invites already asked about this launch: never asked twice.</summary>
    private readonly HashSet<string> _invitesAsked = new();

    private Task<(bool Ok, string Message)>? _inviteSend;
    private string _inviteSendTo = "";

    private void TickInvites()
    {
        if (_invitesTask is { IsCompleted: true } done)
        {
            _invitesTask = null;
            if (done.IsCompletedSuccessfully && done.Result is { } invites)
            {
                _invites = invites;
            }
        }

        if (_inviteSend is { IsCompleted: true } sent)
        {
            _inviteSend = null;
            var (ok, message) = sent.IsCompletedSuccessfully ? sent.Result : (false, "Couldn't reach riffover.com. Try again in a moment.");
            Toast(ok ? $"Invited {_inviteSendTo}" : $"Couldn't invite {_inviteSendTo}", ok ? "It shows in their game for 10 minutes." : message);
        }

        if (!_account.SignedIn || ShotRequested)
        {
            return;
        }

        if (_invitesTask == null && Now - _invitesAt >= InvitesEverySec && !Away && FriendsPossible)
        {
            _invitesAt = Now;
            var client = Friends;
            _invitesTask = Task.Run(() => client.InvitesAsync(_friendsCts.Token));
        }

        // Ask about the newest invite not yet asked about, once back in the menus (never over a song or another question).
        var now = DateTime.UtcNow;
        if (IsMenuPhase && Asking == null && _notes == null && _invites.FirstOrDefault(i => i.ExpiresAt > now && !_invitesAsked.Contains(i.Id)) is { } invite
            && _room?.Code != invite.RoomCode)
        {
            _invitesAsked.Add(invite.Id);
            AskInvite(invite);
        }
    }

    private void AskInvite(RoomInvite invite)
    {
        var name = invite.DisplayName.ToUpperInvariant();
        AskFirst(new ConfirmQuestion($"JOIN {ConfirmQuestion.Quote(name, 24).Trim('“', '”')}'S ROOM?",
                $"{invite.DisplayName} invited you to play together in room {RoomClient.Pretty(invite.RoomCode)}.",
                "JOIN", InRoom ? "Joining leaves the room you're in." : "Invites last 10 minutes.", "Invite") { Danger = false },
            () => AcceptInvite(invite),
            () => DismissInvite(invite));
    }

    private void AcceptInvite(RoomInvite invite)
    {
        DismissInvite(invite);
        GD.Print("[friends] joining a friend's room from an invite");
        _personOpen = null;
        OpenRoomLink(invite.RoomCode);
    }

    private void DismissInvite(RoomInvite invite)
    {
        _invites = _invites.Where(i => i.Id != invite.Id).ToList();
        var client = Friends;
        _ = Task.Run(() => client.DismissAsync(invite.Id, _friendsCts.Token));
    }

    /// <summary>Live invites at the head of FRIENDS.</summary>
    private IEnumerable<MenuEntry> InviteEntries()
    {
        var now = DateTime.UtcNow;
        foreach (var invite in _invites.Where(i => i.ExpiresAt > now))
        {
            var i = invite;
            yield return new MenuEntry("invite:" + i.Id, new MenuItem($"{i.DisplayName.ToUpperInvariant()} INVITED YOU", "JOIN",
                $"Join {i.DisplayName}'s room ({RoomClient.Pretty(i.RoomCode)}) and play together."), () => AcceptInvite(i));
        }
    }

    /// <summary>A friend's page: INVITE TO MY ROOM, while this PC is in a room with a free place.</summary>
    private MenuEntry? InviteEntry(Person p)
    {
        if (!p.Friend || _room is not { InRoom: true } room || room.Pcs.Count >= LoopbackRelay.MaxPcs || RoomOnLan)
        {
            return null;
        }

        return new MenuEntry("invite", new MenuItem("INVITE TO MY ROOM", RoomClient.Pretty(room.Code),
            $"Asks {p.DisplayName} into your room: it shows in their game for 10 minutes."), () =>
        {
            if (_inviteSend != null || _room is not { InRoom: true } r)
            {
                return;
            }

            _crowd.MenuConfirm();
            _inviteSendTo = p.DisplayName;
            var client = Friends;
            _inviteSend = Task.Run(() => client.InviteAsync(p.Username, r.Code, _friendsCts.Token));
        });
    }
}
