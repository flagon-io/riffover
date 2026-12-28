import DraftLegal from "@/components/DraftLegal";
import { pageMetadata } from "@/lib/meta";

export const ensureStatic = "navigation";

export const metadata = { ...pageMetadata({ path: "/privacy", title: "Privacy Statement (draft)", description: "Draft Privacy Statement for Riffover accounts, pending legal review.", image: "/opengraph-image" }), robots: { index: false } };

export default function Privacy() {
  return (
    <DraftLegal
      title="Privacy Statement"
      intro={<p>Riffover is operated by Flagon, Inc. This page is a placeholder outline. The final statement will replace it after legal review.</p>}
      sections={[
        { heading: "Who we are", note: "To be written: the operator (Flagon, Inc.) and how to contact us about privacy." },
        { heading: "What an account stores", note: "To be written: the details collected at sign-up (email, username, country or region, email preference) and for uploads." },
        {
          heading: "Profiles and scores",
          note: "To be written: every account has a profile at riffover.com/u/<username>, public by default, showing the username, picture, bio, main instrument, follower counts and verified scores. A private profile shows only the name, and its scores stay off public leaderboards. Who you follow is visible to you; a follow is public on both profiles' counts. When the game is signed in it uploads a replay of each run (the chart's fingerprint, settings, the controller type and the timed inputs, no audio or recordings of you) and the server scores it. Friends who follow each other can race one another's best run on a song: they see its score over time, never the replay. Replays are kept for personal bests and runs held for review; others are discarded after scoring. Reports you make about a run are seen only by reviewers.",
        },
        {
          heading: "Avatars and Gravatar",
          note: "To be written: a picture you upload is cropped and re-encoded by us, which removes everything hidden in the file (camera details, GPS location), and only the re-encoded copy is kept and shown. Without an upload, and unless you turn off \"Use my Gravatar\", our server asks Gravatar (run by Automattic) whether your email has a picture, by sending a SHA-256 hash of your email address from our server only. Your browser never contacts Gravatar, and the hash never appears in our pages or links. If there's a picture, we keep our own copy and check again about once a week. Other players can report a picture; reviewers can remove it.",
        },
        {
          heading: "Signed-in devices",
          note: "To be written: signing the game in creates a device session named after the device (for example \"Riffover on Windows\"), with when it was last used and an approximate city and country taken from our host's request headers (no precise location and no IP address is stored with it). You can sign out any device, or all others, from Settings. The game stores its sign-in in the operating system's protected storage.",
        },
        {
          heading: "Online rooms",
          note: "To be written: when you open or join a room with PLAY ONLINE, the game connects to Riffover's relay (rooms.riffover.com), which passes messages between the PCs in the room. Without a room open, online play sends nothing. The relay sees the room's code; each player's name (a signed-in player's display name, which the relay gets by checking their sign-in token with our API, or a guest's typed or made-up name) and the seed their room avatar is drawn from; and what the PCs send each other to play together: parts and readiness, the song the host picks and what each PC is doing, scores and which notes each player hit during the song, and, when a friend needs them, the host's chart or song files (an imported song with its own audio), sent in pieces. The relay keeps a room only while it's open (a PC that drops out stays in it for three minutes so it can rejoin) and stores nothing once it closes, song files included. Opening a room needs an account; joining works as a guest. Each signed-in player's run uploads from their own PC like any other run. The game keeps the last room's code on your PC to offer REJOIN.",
        },
        {
          heading: "Friends and online status",
          note: "To be written: friends are people who follow each other. While the game is open and signed in, it tells our server what you're doing about once a minute: in the menus, playing a song, or in a room, with the room's code while your room has a free place. We store that activity, the room code and the time we last heard from the game, one row per account, overwritten each time. Only your friends see it: online, playing or in a room (with JOIN THEIR ROOM while it has a free place), and when you were last seen. When the game closes it signs you off. Turn it off in Settings → PRIVACY → SHOW FRIENDS I'M ONLINE: the game signs you off and stops reporting, and friends see you as offline.",
        },
        {
          heading: "Sharing songs",
          note: "To be written: if you turn on SHARE MY SONGS (signed in), the song server on your PC connects out to Riffover's relay with your sign-in token, and the songs in the folders you share are passed through the relay to whoever asks with your share code. We keep your share: its code, the name friends see, and whether people who follow you see it. The relay keeps the share's name, how many songs it has and when it was last online, so it can say a share is offline. Songs passed through the relay are not stored by it. Anyone with your code can download what you share. Only share songs you have the rights to share.",
        },
        {
          heading: "Supporting Riffover",
          note: "To be written: if you support Riffover (an optional tip on the download page or in Settings), Stripe runs the checkout page and handles your card. We never see or store card details. Stripe shares the payment with us (amount, time, and the email and country you gave it) for our records, receipts, refunds and taxes. We keep the email and amount of each support payment so we can link it to your account and show a SUPPORTER badge on your profile: it links to the account you were signed in to at checkout, or, later, to an account that verifies the same email address. Supporting doesn't create an account. The badge is public on your profile; the email and amounts are not, and only you see your own support history, in Settings.",
        },
        { heading: "How it's used", note: "To be written: running accounts and Explore, security, and product emails for those who opt in." },
        { heading: "Site analytics", note: "To be written: the site counts page views and visits with Vercel Web Analytics, which uses no cookies and doesn't identify individual visitors." },
        {
          heading: "Crash and error reports",
          note: "To be written: the game and the site report crashes and errors to Sentry (run by Functional Software, Inc.) so we can fix them. A game report has the error and where it happened in the code, the game's build, your operating system, processor and graphics card, the screen you were on, and the last warnings before it; if the game itself crashes, the report is cleaned and sent the next time it starts, and never includes a copy of the computer's memory. Reports never include your account, songs, charts or files: before a report leaves your computer the game removes your user folder from any file path and your username from any text, and it doesn't attach its log. The game sends reports by default; turn them off in Settings → PRIVACY → CRASH REPORTS. REPORT A PROBLEM in the game sends only when the player presses SEND: what they typed, the game's log from this session and the one before (which names songs they played), their controllers, system, screen and game settings, with the user folder, username and songs folders taken out. The site's reports have the page, your browser and the error, with no account details; a visit that hits an error also sends a short replay of the page with all text and form fields masked. \"Report a bug\" sends what you write, your email only if you give it, and an optional screenshot. Sentry doesn't store IP addresses for our projects.",
        },
        { heading: "Who it's shared with", note: "To be written: the service providers that host the site, its database, its file storage and the rooms relay, and Sentry for crash and error reports. In a room, the other players see your name, avatar, parts and scores; your friends see your online status." },
        { heading: "Your choices", note: "To be written: changing your details, email preference and profile privacy; downloading your scores from Settings; turning off SHOW FRIENDS I'M ONLINE and SHARE MY SONGS; deleting your account, which deletes your profile, badges, follows, device sessions, scores and stored replays; and asking us to delete the email and amount we keep with your support payments." },
        { heading: "Changes to this statement", note: "To be written: how changes are announced." },
      ]}
    />
  );
}
