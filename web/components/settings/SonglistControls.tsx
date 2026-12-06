"use client";

import { useRouter } from "next/navigation";
import { useState, useTransition } from "react";
import { type ActionResult, deleteSonglist, renameSonglist } from "@/app/settings/actions";
import { inputClass } from "@/components/forms";
import { rowButtonClass } from "./Section";

/**
 * Settings → Songlists: Rename and Delete for one list. Rename opens a field in place; Delete asks once more
 * before it goes. The row of buttons keeps its height (h-9) in every state, so nothing below it moves.
 */
export default function SonglistControls({ id, name, max }: { id: string; name: string; max: number }) {
  const router = useRouter();
  const [mode, setMode] = useState<"idle" | "rename" | "delete">("idle");
  const [value, setValue] = useState(name);
  const [pending, start] = useTransition();
  const [result, setResult] = useState<ActionResult | null>(null);

  const run = (action: () => Promise<ActionResult>) =>
    start(async () => {
      const r = await action();
      setResult(r);
      if (r.ok) setMode("idle");
      router.refresh();
    });

  return (
    <div className="space-y-2">
      {mode === "rename" ? (
        <form
          className="flex flex-wrap items-center gap-2"
          onSubmit={(e) => {
            e.preventDefault();
            run(() => renameSonglist(id, value));
          }}
        >
          <label htmlFor={`rename-${id}`} className="sr-only">
            New name for {name}
          </label>
          <input
            id={`rename-${id}`}
            value={value}
            maxLength={max}
            required
            autoFocus
            onChange={(e) => setValue(e.target.value)}
            className={`${inputClass} h-9 w-full max-w-xs text-sm`}
          />
          <button type="submit" disabled={pending} className="btn btn-primary btn-sm">
            {pending ? "Working…" : "Save"}
          </button>
          <button type="button" disabled={pending} onClick={() => setMode("idle")} className={rowButtonClass}>
            Cancel
          </button>
        </form>
      ) : mode === "delete" ? (
        <div className="flex flex-wrap items-center gap-2">
          <p className="text-sm text-white/80">Delete {name} and its songs?</p>
          <button type="button" disabled={pending} onClick={() => run(() => deleteSonglist(id))} className="btn btn-danger btn-sm">
            {pending ? "Working…" : "Delete list"}
          </button>
          <button type="button" disabled={pending} onClick={() => setMode("idle")} className={rowButtonClass}>
            Cancel
          </button>
        </div>
      ) : (
        <div className="flex flex-wrap items-center gap-2">
          <button
            type="button"
            onClick={() => {
              setValue(name);
              setResult(null);
              setMode("rename");
            }}
            className={rowButtonClass}
          >
            Rename
          </button>
          <button
            type="button"
            onClick={() => {
              setResult(null);
              setMode("delete");
            }}
            className={rowButtonClass}
          >
            Delete
          </button>
        </div>
      )}
      {result && (
        <p role="status" className={`text-sm ${result.ok ? "text-white/60" : "text-lane-red"}`}>
          {result.message}
        </p>
      )}
    </div>
  );
}
