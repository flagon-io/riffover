import type { ExploreItem } from "@/lib/explore/listings";
import { site } from "@/lib/site";

/**
 * Structured data (schema.org JSON-LD) for search engines, one small builder per type, and <JsonLd> to put it
 * on a page. Only facts the site already shows go in: no ratings, reviews or counts we don't have.
 *
 * Google's required fields, per type: Organization (none; url and logo recommended), SoftwareApplication /
 * VideoGame (name, offers.price, and a rating or review for a rich result, which we leave out rather than
 * invent), FAQPage (mainEntity Questions with an acceptedAnswer), BreadcrumbList (itemListElement with
 * position, name and item), TechArticle (none; headline recommended).
 */

type Thing = { "@type": string | string[]; [key: string]: unknown };

const abs = (path: string) => (path.startsWith("http") ? path : `${site.url}${path === "/" ? "" : path}`);

const ORG_ID = `${site.company.url}/#organization`;
const GAME_ID = `${site.url}/#game`;

/** Flagon, Inc., the company behind Riffover. Other nodes point at it by @id. */
export function organization(): Thing {
  return {
    "@type": "Organization",
    "@id": ORG_ID,
    name: site.company.name,
    alternateName: "Flagon",
    url: site.company.url,
    logo: `${site.company.url}/brand/flagon-mark.svg`,
    email: site.company.email,
    sameAs: [site.company.github, site.company.linkedin, site.company.discord],
  };
}

/** The site itself. */
export function website(): Thing {
  return { "@type": "WebSite", "@id": `${site.url}/#website`, name: site.name, url: site.url, publisher: { "@id": ORG_ID } };
}

/**
 * The game: free and open source. operatingSystem says where it runs today (pre-alpha builds for all three), not what it is. A VideoGame is also a SoftwareApplication, so it carries the
 * application fields search engines read (operatingSystem, applicationCategory, offers).
 */
export function videoGame({ downloadUrl }: { downloadUrl?: string } = {}): Thing {
  return {
    "@type": ["VideoGame", "SoftwareApplication"],
    "@id": GAME_ID,
    name: site.name,
    url: site.url,
    description: site.description,
    image: `${site.url}/opengraph-image`,
    genre: ["Rhythm game", "Music game"],
    gamePlatform: "PC",
    operatingSystem: "Windows 10, Windows 11, macOS 11 or later, Linux",
    applicationCategory: "GameApplication",
    playMode: ["SinglePlayer", "MultiPlayer", "CoOp"],
    license: "https://opensource.org/license/mit",
    isAccessibleForFree: true,
    sameAs: [site.repo],
    ...(downloadUrl ? { downloadUrl } : {}),
    offers: { "@type": "Offer", price: "0", priceCurrency: "USD", availability: "https://schema.org/InStock" },
    author: { "@id": ORG_ID },
    publisher: { "@id": ORG_ID },
  };
}

export function faqPage(faqs: { q: string; a: string }[]): Thing {
  return {
    "@type": "FAQPage",
    mainEntity: faqs.map((f) => ({ "@type": "Question", name: f.q, acceptedAnswer: { "@type": "Answer", text: f.a } })),
  };
}

/** Home → … → this page. Pass the trail after Home: [{ name, path }, …]. */
export function breadcrumbs(trail: { name: string; path: string }[]): Thing {
  return {
    "@type": "BreadcrumbList",
    itemListElement: [{ name: "Home", path: "/" }, ...trail].map((c, i) => ({ "@type": "ListItem", position: i + 1, name: c.name, item: abs(c.path) })),
  };
}

export function techArticle(a: { path: string; headline: string; description: string; section: string; image?: string }): Thing {
  return {
    "@type": "TechArticle",
    headline: a.headline,
    description: a.description,
    articleSection: a.section,
    url: abs(a.path),
    mainEntityOfPage: abs(a.path),
    image: abs(a.image ?? `${a.path}/opengraph-image`),
    inLanguage: "en",
    author: { "@id": ORG_ID },
    publisher: { "@id": ORG_ID },
    about: { "@id": GAME_ID },
  };
}

const isoDuration = (sec: number) => {
  const s = Math.round(sec);
  return `PT${Math.floor(s / 60)}M${s % 60}S`;
};

/**
 * An Explore listing as a MusicRecording, only when the facts are real: a named artist and a license link.
 * A listing missing either gets no recording node (null) rather than a guessed one.
 */
export function musicRecording(item: ExploreItem): Thing | null {
  if (!item.artist.trim() || !item.license.url) return null;
  return {
    "@type": "MusicRecording",
    name: item.title,
    url: abs(item.href),
    byArtist: { "@type": "MusicGroup", name: item.artist },
    license: item.license.url,
    ...(item.durationSec ? { duration: isoDuration(item.durationSec) } : {}),
    ...(item.coverUrl ? { image: item.coverUrl } : {}),
    ...(item.credit ? { creditText: item.credit } : {}),
    isAccessibleForFree: true,
  };
}

/** The JSON-LD script tag. Several nodes go in one @graph so they can point at each other. */
export function JsonLd({ data }: { data: (Thing | null)[] }) {
  const graph = data.filter((d): d is Thing => d !== null);
  if (graph.length === 0) return null;
  const json = JSON.stringify({ "@context": "https://schema.org", "@graph": graph }).replace(/</g, "\\u003c");
  return <script type="application/ld+json" dangerouslySetInnerHTML={{ __html: json }} />;
}
