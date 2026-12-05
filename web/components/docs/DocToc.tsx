"use client";

import { useEffect, useState } from "react";
import type { TocEntry } from "@/lib/docs";

/** "On this page": the doc's h2s and h3s, with the section being read highlighted. */
export default function DocToc({ toc }: { toc: TocEntry[] }) {
  const [active, setActive] = useState<string | null>(null);

  useEffect(() => {
    const headings = toc.map((t) => document.getElementById(t.id)).filter((h): h is HTMLElement => !!h);
    if (!headings.length) return;
    // The active section is the last heading above a line a little below the top bar.
    const update = () => {
      let current: string | null = null;
      for (const h of headings) {
        if (h.getBoundingClientRect().top <= 140) current = h.id;
        else break;
      }
      setActive(current);
    };
    update();
    window.addEventListener("scroll", update, { passive: true });
    window.addEventListener("resize", update);
    return () => {
      window.removeEventListener("scroll", update);
      window.removeEventListener("resize", update);
    };
  }, [toc]);

  if (toc.length < 2) return null;
  return (
    <nav aria-labelledby="toc-heading" className="sticky top-16 max-h-[calc(100dvh-4rem)] overflow-y-auto py-12">
      <h2 id="toc-heading" className="font-mono text-[11px] font-medium uppercase tracking-[0.24em] text-amber">
        On this page
      </h2>
      <ul className="mt-4 space-y-1 text-[13px] leading-snug">
        {toc.map((t) => (
          <li key={t.id} className={t.depth === 3 ? "pl-3" : ""}>
            <a
              href={`#${t.id}`}
              aria-current={active === t.id ? "location" : undefined}
              className="block py-1 text-white/60 transition-colors hover:text-white aria-[current=location]:text-amber"
            >
              {t.text}
            </a>
          </li>
        ))}
      </ul>
    </nav>
  );
}
