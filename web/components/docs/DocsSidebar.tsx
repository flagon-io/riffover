"use client";

import Link from "next/link";
import { usePathname } from "next/navigation";
import { useEffect, useState } from "react";

type Group = { section: string; docs: { slug: string; title: string }[] };

/** The docs' table of contents: a sticky column on wide screens, a menu under the top bar on narrow ones. */
export default function DocsSidebar({ groups }: { groups: Group[] }) {
  const pathname = usePathname();
  const [openOn, setOpenOn] = useState<string | null>(null);
  const open = openOn === pathname; // following a link closes the menu
  const current = groups.flatMap((g) => g.docs).find((d) => pathname === `/docs/${d.slug}`);

  useEffect(() => {
    if (!open) return;
    const onKey = (e: KeyboardEvent) => e.key === "Escape" && setOpenOn(null);
    window.addEventListener("keydown", onKey);
    return () => window.removeEventListener("keydown", onKey);
  }, [open]);

  const item =
    "docs-band flex min-h-11 items-center pr-6 pl-4 text-[13px] font-semibold uppercase tracking-[0.16em] text-white/70 transition-colors hover:text-white";
  const list = (
    <div className="space-y-7">
      <ul className="border-y border-white/10">
        <li>
          <Link href="/docs" aria-current={pathname === "/docs" ? "page" : undefined} className={item}>
            Overview
          </Link>
        </li>
      </ul>
      {groups.map((g) => (
        <div key={g.section}>
          <h2 className="px-4 font-mono text-[11px] font-medium uppercase tracking-[0.24em] text-amber">{g.section}</h2>
          <ul className="mt-2 divide-y divide-white/10 border-y border-white/10">
            {g.docs.map((d) => {
              const href = `/docs/${d.slug}`;
              return (
                <li key={d.slug}>
                  <Link href={href} aria-current={pathname === href ? "page" : undefined} className={item}>
                    {d.title}
                  </Link>
                </li>
              );
            })}
          </ul>
        </div>
      ))}
    </div>
  );

  return (
    <>
      {/* Narrow screens: a bar under the site's top bar that opens the list. */}
      <div className="sticky top-16 z-40 border-b border-white/10 bg-ink lg:hidden">
        <button
          type="button"
          aria-expanded={open}
          aria-controls="docs-menu"
          onClick={() => setOpenOn(open ? null : pathname)}
          className="flex h-12 w-full items-center justify-between gap-3 px-5 text-left sm:px-8"
        >
          <span className="flex min-w-0 items-center gap-3">
            <span className="font-mono text-[11px] uppercase tracking-[0.2em] text-amber">Docs</span>
            <span className="truncate text-sm font-semibold text-white/85">{current?.title ?? "Overview"}</span>
          </span>
          <span className="flex shrink-0 items-center gap-2 text-xs font-bold uppercase tracking-[0.12em] text-white/70">
            {open ? "Close" : "Menu"}
            <svg width="16" height="16" viewBox="0 0 24 24" fill="none" stroke="currentColor" strokeWidth="2.2" strokeLinecap="round" aria-hidden="true" className={`transition-transform ${open ? "rotate-180" : ""}`}>
              <path d="m6 9 6 6 6-6" />
            </svg>
          </span>
        </button>
        {open && (
          <nav id="docs-menu" aria-label="Docs" className="max-h-[calc(100dvh-7rem)] overflow-y-auto border-t border-white/10 py-6 pr-5 sm:pr-8">
            {list}
          </nav>
        )}
      </div>

      {/* Wide screens: a sticky column. */}
      <nav
        aria-label="Docs"
        className="sticky top-16 hidden max-h-[calc(100dvh-4rem)] self-start overflow-y-auto py-12 pr-2 lg:block"
      >
        {list}
      </nav>
    </>
  );
}
