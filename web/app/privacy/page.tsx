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
          note: "To be written: every account has a profile at riffover.com/u/<username>, public by default, showing the username, picture, bio, main instrument, follower counts and verified scores. A private profile shows only the name, and its scores stay off public leaderboards. Who you follow is visible to you; a follow is public on both profiles' counts. When the game is signed in it uploads a replay of each run (the chart's fingerprint, settings, the controller type and the timed inputs, no audio or recordings of you) and the server scores it. Replays are kept for personal bests and runs held for review; others are discarded after scoring. Reports you make about a run are seen only by reviewers.",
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
          heading: "Supporting Riffover",
          note: "To be written: if you support Riffover (an optional tip on the download page or in Settings), Stripe runs the checkout page and handles your card. We never see or store card details. Stripe shares the payment with us (amount, time, and the email and country you gave it) for our records, receipts, refunds and taxes. We keep the email and amount of each support payment so we can link it to your account and show a SUPPORTER badge on your profile: it links to the account you were signed in to at checkout, or, later, to an account that verifies the same email address. Supporting doesn't create an account. The badge is public on your profile; the email and amounts are not, and only you see your own support history, in Settings.",
        },
        { heading: "How it's used", note: "To be written: running accounts and Explore, security, and product emails for those who opt in." },
        { heading: "Site analytics", note: "To be written: the site counts page views and visits with Vercel Web Analytics, which uses no cookies and doesn't identify individual visitors." },
        {
          heading: "Crash and error reports",
          note: "To be written: the game and the site report crashes and errors to Sentry (run by Functional Software, Inc.) so we can fix them. A game report has the error and where it happened in the code, the game's build, your operating system, processor and graphics card, the screen you were on, and the last warnings before it; an engine crash also sends a minidump (the state of the crashing part of the game). Reports never include your account, songs, charts or files: before a report leaves your computer the game removes your user folder from any file path and your username from any text, and it doesn't attach its log. The game sends reports by default; turn them off in Settings → PRIVACY → CRASH REPORTS. The site's reports have the page, your browser and the error, with no account details; a visit that hits an error also sends a short replay of the page with all text and form fields masked. \"Report a bug\" sends what you write, your email only if you give it, and an optional screenshot. Sentry doesn't store IP addresses for our projects.",
        },
        { heading: "Who it's shared with", note: "To be written: the service providers that host the site, its database and its file storage, and Sentry for crash and error reports." },
        { heading: "Your choices", note: "To be written: changing your details, email preference and profile privacy; downloading your scores from Settings; deleting your account, which deletes your profile, badges, follows, device sessions, scores and stored replays; and asking us to delete the email and amount we keep with your support payments." },
        { heading: "Changes to this statement", note: "To be written: how changes are announced." },
      ]}
    />
  );
}
