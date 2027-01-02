# Online multiplayer: design

Playing one song together from several PCs (four players at a time, up to eight PCs in a room): what's shared, how the song starts on every PC together, how the PCs talk, and the order it was built in. Repository only (no frontmatter).

**Where it stands:** live in the pre-release. The relay (`services/rooms`) runs on Cloudflare at `wss://rooms.riffover.com/rooms`, and on Node anywhere else; both are tested in CI. Opening a room there needs a Riffover account; joining works as a guest. The game's side is `game/src/Online/Rooms/` and `Main.Room.cs` (`RoomsLive` switches PLAY ONLINE on; `--relay=` or `RIFFOVER_RELAY` points a game at another relay). Friends who are in a room with a free place show IN A ROOM · JOIN on the game's FRIENDS page ([accounts and scores](accounts-and-scores.md#profiles-and-friends)). To try it locally, see [Development](development.md#online-rooms).

## What we're building

- **Rooms on Riffover's relay, or on this network.** A relay room works between any PCs with the internet; a room on this network is hosted by one PC's game and needs no internet or account (see [Rooms on this network](#rooms-on-this-network)).
- **Friends, not strangers.** One player opens a room and gets a short code (`K7Q-2MX`). The others type it in, or open an invite link (`riffover.com/room/K7Q-2MX`, whose page opens `riffover://room/K7Q2MX`), or join from FRIENDS. No matchmaking, no public rooms, no voice or text chat, and no way to find a room you weren't given: the code is the only way in.
- **Who can join** (WHO CAN JOIN MY ROOMS, on the room screen and in Settings → PRIVACY, remembered): FRIENDS + CODE (the default: friends see the room on their FRIENDS list and join in one press; anyone else needs the code) or CODE ONLY (friends see you're in a room, not which one). The host's choice goes to the room's PCs in its `doing` message, and a PC shares the code with its friends only while the host allows it and a place is free. Rooms are never public.
- **Four players at a time, up to eight PCs**, any mix of guitar, bass, drums and vocals: the same four seats as local multiplayer. One PC can bring more than one player (two on one PC and one each on two more, say). Everyone else in the room watches, and anyone can swap between playing and watching between songs (see [Who plays](#who-plays)).
- **Co-op first.** Everyone plays in one band, and the band's results come at the end: what local multiplayer has today. A head-to-head mode (same part, scores side by side) is a small step after that and is listed under [Later](#later).
- **Online play never changes offline play.** With no room open, the game doesn't touch the network. A room that can't be reached says so ([Riffover keeps working without us](works-without-riffover.md)).

Not in v1: ranked online play, cross-room leaderboards.

## What's already there

Local multiplayer was built with remote seats in mind ([Architecture](architecture.md), "The remote seam"):

- `Lobby` already knows a seat can be **remote** (`SeatOwner.Remote(peerId, name)`, `Lobby.SeatRemote`, `Release`), and only a local seat can be the **account seat** that uploads.
- `ISeatState` is a seat's state as the HUD needs it. `SeatSnapshot` is one as data, with a hit or miss mark per note.
- `ISeatFeed` carries snapshots: `Publish` and `TryLatest`, neither of which waits. `InMemorySeatFeed` stands in for the network today. When the lobby has a remote seat, local seats publish to it every frame, a remote seat's judge holds only its notes for drawing, and its gems are marked from its snapshot.
- `JudgeChart.Fingerprint()` is a SHA-256 of a part's canonical notes, already used to tie replays to a chart.

What's missing: a network, a room, agreeing on a song, and starting it together.

## The model: every PC judges its own players

Each PC judges only the players sitting at it, from its own audio, exactly as it does offline, and shares the results. Nobody judges anyone else's inputs, and nothing about a player's run waits on the network.

This sidesteps the hard part of online rhythm games. Inputs never cross the network to be judged, so network latency never touches timing: a hit is judged against the music coming out of your own speakers. What the network carries is a picture of everyone else's run (their score, streak, Surge, health and which notes they hit) for the HUD and the band's results. If a snapshot arrives 150 ms late, a friend's gem changes color 150 ms late. Nothing else happens.

The cost is trust: a PC could lie about its players' scores. That's fine for friends playing together, and online runs don't feed anything ranked beyond each player's own replay. Their replay uploads from their own PC and is re-judged by the server like any other ([Accounts and verified scores](accounts-and-scores.md)).

## Rooms and seats

- **The host** is the PC that opened the room. It picks the song, starts it, and decides who sits where.
- **The room outlives its host.** When the host leaves (LEAVE ROOM, or its game closes and doesn't come back within 30 seconds), the room passes to the PC that joined first among the signed-in ones that are still here; opening a room takes an account, so hosting one does too. Everyone is told who hosts now. A song under way plays on, and the new host answers RESUME and sends PCs that come back into the song. Between songs, the new host keeps the pick if it has the same chart, and otherwise takes it back so it can pick again. Who plays doesn't change: the players with places keep them, in order. The host can also hand the room over from the room's page (MAKE HOST, signed-in PCs only), and stays in the room as an ordinary PC. With nobody signed in left to take over, the room closes and everyone is told why. A room on this network runs inside its host's game, so it still ends with the host.
- **Seats:** a room plays up to four players. Each PC seats its own players as it does locally (one per guitar, drum kit or microphone) and shares their parts and ready; every PC shows its own players first and the others after them, as remote seats with the owner's name.
- **Names:** an account's display name, or "Player 3" for a guest. Guests can join without an account (a room code is enough), so a friend can try it before signing up; opening a room takes an account. Only signed-in players' replays upload. Removing a guest from a room lasts only until they rejoin with the code; the host can open a new room for a fresh code. The host removes a PC from one REMOVE A PC row (left and right pick the PC, and it asks first).
- **Who's where, in a song:** each player's score card says THIS PC, ONLINE · SAM (blue) or ON THIS NETWORK · SAM (green), named by their PC. Another PC's highway has rails in that colour, a faint wash of it and quieter lines, and is a little see-through (more online than on this network); its notes stay solid. Players on this PC keep the plain highway.
- **Who plays:** see the next section. Each PC shows only the players with places, its own first.
- **Ready:** the part select screen works as it does locally, with remote seats shown with their owner's name. The host can start when every seat is ready.

## Who plays

A room holds up to eight PCs, so friends can hang out in one, but a song has four places. The **host decides who has them** so that every PC agrees: each PC claims seats for its own players (its `seat` message, numbered with `seq`), and the host grants places first come first served and tells the room with `roster` (`RoomRoster`). A player keeps their place until their PC stops claiming it. Two PCs adding a player at the same moment can't push a room past four: the host hears one claim first.

- **Watching.** A PC with no player in a place watches. Its own lobby has no seat (`Lobby.Watch`), so every seat shows the room's players. It gets the song like anyone (a watcher that can't play the pick doesn't hold the song up), and when the host starts the song it comes along from the room's page or its results, or with WATCH THE SONG once it's under way (the same catch-up as a player joining late). It judges nobody, saves and uploads nothing, and its results show everyone's cards. Esc while watching goes back to the room's page: a watcher never pauses the room, though the room's pauses still pause it.
- **Swapping.** Between songs, WATCH INSTEAD on the room's page gives this PC's places up, and PLAY takes an open one (shown as N PLACES OPEN, or FULL). The next claim in line gets a freed place.
- **Turned down.** A PC that joins a full room, or adds a player as the last place goes elsewhere, is told so: its extra player leaves, or the whole PC watches when its player 1 had no place. A PC only takes "not in the roster" as a no once the roster's `seen` shows the host had read that claim.
- **A watching host** still picks songs (part select is skipped: the pick goes straight to the room) and starts them with START on the room's page once every player is ready and has the song.

The room's page lists the four places in the roster's order and, under them, who's watching.

## Rooms on this network

PCs on the same network can play with no internet, no account and none of Riffover's servers: the way to play together when they're out of reach ([Riffover keeps working without us](works-without-riffover.md)). PLAY ONLINE → OPEN A ROOM ON THIS NETWORK makes this PC's game the relay: `LanRoomHost` serves a `LoopbackRelay` (the relay's rules in memory) over WebSockets on TCP 47821 (any free port if that's taken), and the host's own game talks to it in memory. Other PCs on the network see the room on their PLAY ONLINE page (JOIN SAM'S ROOM) and join with one press: `LanFinder` broadcasts `{"riffover":"find"}` to UDP 47820 every 1.5 s, and the host's `LanBeacon` answers with the room's code, name, port, players and PCs. Everything in the room is the same `RoomClient` as online: seats, who plays, watching, agreeing on the song (a guest still downloads free songs from Explore when it has the internet, or gets imported songs from the host's PC), starting together on the host's clock, pausing.

- **Only the network.** Internet players can't reach a room hosted on a PC; that's what relay rooms are for, and they work for PCs on the same network too. A room on this network never goes to friends lists or invites and has no code to copy. A guest's game that closes offers REJOIN on its next launch, at the host PC's address, while the host is still playing; the host's own room ends with the host's game. The host listens on IPv4 and IPv6, and PCs find rooms by IPv4 broadcast and by the IPv6 link-local group `ff02::7269:6666` (a room heard both ways is listed once, at its IPv4 address). A host left alone for 20 seconds is told what to check: the same network (guest Wi-Fi keeps PCs apart) and the firewall, which Windows asks about the first time and which, declined, hides the room. A PC only looks for rooms while PLAY ONLINE is open outside a room.
- **Not private.** Anyone on the network who asks gets the room's code and can join, as with any game on a home network. Guest Wi-Fi and networks that keep PCs apart block both finding and joining.
- **Firewalls.** The first time a game hosts or looks, Windows may ask whether Riffover may use the network; the others can't find or join the room unless it's allowed (for the kind of network the PC is on).
- **Limits** as the relay's for each network socket: 256 kB a message, 120 messages a second (bursts of 240), text only, 16 sockets at once; a network PC may only join the room the host opened. The host closing the room closes it for everyone.
- **Trying it on one PC:** `--room=lan` hosts and `--room=lan-join` joins the first room found, in builds run from source (each copy with its own `APPDATA`, as below).

## Agreeing on the song

Every PC needs the same chart and its own way to hear the song. When the host picks a song, the room sends its track key and the fingerprint of the host's chart (its note files). Each PC answers with one of:

| Answer | When | What the player sees |
|---|---|---|
| **Have it** | Same chart (fingerprints match) and audio this PC can play | Ready to go |
| **Can get it** | A free Explore song not downloaded yet, or an imported song with its own audio on the host's PC | "Get it?" GET IT downloads it from Explore or from the host's PC (see below), then part select opens |
| **Different chart** | Audio this PC can play, but another version of the chart or none | "Your chart is different from the host's. Get theirs?" YES downloads it (see below), then ready |
| **Can't play it** | Not in their library, or a music-app song with no music app on this PC | "This song isn't on your PC" |

In practice the catalog's free songs are the reliable choice: everyone can download the same chart and audio. Imported and AUTO CHART songs work when the charts match, which mostly means friends who imported the same pack. Songs heard through a music app work too: each PC plays from its own app, as it does offline, so every player needs the song in their own app, and a song played over a music app is never sent.

**Getting the host's song.** A PC without the host's pick is asked first ("Get “X” from <host>?", GET IT / CANCEL); the host's part select shows that PC deciding, then its progress. A free Explore song downloads from Explore, as it does from the EXPLORE screen. An imported song whose folder has its own audio is sent from the host's PC: the host zips its song files (charts, `song.ini`, audio, art, video; nothing else, at most 300 files and 400 MB) and sends them through the room in pieces, about 2 MB/s. The guest unpacks them strictly (no paths outside the folder, sizes checked) into its own `shared` folder, imports it like any song folder, and part select opens. The player keeps the song afterwards, with their other songs. The prompt says "Only share songs you have the rights to share"; Riffover doesn't otherwise check what's in a player's folders. Charts that play over a music app, and AUTO CHART songs, are never sent this way: there's no audio to send. Every PC still plays its own copy; audio is never streamed during a song.

The song picker in a room marks songs everyone has, and the host can filter to just those.

**Sending the chart.** When a PC has the song's audio but not the host's chart (a different version, or an AUTO CHART of their own), that player is asked first: "Your chart for this song is different from the host's. Get the host's chart?" (GET CHART / NOT NOW). Their own chart is never replaced without asking. NOT NOW leaves them not ready, and the host sees why and can pick another song. On GET CHART, the host's PC sends the chart through the room: its `song.ini` and `notes.mid`, a few hundred kB at most, never any audio. The receiving PC checks the fingerprints, keeps it in the library as another version of the song (marked as from the room and who sent it, like any chart's provenance), and plays it. A chart is sent only to PCs in the room, only for the song being played, and the receiving player sees whose chart it is. A song that's only a chart on the host's PC, with no audio on the guest's, is still "Can't play it".

## Songlists

The host can play one of their songlists with the room (PLAY A SONGLIST on the room's page): the room plays its songs one after another. Only songs the host can play go on it, in the list's order. Each PC treats each song like any pick: a PC without it gets it, gets the host's chart, or sits it out, as above.

- **The first song** opens part select as usual, and the host starts it.
- **After each song** the results stay up for 15 seconds, then the next song opens on every PC. The host can go sooner (NEXT) or STOP THE LIST; guests see what's up next. A PC on the results when the pick comes goes straight to part select.
- **Every song after the first** opens with each player on the part they played, already ready, where the song has that part at that difficulty and they can still play it. Anyone else picks as usual, and a player who wants another part backs out of ready. Once everyone's ready, the host's game starts the song itself three seconds later.
- **At the end of the list** the host is back on the room's page, picking songs one at a time.

Every PC keeps the list (`setlist`), so a new host carries on with it: CONTINUE on the room's page picks the song the list is on. Code: `Main.RoomSetlist.cs`.

## Tours

The host can take the room on their tour (TOUR on the room's page, `Main.Tour.cs`): everyone plays each gig together. The tour is the host's own (its songs, stops, chances and boosts, kept in their `tour.json`), so it carries on alone, with a couch band or with another room later.

- **The host picks** the gig and the boosts. While others are in the room, gigs keep to songs they can get (free ones from Explore, and songs with their own audio) when there are at least three.
- **Every PC hears the gig** (`tour`) before its song's pick: the venue, the goal and the host's boosts, so the stage, HOT START, LOOSE HANDS and LOYAL CROWD are the same for all. HIT FEEL stays standard, as in every room, and a tour is always one band, never head to head.
- **The goal counts everyone** who's still playing: the average, or the best streak. A player whose PC goes quiet is left out. Everyone sees where the band stands during the song.
- **A moment after the song** (1.5 s, for the last notes from the other PCs) the host's game decides, and sends `tour` again with the result. Everyone who played wins the fans for their own band, and the venue opens for them too.
- **Leaving the song** as the host costs the tour a chance; a guest leaving doesn't. If the host's place passes to another PC, the tour stays with the player whose it is.

Code: `Main.RoomTour.cs`, `RoomTour`.

When someone in the room can't play what's on offer, the host backs out to the tour's first page and picks **OTHER SONGS**: three other gigs, or another song for the set they're in. It costs nothing. A guest who moves on from the results before the host's game has counted everyone's notes still gets the gig's fans. If the host's game vanishes in the middle of a gig, nobody decides it: the song plays on, and the gig is the host's to play again.

## Harmonies

A PC has one microphone input, so it has one singer. On a song with harmonies, several singers means one on each PC, each singing a different line of the same song (the lead, or harmony 1-3).

- **Part select.** Each seat's line goes out with its part (`line` in `seats`), so every PC knows who sings what. A singer starts on a line nobody else in the band sings (the lead first, then the harmonies in order) and can still pick any line with ◀ ▶. A line someone else already has shows TAKEN; two singers can share one. Every singer's panel says their line: READY · HARMONY 2.
- **On stage.** Each PC's vocal track is its own singer's line. The band's other singers' lines are drawn in their colour with their name, and the song's lines nobody sings stay faint. A PC with no singer shows a singer from another PC.
- **Results** name each singer's line: LEAD VOCALS EXPERT, HARMONY 2 EXPERT. Each line keeps its own bests on the singer's PC.

Code: `Game/Vocals/SingerLines.cs` (which line a singer starts on), `RoomSeating.Lines` (the lines other PCs' seats picked), `Main.Vocals.cs`.

## Starting together

Every PC plays its own audio, so starting together means every PC's song time 0 falls at the same moment.

1. **A shared clock.** Each PC estimates the offset between its monotonic clock and the relay's with timestamped pings (NTP-style: the offset from the round trip with the shortest delay, out of the last eight). Over a relay a ping takes tens of milliseconds, and the shortest-round-trip estimate is good to a few milliseconds, which is all a shared start needs.
2. **The host announces a start time** a little ahead, on the relay's clock: now plus 3 s, so the message reaches everyone with time to spare.
3. **Each PC converts it to its own clock** and runs the intro it already has (pause, seek, count-in, play), timed so the song starts at that moment. The count-in already lands the song at a chosen local time (`StartCountIn`), and each PC's own START DELAY (`PlayLatencyFor`) and audio offset still apply, so a slow music app on one PC doesn't put it behind.
4. **After that, each PC follows its own audio.** There's no correction between PCs mid-song. Each PC's clock tracks its own playback, which is what judging needs, and remote gems are marked by note index from snapshots, so a few milliseconds between PCs never shows.

If a PC's audio can't start (its music app didn't play), that PC drops out of the song with the usual message, and the others play on.

## During the song

- **Snapshots:** each PC sends its seats' snapshots 15 times a second. Marks go as deltas, the notes resolved since the last snapshot, so a 2,000-note song costs bytes per message, not kilobytes. `Seq` already makes late or repeated snapshots harmless. 15 Hz is plenty for a HUD and keeps a four-PC room around a few kB/s per PC.
- **Band outcome:** each PC computes the band's state from every seat's state: its own seats and the latest snapshot of each remote one. Today's local rules apply unchanged: a seat drops out when its crowd meter empties, and the song fails only when everyone's out.
- **Pause:** any player can pause, and pausing pauses everyone. The pausing PC sends the song position it stopped at. Every PC stops, and the pause menu says who paused. RESUME (anyone) counts everyone back in together from the earliest stopped position, with a fresh start time from the host. Leaving from the pause menu leaves the room's song for that PC only.
- **A lost connection:** a remote seat that goes quiet for 3 s shows OFFLINE on its card, and its gems stop changing. If it comes back, it picks up from its next snapshot. If not, it's left out of the band's results. Local players never notice beyond that card.
- **Results:** each PC shows the band's results from the final snapshots. Local scores save as they do locally (the account seat uploads its replay, other local seats save on this PC), and remote seats' scores are only shown.

## The connection

Snapshots are small, frequent and fine to lose (the next one supersedes it), and the control messages (song pick, ready, start, pause) are rare and must arrive. One ordered connection per PC to a relay is the simplest thing that does both. At 15 Hz, a lost snapshot just means the next one arrives a bit later.

**A relay, not peer to peer.** Every PC connects out to a Riffover room service over a WebSocket, and the service forwards each message to the other PCs in the room. Compared with connecting the PCs to each other directly:

- **It always connects.** No NAT traversal, no port forwarding, and no TURN fallback to pay for anyway.
- **It keeps players' IP addresses private.** Peer to peer would hand every friend's address to everyone in the room.
- **It's tiny.** The service holds no game logic: it checks the room code, forwards messages, and drops a room when its last PC leaves.

**Where it runs.** The website runs on Vercel, which doesn't hold WebSocket connections open, so the relay runs elsewhere. Two hosts are on the table, and the choice is made before online play ships, not before it's built:

- **Cloudflare Workers with a Durable Object per room:** a room is one object that holds its sockets, WebSocket hibernation means an idle room costs nothing, and rooms start close to their first player. Needs a Cloudflare account for Flagon (Workers paid plan, $5 a month).
- **A small always-on Node server (Fly.io):** one process holds every room. Simple to reason about and to run locally, but it's ours to run and patch, and it costs the same idle or busy.

So the relay is written once and hosted either way. `services/rooms/` holds the room logic (codes, membership, forwarding, limits) with no host in it, plus two thin adapters: a Durable Object and a Node WebSocket server. Both pass the same tests, the Node one is what `npm run dev` and the game's tests connect to, and both check game sign-in tokens with the same keys as the API, so signed-in players show their names.

**In the game:** Godot's `WebSocketPeer` needs no new dependencies. A `RoomClient` (Godot-free apart from the socket, unit tested over an in-memory transport) implements `ISeatFeed` and the room's control messages, and does its sending and receiving on its own thread so the game loop never waits on it, as `ISeatFeed` already promises.

**Messages** are small JSON objects with a `type`. They're versioned only by what the service accepts, since there are no users to stay compatible with yet:

| Type | From | Carries |
|---|---|---|
| `hello` | PC | Name, account token or none, game build |
| `room` | Service | Room code, the PCs in it, who hosts |
| `seat` | PC | Claim or release a seat; its part and ready |
| `song` | Host | Song id or key, part fingerprints, difficulty per seat |
| `have` | PC | Have it / can get it / different chart / can't play it |
| `chart` | Host | The chart's files, to the PCs that answered "different chart" (in pieces under the size cap) |
| `song-request` | PC | Asks the host for its song folder |
| `song-file` | Host | The zipped song folder, to the PC that asked (in pieces under the size cap, with its progress) |
| `ping` / `pong` | PC / relay | Timestamps for the shared clock (the relay's) |
| `start` | Host | Start time on the host's clock |
| `snap` | PC | A seat's snapshot, with marks as a delta |
| `pause` / `resume` | Any / host | Stopped position; resume start time |
| `remove` | Host | Takes a PC out of the room (the relay closes it) |
| `host` | Host | Hands the room to another PC (the relay passes it on) |
| `setlist` | Host | The songlist the room is playing through, and the song it's on |
| `tour` | Host | The gig the host's tour is playing with the room, and then how it went |
| `bye` | PC | Leaving |

The service answers `hello` and `ping` itself and forwards the rest. It enforces a message rate per PC and a size cap, and rejects a room that's full or a game build it doesn't speak to.

## Wire format

Every message is one JSON object in a WebSocket text frame, with a `type`. Times are milliseconds.

**Connecting.** A PC opens `wss://<relay>/rooms` and sends `hello` first; anything else first is an error.

```json
{ "type": "hello", "name": "Chase", "token": "rva_…", "build": "0.9.0", "room": "K7Q2MX" }
```

`room` is null to open a new room. `token` is null for a guest. With a token, the relay asks the API who it is (`GET /me` with the bearer token) and uses the account's display name; a token the API refuses is treated as a guest, not an error. **Opening a room needs an account:** a `hello` with `room` null and no token the API accepts gets `error` `sign-in`. Guests only join. A relay with no API configured (local development) can't check tokens, so it lets anyone open a room. A guest's `name` is trimmed to 24 characters, and an empty one becomes "Player N".

**Rejoining.** `hello` may carry `rejoin`, the secret from this PC's last `room` message:

```json
{ "type": "hello", "name": "Chase", "token": "rva_…", "build": "0.9.0", "room": "K7Q2MX", "rejoin": "3f9c…" }
```

If it matches a PC in that room, this socket becomes that PC again: the same id, name, sign-in and, for the host, the host's role, and the relay doesn't ask the API about the token. That works whether the PC is away or its old socket is still open; the old socket is then closed with reason `replaced` and no error. A rejoin never counts against the room's eight PCs. A `rejoin` that matches nobody in the room is ignored and the `hello` is an ordinary join. Everyone, the rejoining PC included, gets `room` afterwards.

**From the relay:**

| Type | Carries |
|---|---|
| `room` | `{ code, you, host, pcs: [{ id, name, signedIn, away }], rejoin }`: sent to everyone on joining and whenever the PCs change. `you` is this PC's id (1, 2, … in join order, never reused in a room). `away` is `true` for a PC whose socket dropped and may still rejoin, and absent for a PC that's here. `rejoin` is this PC's own secret for rejoining (32 hex characters, the same for as long as the PC is in the room); each PC gets only its own |
| `pong` | `{ t, relay }`: the `t` of the PC's `ping`, and the relay's clock (ms since the Unix epoch) when it answered |
| `error` | `{ code, message }` then the socket closes. Codes: `not-found` (no such room), `full` (eight PCs), `build` (a build the relay doesn't accept), `bad-message` (not JSON, no type, `hello` twice, too big), `rate` (too many messages), `removed` (the host removed this PC), `host-left` (the host left and nobody could take over, so the room closed), `sign-in` (opening a room needs a signed-in account), `slow-down` (too many room codes tried or rooms opened from this address; wait a few minutes) |

**The shared clock** is the relay's. A PC sends `{ "type": "ping", "t": <its clock> }`, and from each `pong` takes the round trip and the offset (`relay - (t + rtt / 2)`), keeping the offset from the shortest round trip of its last eight. The host's `start` and `resume` give times on the relay's clock, so every PC converts them with its own offset. A relay is one hop from every PC, so this is more even than syncing through the host.

**Between PCs.** Every other message is forwarded: the relay adds `"from": <id>` (overwriting any `from` the PC sent, so no message uses `from` for anything else) and sends it to every other PC, or only to `to` when the message has one. Only the host may send `song`, `start`, `chart`, `resume`, `remove`, `roster`, `host` and `setlist`; the relay drops those from anyone else. `remove` (`{ "type": "remove", "pc": 3 }`) is handled by the relay: that PC gets `error` `removed` and leaves. So is `host` (`{ "type": "host", "pc": 3 }`): that PC becomes the host if it's here and may host (see below), and everyone gets `room` with the new `host`; otherwise nothing happens.

| Type | Carries |
|---|---|
| `seat` | `{ seq, seats: [{ seat, part, difficulty, ready, name, line }] }`: this PC's seats, all of them, whenever one changes (none while it watches). `seq` counts this PC's `seat` messages up from 0. `seat` is the PC's own seat number (its player 1 is 0): a player is known by their PC and that number, and each PC shows other PCs' players with places in its own open seats, after its own |
| `roster` | `{ players: [{ pc, seat }], seen: { "<pc>": seq } }` (host only): the players with the room's four places, in order, and the newest `seat` message the host had read from each PC. Sent to everyone when either changes, and to a PC that joins |
| `song` | `{ key, title, artist, chart }`: `chart` is the fingerprint of the host's chart (SHA-256 of its note files): a PC whose chart for the song has another answers `different`. An empty `key` takes the pick back: no song is picked (a new host that can't play the last one) |
| `setlist` | `{ name, at, songs: [{ key, title, artist }] }` (host only): the songlist the room plays through (at most 200 songs) and the index of the song it's on; with no `songs`, no list. Sent before the `song` it picks, and to a PC that joins |
| `tour` | `{ key, venue, stop, song, songs, goal, percent, surge, ms, loyal, result: { met, percent, fans, chances, over } }`: the gig's song, where it's played (`stop` 0 to 7), what it asks for (`goal`: `accuracy`, `streak`, `perfect` or `crowd`) and the boosts in it; `result` once it's been played. With no `key`, the room's off tour. Sent before the `song` it picks, and to a PC that joins. PCs take it only from the host, and hold every number to what a tour can ask |
| `have` | `{ key, answer: "have" \| "get" \| "different" \| "cant" }`; then `"getting"` while a catalog song downloads or a chart is sent, and `"have"` when ready |
| `chart-request` | `{ key }`: this PC said yes to the host's chart |
| `chart` | `{ key, to, part: n, of: m, data }`: the host's chart (song.ini and notes.mid as a zip, base64), in pieces of at most 48 kB |
| `start` | `{ key, at }`: the song's time 0 on the relay's clock |
| `snap` | `{ seat, seq, notes, ready, score, streak, mult, health, surge, surgeOn, acc, out, hits, misses, best, perfects, first, marks }`: `best` (longest streak) and `perfects` are for results and tour goals; `notes` is the part's note count, and `marks` a string, one letter per note from note `first` on (`H` hit, `M` missed, `.` unchanged): the notes resolved since this PC's last snap for that seat |
| `pause` | `{ at }`: the song position (seconds) this PC stopped at |
| `resume` | `{ position, at }`: play from song position `position` (seconds), counted in to start at `at` on the relay's clock |
| `resume-request` | A guest pressed RESUME: sent `to` the host, who answers with `resume` for everyone |
| `bye` | Leaving for good |

**Leaving and dropping out.** A PC that sends `bye` leaves for good, and so does one the relay closes with an error (including `removed`). A socket that closes without `bye` (the game crashed, the network dropped) leaves its PC in the room as away for three minutes (`AWAY_MS`, 180000 ms), even mid-song. An away PC keeps its place: it counts toward the room's eight PCs and keeps its places in the roster. The relay forwards nothing to an away PC; messages for it are dropped. The host may `remove` an away PC. When an away PC's time is up it is removed and everyone gets `room`. A room whose PCs are all away stays open until their time is up. A PC that comes back without its `rejoin` secret, or after its time is up, joins as a new PC.

**A new host.** The room passes on when its host leaves for good, when an away host's time is up, and when the host has been away 30 seconds (`HOST_AWAY_MS`) while a PC that may host is here; the old host, back after that, is an ordinary PC. It passes to the PC that joined first among those that may host, one that's here before one that's away. A PC may host when it's signed in, wherever opening a room needs an account (a relay with no API lets any PC host). Everyone gets `room` with the new `host`. With nobody who may host, every PC gets `error` `host-left` and the room is gone (an away host keeps the room until its time is up instead). The new host's game takes over from the last `roster` (its players keep their places, in order), sends `roster` straight away, and keeps the `start`, `pause` and `resume` it heard, so it can send `catch-up` to a PC that comes back mid-song.

**Limits.** A message is at most 64 kB. A PC may send 120 messages a second on average (bursts of 240). A room holds eight PCs, away ones included, and the relay keeps no room once its last PC leaves or runs out of time. Room codes are six characters from `23456789ABCDEFGHJKMNPQRSTUVWXYZ` (no 0/O, 1/I/L), shown as `K7Q-2MX`.

**Guessing codes.** Rooms are never public, so nobody may find one, or see who's in it, by trying codes. Per client address (an IPv6 address by its /64), the relay allows 10 failed joins (`not-found` or `full`, so a full room tells a guesser no more than a missing one) and 20 room opens in any ten minutes. An IPv6 address's /48 counts too, with four times that (40 failed joins, 80 opens): some connections get a /56 or a whole /48, and mustn't get ten guesses for each of their /64s, while neighbours sharing a /48 only meet the looser limit together. IPv4 addresses have just the one limit. Past either, every `hello` from that address gets `error` `slow-down` ("Too many room codes tried. Wait a few minutes."), in the same shape as any other error, until the oldest attempt is ten minutes old. A join that gets in, a rejoin with a valid secret, and a join refused for another reason (`build`, say) don't count. Each join takes its slot before the room is looked up and gives it back once it's known not to count, so codes sent all at once can't get past the limit. On Fly the Node host takes the address from `Fly-Client-IP` (with `RIFFOVER_TRUST_PROXY=1`; otherwise from the socket); on Cloudflare the Worker takes it from `CF-Connecting-IP` and keeps the counts in one more Durable Object per address (`LimitObject`; one per /48 for IPv6, holding its /64s' counts as well), checked before the `hello` reaches the room's object. If that object can't be reached, the Worker counts in its isolate instead: looser, since each isolate counts apart, but never no limit.

## Privacy and safety

- The relay sees display names, room codes and game messages, and stores nothing once a room closes. No IP addresses go to other players.
- Guests are anonymous: a name the room makes up, or one they type, checked against the same word list as display names.
- There's no chat, so there's nothing to moderate in v1. The host can remove a PC from the room between songs.
- The privacy page gets a short "Online rooms" section when this ships.

## Steam

Steam's friends list and invites are another way into the same rooms: INVITE FROM STEAM and JOIN GAME carry the room's `riffover://room/CODE` link (built, and off until the game has an App ID; see [Started from Steam](architecture.md#started-from-steam-gamesrcmainsteamcs-gamesrcplatformsteamcs)). The connection stays the relay, so players with and without Steam play together. Steam's own relay can replace ours for Steam-only rooms later if that ever matters; behind `RoomClient` it's a different transport, not a different design.

## Build order

1. ~~**The room protocol in memory.**~~ Done: `RoomClient` over `LoopbackRelay` (the relay's rules in memory) is tested for seats, song agreement, the shared clock, snapshots, charts, pause and resume, and leaving.
2. ~~**The room service.**~~ Done: `services/rooms`, a core with Node and Cloudflare hosts, tested over real sockets in CI. Not deployed.
3. ~~**Rooms in the game.**~~ Done: PLAY → PLAY ONLINE (open a room, or join with a code), other PCs' players on part select, the host's chart on request, starting and pausing together, and `riffover://room/CODE` links. Checked with two games on one PC against the local Node relay (`--room=open` and `--room=CODE`). A player whose PC goes quiet for 3 s shows OFFLINE (and LEFT THE SONG on results); leaving the song counts the rest of the room back in. `--net-delay=120,30` (`DelayedRoomTransport`) adds round-trip delay and jitter in development builds, to see what friends far apart get. A guest without the host's pick gets it while the room waits: free songs from Explore, imported songs with their own audio from the host's PC (`SharedSong`; checked live with an 18 MB song folder with stems). The room screen is a lobby: what the host is doing (the song they're looking at), and the room's four places with each player's avatar (drawn from their account, or made up for a guest: `RoomAvatar`), tag and part; each PC shares what it's doing (`doing`). In a song, with one player at the PC, their highway takes the middle and the other PCs' players sit smaller and faded at the sides (`StageScene.Focus`); remote notes leave the strike line on time and a miss shows once that PC reports it, snapshots go out 30 times a second with the frets held. A game that closes in a room offers REJOIN on its next launch (`user://room.json`) and comes back into a song under way at the room's moment.
4. ~~**Pick the host and deploy it.**~~ Done: Cloudflare, deployed at `wss://rooms.riffover.com/rooms`, by the Deploy room relay workflow whenever a push to `main` changes `services/rooms`. It's on the account that holds riffover.com's DNS, since a Worker's custom domain must be in its own account; it moves to Flagon with the domain. `RoomsLive` is on.
5. ~~**Rooms from the friends list.**~~ Done: the game's FRIENDS page shows which friends are online, playing or in a room, and JOIN THEIR ROOM joins a friend's room while it has a free place (the code comes with their presence, `/me/presence` in [the API](api.md#friends-and-presence)). PLAY ONLINE → JOIN A FRIEND opens it.

## Later

Nothing planned. Built since this was written: head to head (the room's MODE), invites (INVITE TO MY ROOM, and JOIN SAM'S ROOM? on the friend's side), joining a song under way (JOIN THE SONG), watching, the room passing to a new host, and [songlists played as a room](#songlists).

## Decided

- **Host:** Cloudflare (a Worker and one Durable Object per room), picked 2026-12-08. The Node server and `fly.toml` stay, tested in CI, as the way to run a relay anywhere else.
- **Guests:** may join with a room code, but only a signed-in player can open a room. Only signed-in players' scores upload.
- **Different charts:** the player is told their chart differs from the host's and asked whether to get the host's; on yes, the room sends it (above).
- **Sharing songs:** a guest may get the host's pick from the host's PC when it's an imported song with its own audio, with no check beyond a reminder to share only songs they have the rights to share (user, 2026-12-07). Charts that play over a music app are never sent.
