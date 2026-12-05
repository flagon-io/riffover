"use client";

import { useId, useState, useTransition } from "react";
import { report, reportAvatarOf } from "@/app/u/actions";

/** "Report" on a score (a reviewer looks at the replay) or on a player's avatar (`avatarOf`): a short reason, then review. */
export default function ReportButton({ playId, avatarOf, label = "Report" }: { playId?: string; avatarOf?: string; label?: string }) {
  const [open, setOpen] = useState(false);
  const [reason, setReason] = useState("");
  const [result, setResult] = useState<{ ok: boolean; message: string } | null>(null);
  const [pending, start] = useTransition();
  const id = useId();
  if (result?.ok) return <span className="text-xs text-white/60">Reported</span>;
  if (!open)
    return (
      <button type="button" onClick={() => setOpen(true)} className="font-mono text-[10px] uppercase tracking-[0.18em] text-white/60 hover:text-lane-red">
        {label}
      </button>
    );
  return (
    <form
      className="flex flex-wrap items-center gap-2"
      onSubmit={(e) => {
        e.preventDefault();
        start(async () => setResult(avatarOf ? await reportAvatarOf(avatarOf, reason) : await report(playId ?? "", reason)));
      }}
    >
      <label htmlFor={id} className="sr-only">
        What looks wrong
      </label>
      <input
        id={id}
        value={reason}
        onChange={(e) => setReason(e.target.value)}
        maxLength={500}
        placeholder="What looks wrong?"
        className="cut-sm h-8 w-48 border border-white/20 bg-black/40 px-2 text-sm focus:border-amber focus:outline-none"
      />
      <button type="submit" disabled={pending} className="cut-sm h-8 border border-lane-red/60 px-3 font-mono text-[10px] uppercase tracking-[0.18em] text-lane-red disabled:opacity-50">
        Send
      </button>
      <button type="button" onClick={() => setOpen(false)} className="font-mono text-[10px] uppercase tracking-[0.18em] text-white/60">
        Cancel
      </button>
      {result && !result.ok && <span className="text-xs text-lane-red">{result.message}</span>}
    </form>
  );
}
