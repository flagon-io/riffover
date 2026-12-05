import { cacheLife } from "next/cache";
import Link from "next/link";
import { GemRow } from "@/components/ui";
import Wordmark from "@/components/Wordmark";
import { pages, site } from "@/lib/site";

/** Cached into the static shell; the year refreshes on the next deploy. */
async function year() {
  "use cache";
  cacheLife("max");
  return new Date().getFullYear();
}

export default async function Footer() {
  return (
    <footer className="border-t border-white/10 bg-black px-5 py-14">
      <div className="mx-auto flex max-w-7xl flex-col gap-10 md:flex-row md:items-start md:justify-between">
        <div>
          <Link href="/" className="block w-fit" aria-label="Riffover home">
            <Wordmark detail="flat" className="h-10 w-auto" />
          </Link>
          <GemRow size={10} className="mt-5 flex w-fit" />
        </div>
        <nav aria-label="Footer" className="grid grid-cols-2 gap-x-12 gap-y-0 text-sm text-white/70 md:gap-y-3">
          {pages.map((p) => (
            <Link key={p.href} href={p.href} className="py-2.5 hover:text-white md:py-0">
              {p.label}
            </Link>
          ))}
          <a href={site.repo} rel="noopener" className="py-2.5 hover:text-white md:py-0">GitHub</a>
          <Link href="/content-policy" className="py-2.5 hover:text-white md:py-0">Content policy</Link>
          <a href={`${site.repo}/issues`} rel="noopener" className="py-2.5 hover:text-white md:py-0">Report a bug</a>
          <a href={site.api} className="py-2.5 hover:text-white md:py-0">API</a>
        </nav>
      </div>
      <div className="mx-auto mt-12 flex max-w-7xl flex-col gap-3 border-t border-white/10 pt-8 text-xs leading-relaxed text-white/45 md:flex-row md:justify-between">
        <p className="max-w-3xl">
          Riffover is an independent project and is not affiliated with, endorsed by, or sponsored by any music service or
          game publisher. All trademarks belong to their respective owners.
        </p>
        <p>© {await year()} Flagon, Inc.</p>
      </div>
    </footer>
  );
}
