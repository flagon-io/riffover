import DocsSidebar from "@/components/docs/DocsSidebar";
import { groupDocs } from "@/lib/docs";
import { getDocs } from "./data";
import "./docs.css";
import { HeroBackdrop } from "@/components/PageHero";

export const ensureStatic = "navigation";

export default async function DocsLayout({ children }: { children: React.ReactNode }) {
  const groups = groupDocs(await getDocs()).map((g) => ({
    section: g.section,
    docs: g.docs.map((d) => ({ slug: d.slug, title: d.title })),
  }));
  return (
    <div className="relative bg-ink">
      <a
        href="#doc"
        className="cut-sm sr-only z-[70] bg-amber px-4 py-2 text-sm font-bold text-black focus:not-sr-only focus:fixed focus:top-20 focus:left-4"
      >
        Skip to article
      </a>
      {/* The screen title, as in the game's menus: a tracked eyebrow, the name in Anton, a rule across the page. */}
      <div className="relative isolate overflow-hidden border-b border-white/10">
        <HeroBackdrop glow="docs" base="ink" seed={13} />
        <div className="relative mx-auto max-w-7xl px-5 pt-10 pb-7 sm:px-8 sm:pt-14 sm:pb-9">
          <p className="font-mono text-[11px] font-medium uppercase tracking-[0.24em] text-amber">Riffover · Documentation</p>
          <p className="mt-1 font-display text-4xl uppercase leading-none text-white sm:text-5xl">Docs</p>
        </div>
      </div>
      <div className="mx-auto max-w-7xl lg:grid lg:grid-cols-[15rem_minmax(0,1fr)] lg:gap-10 lg:px-8">
        <DocsSidebar groups={groups} />
        <div className="min-w-0 px-5 sm:px-8 lg:px-0">{children}</div>
      </div>
    </div>
  );
}
