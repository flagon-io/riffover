"use client";

import { useRouter } from "next/navigation";
import { useState } from "react";
import { inputClass, Notice, SubmitButton } from "../forms";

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
