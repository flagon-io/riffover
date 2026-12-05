import Link from "next/link";
import { groupDocs } from "@/lib/docs";
import { JsonLd, breadcrumbs } from "@/lib/jsonld";
import { pageMetadata } from "@/lib/meta";
import { site } from "@/lib/site";
import { getDocs } from "./data";

export const ensureStatic = "navigation";

export const metadata = pageMetadata({
  path: "/docs",
  title: "Docs",
  description: "Get started with Riffover, make songs and charts, import community charts, run your own source, and see how the game works.",
});

const sectionBlurbs: Record<string, string> = {
  Guides: "Making, importing and sharing songs and charts.",
  Reference: "File formats and protocols, field by field.",
  Developers: "How Riffover is built, for contributors.",
};

export default async function DocsIndex() {
  const groups = groupDocs(await getDocs());
  return (
    <article id="doc" tabIndex={-1} className="py-10 outline-none sm:py-14">
      <div className="max-w-3xl">
        <p className="font-mono text-[11px] font-medium uppercase tracking-[0.24em] text-amber">Overview</p>
        <h1 className="mt-2 font-display text-4xl uppercase leading-[1.02] text-white sm:text-5xl">Songs, charts and sources</h1>
        <p className="mt-5 text-lg leading-relaxed text-white/70">
          How to make songs and charts for Riffover, bring in charts you already have, and run a source of your own. These pages
          are the Markdown in the{" "}
          <a href={`${site.repo}/tree/main/docs`} rel="noopener" className="text-white underline decoration-amber/60 underline-offset-4 hover:decoration-amber">
            docs folder on GitHub
          </a>
          , so they always match the code.
        </p>
      </div>

      <div className="mt-12 space-y-12">
        {groups.map((g) => (
          <section key={g.section} aria-labelledby={`section-${g.section}`}>
            <div className="flex flex-wrap items-baseline justify-between gap-x-6 gap-y-1">
              <h2 id={`section-${g.section}`} className="font-mono text-[11px] font-medium uppercase tracking-[0.24em] text-amber">
                {g.section}
              </h2>
              {sectionBlurbs[g.section] && <p className="font-mono text-[11px] uppercase tracking-[0.16em] text-white/50">{sectionBlurbs[g.section]}</p>}
            </div>
            <ul className="mt-3 divide-y divide-white/10 border-y border-white/10">
              {g.docs.map((d) => (
                <li key={d.slug}>
                  <Link href={`/docs/${d.slug}`} className="group grid gap-x-8 gap-y-1 py-5 sm:grid-cols-[minmax(0,1fr)_minmax(0,1fr)_auto] lg:grid-cols-[minmax(0,1.1fr)_minmax(0,1fr)_auto] sm:items-baseline">
                    <span className="font-display text-2xl uppercase leading-tight text-white transition-colors group-hover:text-amber sm:text-[1.7rem]">{d.title}</span>
                    <span className="text-sm leading-relaxed text-white/65">{d.description}</span>
                    <span aria-hidden="true" className="hidden font-mono text-[11px] uppercase tracking-[0.24em] text-white/60 transition-colors group-hover:text-amber sm:block">
                      Read →
                    </span>
                  </Link>
                </li>
              ))}
            </ul>
          </section>
        ))}
      </div>
      <JsonLd data={[breadcrumbs([{ name: "Docs", path: "/docs" }])]} />
    </article>
  );
}
