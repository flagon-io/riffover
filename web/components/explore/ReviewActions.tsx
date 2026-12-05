"use client";

import { useRouter } from "next/navigation";
import { useState } from "react";
import { inputClass, Notice, SubmitButton } from "../forms";

/** Reasons to start from. Copyright is the main one, so it's first. */
const REASONS = [
  ["Copyright", "Copyright: the audio isn't your own work or openly licensed (or we couldn't verify the license). Upload the chart on its own instead: charts are welcome for any song."],
  ["Wrong license", "The license picked doesn't match the one the music was released under. Fix the license and the credit line, and upload again."],
  ["Credit", "The credit line doesn't meet the license (it needs the title, the artist and the license). Fix it and upload again."],
  ["Chart", "The chart doesn't play properly in Riffover."],
] as const;

/** Approve or reject (with a reason the uploader sees) one pending package. */
export default function ReviewActions({ id }: { id: string }) {
  const router = useRouter();
  const [reason, setReason] = useState("");
  const [pending, setPending] = useState(false);
  const [error, setError] = useState<string | null>(null);

  async function send(action: "approve" | "reject") {
    setPending(true);
    setError(null);
    const res = await fetch(`/admin/submissions/${id}/review`, {
      method: "POST",
      headers: { "content-type": "application/json" },
      body: JSON.stringify({ action, reason: reason || undefined }),
    });
    setPending(false);
    if (!res.ok) {
      const body = await res.json().catch(() => ({}));
      return setError(body.message ?? "That didn't work.");
    }
    router.refresh();
  }

  return (
    <div className="space-y-3">
      {error && <Notice tone="error">{error}</Notice>}
      <label className="block text-xs font-bold uppercase tracking-[0.14em] text-white/60" htmlFor={`reason-${id}`}>
        Reason (needed to reject; the uploader sees it)
      </label>
      <div className="flex flex-wrap gap-2" aria-label="Start from a reason">
        {REASONS.map(([label, text]) => (
          <button
            key={label}
            type="button"
            onClick={() => setReason(text)}
            className={`cut-sm px-3 py-1.5 text-xs font-bold uppercase tracking-[0.12em] ${label === "Copyright" ? "bg-lane-red/15 text-lane-red hover:bg-lane-red/25" : "bg-white/10 text-white/80 hover:bg-white/20"}`}
          >
            {label}
          </button>
        ))}
      </div>
      <textarea id={`reason-${id}`} value={reason} onChange={(e) => setReason(e.target.value)} maxLength={1000} rows={2} className={`${inputClass} h-auto py-3`} />
      <div className="flex flex-wrap gap-3">
        <SubmitButton type="button" pending={pending} onClick={() => send("approve")}>
          Approve
        </SubmitButton>
        <SubmitButton type="button" pending={pending} variant="danger" onClick={() => send("reject")} disabled={!reason.trim()}>
          Reject
        </SubmitButton>
      </div>
    </div>
  );
}
