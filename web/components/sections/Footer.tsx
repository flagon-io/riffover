import { cacheLife } from "next/cache";
import Link from "next/link";
import { GemRow } from "@/components/ui";
import Wordmark from "@/components/Wordmark";
import FooterAccount from "./FooterAccount";
import ReportBug from "@/components/ReportBug";
import { site } from "@/lib/site";

/** Cached into the static shell; the year refreshes on the next deploy. */
async function year() {
  "use cache";
  cacheLife("max");
  return new Date().getFullYear();
}

type FooterLink = { href: string; label: string };

/**
 * The footer's columns, grouped the way a visitor looks for things: the game, its songs, the docs, an account,
 * and the company behind it. Every link is a real page. Privacy and Terms sit in the bottom row.
 */
const groups: { id: string; heading: string; links: FooterLink[] }[] = [
  {
    id: "game",
    heading: "Game",
    links: [
      { href: "/download", label: "Download" },
      { href: "/how-it-works", label: "How it works" },
      { href: "/features", label: "Features" },
      { href: "/faq", label: "FAQ" },
      { href: "/changelog", label: "Changelog" },
      { href: "/shop", label: "Shop" },
    ],
  },
  {
    id: "explore",
    heading: "Explore",
    links: [
      { href: "/explore", label: "Browse songs" },
      { href: "/explore/upload", label: "Share a song or chart" },
      { href: "/content-policy", label: "Content policy" },
      { href: "/leaderboards", label: "Leaderboards" },
      { href: "/fair-play", label: "Fair play" },
    ],
  },
  {
    id: "developers",
    heading: "Developers",
    links: [
      { href: "/docs", label: "Docs" },
      { href: "/docs/search-protocol", label: "Source protocol" },
      { href: "/docs/api", label: "REST API" },
      { href: site.repo, label: "GitHub" },
    ],
  },
  {
    id: "account",
    heading: "Account",
    links: [], // FooterAccount: depends on whether you're signed in
  },
  {
    id: "flagon",
    heading: "Flagon",
    links: [
      { href: site.company.url, label: "Flagon, Inc." },
      { href: site.company.blog, label: "Blog" },
      { href: site.company.handbook, label: "Handbook" },
      { href: site.company.discord, label: "Discord" },
      { href: `mailto:${site.company.email}`, label: "Contact" },
    ],
  },
];

const footerLinkClass = "inline-block py-1.5 text-white/70 transition-colors hover:text-white md:py-1";

function FooterAnchor({ href, label }: FooterLink) {
  const className = footerLinkClass;
  return href.startsWith("/") ? (
    <Link href={href} className={className}>
      {label}
    </Link>
  ) : (
    <a href={href} rel="noopener" className={className}>
      {label}
    </a>
  );
}

export default async function Footer() {
  return (
    <footer className="border-t border-white/10 bg-black">
      <div className="px-5 pt-14 pb-14 sm:px-8 sm:pb-16">
        <div className="mx-auto grid max-w-[76rem] gap-12 lg:grid-cols-[minmax(0,15rem)_minmax(0,1fr)] lg:gap-16">
          <div>
            <Link href="/" className="block w-fit" aria-label="Riffover home">
              <Wordmark detail="flat" className="h-10 w-auto" />
            </Link>
            <GemRow size={10} className="mt-5 flex w-fit" />
            <p className="mt-6 max-w-xs text-sm leading-relaxed text-white/70">
              An open-source rhythm game for your computer. Free to download. A product of{" "}
              <a href={site.company.url} rel="noopener" className="whitespace-nowrap font-semibold text-white underline decoration-amber/60 underline-offset-4 hover:decoration-amber">
                Flagon, Inc.
              </a>
            </p>
          </div>

          {/* Headed lists, all in the HTML at every width: two columns on phones, three on tablets, five on desktop. */}
          <nav aria-label="Footer" className="grid grid-cols-2 gap-x-6 gap-y-10 text-sm sm:grid-cols-3 lg:grid-cols-5">
            {groups.map((g) => (
              <div key={g.id}>
                <h2 id={`footer-${g.id}`} className="eyebrow text-[11px] text-amber">
                  {g.heading}
                </h2>
                <ul aria-labelledby={`footer-${g.id}`} className="mt-3">
                  {g.id === "account" ? (
                    <FooterAccount />
                  ) : (
                    <>
                      {g.links.map((l) => (
                        <li key={l.href}>
                          <FooterAnchor {...l} />
                        </li>
                      ))}
                      {g.id === "developers" && (
                        <li>
                          <ReportBug className={footerLinkClass} />
                        </li>
                      )}
                    </>
                  )}
                </ul>
              </div>
            ))}
          </nav>
        </div>
      </div>

      {/* One quiet row under a full-width rule: the disclaimer on the left, the company and legal links on the right; stacked on phones. */}
      <div className="border-t border-white/10 px-5 py-7 sm:px-8 sm:py-8">
        <div className="mx-auto flex max-w-[76rem] flex-col gap-4 text-xs leading-relaxed text-white/60 lg:flex-row lg:items-baseline lg:justify-between lg:gap-10">
          <p className="max-w-3xl lg:max-w-none">
            Riffover is an independent game, not affiliated with, endorsed or sponsored by any music service or game publisher. Trademarks belong to
            their owners.
          </p>
          <ul aria-label="Legal" className="flex shrink-0 items-baseline gap-6 whitespace-nowrap">
            <li>
              © {await year()}{" "}
              <a href={site.company.url} rel="noopener" className="transition-colors hover:text-white">
                Flagon, Inc.
              </a>
            </li>
            <li>
              <a href={site.company.privacy} className="transition-colors hover:text-white">
                Privacy
              </a>
            </li>
            <li>
              <a href={site.company.terms} className="transition-colors hover:text-white">
                Terms
              </a>
            </li>
          </ul>
        </div>
      </div>
    </footer>
  );
}
