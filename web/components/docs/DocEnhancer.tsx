"use client";

import { useEffect, useRef } from "react";
import config from "@/lib/mermaid-config.json";

/**
 * The bits of a doc that need the browser: copy buttons on code blocks, and diagrams (```mermaid in the
 * Markdown) that have no drawing saved yet (lib/diagrams.ts), drawn here so the diagram library loads only when needed.
 */
export default function DocEnhancer({ html, hasDiagrams }: { html: string; hasDiagrams: boolean }) {
  const ref = useRef<HTMLDivElement>(null);

  useEffect(() => {
    const root = ref.current;
    if (!root) return;
    const timers = new Set<ReturnType<typeof setTimeout>>();
    const onClick = async (e: MouseEvent) => {
      const button = (e.target as HTMLElement).closest<HTMLButtonElement>("button[data-copy]");
      if (!button) return;
      const code = button.closest(".code-block")?.querySelector("pre")?.innerText ?? "";
      try {
        await navigator.clipboard.writeText(code.replace(/\n$/, ""));
        button.textContent = "Copied";
      } catch {
        button.textContent = "Press Ctrl+C";
        const range = document.createRange();
        range.selectNodeContents(button.closest(".code-block")!.querySelector("pre")!);
        window.getSelection()?.removeAllRanges();
        window.getSelection()?.addRange(range);
      }
      const t = setTimeout(() => (button.textContent = "Copy"), 2000);
      timers.add(t);
    };
    root.addEventListener("click", onClick);
    return () => {
      root.removeEventListener("click", onClick);
      timers.forEach(clearTimeout);
    };
  }, []);

  useEffect(() => {
    if (!hasDiagrams || !ref.current) return;
    const nodes = Array.from(ref.current.querySelectorAll<HTMLElement>("pre.mermaid:not([data-processed])"));
    if (!nodes.length) return;
    let cancelled = false;
    import("mermaid").then(({ default: mermaid }) => {
      if (cancelled) return;
      mermaid.initialize(config as Parameters<typeof mermaid.initialize>[0]);
      const done = () => nodes.forEach((n) => n.removeAttribute("aria-busy"));
      mermaid
        .run({ nodes })
        .then(done)
        .catch(() => {
          // A diagram that doesn't parse shows its source text, which still reads.
          nodes.forEach((n) => n.setAttribute("data-failed", ""));
          done();
        });
    });
    return () => {
      cancelled = true;
    };
  }, [hasDiagrams, html]);

  return <div ref={ref} className="doc-body" dangerouslySetInnerHTML={{ __html: html }} />;
}
