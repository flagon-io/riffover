"use client";

import { useRouter } from "next/navigation";
import { useState, useTransition } from "react";
import type { ActionResult } from "@/app/settings/actions";
import { rowButtonClass } from "./Section";

/**
 * A button that runs one bound server action (sign out this device, unfollow) and says how it went. The
 * message is announced, and stays put where the button was once the row is gone.
 */
export default function ActionButton({ action, children, className = rowButtonClass, label, disabled }: { action: () => Promise<ActionResult>; children: React.ReactNode; className?: string; label?: string; disabled?: boolean }) {
  const router = useRouter();
  const [pending, start] = useTransition();
  const [result, setResult] = useState<ActionResult | null>(null);
  return (
    <div className="flex flex-col items-start gap-2 sm:items-end">
      <button
        type="button"
        aria-label={label}
        disabled={pending || disabled}
        onClick={() =>
          start(async () => {
            const r = await action();
            setResult(r);
            router.refresh();
          })
        }
        className={className}
      >
        {pending ? "Working…" : children}
      </button>
      <p role="status" className={`max-w-xs text-sm sm:text-right ${result?.ok === false ? "text-lane-red" : "text-white/60"}`}>
        {result?.message}
      </p>
    </div>
  );
}
