"use client";

import Link from "next/link";
import { useRouter } from "next/navigation";
import { useEffect } from "react";

/** "ESC Discover", like the game's back hint; Esc on the keyboard goes back too, unless something else (a field, a dialog) has it. */
export default function EscBack({ href = "/discover", label = "Discover" }: { href?: string; label?: string }) {
  const router = useRouter();
  useEffect(() => {
    const onKey = (e: KeyboardEvent) => {
      if (e.key !== "Escape" || e.defaultPrevented || e.metaKey || e.ctrlKey || e.altKey) return;
      const t = e.target as HTMLElement | null;
      if (t?.closest("input, textarea, select, [contenteditable], [role=dialog]") || document.querySelector("[role=dialog]")) return;
      router.push(href);
    };
    window.addEventListener("keydown", onKey);
    return () => window.removeEventListener("keydown", onKey);
  }, [router, href]);
  return (
    <Link href={href} className="group eyebrow inline-flex items-center gap-3 text-[11px] text-white/65 hover:text-white">
      <span className="keycap group-hover:bg-amber">Esc</span>
      {label}
    </Link>
  );
}
