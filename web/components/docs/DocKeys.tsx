"use client";

import { useRouter } from "next/navigation";
import { useEffect } from "react";

/**
 * ← and → turn the page, like the prompts in the game's menus. Only when nothing else wants the keys: not in a
 * field, not with a modifier, and not while a scrollable code block or table has focus.
 */
export default function DocKeys({ prev, next }: { prev: string | null; next: string | null }) {
  const router = useRouter();
  useEffect(() => {
    const onKey = (e: KeyboardEvent) => {
      if (e.defaultPrevented || e.altKey || e.ctrlKey || e.metaKey || e.shiftKey) return;
      const t = document.activeElement;
      if (t && t !== document.body && !(t instanceof HTMLElement && t.id === "doc") && t.id !== "main") return;
      const to = e.key === "ArrowLeft" ? prev : e.key === "ArrowRight" ? next : null;
      if (!to) return;
      e.preventDefault();
      router.push(to);
    };
    window.addEventListener("keydown", onKey);
    return () => window.removeEventListener("keydown", onKey);
  }, [prev, next, router]);
  return null;
}
