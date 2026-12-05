import Link from "next/link";

export type RelatedLink = { href: string; title: string; line: string };

/** "Keep going": a row of descriptive links to the pages that pick up where this one stops. */
export default function Related({ links }: { links: RelatedLink[] }) {
  return (
    <nav aria-labelledby="related-title" className="border-t border-white/10 bg-ink px-5 py-14 sm:px-8 sm:py-16">
      <div className="mx-auto max-w-[76rem]">
        <h2 id="related-title" className="eyebrow text-amber">
          Keep going
        </h2>
        <ul className="mt-5 grid gap-px border-y border-white/10 sm:grid-cols-3 sm:border-y-0">
          {links.map((l) => (
            <li key={l.href} className="border-b border-white/10 last:border-b-0 sm:border-b-0">
              <Link href={l.href} className="group block py-5 sm:py-2 sm:pr-8">
                <span className="block font-display text-2xl uppercase text-white transition-colors group-hover:text-amber">
                  {l.title} <span aria-hidden="true">→</span>
                </span>
                <span className="mt-1.5 block text-sm leading-relaxed text-white/65">{l.line}</span>
              </Link>
            </li>
          ))}
        </ul>
      </div>
    </nav>
  );
}
