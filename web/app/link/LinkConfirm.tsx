"use client";

import { useState, useTransition } from "react";
import { answerDevice, type LinkResult } from "./actions";

/** Approve / Not me for one device code, then what to do next. */
export default function LinkConfirm({ code, device }: { code: string; device: string }) {
  const [pending, start] = useTransition();
  const [result, setResult] = useState<LinkResult | null>(null);
  if (result?.ok)
    return result.approved ? (
      <div role="status" className="border-l-2 border-lane-green bg-lane-green/10 px-5 py-4">
        <p className="font-display text-3xl uppercase text-lane-green">You&apos;re signed in</p>
        <p className="mt-2 text-white/80">Go back to the game: {result.device} finishes signing in by itself in a few seconds. You can close this page.</p>
      </div>
    ) : (
      <div role="status" className="cut cut-flush-tl border-l-2 border-white/30 bg-white/5 px-5 py-4">
        <p className="font-display text-3xl uppercase">Turned down</p>
        <p className="mt-2 text-white/70">Nothing was signed in. If you didn&apos;t start this, someone may have sent you their code: ignore it.</p>
      </div>
    );
  const run = (approve: boolean) => start(async () => setResult(await answerDevice(code, approve)));
  return (
    <div>
      <div className="flex flex-wrap gap-3">
        <button
          type="button"
          disabled={pending}
          onClick={() => run(true)}
          aria-label={`Sign in ${device}`}
          className="cut cut-chip inline-flex h-12 items-center justify-center bg-amber px-6 font-mono text-[13px] font-semibold uppercase tracking-[0.2em] text-ink transition-colors hover:bg-amber-hot disabled:opacity-50"
        >
          {pending ? "Working…" : "Sign in"}
        </button>
        <button
          type="button"
          disabled={pending}
          onClick={() => run(false)}
          className="cut inline-flex h-12 items-center justify-center border border-white/25 px-6 font-mono text-[13px] font-semibold uppercase tracking-[0.2em] text-white transition-colors hover:border-white/60 hover:bg-white/5 disabled:opacity-50"
        >
          Not me
        </button>
      </div>
      {result && !result.ok && (
        <p role="alert" className="mt-4 text-sm text-lane-red">
          {result.message}
        </p>
      )}
    </div>
  );
}
