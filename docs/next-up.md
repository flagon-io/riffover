# Next up

Where Riffover's development stands and what comes next, in order, so work can pick up from here. This doc stays in the repository and isn't published on the site. Update it when something here is done or the order changes.

Last updated 2026-12-09, after dev build #13 and the band and rooms work since.

## Where things stand

- **Dev builds.** Pre-alpha builds for Windows, macOS and Linux come from the [Dev build workflow](../.github/workflows/dev-build.yml) (see [Development](development.md)). Build #13 has online rooms, invites, head to head and joining a song under way. It also has the in-game update prompt (BUILD #N IS OUT, with the build's notes) and the old-build notices (riffover.com tells builds older than `RIFFOVER_GAME_MIN_BUILD` which build to get to; see [REST API](api.md#old-game-builds)). Builds are unsigned: Windows SmartScreen warns about them.
- **Room relay.** Live on Cloudflare at `wss://rooms.riffover.com/rooms`. Deploys by itself when a push to `main` changes `services/rooms`, once its tests pass ([Deploy room relay](../.github/workflows/deploy-rooms.yml); see [its README](../services/rooms/README.md)). Last deployed 2026-12-09 by that workflow, with eight PCs to a room. The workflow's `CLOUDFLARE_API_TOKEN` secret is a token scoped to the relay's Cloudflare account and the riffover.com zone.
- **Multiplayer since build #13.** Not in a build yet:
  - PLAY opens the band lobby: up to four players on one PC.
  - Rooms hold eight PCs, and the host's PC grants the four places.
  - The other PCs watch and can swap in (WATCH INSTEAD and PLAY).
  - Rooms on this network need no account and no internet.
  - The stage makes room for a full band: bigger highways, a closer camera, and the crowd kept off the outer tracks.

  Checked on one PC with four game windows in one room on this network, using the dev flags in [Development](development.md) (`--bot`, `--guests`, `--watch`, `--start-when`). The host had two players, two windows had one each, and the fourth watched. The song started in every window, every window scored all four players, and the watching window followed along.
- **Tests.** CI runs every suite on each push to `main`: the game (C#, Windows and Linux), the website, the room relay (both hosts), the song server, and accessibility. All pass.
- **AUTO CHART.** Measured with [`tools/eval`](../tools/eval/README.md) against 84 hand-charted songs: guitar F1 0.544, drum F1 0.672 (kick 0.317, snare 0.414). The README's later sections record what was tried and why it was kept or dropped.

## 1. Play a dev build online, with people

Rooms, invites, head to head and the update prompt are tested in code (unit tests, and the relay over real sockets), but no build has been played online by people on different networks. This is the largest risk left for the release candidate. Play it on at least two PCs on different networks, ideally three or four, with one PC still on the previous build.

- [ ] **Update prompt.** A PC on the previous build sees BUILD #N IS OUT with the notes back in the menus, once. UPDATE installs and restarts; CANCEL leaves it until the next build.
- [ ] **Open and join.** A signed-in player opens a room. A guest (not signed in) joins with the code. A wrong code says so.
- [ ] **Invites.** INVITE TO MY ROOM from a friend's page, INVITE A FRIEND from the room. The friend gets JOIN SAM'S ROOM? in the menus, and NOT NOW dismisses it.
- [ ] **A song together.** The host picks, everyone chooses a part, READY, and the host starts the song with START THE SONG. Check that everyone starts together, that the other players' notes and scores show, and the results.
- [ ] **Head to head.** MODE on the room's page. Results rank the players and name the winner, and ties share a place.
- [ ] **Different charts.** A player with a different chart for the song is told and asked whether to get the host's, and the room sends it.
- [ ] **Joining late.** A PC on another page when the song starts gets JOIN THE SONG and comes in where the song is.
- [ ] **Crash and rejoin.** Kill the game mid-song on one PC and reopen it. It comes back to the room, including when others on the same network have just mistyped codes.
- [ ] **Leaving.** LEAVE ROOM, the host leaving (the room closes and says so), and a removed PC.
- [ ] **Two on one PC, two elsewhere.** Two players join the band on one PC (PLAY, then Green on the second guitar), take it online, and two more PCs join: all four play one song, every PC shows the same four.
- [ ] **Watching and swapping.** Six PCs in one room: the fifth and sixth watch (WATCHING: under the places), see the song's highways, and Esc only takes them back to the room. WATCH INSTEAD on a player's PC, then PLAY on a watcher's: the place moves. A watching host starts a song from the room's page.
- [ ] **Rooms on this network.** Two or three PCs on one home network with the internet unplugged: OPEN A ROOM ON THIS NETWORK, the others see JOIN …'S ROOM, and a song plays together. Note whether Windows asked about the firewall, and what happens if it's declined.
- [ ] **A full band on real screens.** Four highways at 16:9, 16:10 (Steam Deck), ultrawide and a portrait window: every highway, its meters and its callouts fit, and nobody in the crowd stands on a highway. Also one player per PC with three or four in the room (the wide view, with the other PCs' highways faded at the sides).
- [ ] **Real controllers in the band lobby.** Two guitars, a drum kit and a controller on one PC: each joins with Green or Start, a guest leaves with Red or Esc on their own device, and a guest's device can't steer the menus. So far only stand-in devices have been tried.
- [ ] **Bad networks.** A slow or lossy connection (a phone hotspot). Note what timing feels like.
- [ ] **Offline.** With no network, everything but online play works as before ([Riffover keeps working without us](works-without-riffover.md)).

File what breaks as GitHub issues, with the build number and each PC's log (Godot's `user://logs/godot.log`, in the game's user folder).

## 2. AUTO CHART: guitar lanes

Notes land at the right times (guitar F1 0.544), but which lane each note is on barely follows the music. Matched notes are on the hand-made chart's lane 23–37% of the time, where chance is 20%. Matched pairs move the same way as the hand-made chart's 0.445 of the time, where chance is about 0.33. Lanes are what make a chart feel played rather than generated, so they're the next charter work.

- **Measure.** `dotnet run --project tools/eval -c Release -- <songs> --pitch` shows whether the analysis' pitch moves with the hand-made lanes. `--pitchlab` scores other ways of reading pitch without charting. `--part=guitar` shows what a separated guitar would give: the upper bound for separation.
- **Where to look.** The lane planner in [`ChartRules.cs`](../game/src/Charts/Learn/ChartRules.cs) (`LaneWrongWay`, `LaneMissedMove`, `LaneSameMove`, `LaneStepError`, `LaneRangePull`) and the pitch read in [`ChartGenerator.cs`](../game/src/Charts/Learn/ChartGenerator.cs) (`PitchMethod`). The eval README's "Lanes follow the music" and "1.3.1: root-note pitch" sections record what's been tried.
- **Snares** have hit what band energy can tell apart (see the eval README's drums section). More needs a separated drum signal, which is a bigger piece of work than tuning.

## 3. Sign the Windows builds

Signing stops SmartScreen's warning. Everything in the game is ready for it: the updater checks signed installers (`InstallerSignature`), and a signed copy only takes signed updates. The certificate will come from Azure Artifact Signing, under Flagon, Inc. That's waiting on the company's identity validation, and private notes on that are kept outside this repository.

Once there's a certificate profile:

- [ ] Replace the PFX steps in [`dev-build.yml`](../.github/workflows/dev-build.yml) (`WINDOWS_SIGN_CERT`, `WINDOWS_SIGN_PASSWORD`) with `azure/artifact-signing-action`, signed in with GitHub OIDC (an Entra app registration with a federated credential for this repository, given the Artifact Signing Certificate Profile Signer role). Every signature needs a timestamp (`http://timestamp.acs.microsoft.com`), as the certificates last three days.
- [ ] Keep the step that checks each signature and writes `installer.signer` into `latest.json`.
- [ ] Update the signing paragraph in [Architecture](architecture.md) and the "Not signed by a developer" line in the release notes.
- [ ] Consider pinning the certificate's issuer as well as its name (see Known gaps).

## Known gaps

Found in review and left on purpose for now. None of them blocks play.

- **Watching has only been tried on one PC.** A watching window followed a whole song in the four-window test, but never on another PC over the internet relay. It's in the playtest above.
- **A room on this network can't be rejoined** after the game closes (it lives in the host's game, and a guest isn't saved for REJOIN), and it's IPv4 only. If the firewall prompt is declined, nothing on the host says the others can't see it.
- **The host's REMOVE rows** grow to seven with eight PCs; they'd read better folded into one REMOVE A PC row.
- **The band layout was tuned at 1280×720.** Other shapes rely on the camera's field of view adapting; check them in the playtest.
- **The relay deploys from the syntaqx Cloudflare account.** It lives there because riffover.com's DNS does. When the domain moves to Flagon: deploy the relay there, make a Flagon token for the workflow, and revoke the old one.

- **The updater checks the signer by name.** An update must be signed with a certificate Windows trusts that names Flagon, Inc. Another company with the same name could, in principle, get such a certificate. Pin the issuer (the Artifact Signing CA) when signing goes live.
- **Room-code limits group IPv6 by /64.** One home connection is usually a /64, but some get a /56 and cloud servers a /48, which would allow more guesses per address. Grouping wider would also limit more innocent neighbours together, so this is a trade-off, not a bug.
- **The relay's fallback limiter has no automated test.** When an address's `LimitObject` can't be reached, the Worker counts in the isolate instead (`localLimits` in `services/rooms/src/worker/index.ts`). The local test setup can't make a Durable Object fail on cue.
- **The Open in Riffover client doesn't read old-build notices.** Its calls don't go through `ServerSupportHandler`. Every other call to riffover.com does, so the notice still arrives.
- **Dev builds aren't played before they're published.** Each build's notes say so. The online playtest above is the first deliberate pass.

## Later

- **STUDIO on macOS and Linux**, and STUDIO's own polish pass, wait until the rest is stable.
- **Rooms:**
  - setlists played as a room;
  - the host passing the room on, so a room survives its host leaving;
  - rejoining a room on this network ([Online multiplayer: design](online-multiplayer.md#later)).
- **Go-live** dashboard steps (Stripe, Vercel, email) are in the [Go-live checklist](go-live.md). They're not scheduled yet.
