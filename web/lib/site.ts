export const site = {
  name: "Riffover",
  url: "https://www.riffover.com",
  /**
   * Where the site links to the REST API. Production: api.riffover.com, which next.config.ts rewrites to this
   * app's /api. Anywhere else (localhost, Vercel previews) the same app answers at /api.
   */
  api: process.env.VERCEL_ENV === "production" ? "https://api.riffover.com" : "/api",
  repo: "https://github.com/flagon-io/riffover",
  /**
   * The company behind Riffover: the footer links back to it, and it's the publisher in the structured data.
   * Riffover has no contact channels of its own: questions, chat and press go to Flagon's.
   */
  company: {
    name: "Flagon, Inc.",
    url: "https://www.flagon.io",
    /** Terms and Privacy are Flagon's, for all its products, with a section for Riffover in each. */
    terms: "https://www.flagon.io/terms",
    privacy: "https://www.flagon.io/privacy",
    blog: "https://www.flagon.io/blog",
    handbook: "https://www.flagon.io/handbook",
    github: "https://github.com/flagon-io",
    discord: "https://discord.gg/dtYQs6rPXN",
    linkedin: "https://www.linkedin.com/company/flagon-io",
    email: "hey@flagon.io",
  },
  /** Where takedown requests and content reports go (linked from the content policy). Flagon's: riffover.com only sends mail. */
  contentEmail: "hey@flagon.io",
  title: "Riffover: play any song, bring the band",
  tagline: "Play any song. Bring the band.",
  /**
   * Where players get the game. The Windows downloads come from the rolling development build, which
   * .github/workflows/dev-build.yml republishes whenever a build is cut by hand; the download page reads its
   * manifest (lib/builds.ts) for the links, build number and date.
   */
  downloads: {
    manifest: "https://github.com/flagon-io/riffover/releases/download/dev/latest.json",
    builds: "https://github.com/flagon-io/riffover/releases/tag/dev",
  },
  description:
    "Riffover is a free, open-source rhythm game for the music you already love. If your music app plays it, Riffover can chart it in one listen. Play guitar, bass, drums or vocals with up to four players, on one PC or online in a room with friends. Record and edit your own charts and publish them to Explore. Accounts are optional: play without signing in, and it keeps working offline. Pre-alpha builds for Windows, macOS and Linux.",
};

/** The main pages, for the top bar, the 404 page and the sitemap. (The footer groups its own links.) */
export const pages = [
  { href: "/how-it-works", label: "How it works" },
  { href: "/features", label: "Features" },
  { href: "/explore", label: "Explore" },
  { href: "/shop", label: "Shop" },
  { href: "/faq", label: "FAQ" },
  { href: "/docs", label: "Docs" },
  { href: "/download", label: "Download" },
  { href: "/changelog", label: "Changelog" },
] as const;

/** The top bar's links, in the order a visitor decides: what it is, what it does, what to play it with,
 * what's left to ask. Download isn't here: it's the bar's gold button. The changelog is linked from the download page and footer. */
export const navPages = pages.filter((p) => p.href !== "/download" && p.href !== "/changelog");

/** Fret colors, shared by the 3D stage, the logo and the UI accents. Order is lane 0 → 4. */
export const lanes = {
  green: "#3ddc84",
  red: "#ff4d5e",
  yellow: "#ffd43b",
  blue: "#4dabf7",
  orange: "#ff922b",
} as const;

export const laneColors = [lanes.green, lanes.red, lanes.yellow, lanes.blue, lanes.orange] as const;
